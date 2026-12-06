"""Split the two Imprint creature sheets and prepare their Unity models and shared PBR atlases.

python Tools/Blender/package_imprint_summons.py <sentries.glb> <hounds.glb> --blender <blender.exe>
"""
import sys
from pathlib import Path


def export_sheet(path, output, hounds):
    import bpy
    import bmesh
    import numpy as np
    from math import pi
    from mathutils import Matrix

    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=str(path))
    sheet, = [o for o in bpy.context.scene.objects if o.type == 'MESH']
    sheet.data.transform(sheet.matrix_world)
    sheet.matrix_world = Matrix.Identity(4)
    points = np.array([v.co[:] for v in sheet.data.vertices])
    x, y, z = points.T
    if hounds:
        upper, left = z > .41, x < -.04
        layout = [('Hunter', upper & left, .96), ('PackHound', upper & ~left, .72),
                  ('Packleader', ~upper & left, 1.24)]
    else:
        upper, left = z > .40, x < -.065
        # Two complete Bastions sit one behind the other on the source sheet.
        layout = [('Familiar', upper & left, .52), ('Guardian', upper & ~left, 1.08),
                  ('ViseWarden', ~upper & left, 1.12), ('Bastion', ~upper & ~left & (y > -.04), 1.42)]
    sheet.active_material.name = output.name
    for name, mask, height in layout:
        obj = sheet.copy()
        obj.data = sheet.data.copy()
        bpy.context.collection.objects.link(obj)
        obj.name = obj.data.name = name
        bm = bmesh.new()
        bm.from_mesh(obj.data)
        if any(len({bool(mask[v.index]) for v in face.verts}) > 1 for face in bm.faces):
            raise ValueError(f'The sheet boundary cuts a triangle of {name}')
        bmesh.ops.delete(bm, geom=[v for v in bm.verts if not mask[v.index]], context='VERTS')
        bmesh.ops.remove_doubles(bm, verts=list(bm.verts), dist=1e-6)
        bm.to_mesh(obj.data)
        bm.free()
        v = points[mask]
        low, high = v.min(0), v.max(0)
        sole = v[v[:, 2] < low[2] + .055 * (high[2]-low[2])]
        center = (sole.min(0) + sole.max(0)) / 2
        center[2] = low[2]
        obj.data.transform(Matrix.Scale(height/(high[2]-low[2]), 4) @
                           Matrix.Rotation(-pi/2, 4, 'Z') @ Matrix.Translation(-center))
        bpy.ops.object.select_all(action='DESELECT')
        obj.select_set(True)
        bpy.context.view_layer.objects.active = obj
        decimate = obj.modifiers.new('Game mesh', 'DECIMATE')
        decimate.ratio = min(1., 6500 / len(obj.data.polygons))
        decimate.use_collapse_triangulate = True
        bpy.ops.object.modifier_apply(modifier=decimate.name)
        if hounds or name == 'Familiar':
            rig_mobile(obj, height, name == 'Familiar')
        else:
            rig_sentry(obj, height)
        bpy.ops.export_scene.fbx(filepath=str(output/(name+'.fbx')), use_selection=True,
            object_types={'MESH', 'ARMATURE'}, axis_forward='-Z', axis_up='Y',
            apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL', bake_space_transform=False,
            add_leaf_bones=False, bake_anim=False, mesh_smooth_type='OFF', use_tspace=True,
            path_mode='STRIP', embed_textures=False)
        print(f'{name} {len(obj.data.polygons)} triangles, height {height:.2f} m', flush=True)


def rig_sentry(obj, height):
    import bpy
    import bmesh
    # Cut a mechanical bearing at the top face of the pedestal. Each face, including
    # the two new end caps, must move rigidly with exactly one side of the joint.
    joint_z = height * {'Guardian': .118, 'ViseWarden': .116, 'Bastion': .126}[obj.name]
    combined = bmesh.new()
    for upper, name in [(False, 'Plinth'), (True, 'Crown')]:
        # The sculpted slab has irregular corner caps. Take the upper piece just
        # above them, then seat the paws on the bearing so no slab fragment swivels.
        cut_z = joint_z + (.037*height if upper else 0)
        group = obj.vertex_groups.new(name=name)
        half = bmesh.new()
        half.from_mesh(obj.data)
        cut = bmesh.ops.bisect_plane(half, geom=[*half.verts, *half.edges, *half.faces],
            plane_co=(0, 0, cut_z), plane_no=(0, 0, 1), dist=1e-6,
            clear_inner=upper, clear_outer=not upper)
        rim = [e for e in cut['geom_cut'] if isinstance(e, bmesh.types.BMEdge) and e.is_boundary]
        caps = bmesh.ops.holes_fill(half, edges=rim)['faces']
        if not caps:
            raise ValueError(f'No swivel cap for {obj.name} {name}')
        uv = half.loops.layers.uv.active
        for f in caps:
            f.normal_update()
            if (f.normal.z > 0) == upper:
                f.normal_flip()
            f.smooth = False
            for loop in f.loops:
                p = loop.vert.co / height
                loop[uv].uv = (.3086+.013*p.x, .1406+.013*p.y)
        bmesh.ops.triangulate(half, faces=caps)
        weights = half.verts.layers.deform.verify()
        for v in half.verts:
            v[weights][group.index] = 1.
            if upper:
                v.co.z = joint_z + .0015*height + (v.co.z-cut_z)*(height-joint_z)/(height-cut_z)
        part = bpy.data.meshes.new('Bearing part')
        half.to_mesh(part)
        half.free()
        combined.from_mesh(part)
        bpy.data.meshes.remove(part)
    weights = combined.verts.layers.deform.active
    for face in combined.faces:
        if len({tuple(v[weights].keys()) for v in face.verts}) != 1:
            raise ValueError('A swivel face has mixed bone assignments')
    combined.to_mesh(obj.data)
    combined.free()
    obj.data.update()
    arm_data = bpy.data.armatures.new(obj.name+'Bones')
    arm = bpy.data.objects.new(obj.name+'Rig', arm_data)
    bpy.context.collection.objects.link(arm)
    arm.select_set(True)
    bpy.context.view_layer.objects.active = arm
    bpy.ops.object.mode_set(mode='EDIT')
    base = arm_data.edit_bones.new('Plinth')
    base.head, base.tail = (0, 0, 0), (0, 0, joint_z)
    crown = arm_data.edit_bones.new('Crown')
    crown.head, crown.tail, crown.parent = base.tail, (0, 0, height*.86), base
    bpy.ops.object.mode_set(mode='OBJECT')
    obj.parent = arm
    obj.modifiers.new('Swivel', 'ARMATURE').object = arm


def rig_mobile(obj, height, familiar):
    import bpy
    import numpy as np
    from mathutils import Vector

    v = np.array([vert.co[:] for vert in obj.data.vertices]) / height
    lateral, forward, up = v[:, 0], -v[:, 1], v[:, 2]
    feet = up < .13
    middle = (forward[feet].min() + forward[feet].max()) * .5
    half_length = max(.1, np.ptp(forward[feet]) * .5)
    along = (forward-middle) / half_length

    def smooth(a):
        a = np.clip(a, 0, 1)
        return a*a*(3-2*a)

    arm_data = bpy.data.armatures.new(obj.name+'Bones')
    arm = bpy.data.objects.new(obj.name+'Rig', arm_data)
    bpy.context.collection.objects.link(arm)
    arm.select_set(True)
    bpy.context.view_layer.objects.active = arm
    bpy.ops.object.mode_set(mode='EDIT')

    def bone(name, xyz, tip, parent=None):
        b = arm_data.edit_bones.new(name)
        b.head = Vector(xyz)*height
        b.tail = Vector(tip)*height
        if parent:
            b.parent = arm_data.edit_bones[parent]

    bone('Body', (0, -middle, .44), (0, -middle, .64))
    bone('Head', (0, -(middle+.63*half_length), .56), (0, -(middle+.82*half_length), .76), 'Body')
    bone('Jaw', (0, -(middle+.68*half_length), .54), (0, -(middle+half_length), .53), 'Head')
    bone('Tail', (0, -(middle-.73*half_length), .48), (0, -(middle-half_length), .54), 'Body')
    head = smooth((along-.32)/.72) * smooth((up-.4)/.27)
    tail = smooth((-along-.75)/.48) * smooth((up-.30)/.17)
    remainder = 1-head-tail
    jaw = head*smooth((along-.66)/.32)*(1-smooth((up-.53)/.12))
    weights = {'Head':head-jaw, 'Jaw':jaw, 'Tail':tail}
    legs = smooth(((.56 if familiar else .63)-up)/.30) * remainder
    front = smooth((along+.12)/.24)
    width = max(.015, np.ptp(lateral[feet]) * .16)
    right = smooth((lateral+width)/(2*width))
    for limb, fore in [('Fore', True), ('Hind', False)]:
        for side, sign in [('L', -1), ('R', 1)]:
            key = limb+side
            foot = feet & ((along>0)==fore) & (lateral*sign>=0)
            if not np.any(foot):
                foot = feet & ((along>0)==fore)
            toe = np.median(v[foot], axis=0)
            hip = (toe[0], toe[1], .45 if familiar else .57)
            knee = (toe[0], toe[1]+(.045 if fore else -.09), .27)
            ankle = (toe[0], toe[1], .105)
            bone(key, hip, knee, 'Body')
            bone(key+'Shin', knee, ankle, key)
            bone(key+'Paw', ankle, (toe[0],toe[1]-.10,.04), key+'Shin')
            influence = legs*(front if fore else 1-front)*(right if sign>0 else 1-right)
            upper = smooth((up-.19)/.15)
            lower = smooth((up-.075)/.065)
            weights[key] = influence*upper
            weights[key+'Shin'] = influence*(1-upper)*lower
            weights[key+'Paw'] = influence*(1-upper)*(1-lower)
    bpy.ops.object.mode_set(mode='OBJECT')
    weights['Body'] = remainder-legs
    for key, w in weights.items():
        group = obj.vertex_groups.new(name=key)
        for i in np.flatnonzero(w>.0001):
            group.add([int(i)], float(w[i]), 'REPLACE')
    obj.parent = arm
    obj.modifiers.new('Gait', 'ARMATURE').object = arm
    obj.select_set(True)
    arm.select_set(True)


if __name__ == '__main__':
    if '--' in sys.argv:
        a, b, target = map(Path, sys.argv[sys.argv.index('--')+1:])
        export_sheet(a, target/'Sentries', False)
        export_sheet(b, target/'Hounds', True)
    else:
        import argparse
        import shutil
        import subprocess
        from package_vibration_hammers import pack_textures
        from imprint_emission import bake_emission
        parser = argparse.ArgumentParser(description=__doc__)
        parser.add_argument('sentries', type=Path)
        parser.add_argument('hounds', type=Path)
        parser.add_argument('--blender', default='blender')
        args = parser.parse_args()
        root = Path(__file__).resolve().parents[2]
        art = root/'Assets/Astral/Art/Summons/Imprint'
        sources = root/'SourceArt/ImprintSummons'
        sources.mkdir(parents=True, exist_ok=True)
        for source, name in [(args.sentries, 'Sentries'), (args.hounds, 'Hounds')]:
            archived = sources/(name+'.glb')
            if source.resolve() != archived.resolve():
                shutil.copyfile(source, archived)
            (art/name).mkdir(parents=True, exist_ok=True)
            pack_textures(archived, art/name)
            bake_emission(archived, art/name)
        subprocess.run([args.blender, '--background', '--factory-startup', '--python-exit-code', '1',
            '--python', str(Path(__file__).resolve()), '--', str(sources/'Sentries.glb'),
            str(sources/'Hounds.glb'), str(art)], check=True)
