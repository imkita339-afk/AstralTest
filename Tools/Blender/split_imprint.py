"""Split the AI-generated Imprint (Печатник) sheet into the five hand-held weapon models.

Run:
  blender.exe -b --factory-startup --python Tools/Blender/split_imprint.py -- <source.glb> <project root>

The source is one static mesh with all five stages laid out like the concept sheet
(Docs/Concepts/Weapons/Firearm-And-Arsenal-v1/imprint-progression.png):
  top row     I Печатник (disc, tall, leftmost) · II Порог · III Переход
  bottom row  II Муляж · III Маскарад

Writes:
  Assets/Astral/Art/Weapons/Imprint/  Imprint.fbx, Threshold.fbx, Passage.fbx, Decoy.fbx, Masquerade.fbx,
                                      Imprint_BaseColor.jpg, Imprint_Normal.jpg, Imprint_MetallicSmoothness.png
  SourceArt/Imprint/                  source copy, split_report.json, previews/

Each model keeps the shared texture atlas. The pivot sits in the grip of the handle (top centre),
so the game hangs the press from the hero's hand. All five share one scale: the disc is 0.6 m tall.
"""
import bpy, sys, json, math, shutil
from pathlib import Path
import numpy as np
from mathutils import Vector, Matrix

argv = sys.argv[sys.argv.index('--') + 1:]
SRC_GLB, ROOT = Path(argv[0]), Path(argv[1])
ART = ROOT / 'Assets/Astral/Art/Weapons/Imprint'
SRC = ROOT / 'SourceArt/Imprint'
for d in (ART, SRC / 'previews'):
    d.mkdir(parents=True, exist_ok=True)
DISC_HEIGHT = 0.60

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
bpy.ops.import_scene.gltf(filepath=str(SRC_GLB))
obj = [o for o in scene.objects if o.type == 'MESH'][0]
mw = obj.matrix_world.copy(); obj.parent = None
obj.data.transform(mw); obj.matrix_world = Matrix.Identity(4)
for o in list(scene.objects):
    if o is not obj: bpy.data.objects.remove(o)
me = obj.data

# ---- textures: glTF metallic-roughness (B metal, G rough) -> Unity Standard (R metal, A smooth)
mat = me.materials[0]
def tex_image(socket_name):
    bsdf = next(n for n in mat.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
    stack = [bsdf.inputs[socket_name]]
    while stack:
        s = stack.pop()
        for link in s.links:
            n = link.from_node
            if n.type == 'TEX_IMAGE': return n.image
            stack.extend(n.inputs)
    return None
base, rough, normal = tex_image('Base Color'), tex_image('Roughness'), tex_image('Normal')
def save_copy(img, path, fmt):
    copy = img.copy(); copy.filepath_raw = str(path); copy.file_format = fmt; copy.save()
save_copy(base, ART / 'Imprint_BaseColor.jpg', 'JPEG')
save_copy(normal, ART / 'Imprint_Normal.jpg', 'JPEG')
w, h = rough.size
px = np.empty(w * h * 4, np.float32); rough.pixels.foreach_get(px); px = px.reshape(-1, 4)
ms = np.zeros_like(px); ms[:, 0] = px[:, 2]; ms[:, 1] = px[:, 2]; ms[:, 2] = px[:, 2]; ms[:, 3] = 1.0 - px[:, 1]
out = bpy.data.images.new('Imprint_MetallicSmoothness', w, h, alpha=True, float_buffer=False)
out.pixels.foreach_set(ms.ravel()); out.filepath_raw = str(ART / 'Imprint_MetallicSmoothness.png'); out.file_format = 'PNG'; out.save()

# ---- split into loose parts, then group touching parts into the five items
bpy.context.view_layer.objects.active = obj; obj.select_set(True)
bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT')
bpy.ops.mesh.separate(type='LOOSE'); bpy.ops.object.mode_set(mode='OBJECT')
parts = [o for o in scene.objects if o.type == 'MESH']
def bounds(o):
    v = np.array([o.matrix_world @ Vector(c) for c in o.bound_box]); return v.min(0), v.max(0)
info = [(o, *bounds(o)) for o in parts]
# union-find on boxes that touch (2 mm margin)
parent = list(range(len(info)))
def find(i):
    while parent[i] != i: parent[i] = parent[parent[i]]; i = parent[i]
    return i
M = 0.002
for i in range(len(info)):
    for j in range(i + 1, len(info)):
        a, b = info[i], info[j]
        if np.all(a[1] - M <= b[2]) and np.all(b[1] - M <= a[2]): parent[find(i)] = find(j)
groups = {}
for i in range(len(info)): groups.setdefault(find(i), []).append(i)
clusters = []
for idx in groups.values():
    lo = np.min([info[i][1] for i in idx], 0); hi = np.max([info[i][2] for i in idx], 0)
    clusters.append({'parts': [info[i][0] for i in idx], 'lo': lo, 'hi': hi, 'verts': sum(len(info[i][0].data.vertices) for i in idx)})
clusters.sort(key=lambda c: -c['verts'])
items, extras = clusters[:5], clusters[5:]
for e in extras:   # stray fragments join the item whose box is nearest
    c = (e['lo'] + e['hi']) / 2
    best = min(items, key=lambda it: np.linalg.norm(np.maximum(0, np.maximum(it['lo'] - c, c - it['hi']))))
    best['parts'] += e['parts']; best['lo'] = np.minimum(best['lo'], e['lo']); best['hi'] = np.maximum(best['hi'], e['hi'])
assert len(items) == 5, f'expected five items, found {len(items)}'

def centre(it): return (it['lo'] + it['hi']) / 2
items.sort(key=lambda it: centre(it)[0])
disc = items[0]
rest = items[1:]
mid_z = np.median([centre(it)[2] for it in rest])
top = sorted([it for it in rest if centre(it)[2] >= mid_z], key=lambda it: centre(it)[0])
bottom = sorted([it for it in rest if centre(it)[2] < mid_z], key=lambda it: centre(it)[0])
assert len(top) == 2 and len(bottom) == 2, 'unexpected layout'
named = {'Imprint': disc, 'Threshold': top[0], 'Passage': top[1], 'Decoy': bottom[0], 'Masquerade': bottom[1]}
scale = DISC_HEIGHT / float(disc['hi'][2] - disc['lo'][2])

report = {'scale': scale, 'items': {}}
for o in list(scene.objects): o.select_set(False)
for name, it in named.items():
    bpy.ops.object.select_all(action='DESELECT')
    for p in it['parts']: p.select_set(True)
    bpy.context.view_layer.objects.active = it['parts'][0]
    if len(it['parts']) > 1: bpy.ops.object.join()
    o = bpy.context.view_layer.objects.active
    o.name = o.data.name = name
    lo, hi = it['lo'], it['hi']
    height = float(hi[2] - lo[2])
    grip = Vector(((lo[0] + hi[0]) / 2, (lo[1] + hi[1]) / 2, hi[2] - height * 0.07))
    o.data.transform(Matrix.Scale(scale, 4) @ Matrix.Translation(-grip))
    o.matrix_world = Matrix.Identity(4)
    o.data.update()
    bpy.ops.object.select_all(action='DESELECT'); o.select_set(True); bpy.context.view_layer.objects.active = o
    bpy.ops.export_scene.fbx(filepath=str(ART / f'{name}.fbx'), use_selection=True, object_types={'MESH'},
                             apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL', axis_forward='-Z', axis_up='Y',
                             bake_space_transform=True, add_leaf_bones=False, bake_anim=False, path_mode='STRIP', use_tspace=True)
    dims = [float(x) * scale for x in (hi - lo)]
    report['items'][name] = {'vertices': len(o.data.vertices), 'size_m': [round(d, 3) for d in dims]}
    o.hide_render = True

# ---- previews: each item alone, lit from the front
cam = bpy.data.objects.new('cam', bpy.data.cameras.new('cam')); scene.collection.objects.link(cam); scene.camera = cam
sun = bpy.data.objects.new('sun', bpy.data.lights.new('sun', 'SUN')); sun.data.energy = 4; sun.rotation_euler = (0.7, 0.2, 0.4)
scene.collection.objects.link(sun)
world = bpy.data.worlds.new('w'); scene.world = world; world.use_nodes = True
world.node_tree.nodes['Background'].inputs[1].default_value = 0.8
scene.render.resolution_x = scene.render.resolution_y = 480
for name in named:
    o = scene.objects[name]
    for other in named: scene.objects[other].hide_render = other != name
    v = np.array([Vector(c) for c in o.bound_box]); c = Vector(((v.min(0) + v.max(0)) / 2).tolist())
    r = float(np.linalg.norm(v.max(0) - v.min(0))) / 2
    d = Vector((0.25, -1, 0.12)).normalized(); cam.location = c + d * r * 3
    cam.rotation_euler = (-d).to_track_quat('-Z', 'Y').to_euler()
    scene.render.filepath = str(SRC / 'previews' / f'{name}.png'); bpy.ops.render.render(write_still=True)

shutil.copy2(SRC_GLB, SRC / 'Imprint_source.glb')
(SRC / 'split_report.json').write_text(json.dumps(report, indent=2), encoding='utf-8')
print('IMPRINT_SPLIT', json.dumps(report))
