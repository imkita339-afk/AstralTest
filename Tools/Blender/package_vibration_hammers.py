"""Package the three hammers supplied on one GLB sheet.

python Tools/Blender/package_vibration_hammers.py sheet.glb --blender path/to/blender
After importing, use Astral > Art > Bake vibration hammers in Unity.
"""
import sys
from pathlib import Path


def pack_textures(source, output):
    import io
    import json
    import struct
    from PIL import Image, ImageOps

    with source.open('rb') as stream:
        magic, version, _ = struct.unpack('<4sII', stream.read(12))
        if (magic, version) != (b'glTF', 2):
            raise ValueError('Expected glTF 2 binary')
        length, _ = struct.unpack('<II', stream.read(8))
        doc = json.loads(stream.read(length))
        length, _ = struct.unpack('<II', stream.read(8))
        data = stream.read(length)

    def texture(slot, size):
        image = doc['images'][doc['textures'][slot['index']]['source']]
        view = doc['bufferViews'][image['bufferView']]
        start = view.get('byteOffset', 0)
        with Image.open(io.BytesIO(data[start:start+view['byteLength']])) as original:
            return original.convert('RGB').resize((size, size), Image.Resampling.LANCZOS)

    material = doc['materials'][0]
    pbr = material['pbrMetallicRoughness']
    texture(pbr['baseColorTexture'], 2048).save(output/'Color.jpg', quality=94, subsampling=0)
    texture(material['normalTexture'], 1024).save(output/'Normal.png', optimize=True)
    mask = texture(pbr['metallicRoughnessTexture'], 1024)
    metal = mask.getchannel('B')
    smoothness = ImageOps.invert(mask.getchannel('G'))
    Image.merge('RGBA', (metal, metal, metal, smoothness)).save(output/'MetalSmooth.png', optimize=True)


def pack_meshes(source, output):
    import bpy
    import bmesh
    import numpy as np
    from mathutils import Matrix

    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=str(source))
    sheet, = [o for o in bpy.context.scene.objects if o.type == 'MESH']
    sheet.data.transform(sheet.matrix_world)
    sheet.parent = None
    sheet.matrix_world = Matrix.Identity(4)
    xs = [v.co.x for v in sheet.data.vertices]
    spans = sorted((min(xs[j] for j in p.vertices), max(xs[j] for j in p.vertices)) for p in sheet.data.polygons)
    groups = []
    for left, right in spans:
        if groups and left <= groups[-1][1] + .003:
            groups[-1][1] = max(right, groups[-1][1])
        else:
            groups.append([left, right])
    names = ('Vibration', 'Irritation', 'Carapace')
    if len(groups) != len(names):
        raise ValueError('The sheet must contain three separate silhouettes from left to right')

    finished = []
    for name, (left, right) in zip(names, groups):
        obj = sheet.copy()
        obj.data = sheet.data.copy()
        obj.name = obj.data.name = name
        bpy.context.collection.objects.link(obj)
        bm = bmesh.new()
        bm.from_mesh(obj.data)
        bmesh.ops.delete(bm, geom=[v for v in bm.verts if not left <= v.co.x <= right], context='VERTS')
        bmesh.ops.remove_doubles(bm, verts=list(bm.verts), dist=1e-6)
        bm.to_mesh(obj.data)
        bm.free()
        # Center the shaft, independently of the asymmetric head. +Z is up in Blender.
        points = np.array([v.co[:] for v in obj.data.vertices])
        foot, top = points[:, 2].min(), points[:, 2].max()
        shaft = points[(points[:, 2] > foot + .32*(top-foot)) & (points[:, 2] < foot + .48*(top-foot))]
        middle = (shaft.max(axis=0) + shaft.min(axis=0))*.5
        obj.data.transform(Matrix.Scale(2.72/(top-foot), 4) @ Matrix.Translation((-middle[0], -middle[1], -foot)))
        bpy.ops.object.select_all(action='DESELECT')
        obj.select_set(True)
        bpy.context.view_layer.objects.active = obj
        full = obj.copy()
        full.data = obj.data.copy()
        bpy.context.collection.objects.link(full)
        before = sum(len(p.vertices)-2 for p in obj.data.polygons)
        decimate = obj.modifiers.new('Game topology', 'DECIMATE')
        decimate.ratio = min(1., 4500/before)
        decimate.use_collapse_triangulate = True
        bpy.ops.object.modifier_apply(modifier=decimate.name)
        normals = obj.modifiers.new('Original surface normals', 'DATA_TRANSFER')
        normals.object = full
        normals.use_loop_data = True
        normals.data_types_loops = {'CUSTOM_NORMAL'}
        normals.loop_mapping = 'POLYINTERP_NEAREST'
        bpy.ops.object.modifier_apply(modifier=normals.name)
        bpy.data.objects.remove(full, do_unlink=True)
        obj.data.materials.clear()
        obj.data.calc_loop_triangles()
        print(f'{name}: {before} -> {len(obj.data.loop_triangles)} triangles', flush=True)
        finished.append(obj)

    bpy.ops.object.select_all(action='DESELECT')
    for obj in finished:
        obj.select_set(True)
    bpy.ops.export_scene.fbx(filepath=str(output/'VibrationHammers.fbx'), use_selection=True,
        object_types={'MESH'}, apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL',
        axis_forward='-Z', axis_up='Y', bake_space_transform=True, bake_anim=False,
        add_leaf_bones=False, path_mode='STRIP', embed_textures=False, use_tspace=True)


if __name__ == '__main__':
    if '--' in sys.argv:  # Running in Blender
        pack_meshes(*[Path(v) for v in sys.argv[sys.argv.index('--')+1:]])
    else:
        import argparse
        import subprocess
        parser = argparse.ArgumentParser(description=__doc__)
        parser.add_argument('source', type=Path)
        parser.add_argument('--blender', default='blender')
        args = parser.parse_args()
        root = Path(__file__).resolve().parents[2]
        out = root/'Assets/Astral/Art/Weapons/GravihammerProgression/Vibration'
        out.mkdir(parents=True, exist_ok=True)
        pack_textures(args.source, out)
        subprocess.run([args.blender, '--background', '--factory-startup', '--python-exit-code', '1',
            '--python', str(Path(__file__).resolve()), '--', str(args.source.resolve()), str(out)], check=True)
