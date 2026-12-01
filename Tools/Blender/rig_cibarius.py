"""Rig the AI-generated boss Cibarius, the God of Blight (AstralEnemy.Cibarius / CibariusRig).

Run:
  blender.exe -b --factory-startup --python Tools/Blender/rig_cibarius.py -- <source.glb> <project root>

Writes:
  Assets/Astral/Resources/Cibarius/  - Cibarius.fbx, Cibarius.rig.json, Textures/ (albedo, normal, metallic, emission)
  SourceArt/Cibarius/                - Cibarius_rig.blend, source copy, rig_report.json

The source is one fused static surface (front = -Y, the amber bell hangs there). It is cut geometrically:
  legs   - the three spikes left below HIP when the mesh is cut there, each split at its knee;
  bell   - the piece hanging in front of the trunk below BELL_TOP (its own component once cut there);
  cap    - everything above CAP_LOW, with three rim regions facing the three legs (the sectors);
  plates - the dark scales on the chest at both sides of the bell.
Bones: Root, Body (trunk, pivot at the hips), Cap, CapRim_<i>, Plate_L/R, BellMount (on the trunk axis, no weight),
Bell (rigid, pivot at its hook), Leg_<i>_Upper/Lower, Front (no weight, marks the bell side).
Faces go to five material slots (Body, Leg_0..2, Bell) so each support and the bell can glow on its own.
"""
import bpy, sys, json, math, shutil
from pathlib import Path
import numpy as np
from mathutils import Vector, Matrix

argv = sys.argv[sys.argv.index('--') + 1:]
SRC_GLB, ROOT = Path(argv[0]).resolve(), Path(argv[1]).resolve()
NAME = 'Cibarius'
ART = ROOT / 'Assets/Astral/Resources' / NAME
SRC = ROOT / 'SourceArt' / NAME
for d in (ART / 'Textures', SRC / 'Textures'):
    d.mkdir(parents=True, exist_ok=True)

HIP = 0.40            # the legs are separate below this height
HIP_FADE = 0.09       # leg weight fades into the trunk over this band above HIP
KNEE = (0.15, 0.25)   # lower-leg weight fades in between these heights
BELL_TOP = 0.50       # the bell is its own piece below this height
CAP_LOW = (0.60, 0.68)
RIM = (0.17, 0.40)    # rim weight grows with the distance from the cap axis
PLATES = (0.44, 0.64)

def smooth(x):
    x = np.clip(x, 0, 1)
    return x * x * (3 - 2 * x)

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
bpy.ops.import_scene.gltf(filepath=str(SRC_GLB))
obj = [o for o in scene.objects if o.type == 'MESH'][0]
mw = obj.matrix_world.copy(); obj.parent = None
obj.data.transform(mw); obj.matrix_world = Matrix.Identity(4)
for o in list(scene.objects):
    if o is not obj: bpy.data.objects.remove(o)
obj.name = obj.data.name = NAME
me = obj.data
n = len(me.vertices)
V = np.empty(n * 3, np.float32); me.vertices.foreach_get('co', V); V = V.reshape(-1, 3)

key = np.round(V / 1e-5).astype(np.int64)
_, uid = np.unique(key, axis=0, return_inverse=True); uid = uid.ravel()
nu = uid.max() + 1
ev = np.empty(len(me.edges) * 2, np.int32); me.edges.foreach_get('vertices', ev)
E = np.unique(np.sort(uid[ev.reshape(-1, 2)], 1), axis=0); E = E[E[:, 0] != E[:, 1]]
U = np.zeros((nu, 3)); np.add.at(U, uid, V); U /= np.bincount(uid, minlength=nu)[:, None]

def components(mask):
    par = np.arange(nu)
    def find(a):
        r = a
        while par[r] != r: r = par[r]
        while par[a] != r: par[a], a = r, par[a]
        return r
    for a, b in E[mask[E[:, 0]] & mask[E[:, 1]]]:
        ra, rb = find(a), find(b)
        if ra != rb: par[ra] = rb
    idx = np.where(mask)[0]
    roots = np.array([find(i) for i in idx])
    labels, counts = np.unique(roots, return_counts=True)
    return [idx[roots == labels[k]] for k in np.argsort(-counts)]

# Centre the support triangle on the origin.
feet = [c for c in components(U[:, 2] < 0.1) if len(c) > 20]
assert len(feet) == 3, f'expected three feet, found {len(feet)}'
center = np.mean([U[c][np.argmin(U[c][:, 2])] for c in feet], 0); center[2] = 0
V -= center; U -= center
me.vertices.foreach_set('co', V.ravel()); me.update()
X, Y, Z = U[:, 0], U[:, 1], U[:, 2]
R = np.hypot(X, Y); TH = np.arctan2(Y, X)

weights = {}
pivots, tails = {}, {}

# Bell: the piece hanging in front of the trunk once cut at BELL_TOP.
bell = [c for c in components(Z < BELL_TOP) if Y[c].mean() < -0.04 and abs(X[c].mean()) < 0.05 and Z[c].min() > 0.2 and len(c) > 200]
assert len(bell) == 1, f'expected one bell piece, found {len(bell)}'
bell = bell[0]
in_bell = np.zeros(nu, bool); in_bell[bell] = True
w = np.zeros(nu); w[bell] = 1; weights['Bell'] = w
bell_lo, bell_hi = U[bell].min(0), U[bell].max(0)
hook = np.array([U[bell][:, 0].mean(), U[bell][Z[bell] > bell_hi[2] - 0.02][:, 1].mean(), bell_hi[2]])
pivots['Bell'] = hook; tails['Bell'] = np.array([hook[0], hook[1], bell_lo[2]])

# Legs: three spikes below HIP (the bell excluded), ordered counter-clockwise from the back (+Y).
legs = [c for c in components((Z < HIP) & ~in_bell) if Z[c].min() < 0.03 and len(c) > 300]
assert len(legs) == 3, f'expected three legs, found {len(legs)}'
legs.sort(key=lambda c: (np.arctan2(Y[c].mean(), X[c].mean()) - math.pi / 2) % (2 * math.pi))
leg_dirs = []
for i, c in enumerate(legs):
    tip = U[c[Z[c] < 0.02]].mean(0)
    hip = U[c[Z[c] > HIP - 0.04]].mean(0)
    knee = U[c[np.abs(Z[c] - sum(KNEE) / 2) < 0.02]].mean(0)
    leg_dirs.append(math.atan2(tip[1], tip[0]))
    pivots[f'Leg_{i}_Upper'] = hip; tails[f'Leg_{i}_Upper'] = knee
    pivots[f'Leg_{i}_Lower'] = knee; tails[f'Leg_{i}_Lower'] = tip
leg_dirs = np.array(leg_dirs)
print('leg directions (deg):', np.degrees(leg_dirs).round(1))

def sector_share(theta, power):
    s = np.stack([np.maximum(0, np.cos(theta - d)) ** power for d in leg_dirs], 1) + 1e-6
    return s / s.sum(1, keepdims=True)

leg_total = np.zeros(nu)
member = np.full(nu, -1)
for i, c in enumerate(legs): member[c] = i
share = sector_share(TH, 6)
legw = np.zeros((nu, 3))
fade = smooth((HIP + HIP_FADE - Z) / HIP_FADE) * (~in_bell)
for i in range(3):
    legw[:, i] = np.where(member >= 0, (member == i).astype(float), share[:, i]) * fade
lower = smooth((KNEE[1] - Z) / (KNEE[1] - KNEE[0]))
for i in range(3):
    weights[f'Leg_{i}_Upper'] = legw[:, i] * (1 - lower)
    weights[f'Leg_{i}_Lower'] = legw[:, i] * lower

# Cap and its rim over each sector.
capw = smooth((Z - CAP_LOW[0]) / (CAP_LOW[1] - CAP_LOW[0]))
rim = smooth((R - RIM[0]) / (RIM[1] - RIM[0]))
rshare = sector_share(TH, 2)
cap_top = Z.max()
rim_height = float(np.median(Z[(R > RIM[1]) & (Z > CAP_LOW[0])]))
for i in range(3):
    weights[f'CapRim_{i}'] = capw * rim * rshare[:, i]
    d = np.array([math.cos(leg_dirs[i]), math.sin(leg_dirs[i]), 0])
    pivots[f'CapRim_{i}'] = d * RIM[0] + np.array([0, 0, rim_height])
    tails[f'CapRim_{i}'] = d * (R.max() * .95) + np.array([0, 0, rim_height - 0.02])
weights['Cap'] = capw * (1 - rim)
pivots['Cap'] = np.array([0, 0, CAP_LOW[0]]); tails['Cap'] = np.array([0, 0, cap_top])

# Chest plates at both sides of the bell.
band = smooth((Z - PLATES[0]) / 0.05) * smooth((PLATES[1] - Z) / 0.05)
bins = np.clip(((Z - PLATES[0]) / 0.02).astype(int), 0, int((PLATES[1] - PLATES[0]) / 0.02))
mid = np.array([np.median(Y[(bins == b) & ~in_bell]) for b in range(bins.max() + 1)])
front = smooth((mid[bins] - Y) / 0.05) * (1 - capw) * (~in_bell) * (1 - legw.sum(1))
for side, sign in (('L', -1), ('R', 1)):
    lateral = smooth((sign * X - 0.015) / 0.05)
    weights[f'Plate_{side}'] = band * front * lateral * 0.95
    pivots[f'Plate_{side}'] = np.array([sign * 0.13, -0.04, sum(PLATES) / 2])
    tails[f'Plate_{side}'] = np.array([sign * 0.02, -0.12, sum(PLATES) / 2])

total = sum(weights.values())
over = total > 1
for w in weights.values(): w[over] /= total[over]
weights['Body'] = 1 - np.clip(sum(weights.values()), 0, 1)
pivots['Body'] = np.array([0, 0, HIP]); tails['Body'] = np.array([0, 0, CAP_LOW[0]])

arm_data = bpy.data.armatures.new(NAME + '_Armature')
arm = bpy.data.objects.new(NAME + '_Armature', arm_data); scene.collection.objects.link(arm)
bpy.context.view_layer.objects.active = arm
bpy.ops.object.mode_set(mode='EDIT')
eb = arm_data.edit_bones
def bone(name, head, tail, parent=None, deform=True):
    e = eb.new(name); e.head = Vector(head); e.tail = Vector(tail)
    if (e.tail - e.head).length < 1e-3: e.tail = e.head + Vector((0, 0, 0.05))
    e.parent = eb[parent] if parent else None; e.use_deform = deform
    return e
bone('Root', (0, 0, 0), (0, 0.1, 0), deform=False)
bone('Body', pivots['Body'], tails['Body'], 'Root')
bone('Front', (0, -0.3, HIP), (0, -0.35, HIP), 'Body', False)
bone('Cap', pivots['Cap'], tails['Cap'], 'Body')
for i in range(3): bone(f'CapRim_{i}', pivots[f'CapRim_{i}'], tails[f'CapRim_{i}'], 'Cap')
for side in 'LR': bone(f'Plate_{side}', pivots[f'Plate_{side}'], tails[f'Plate_{side}'], 'Body')
bone('BellMount', (0, 0, hook[2]), (0, -0.05, hook[2]), 'Body', False)
bone('Bell', pivots['Bell'], tails['Bell'], 'BellMount')
for i in range(3):
    bone(f'Leg_{i}_Upper', pivots[f'Leg_{i}_Upper'], tails[f'Leg_{i}_Upper'], 'Body')
    bone(f'Leg_{i}_Lower', pivots[f'Leg_{i}_Lower'], tails[f'Leg_{i}_Lower'], f'Leg_{i}_Upper')
for e in eb: e.align_roll(Vector((0, 0, 1)) if abs((e.tail - e.head).normalized().z) < 0.9 else Vector((0, -1, 0)))
bpy.ops.object.mode_set(mode='OBJECT')

groups = {name: obj.vertex_groups.new(name=name) for name in weights}
for name, w in weights.items():
    vw = w[uid]
    for value in np.unique(np.round(vw[vw > 0.002], 3)):
        idx = np.where(np.abs(np.round(vw, 3) - value) < 1e-6)[0].tolist()
        groups[name].add(idx, float(value), 'REPLACE')
obj.parent = arm
mod = obj.modifiers.new('Armature', 'ARMATURE'); mod.object = arm

# Textures, then five material slots sharing them.
mat = obj.active_material
roles = {}
for node in mat.node_tree.nodes:
    if node.type != 'TEX_IMAGE' or not node.image: continue
    link = node.outputs['Color'].links[0] if node.outputs['Color'].links else None
    role = 'BaseColor' if link and link.to_socket.name == 'Base Color' else 'Normal' if link and link.to_node.type == 'NORMAL_MAP' else 'MetallicRoughness'
    old = node.image
    old.filepath_raw = str(SRC / 'Textures' / f'{NAME}_{role}.png'); old.file_format = 'PNG'
    old.save()
    roles[role] = old
    img = bpy.data.images.load(old.filepath_raw); img.colorspace_settings.name = old.colorspace_settings.name; node.image = img
print('texture roles', list(roles))

def save_jpg(image, path, size=None):
    copy = image.copy()
    if size: copy.scale(size, size)
    copy.filepath_raw = str(path); copy.file_format = 'JPEG'
    scene.render.image_settings.quality = 92
    copy.save()
    bpy.data.images.remove(copy)

base = roles['BaseColor']
save_jpg(base, ART / 'Textures' / f'{NAME}_BaseColor.jpg')
if 'Normal' in roles: save_jpg(roles['Normal'], ART / 'Textures' / f'{NAME}_Normal.jpg')
if 'MetallicRoughness' in roles:
    # glTF packs roughness in G and metal in B; Unity Standard reads metal in R and smoothness in A.
    mr = roles['MetallicRoughness']; w_, h_ = mr.size
    px = np.empty(w_ * h_ * 4, np.float32); mr.pixels.foreach_get(px); px = px.reshape(-1, 4)
    out = np.stack([px[:, 2], px[:, 2], px[:, 2], 1 - px[:, 1]], 1)
    img = bpy.data.images.new(NAME + '_MetallicGloss', w_, h_, alpha=True)
    img.pixels.foreach_set(out.ravel()); img.scale(1024, 1024)
    img.filepath_raw = str(ART / 'Textures' / f'{NAME}_MetallicGloss.png'); img.file_format = 'PNG'; img.save()
# Emission: the amber glow (bell, orbs, gills, mycelium veins) from the albedo.
w_, h_ = base.size
px = np.empty(w_ * h_ * 4, np.float32); base.pixels.foreach_get(px); px = px.reshape(-1, 4)
r_, g_, b_ = px[:, 0], px[:, 1], px[:, 2]
amber = smooth((r_ - 0.42) / 0.3) * smooth((g_ - b_ * 1.6 - 0.05) / 0.25) * smooth((g_ - 0.22) / 0.25)
glow = np.stack([r_ * amber, g_ * amber, b_ * amber * 0.6, np.ones_like(r_)], 1)
img = bpy.data.images.new(NAME + '_Emission', w_, h_)
img.pixels.foreach_set(glow.ravel().astype(np.float32)); img.scale(1024, 1024)
img.filepath_raw = str(ART / 'Textures' / f'{NAME}_Emission.png'); img.file_format = 'PNG'; img.save()

slots = ['Body', 'Leg_0', 'Leg_1', 'Leg_2', 'Bell']
mat.name = NAME + '_Body'
for s in slots[1:]:
    m = mat.copy(); m.name = NAME + '_' + s; me.materials.append(m)
loop_v = np.empty(len(me.loops), np.int32); me.loops.foreach_get('vertex_index', loop_v)
poly_start = np.empty(len(me.polygons), np.int32); me.polygons.foreach_get('loop_start', poly_start)
first = uid[loop_v[poly_start]]
part = np.zeros(len(me.polygons), np.int32)
for i in range(3): part[legw[first, i] > 0.5] = 1 + i
part[in_bell[first]] = 4
me.polygons.foreach_set('material_index', part); me.update()

for o in scene.objects: o.select_set(True)
bpy.context.view_layer.objects.active = arm
bpy.ops.export_scene.fbx(filepath=str(ART / f'{NAME}.fbx'), use_selection=True, object_types={'ARMATURE', 'MESH'},
                         apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL', axis_forward='-Z', axis_up='Y',
                         add_leaf_bones=False, bake_anim=False, path_mode='STRIP', use_tspace=True)
shutil.copy2(SRC_GLB, SRC / f'{NAME}_source.glb')

def p(v): return {'x': round(float(v[0]), 5), 'y': round(float(v[1]), 5), 'z': round(float(v[2]), 5)}
rig = {'version': 1, 'body': 'Body', 'front': 'Front', 'cap': 'Cap', 'bellMount': 'BellMount', 'bell': 'Bell',
       'rims': [f'CapRim_{i}' for i in range(3)], 'plates': ['Plate_L', 'Plate_R'],
       'upperLegs': [f'Leg_{i}_Upper' for i in range(3)], 'lowerLegs': [f'Leg_{i}_Lower' for i in range(3)],
       'slots': slots,
       'height': round(float(Z.max()), 5), 'hipHeight': HIP, 'capRadius': round(float(R[Z > CAP_LOW[0]].max()), 5),
       'capLow': CAP_LOW[0], 'rimHeight': round(rim_height, 5),
       'bellTop': round(float(bell_hi[2]), 5), 'bellBottom': round(float(bell_lo[2]), 5),
       'bellRadius': round(float(max(bell_hi[0] - bell_lo[0], bell_hi[1] - bell_lo[1]) / 2), 5),
       'hook': p(hook), 'feet': [p(tails[f'Leg_{i}_Lower']) for i in range(3)]}
(ART / f'{NAME}.rig.json').write_text(json.dumps(rig, indent=1), encoding='utf8')
bpy.ops.wm.save_as_mainfile(filepath=str(SRC / f'{NAME}_rig.blend'))
infl = np.array([len(v.groups) for v in me.vertices])
report = {'vertices': n, 'faces': len(me.polygons), 'bones': [b.name for b in arm_data.bones],
          'bone_vertices': {k: int((w[uid] > 0.5).sum()) for k, w in weights.items()},
          'slot_faces': {s: int((part == i).sum()) for i, s in enumerate(slots)},
          'max_influences': int(infl.max()), 'unweighted_vertices': int((infl == 0).sum())}
(SRC / 'rig_report.json').write_text(json.dumps(report, indent=2), encoding='utf8')
print('CIBARIUS RIGGED', json.dumps(report), flush=True)
