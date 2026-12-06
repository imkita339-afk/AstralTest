"""Package the playable hand seals from the summoner weapon sheet.

python Tools/Blender/package_imprint_handles.py sheet.glb --blender path/to/blender
"""
import sys
from pathlib import Path


def export(source, output):
    import bpy
    import bmesh
    import numpy as np
    from mathutils import Matrix

    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=str(source))
    sheet, = [o for o in bpy.context.scene.objects if o.type == 'MESH']
    sheet.data.transform(sheet.matrix_world)
    sheet.matrix_world = Matrix.Identity(4)
    points = np.array([v.co[:] for v in sheet.data.vertices])
    x, _, z = points.T
    left, middle, right = x < -.28, (x > -.28) & (x < .045), (x > .045) & (x < .36)
    # The seven silhouettes match the weapon turnarounds. The far-right saddled form is retired.
    pieces = [('Familiar', left & (z > .373), .46), ('Guardian', middle & (z > .373), .46),
              ('Hunter', left & (z < .373), .48), ('ViseWarden', middle & (z < .373), .51),
              ('Bastion', right & (z > .33), .54), ('Packleader', right & (z < .33), .52)]
    for name, mask, height in pieces:
        verts = points[mask]
        bottom, top = np.min(verts[:, 2]), np.max(verts[:, 2])
        span = top - bottom
        grip_band = verts[verts[:, 2] > top - .095*span]
        grip = (grip_band.min(0) + grip_band.max(0))*.5
        grip[2] = top - span*.075
        scale = height/span
        obj = sheet.copy()
        obj.data = sheet.data.copy()
        obj.name = obj.data.name = name+'Seal'
        bpy.context.collection.objects.link(obj)
        bm = bmesh.new()
        bm.from_mesh(obj.data)
        if any(len({bool(mask[v.index]) for v in f.verts})>1 for f in bm.faces):
            raise ValueError(f'Separation cuts the {name} seal')
        bmesh.ops.delete(bm, geom=[v for v in bm.verts if not mask[v.index]], context='VERTS')
        bmesh.ops.remove_doubles(bm, verts=list(bm.verts), dist=1e-6)
        bm.to_mesh(obj.data)
        bm.free()
        obj.data.transform(Matrix.Scale(scale,4) @ Matrix.Translation(-grip))
        obj.data.update()
        # The marker follows the lower rim of this particular mesh, including asymmetric seals.
        sole = verts[verts[:,2] < bottom+.025*span]
        exit_point = (sole.min(0)+sole.max(0))*.5
        exit_point[2] = bottom
        socket = bpy.data.objects.new('LashSocket', None)
        bpy.context.collection.objects.link(socket)
        socket.parent = obj
        socket.location = (exit_point-grip)*scale
        bpy.ops.object.select_all(action='DESELECT')
        obj.select_set(True)
        socket.select_set(True)
        bpy.context.view_layer.objects.active = obj
        bpy.ops.export_scene.fbx(filepath=str(output/(name+'Seal.fbx')), use_selection=True,
            object_types={'MESH','EMPTY'}, axis_forward='-Z', axis_up='Y', bake_space_transform=True,
            apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL', bake_anim=False,
            mesh_smooth_type='OFF', use_tspace=True, path_mode='STRIP')
        print(name, len(obj.data.polygons),'triangles; height',height, flush=True)
        bpy.data.objects.remove(socket,do_unlink=True)


if __name__ == '__main__':
    if '--' in sys.argv:
        export(*map(Path,sys.argv[sys.argv.index('--')+1:]))
    else:
        import argparse
        import shutil
        import subprocess
        from package_vibration_hammers import pack_textures
        parser=argparse.ArgumentParser(description=__doc__)
        parser.add_argument('sheet', type=Path)
        parser.add_argument('--blender', default='blender')
        args=parser.parse_args()
        root=Path(__file__).resolve().parents[2]
        source=root/'SourceArt/Imprint/SummonerSeals.glb'
        if args.sheet.resolve()!=source.resolve():
            shutil.copyfile(args.sheet,source)
        output=root/'Assets/Astral/Art/Weapons/Imprint/Summoner'
        output.mkdir(parents=True,exist_ok=True)
        pack_textures(source,output)
        subprocess.run([args.blender,'-b','--factory-startup','--python-exit-code','1',
            '--python',str(Path(__file__).resolve()),'--',str(source),str(output)],check=True)
