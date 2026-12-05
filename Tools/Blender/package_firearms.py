"""Package the AI-generated firearm sheet (Carbine, Singularity, Squall, Buckshot) for the game.

Run:
  blender.exe -b --factory-startup --python Tools/Blender/package_firearms.py -- <source.glb> <project root>

The source is one fused mesh with the four guns laid out on a 2x2 sheet in the XZ plane,
barrels toward -X:   top row    Carbine (left)  Singularity (right)
                     bottom row Squall  (left)  Buckshot    (right)
Each gun becomes its own mesh object with the origin at the hand grip and the barrel
toward Blender -Y (Unity +Z). Up stays Blender +Z (Unity +Y).

Writes:
  Assets/Astral/Resources/Firearms/  Firearms.fbx, Firearms.rig.json, Textures/ (BaseColor, Normal, MetalSmooth)
  SourceArt/Firearms/                source copy, Firearms.blend, Textures/
"""
import bpy, bmesh, sys, json, math, shutil
from pathlib import Path
import numpy as np
from mathutils import Vector, Matrix

argv = sys.argv[sys.argv.index('--') + 1:]
SRC_GLB, ROOT = Path(argv[0]), Path(argv[1])
NAME = 'Firearms'
ART = ROOT / 'Assets/Astral/Resources' / NAME
SRC = ROOT / 'SourceArt' / NAME
for d in (ART / 'Textures', SRC / 'Textures'):
    d.mkdir(parents=True, exist_ok=True)

ROW_SPLIT_Z = 0.29     # top row above
COLUMN_SPLIT_X = -0.20 # left column below
# Hand grip centre of every gun on the sheet (Blender X, Z); measured on the side render.
GUNS = {
    'Carbine':     dict(top=True,  left=True,  grip=(-0.342, 0.400), support=[0,.040,.130]),
    'Singularity': dict(top=True,  left=False, grip=(0.352, 0.405), support=[0,.065,.185]),
    'Squall':      dict(top=False, left=True,  grip=(-0.318, 0.072), support=[0,.014,.125]),
    'Buckshot':    dict(top=False, left=False, grip=(0.268, 0.160), support=[0,-.045,.150]),
}

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
bpy.ops.import_scene.gltf(filepath=str(SRC_GLB))
source = [o for o in scene.objects if o.type == 'MESH'][0]
mw = source.matrix_world.copy(); source.parent = None
source.data.transform(mw); source.matrix_world = Matrix.Identity(4)
for o in list(scene.objects):
    if o is not source: bpy.data.objects.remove(o)

# Textures: base colour and normal as shipped; glTF metallic (B) / roughness (G) become
# Unity Standard metallic (R) / smoothness (A).
mat = source.active_material
for node in mat.node_tree.nodes:
    if node.type != 'TEX_IMAGE' or not node.image: continue
    link = node.outputs['Color'].links[0] if node.outputs['Color'].links else None
    target = link.to_node if link else None
    role = 'BaseColor' if link and link.to_socket.name == 'Base Color' else 'Normal' if target and target.type == 'NORMAL_MAP' else 'MetallicRoughness'
    img = node.image
    data = img.packed_file.data if img.packed_file else Path(bpy.path.abspath(img.filepath)).read_bytes()
    (SRC / 'Textures' / f'{NAME}_{role}.jpg').write_bytes(data)
    if role != 'MetallicRoughness':
        (ART / 'Textures' / f'{NAME}_{role}.jpg').write_bytes(data)
        continue
    w, h = img.size
    px = np.empty(w * h * 4, np.float32); img.pixels.foreach_get(px); px = px.reshape(-1, 4)
    out = np.zeros_like(px)
    out[:, 0] = out[:, 1] = out[:, 2] = px[:, 2]
    out[:, 3] = 1 - px[:, 1]
    ms = bpy.data.images.new(f'{NAME}_MetalSmooth', w, h, alpha=True)
    ms.colorspace_settings.name = 'Non-Color'
    ms.pixels.foreach_set(out.ravel())
    ms.filepath_raw = str(ART / 'Textures' / f'{NAME}_MetalSmooth.png'); ms.file_format = 'PNG'; ms.save()
    print('TEXTURE', role, w, h, 'metal mean', float(px[:, 2].mean()), 'rough mean', float(px[:, 1].mean()))
mat.name = NAME

spin = Matrix.Rotation(math.radians(90), 4, 'Z')   # barrel -X -> -Y (Unity +Z)
rig = {'version': 2, 'guns': []}
objects = []
for name, g in GUNS.items():
    obj = source.copy(); obj.data = source.data.copy(); obj.name = obj.data.name = name
    scene.collection.objects.link(obj)
    bm = bmesh.new(); bm.from_mesh(obj.data)
    drop = []
    for f in bm.faces:
        c = f.calc_center_median()
        if (c.z > ROW_SPLIT_Z) != g['top'] or (c.x < COLUMN_SPLIT_X) != g['left']: drop.append(f)
    bmesh.ops.delete(bm, geom=drop, context='FACES')
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context='VERTS')
    bm.to_mesh(obj.data); bm.free()
    gx, gz = g['grip']
    obj.data.transform(spin @ Matrix.Translation((-gx, 0, -gz)))
    V = np.empty(len(obj.data.vertices) * 3, np.float32); obj.data.vertices.foreach_get('co', V); V = V.reshape(-1, 3)
    lo, hi = V.min(0), V.max(0)
    # Muzzle: centre of the frontmost 1.5 cm of the barrel.
    front = V[V[:, 1] < lo[1] + 0.015]
    muzzle = front.mean(0)
    # Blender (x, y, z) -> Unity (-x, z, -y)
    unity = lambda p: [round(float(-p[0]), 5), round(float(p[2]), 5), round(float(-p[1]), 5)]
    # JsonUtility reads a list: grip is the origin, Unity +Z is forward.
    rig['guns'].append({'name': name, 'support': g['support'], 'muzzle': unity(muzzle), 'front': round(float(-lo[1]), 5), 'back': round(float(hi[1]), 5),
                        'top': round(float(hi[2]), 5), 'bottom': round(float(lo[2]), 5), 'vertices': len(obj.data.vertices)})
    objects.append(obj)
bpy.data.objects.remove(source)

bpy.ops.object.select_all(action='DESELECT')
for o in objects: o.select_set(True)
bpy.context.view_layer.objects.active = objects[0]
bpy.ops.export_scene.fbx(filepath=str(ART / f'{NAME}.fbx'), use_selection=True, object_types={'MESH'},
                         apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL', axis_forward='-Z', axis_up='Y',
                         bake_space_transform=True, bake_anim=False, path_mode='STRIP', embed_textures=False, use_tspace=True)
(ART / f'{NAME}.rig.json').write_text(json.dumps(rig, indent=1), encoding='utf8')
shutil.copy2(SRC_GLB, SRC / f'{NAME}_source.glb')
bpy.ops.wm.save_as_mainfile(filepath=str(SRC / f'{NAME}.blend'))
print('FIREARMS PACKAGED', json.dumps(rig), flush=True)
