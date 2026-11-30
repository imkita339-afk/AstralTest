"""Rig the AI-generated Mycelium Wyrm mesh: spine chain, smooth weights, example actions.

Run:
  blender.exe -b --factory-startup --python Tools/Blender/rig_mycelium_wyrm.py -- <source.glb> <project root>

Writes:
  Assets/Astral/Resources/MyceliumWyrm/  - loaded by the game (MyceliumWyrmRig.cs)
    MyceliumWyrm.fbx, MyceliumWyrm.rig.json (joint layout), Textures/ (albedo, normal)
  SourceArt/MyceliumWyrm/MyceliumWyrm_rig.blend, MyceliumWyrm_rigged.glb, rig_report.json, previews/, Textures/

The game does not play the example actions: it drives the 14 deform bones along the
worm's path. MyceliumWyrm.rig.json tells it where each bone's stretch of body sits.

Rig layout (Unity Generic / Blender):
  Root (floor, no deform)
   └ Body  - back hump with the mushrooms, pivot of the whole creature
      ├ Chest → Neck → Head      (front chain, bones point toward the snout)
      └ Tail_01 … Tail_10        (rear chain, ends in the curled tip)

Weights are not Blender's "automatic weights" (bone heat fails on fused AI meshes).
Every vertex is projected onto the body centerline and blended between the two
nearest bones along it, so the mushrooms move with the stretch of back they grow from.
"""
import bpy, sys, json, math, shutil
from pathlib import Path
import numpy as np
from mathutils import Vector, Matrix, Quaternion, kdtree

argv = sys.argv[sys.argv.index('--') + 1:]
SRC_GLB = Path(argv[0])
ROOT = Path(argv[1])
ART = ROOT / 'Assets/Astral/Resources/MyceliumWyrm'
SRC = ROOT / 'SourceArt/MyceliumWyrm'
PREV = SRC / 'previews'
for d in (ART / 'Textures', SRC / 'Textures', PREV):
    d.mkdir(parents=True, exist_ok=True)

FPS = 30
TAIL_BONES = 10
# Joint positions along the body (metres along the long axis, snout at ~-0.41).
NECK_AT, CHEST_AT, BODY_AT, TAIL_AT = -0.27, -0.19, -0.07, 0.05
TIP_START = 0.69          # past this the tail curls upward
MUSHROOM_ZONE = (-0.25, 0.10)   # stretch of back the mushrooms grow on

# ---------------------------------------------------------------- import
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
scene.render.fps = FPS
bpy.ops.import_scene.gltf(filepath=str(SRC_GLB))
meshes = [o for o in scene.objects if o.type == 'MESH']
assert len(meshes) == 1, f'expected one mesh, got {len(meshes)}'
obj = meshes[0]
mw = obj.matrix_world.copy()
obj.parent = None
# Head toward Blender -Y: with axis_forward='-Z', axis_up='Y' that is Unity +Z.
obj.data.transform(Matrix.Rotation(math.radians(90), 4, 'Z') @ mw)
obj.matrix_world = Matrix.Identity(4)
for o in list(scene.objects):
    if o is not obj:
        bpy.data.objects.remove(o)
obj.name = obj.data.name = 'MyceliumWyrm'

me = obj.data
n = len(me.vertices)
V = np.empty(n * 3, np.float32); me.vertices.foreach_get('co', V); V = V.reshape(-1, 3)
li = np.empty(len(me.loops), np.int32); me.loops.foreach_get('vertex_index', li)
used = np.zeros(n, bool); used[li] = True
W, A, H = V[:, 0], V[:, 1], V[:, 2]          # width, long axis (snout→tail), height

# ---------------------------------------------------------------- centerline
pts = []
amin = A[used].min()
for lo in np.arange(amin, TIP_START, 0.02):
    m = used & (A >= lo) & (A < lo + 0.02)
    if m.sum() < 20:
        continue
    w0, w1 = W[m].min(), W[m].max()
    pts.append([(w0 + w1) / 2, lo + 0.01, H[m].min() + (w1 - w0) / 2])   # roughly round cross-section
pts = np.array(pts)
for k in (0, 2):                                # light smoothing, ends kept
    pts[1:-1, k] = (pts[:-2, k] + pts[1:-1, k] + pts[2:, k]) / 3
pts = np.vstack([[pts[0, 0], amin, pts[0, 2]], pts])
tip = used & (A > TIP_START)
h = pts[-1, 2] + 0.01
tip_pts = []
while True:
    m = tip & (H >= h) & (H < h + 0.01)
    if m.sum() < 5:
        break
    tip_pts.append([W[m].mean(), (A[m].min() + A[m].max()) / 2, h + 0.005])
    h += 0.01
pts = np.vstack([pts, np.array(tip_pts)])

seg = np.linalg.norm(np.diff(pts, axis=0), axis=1)
cum = np.concatenate([[0], np.cumsum(seg)])
S = np.linspace(0, cum[-1], 800)
dense = np.stack([np.interp(S, cum, pts[:, k]) for k in range(3)], 1)

def s_at(a):
    return S[np.argmax(dense[:, 1] >= a)]
def p_at(s):
    return Vector([np.interp(s, S, dense[:, k]) for k in range(3)])

s_neck, s_chest, s_body, s_tail = (s_at(a) for a in (NECK_AT, CHEST_AT, BODY_AT, TAIL_AT))
s_end = S[-1]
tail_knots = np.linspace(s_tail, s_end, TAIL_BONES + 1)

# (name, s_from, s_to, parent, connected). Bone head sits at s_from.
specs = [('Body', s_body, s_tail, 'Root', False),
         ('Chest', s_body, s_chest, 'Body', False),
         ('Neck', s_chest, s_neck, 'Chest', True),
         ('Head', s_neck, 0.0, 'Neck', True)]
for i in range(TAIL_BONES):
    specs.append((f'Tail_{i + 1:02d}', tail_knots[i], tail_knots[i + 1],
                  'Body' if i == 0 else f'Tail_{i:02d}', True))
# Order along the body, snout → tip, with the stretch of centerline each bone owns.
along = [('Head', 0.0, s_neck), ('Neck', s_neck, s_chest), ('Chest', s_chest, s_body),
         ('Body', s_body, s_tail)] + [(f'Tail_{i + 1:02d}', tail_knots[i], tail_knots[i + 1])
                                      for i in range(TAIL_BONES)]

# ---------------------------------------------------------------- armature
arm_data = bpy.data.armatures.new('MyceliumWyrm_Armature')
arm = bpy.data.objects.new('MyceliumWyrm_Armature', arm_data)
scene.collection.objects.link(arm)
arm.show_in_front = True
bpy.context.view_layer.objects.active = arm
bpy.ops.object.mode_set(mode='EDIT')
eb = arm_data.edit_bones
root_pos = p_at(s_body); root_pos.z = 0
r = eb.new('Root'); r.head = root_pos; r.tail = root_pos + Vector((0, -0.1, 0)); r.use_deform = False
r.align_roll(Vector((0, 0, 1)))
for name, s0, s1, parent, connected in specs:
    b = eb.new(name)
    b.head, b.tail = p_at(s0), p_at(s1)
    b.parent = eb[parent]
    b.use_connect = connected
    b.align_roll(Vector((0, 0, 1)))
bpy.ops.object.mode_set(mode='OBJECT')

# ---------------------------------------------------------------- weights
kd = kdtree.KDTree(len(dense))
for i, p in enumerate(dense):
    kd.insert(p, i)
kd.balance()
nearest = np.array([kd.find(Vector(c))[1] for c in V])
vs = S[nearest]                                              # centerline position of each vertex
names = [a[0] for a in along]
nb = len(names)
# Each bone keeps a rigid core; weights blend only across a band around each joint.
joints = np.array([b for _, _, b in along[:-1]])
lens = np.array([b - a for _, a, b in along])
half = 0.45 * np.minimum(lens[:-1], lens[1:])
Wt = np.zeros((n, nb))
seg_idx = np.clip(np.searchsorted(joints, vs), 0, nb - 1)
Wt[np.arange(n), seg_idx] = 1
for k, (j, b) in enumerate(zip(joints, half)):
    m = np.abs(vs - j) < b
    t = (vs[m] - (j - b)) / (2 * b); t = t * t * (3 - 2 * t)
    Wt[m] = 0; Wt[m, k] = 1 - t; Wt[m, k + 1] = t

# Mushrooms are fused into the body. Vertices outside the body's round cross-section
# (caps, stalks) get their weights harmonically smoothed from where they attach, so a
# whole cap follows its stalk instead of being split across a joint.
slice_r = []
for p in pts:
    m = used & (np.abs(A - p[1]) < 0.012) & (H < p[2] + 0.25)
    slice_r.append((W[m].max() - W[m].min()) / 2 if m.sum() > 10 else 0.03)
rad_s = np.interp(S, cum, np.array(slice_r))
up = H - dense[nearest, 2]
mush = used & (up > 1.1 * rad_s[nearest]) & (A > MUSHROOM_ZONE[0]) & (A < MUSHROOM_ZONE[1])
key = np.round(V / 1e-5).astype(np.int64)
_, uid = np.unique(key, axis=0, return_inverse=True); uid = uid.ravel()
nu = uid.max() + 1
ev = np.empty(len(me.edges) * 2, np.int32); me.edges.foreach_get('vertices', ev)
e = uid[ev.reshape(-1, 2)]; e = e[e[:, 0] != e[:, 1]]
e = np.unique(np.sort(e, 1), axis=0)
Wu = np.zeros((nu, nb)); np.add.at(Wu, uid, Wt)
cnt = np.bincount(uid, minlength=nu)[:, None]; Wu /= cnt
free = np.zeros(nu, bool); free[uid[mush]] = True
deg = np.bincount(e.ravel(), minlength=nu)[:, None].astype(float)
for _ in range(400):
    acc = np.zeros_like(Wu)
    np.add.at(acc, e[:, 0], Wu[e[:, 1]]); np.add.at(acc, e[:, 1], Wu[e[:, 0]])
    Wu[free] = (acc[free] / np.maximum(deg[free], 1))
Wt = Wu[uid]
Wt[Wt < 0.02] = 0
order = np.argsort(-Wt, 1)[:, :4]                            # Unity skins with up to 4 bones
keep = np.zeros_like(Wt, bool); np.put_along_axis(keep, order, True, 1)
Wt[~keep] = 0
Wt /= Wt.sum(1, keepdims=True)

groups = [obj.vertex_groups.new(name=nm) for nm in names]
for i in range(n):
    for k in np.nonzero(Wt[i])[0]:
        groups[k].add([i], float(Wt[i, k]), 'REPLACE')
mushroom_vertices = int(mush.sum())

obj.parent = arm
mod = obj.modifiers.new('Armature', 'ARMATURE'); mod.object = arm

# ---------------------------------------------------------------- example actions
DEFORM = names
def q(pitch=0.0, yaw=0.0, roll=0.0):
    """Bone-local rotation in degrees: pitch lifts the bone's far end, yaw swings it sideways."""
    return (Quaternion((0, 0, 1), math.radians(yaw)) @ Quaternion((1, 0, 0), math.radians(pitch))
            @ Quaternion((0, 1, 0), math.radians(roll)))

def make_action(name, frames, pose_fn, cyclic):
    ad = arm.animation_data or arm.animation_data_create()
    act = bpy.data.actions.new(name)
    ad.action = act
    for f in frames:
        pose = pose_fn(f)
        for pb in arm.pose.bones:
            val = pose.get(pb.name, Quaternion())
            rot, loc = val if isinstance(val, tuple) else (val, (0, 0, 0))
            pb.rotation_mode = 'QUATERNION'
            pb.rotation_quaternion = rot
            pb.location = loc
            pb.keyframe_insert('rotation_quaternion', frame=f, group=pb.name)
            pb.keyframe_insert('location', frame=f, group=pb.name)
    act.use_fake_user = True
    end = frames[-1]
    ad.action = None
    track = ad.nla_tracks.new(); track.name = name
    strip = track.strips.new(name, 0, act)
    strip.action_frame_start, strip.action_frame_end = 0, end
    return {'name': name, 'frames': end, 'seconds': round(end / FPS, 3), 'loop': cyclic}

# Order snout → tip; front chain bones point the other way, so their sideways bend is mirrored.
FRONT = {'Head', 'Neck', 'Chest'}
def wave(f, period, yaw_amp, pitch_amp, k_step, pitch_lag):
    ph = 2 * math.pi * f / period
    out = {}
    for k, nm in enumerate(DEFORM):
        y = yaw_amp[k] * math.sin(ph - k * k_step)
        p = pitch_amp[k] * math.sin(ph - k * k_step + pitch_lag)
        out[nm] = q(pitch=p, yaw=-y if nm in FRONT else y)
    return out

T_CRAWL, T_IDLE = 40, 90
tail_ramp = list(np.linspace(4, 8, TAIL_BONES))
crawl = lambda f: wave(f, T_CRAWL,
                       yaw_amp=[3, 3, 2, 1.5] + tail_ramp,
                       pitch_amp=[1, 2, 2, 1.5] + [3] * TAIL_BONES,
                       k_step=0.55, pitch_lag=1.2)
def idle(f):
    ph = 2 * math.pi * f / T_IDLE
    out = wave(f, T_IDLE, yaw_amp=[0, 0, 0, 0] + list(np.linspace(1.5, 5, TAIL_BONES)),
               pitch_amp=[0] * 4 + [0] * (TAIL_BONES - 2) + [5, 8], k_step=0.4, pitch_lag=0.8)
    out['Head'] = q(pitch=-2 * math.sin(2 * ph), yaw=4 * math.sin(ph))
    out['Neck'] = q(pitch=1.5 * math.sin(ph))
    out['Chest'] = q(pitch=1.0 * math.sin(ph + 0.5))
    return out

RAM_KEYS = {  # frame: {bone: (pitch, yaw)}; front rears up, then the whole body thrusts forward
    0: {},
    12: {'Chest': (8, 0), 'Neck': (16, 0), 'Head': (-14, 0), 'Tail_01': (2, 0), 'Tail_02': (2, 0)},
    16: {'Chest': (10, 0), 'Neck': (19, 0), 'Head': (-17, 0), 'Tail_01': (3, 0), 'Tail_02': (2, 0)},
    22: {'Chest': (-2, 0), 'Neck': (-3, 0), 'Head': (4, 0), 'Tail_01': (5, 0), 'Tail_02': (4, 0), 'Tail_03': (3, 0)},
    30: {'Chest': (2, 0), 'Neck': (2, 0), 'Head': (-2, 0)},
    45: {},
}
# Body slide along its own axis (local +Y points to the tail): pull back, thrust, settle.
RAM_BODY_SLIDE = {0: 0, 12: 0.04, 16: 0.05, 22: -0.12, 30: -0.09, 45: 0}
def ram(f):
    out = {b: q(pitch=p, yaw=y) for b, (p, y) in RAM_KEYS[f].items()}
    out['Body'] = (out.get('Body', Quaternion()), (0, RAM_BODY_SLIDE[f], 0))
    return out

actions = [make_action('Idle', list(range(0, T_IDLE + 1, 3)), idle, True),
           make_action('Crawl', list(range(0, T_CRAWL + 1, 2)), crawl, True),
           make_action('Ram', sorted(RAM_KEYS), ram, False)]
scene.frame_start, scene.frame_end = 0, T_IDLE

# ---------------------------------------------------------------- textures (for the FBX)
mat = obj.active_material
tex_files = {}
for node in mat.node_tree.nodes:
    if node.type != 'TEX_IMAGE' or not node.image:
        continue
    to = node.outputs['Color'].links[0].to_node if node.outputs['Color'].links else None
    sock = node.outputs['Color'].links[0].to_socket.name if to else ''
    role = ('BaseColor' if sock == 'Base Color' else 'Normal' if to.type == 'NORMAL_MAP'
            else 'MetallicRoughness')
    old = node.image
    path = SRC / 'Textures' / f'MyceliumWyrm_{role}.jpg'
    data = old.packed_file.data if old.packed_file else Path(bpy.path.abspath(old.filepath)).read_bytes()
    path.write_bytes(data)
    if role != 'MetallicRoughness':     # metal is ~0 and roughness a flat ~0.7: the Unity material uses constants
        (ART / 'Textures' / path.name).write_bytes(data)
    img = bpy.data.images.load(str(path))
    img.name = f'MyceliumWyrm_{role}'
    img.colorspace_settings.name = old.colorspace_settings.name
    node.image = img
    if old.users == 0:
        bpy.data.images.remove(old)
    tex_files[role] = path.name
mat.name = 'MyceliumWyrm'

# ---------------------------------------------------------------- export
for o in scene.objects:
    o.select_set(True)
bpy.context.view_layer.objects.active = arm
bpy.ops.export_scene.fbx(filepath=str(ART / 'MyceliumWyrm.fbx'), use_selection=True,
                         object_types={'ARMATURE', 'MESH'}, apply_unit_scale=True,
                         apply_scale_options='FBX_SCALE_ALL', axis_forward='-Z', axis_up='Y',
                         add_leaf_bones=False, primary_bone_axis='Y', secondary_bone_axis='X',
                         use_armature_deform_only=False, bake_anim=True,
                         bake_anim_use_all_bones=True, bake_anim_use_nla_strips=True,
                         bake_anim_use_all_actions=False, bake_anim_force_startend_keying=True,
                         bake_anim_simplify_factor=0.0, path_mode='RELATIVE', use_tspace=True)
shutil.copy2(SRC_GLB, SRC / 'MyceliumWyrm_source.glb')

# Joint layout for the game, in path order (snout first). Coordinates are Blender object
# space folded to (forward = -Y, up = Z); the game matches them to the imported mesh.
def tangent_to_head(s):
    i = int(np.clip(np.searchsorted(S, s), 1, len(S) - 1))
    d = dense[i - 1] - dense[i]
    d /= np.linalg.norm(d)
    return float(-d[1]), float(d[2])
rig_joints = []
for nm, a, b in along:
    mid = (a + b) / 2
    c = p_at(mid)
    tf, tu = tangent_to_head(mid)
    rig_joints.append({'bone': nm, 's': round(float(mid), 5), 'forward': round(-c.y, 5), 'up': round(c.z, 5),
                       'tangentForward': round(tf, 5), 'tangentUp': round(tu, 5),
                       'radius': round(float(np.interp(mid, S, rad_s)), 5)})
rig = {'version': 1, 'length': round(float(A[used].max() - A[used].min()), 5),
       'front': round(float(-A[used].min()), 5), 'bottom': round(float(H[used].min()), 5), 'joints': rig_joints}
(ART / 'MyceliumWyrm.rig.json').write_text(json.dumps(rig, indent=1), encoding='utf8')
bpy.ops.export_scene.gltf(filepath=str(SRC / 'MyceliumWyrm_rigged.glb'), export_format='GLB',
                          use_selection=True, export_skins=True, export_animations=True,
                          export_animation_mode='NLA_TRACKS')
bpy.ops.wm.save_as_mainfile(filepath=str(SRC / 'MyceliumWyrm_rig.blend'))

# ---------------------------------------------------------------- report
infl = np.zeros(n, int); wsum = np.zeros(n)
for v in me.vertices:
    infl[v.index] = len(v.groups); wsum[v.index] = sum(g.weight for g in v.groups)
report = {
    'source': SRC_GLB.name,
    'vertices': n, 'triangles': len(li) // 3,
    'length_m': round(float(A[used].max() - A[used].min()), 3),
    'height_m': round(float(H[used].max()), 3),
    'bones': ['Root'] + [s[0] for s in specs],
    'bone_lengths_m': {b.name: round(b.length, 3) for b in arm_data.bones},
    'mushroom_vertices_smoothed': mushroom_vertices,
    'max_influences': int(infl.max()), 'unweighted_vertices': int((infl == 0).sum()),
    'weight_sum_range': [round(float(wsum.min()), 4), round(float(wsum.max()), 4)],
    'actions': actions, 'textures': tex_files,
    'unity_forward': '+Z (head)',
}
(SRC / 'rig_report.json').write_text(json.dumps(report, indent=2), encoding='utf8')
print('MYCELIUM WYRM RIGGED', json.dumps(report), flush=True)
