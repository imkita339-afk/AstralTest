"""Rig the AI-generated mechanical Drill Worm for the game (same runtime as the Mycelium Wyrm).

Run:
  blender.exe -b --factory-startup --python Tools/Blender/rig_drill_worm.py -- <source.glb> <project root>

Writes:
  Assets/Astral/Resources/DrillWorm/  - DrillWorm.fbx, DrillWorm.rig.json, Textures/ (albedo, normal)
  SourceArt/DrillWorm/                - DrillWorm_rig.blend, source copy, rig_report.json, previews/, Textures/

Bones: Head (armoured head with the drill) and Segment_01..08 along the body, plus Drill, which
owns the drill cone only; the game spins it around the body axis (AuthoredWormRig.Spinner).
Weights: rigid plates per bone, blended only across a narrow band at each joint, so metal
sections turn against each other instead of stretching.
"""
import bpy, sys, json, math, shutil
from pathlib import Path
import numpy as np
from mathutils import Vector, Matrix, kdtree

argv = sys.argv[sys.argv.index('--') + 1:]
SRC_GLB, ROOT = Path(argv[0]), Path(argv[1])
NAME = 'DrillWorm'
ART = ROOT / 'Assets/Astral/Resources' / NAME
SRC = ROOT / 'SourceArt' / NAME
for d in (ART / 'Textures', SRC / 'Textures', SRC / 'previews'):
    d.mkdir(parents=True, exist_ok=True)

DRILL_END = -0.365     # the drill cone ends here (metres along the body, snout at -0.55)
# Joints sit in the narrow gaps between plate rings (cross-section minima), so every ring
# stays rigid: the head housing ends at the first gap, then eight rings to the tail tip.
GAPS = [-0.10, 0.03, 0.15, 0.265, 0.375, 0.47, 0.545, 0.60]
HEAD_END = GAPS[0]
SEGMENTS = len(GAPS)
BLEND = 0.25           # fraction of the shorter neighbour blended at each joint

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
bpy.ops.import_scene.gltf(filepath=str(SRC_GLB))
obj = [o for o in scene.objects if o.type == 'MESH'][0]
mw = obj.matrix_world.copy(); obj.parent = None
obj.data.transform(Matrix.Rotation(math.radians(90), 4, 'Z') @ mw)   # head toward -Y (Unity +Z)
obj.matrix_world = Matrix.Identity(4)
for o in list(scene.objects):
    if o is not obj: bpy.data.objects.remove(o)
obj.name = obj.data.name = NAME
me = obj.data
n = len(me.vertices)
V = np.empty(n * 3, np.float32); me.vertices.foreach_get('co', V); V = V.reshape(-1, 3)
li = np.empty(len(me.loops), np.int32); me.loops.foreach_get('vertex_index', li)
used = np.zeros(n, bool); used[li] = True
W, A, H = V[:, 0], V[:, 1], V[:, 2]

# Centerline: middle of each cross-section (the worm is straight, plates hang a little lower).
pts, half = [], []
amin, amax = A[used].min(), A[used].max()
for lo in np.arange(amin, amax, 0.02):
    m = used & (A >= lo) & (A < lo + 0.02)
    if m.sum() < 10: continue
    pts.append([(W[m].min() + W[m].max()) / 2, lo + 0.01, (H[m].min() + H[m].max()) / 2])
    half.append(((W[m].max() - W[m].min()) + (H[m].max() - H[m].min())) / 4)
pts, half = np.array(pts), np.array(half)
for k in (0, 2):
    pts[1:-1, k] = (pts[:-2, k] + pts[1:-1, k] + pts[2:, k]) / 3
pts = np.vstack([[pts[0, 0], amin, pts[0, 2]], pts, [pts[-1, 0], amax, pts[-1, 2]]])
half = np.concatenate([[half[0]], half, [half[-1]]])
seg = np.linalg.norm(np.diff(pts, axis=0), axis=1); cum = np.concatenate([[0], np.cumsum(seg)])
S = np.linspace(0, cum[-1], 600)
dense = np.stack([np.interp(S, cum, pts[:, k]) for k in range(3)], 1)
rad = np.interp(S, cum, half)
def s_at(a): return S[np.argmax(dense[:, 1] >= a)]
def p_at(s): return Vector([np.interp(s, S, dense[:, k]) for k in range(3)])

s_head = s_at(HEAD_END)
knots = np.array([s_at(g) for g in GAPS] + [S[-1]])
along = [('Head', 0.0, s_head)] + [(f'Segment_{i + 1:02d}', knots[i], knots[i + 1]) for i in range(SEGMENTS)]

# Armature: Root → Head (from the neck toward the drill) → Drill; Head → Segment chain toward the tail.
arm_data = bpy.data.armatures.new(NAME + '_Armature')
arm = bpy.data.objects.new(NAME + '_Armature', arm_data); scene.collection.objects.link(arm)
bpy.context.view_layer.objects.active = arm
bpy.ops.object.mode_set(mode='EDIT')
eb = arm_data.edit_bones
r = eb.new('Root'); r.head = Vector((0, p_at(s_head).y, 0)); r.tail = r.head + Vector((0, -0.1, 0)); r.use_deform = False
h = eb.new('Head'); h.head, h.tail = p_at(s_head), p_at(0.0); h.parent = r
d = eb.new('Drill'); d.head, d.tail = p_at(s_at(DRILL_END)), p_at(0.0); d.parent = h
prev = h
for nm, s0, s1 in along[1:]:
    b = eb.new(nm); b.head, b.tail = p_at(s0), p_at(s1); b.parent = prev; b.use_connect = prev is not h
    if prev is h: b.head = h.head
    prev = b
for b in eb: b.align_roll(Vector((0, 0, 1)))
bpy.ops.object.mode_set(mode='OBJECT')

# Weights: each vertex belongs to the stretch of centerline it projects onto.
kd = kdtree.KDTree(len(dense))
for i, p in enumerate(dense): kd.insert(p, i)
kd.balance()
nearest = np.array([kd.find(Vector(c))[1] for c in V])
vs = S[nearest]
names = [a[0] for a in along]; nb = len(names)
joints = np.array([b for _, _, b in along[:-1]])
lens = np.array([b - a for _, a, b in along])
bandw = BLEND * np.minimum(lens[:-1], lens[1:])
Wt = np.zeros((n, nb))
idx = np.clip(np.searchsorted(joints, vs), 0, nb - 1)
Wt[np.arange(n), idx] = 1
for k, (j, b) in enumerate(zip(joints, bandw)):
    m = np.abs(vs - j) < b
    t = (vs[m] - (j - b)) / (2 * b); t = t * t * (3 - 2 * t)
    Wt[m] = 0; Wt[m, k] = 1 - t; Wt[m, k + 1] = t
drill = used & (A < DRILL_END)
groups = {nm: obj.vertex_groups.new(name=nm) for nm in names + ['Drill']}
for i in range(n):
    if drill[i]:
        groups['Drill'].add([i], 1.0, 'REPLACE'); continue
    for k in np.nonzero(Wt[i])[0]:
        groups[names[k]].add([i], float(Wt[i, k]), 'REPLACE')
obj.parent = arm
mod = obj.modifiers.new('Armature', 'ARMATURE'); mod.object = arm

# Textures: albedo and normal go to the game; metal/roughness stays with the source.
mat = obj.active_material
for node in mat.node_tree.nodes:
    if node.type != 'TEX_IMAGE' or not node.image: continue
    link = node.outputs['Color'].links[0] if node.outputs['Color'].links else None
    role = 'BaseColor' if link and link.to_socket.name == 'Base Color' else 'Normal' if link and link.to_node.type == 'NORMAL_MAP' else 'MetallicRoughness'
    old = node.image
    data = old.packed_file.data if old.packed_file else Path(bpy.path.abspath(old.filepath)).read_bytes()
    path = SRC / 'Textures' / f'{NAME}_{role}.jpg'; path.write_bytes(data)
    if role != 'MetallicRoughness': (ART / 'Textures' / path.name).write_bytes(data)
    img = bpy.data.images.load(str(path)); img.colorspace_settings.name = old.colorspace_settings.name; node.image = img
    if role == 'MetallicRoughness':
        # Unity Standard reads metal from RGB and smoothness from alpha (glTF: metal B, roughness G).
        src = bpy.data.images.load(str(path)); src.scale(2048, 2048)
        px = np.array(src.pixels[:], dtype=np.float32).reshape(-1, 4)
        out = np.zeros_like(px); out[:, 0] = out[:, 1] = out[:, 2] = px[:, 2]; out[:, 3] = 1 - px[:, 1]
        ms = bpy.data.images.new(NAME + '_MetallicSmoothness', 2048, 2048, alpha=True); ms.pixels = out.ravel()
        ms.filepath_raw = str(ART / 'Textures' / f'{NAME}_MetallicSmoothness.png'); ms.file_format = 'PNG'; ms.save()
mat.name = NAME

for o in scene.objects: o.select_set(True)
bpy.context.view_layer.objects.active = arm
bpy.ops.export_scene.fbx(filepath=str(ART / f'{NAME}.fbx'), use_selection=True, object_types={'ARMATURE', 'MESH'},
                         apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL', axis_forward='-Z', axis_up='Y',
                         add_leaf_bones=False, bake_anim=False, path_mode='RELATIVE', use_tspace=True)
shutil.copy2(SRC_GLB, SRC / f'{NAME}_source.glb')

def tangent_to_head(s):
    i = int(np.clip(np.searchsorted(S, s), 1, len(S) - 1))
    v = dense[i - 1] - dense[i]; v /= np.linalg.norm(v)
    return float(-v[1]), float(v[2])
rig = {'version': 1, 'length': round(float(amax - amin), 5), 'front': round(float(-amin), 5),
       'bottom': round(float(H[used].min()), 5), 'spinner': 'Drill', 'joints': []}
for nm, a, b in along:
    mid = (a + b) / 2; c = p_at(mid); tf, tu = tangent_to_head(mid)
    rig['joints'].append({'bone': nm, 's': round(float(mid), 5), 'forward': round(-c.y, 5), 'up': round(c.z, 5),
                          'tangentForward': round(tf, 5), 'tangentUp': round(tu, 5), 'radius': round(float(np.interp(mid, S, rad)), 5)})
(ART / f'{NAME}.rig.json').write_text(json.dumps(rig, indent=1), encoding='utf8')
bpy.ops.wm.save_as_mainfile(filepath=str(SRC / f'{NAME}_rig.blend'))
infl = np.array([len(v.groups) for v in me.vertices])
report = {'vertices': n, 'bones': ['Root'] + names + ['Drill'], 'drill_vertices': int(drill.sum()),
          'max_influences': int(infl.max()), 'unweighted_vertices': int((infl == 0).sum()), 'length_m': rig['length']}
(SRC / 'rig_report.json').write_text(json.dumps(report, indent=2), encoding='utf8')
print('DRILL WORM RIGGED', json.dumps(report), flush=True)
