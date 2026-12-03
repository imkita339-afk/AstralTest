"""Split an AI-generated prop sheet (several props merged into one static glTF mesh) into
separate ground-centred props, optimise them and export each one as FBX.

Run:
  blender.exe -b --factory-startup --python Tools/Blender/split_kit.py -- <source.glb> <out dir> <prefix> [max tris per prop] [texture size]

Writes into <out dir>:
  <prefix>_<n>.fbx              one prop per cluster, pivot at the centre of its footprint on the ground
  <prefix>_BaseColor.jpg, <prefix>_Normal.jpg, <prefix>_MetallicSmoothness.png  (shared atlas, Unity Standard layout)
  previews/<prefix>_<n>.png     three-quarter preview of each prop
  <prefix>_report.json          size (m, Blender units), triangle counts before/after

Clusters are loose mesh parts whose bounding boxes touch (2 mm margin); tiny strays join the
nearest cluster. Each prop is decimated (collapse) down to the triangle budget; UVs are kept, the
shared normal map carries the fine detail.
"""
import bpy, sys, json, math
from pathlib import Path
import numpy as np
from mathutils import Vector, Matrix

argv = sys.argv[sys.argv.index('--') + 1:]
SRC_GLB, OUT, PREFIX = Path(argv[0]), Path(argv[1]), argv[2]
MAX_TRIS = int(argv[3]) if len(argv) > 3 else 3500
TEX = int(argv[4]) if len(argv) > 4 else 2048
(OUT / 'previews').mkdir(parents=True, exist_ok=True)

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
bpy.ops.import_scene.gltf(filepath=str(SRC_GLB))
obj = [o for o in scene.objects if o.type == 'MESH'][0]
mw = obj.matrix_world.copy(); obj.parent = None
obj.data.transform(mw); obj.matrix_world = Matrix.Identity(4)
for o in list(scene.objects):
    if o is not obj: bpy.data.objects.remove(o)
me = obj.data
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
def save_copy(img, path, fmt, size):
    copy = img.copy()
    if copy.size[0] > size: copy.scale(size, size)
    copy.filepath_raw = str(path); copy.file_format = fmt; copy.save()
save_copy(base, OUT / f'{PREFIX}_BaseColor.jpg', 'JPEG', TEX)
save_copy(normal, OUT / f'{PREFIX}_Normal.jpg', 'JPEG', TEX)
rcopy = rough.copy()
if rcopy.size[0] > TEX: rcopy.scale(TEX, TEX)
w, h = rcopy.size
px = np.empty(w * h * 4, np.float32); rcopy.pixels.foreach_get(px); px = px.reshape(-1, 4)
ms = np.zeros_like(px); ms[:, 0] = px[:, 2]; ms[:, 1] = px[:, 2]; ms[:, 2] = px[:, 2]; ms[:, 3] = 1.0 - px[:, 1]
out = bpy.data.images.new(f'{PREFIX}_MetallicSmoothness', w, h, alpha=True, float_buffer=False)
out.pixels.foreach_set(ms.ravel()); out.filepath_raw = str(OUT / f'{PREFIX}_MetallicSmoothness.png'); out.file_format = 'PNG'; out.save()

# glTF stores one vertex per UV corner, so the surface arrives cut open along every texture seam.
# Weld it first: simplifying a cut surface shrinks each flap on its own and leaves holes.
import bmesh
def open_edges(mesh):
    bm = bmesh.new(); bm.from_mesh(mesh); n = sum(1 for e in bm.edges if len(e.link_faces) == 1); bm.free(); return n
bm = bmesh.new(); bm.from_mesh(me)
bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6)
bm.to_mesh(me); bm.free(); me.update()
print('KIT_WELD open edges', open_edges(me))

bpy.context.view_layer.objects.active = obj; obj.select_set(True)
bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT')
bpy.ops.mesh.separate(type='LOOSE'); bpy.ops.object.mode_set(mode='OBJECT')
parts = [o for o in scene.objects if o.type == 'MESH']
def bounds(o):
    v = np.array([o.matrix_world @ Vector(c) for c in o.bound_box]); return v.min(0), v.max(0)
info = [(o, *bounds(o)) for o in parts]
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
total = sum(c['verts'] for c in clusters)
items = [c for c in clusters if c['verts'] >= total * 0.01]
for e in [c for c in clusters if c['verts'] < total * 0.01]:
    c = (e['lo'] + e['hi']) / 2
    best = min(items, key=lambda it: np.linalg.norm(np.maximum(0, np.maximum(it['lo'] - c, c - it['hi']))))
    best['parts'] += e['parts']; best['lo'] = np.minimum(best['lo'], e['lo']); best['hi'] = np.maximum(best['hi'], e['hi'])
# reading order on the sheet: by Y (rows, glTF -Z), then X
items.sort(key=lambda it: (round(float(-(it['lo'][1] + it['hi'][1]) / 2), 1), float((it['lo'][0] + it['hi'][0]) / 2)))

report = {'items': {}}
names = []
for n, it in enumerate(items):
    name = f'{PREFIX}_{n}'
    bpy.ops.object.select_all(action='DESELECT')
    for p in it['parts']: p.select_set(True)
    bpy.context.view_layer.objects.active = it['parts'][0]
    if len(it['parts']) > 1: bpy.ops.object.join()
    o = bpy.context.view_layer.objects.active
    o.name = o.data.name = name
    lo, hi = it['lo'], it['hi']
    foot = Vector(((lo[0] + hi[0]) / 2, (lo[1] + hi[1]) / 2, lo[2]))
    o.data.transform(Matrix.Translation(-foot)); o.matrix_world = Matrix.Identity(4); o.data.update()
    before = sum(len(p.vertices) - 2 for p in o.data.polygons)
    o.data.polygons.foreach_set('use_smooth', [True] * len(o.data.polygons))
    if before > MAX_TRIS:
        full = o.copy(); full.data = o.data.copy(); scene.collection.objects.link(full)
        mod = o.modifiers.new('decimate', 'DECIMATE'); mod.decimate_type = 'COLLAPSE'; mod.ratio = MAX_TRIS / before
        mod.use_collapse_triangulate = True
        bpy.ops.object.modifier_apply(modifier=mod.name)
        # The normal map was baked against the dense surface: keep its shading normals.
        dt = o.modifiers.new('normals', 'DATA_TRANSFER'); dt.object = full
        dt.use_loop_data = True; dt.data_types_loops = {'CUSTOM_NORMAL'}; dt.loop_mapping = 'POLYINTERP_NEAREST'
        bpy.ops.object.modifier_apply(modifier=dt.name)
        bpy.data.objects.remove(full)
    holes = open_edges(o.data)
    after = sum(len(p.vertices) - 2 for p in o.data.polygons)
    bpy.ops.object.select_all(action='DESELECT'); o.select_set(True); bpy.context.view_layer.objects.active = o
    bpy.ops.export_scene.fbx(filepath=str(OUT / f'{name}.fbx'), use_selection=True, object_types={'MESH'},
                             apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL', axis_forward='-Z', axis_up='Y',
                             bake_space_transform=True, add_leaf_bones=False, bake_anim=False, path_mode='STRIP', use_tspace=True)
    report['items'][name] = {'size': [round(float(x), 4) for x in (hi - lo)], 'tris_before': before, 'tris_after': after, 'open_edges': holes,
                             'sheet_centre': [round(float(x), 3) for x in (lo + hi) / 2]}
    names.append(name)

cam = bpy.data.objects.new('cam', bpy.data.cameras.new('cam')); scene.collection.objects.link(cam); scene.camera = cam
sun = bpy.data.objects.new('sun', bpy.data.lights.new('sun', 'SUN')); sun.data.energy = 4; sun.rotation_euler = (0.7, 0.2, 0.4)
scene.collection.objects.link(sun)
world = bpy.data.worlds.new('w'); scene.world = world; world.use_nodes = True
world.node_tree.nodes['Background'].inputs[1].default_value = 0.8
scene.render.resolution_x = scene.render.resolution_y = 700
for name in names:
    o = scene.objects[name]
    for other in names: scene.objects[other].hide_render = other != name
    v = np.array([Vector(c) for c in o.bound_box]); c = Vector(((v.min(0) + v.max(0)) / 2).tolist())
    r = float(np.linalg.norm(v.max(0) - v.min(0))) / 2
    d = Vector((0.55, -1, 0.45)).normalized(); cam.location = c + d * r * 2.8
    cam.rotation_euler = (-d).to_track_quat('-Z', 'Y').to_euler()
    scene.render.filepath = str(OUT / 'previews' / f'{name}.png'); bpy.ops.render.render(write_still=True)
(OUT / f'{PREFIX}_report.json').write_text(json.dumps(report, indent=2), encoding='utf-8')
print('KIT_SPLIT', json.dumps(report))
