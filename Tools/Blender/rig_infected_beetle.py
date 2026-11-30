"""Rig the AI-generated Infected Beetle for the game (BiomeEnemyVisual / AuthoredBeetleRig).

Run:
  blender.exe -b --factory-startup --python Tools/Blender/rig_infected_beetle.py -- <source.glb> <project root>

Writes:
  Assets/Astral/Resources/InfectedBeetle/  - InfectedBeetle.fbx, InfectedBeetle.rig.json, Textures/ (albedo, normal)
  SourceArt/InfectedBeetle/                - InfectedBeetle_rig.blend, source copy, rig_report.json, Textures/

The mesh is one fused surface. Legs and hind wings are found geometrically:
  legs  - the six pieces left below the belly when the mesh is cut at LEG_TOP (each reaches the ground);
  wings - the two thin sheets behind the body (past WING_CORE), grown forward along the sheet to its root.
Bones: Body (everything else), Leg_<F|M|R><L|R>, Wing_<L|R>, plus Nose (no weight) marking the front.
Each limb bone sits at its hinge; weights fade into the body over a short band, so limbs bend at the joint.
"""
import bpy, sys, json, math, shutil
from pathlib import Path
import numpy as np
from mathutils import Vector, Matrix

argv = sys.argv[sys.argv.index('--') + 1:]
SRC_GLB, ROOT = Path(argv[0]), Path(argv[1])
NAME = 'InfectedBeetle'
ART = ROOT / 'Assets/Astral/Resources' / NAME
SRC = ROOT / 'SourceArt' / NAME
for d in (ART / 'Textures', SRC / 'Textures'):
    d.mkdir(parents=True, exist_ok=True)

LEG_TOP = 0.17         # legs are what hangs below this height
LEG_FADE = 0.05        # leg weight fades into the body over this height under LEG_TOP
WING_CORE = 0.17       # behind this the wings are free sheets
WING_SHEET = (0.09, 0.12)     # lateral band of the folded wing sheets
WING_ROOT = (0.27, 0.415, 0.06)   # the sheet is grown forward only above the abdomen, below the elytra, behind this
WING_FADE = 0.07       # wing weight fades in over this length from the wing root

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
W, A, H = V[:, 0], V[:, 1], V[:, 2]      # across, along (head at -A), up

# Connectivity on position-merged vertices (UV seams split the surface).
key = np.round(V / 1e-5).astype(np.int64)
_, uid = np.unique(key, axis=0, return_inverse=True); uid = uid.ravel()
nu = uid.max() + 1
ev = np.empty(len(me.edges) * 2, np.int32); me.edges.foreach_get('vertices', ev)
E = np.unique(np.sort(uid[ev.reshape(-1, 2)], 1), axis=0); E = E[E[:, 0] != E[:, 1]]
U = np.zeros((nu, 3)); np.add.at(U, uid, V); U /= np.bincount(uid, minlength=nu)[:, None]
UW, UA, UH = U[:, 0], U[:, 1], U[:, 2]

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

weights = {}   # bone -> per merged vertex weight
pivots, tips = {}, {}

# Legs: pieces below the belly that reach the ground.
legs = [c for c in components(UH < LEG_TOP) if UH[c].min() < 0.02]
assert len(legs) == 6, f'expected six legs, found {len(legs)}'
legs.sort(key=lambda c: UA[c].mean())
for rank, c in enumerate(legs):
    row = 'FMR'[rank // 2]
    side = 'L' if UW[c].mean() < 0 else 'R'
    name = f'Leg_{row}{side}'
    w = np.zeros(nu)
    w[c] = np.clip((LEG_TOP - UH[c]) / LEG_FADE, 0, 1)
    w[c] = w[c] * w[c] * (3 - 2 * w[c])
    weights[name] = w
    top = c[UH[c] > LEG_TOP - 0.02]
    pivots[name] = U[top].mean(0)
    tips[name] = U[c[UH[c] < 0.02]].mean(0)

# Wings: the free sheets behind the body, grown forward along the sheet band to their root.
cores = [c for c in components(UA > WING_CORE) if UA[c].max() > 0.45][:2]
assert len(cores) == 2, 'expected two wing sheets'
sheet = (np.abs(UW) > WING_SHEET[0]) & (np.abs(UW) < WING_SHEET[1]) & (UH > WING_ROOT[0]) & (UH < WING_ROOT[1]) & (UA > WING_ROOT[2])
for c in cores:
    side = 'L' if UW[c].mean() < 0 else 'R'
    name = f'Wing_{side}'
    grown = np.union1d(c, np.concatenate([g for g in components(sheet) if np.intersect1d(g, c).size] or [c]))
    root = UA[grown].min()
    w = np.zeros(nu)
    w[grown] = np.clip((UA[grown] - root) / WING_FADE, 0, 1)
    w[grown] = w[grown] * w[grown] * (3 - 2 * w[grown])
    weights[name] = w
    pivots[name] = U[grown[UA[grown] < root + 0.03]].mean(0)
    tips[name] = U[grown[UA[grown] > UA[grown].max() - 0.05]].mean(0)
    print(f'{name}: {len(grown)} vertices, root at {root:.3f}')

total = sum(weights.values())
over = total > 1
for w in weights.values(): w[over] /= total[over]
weights['Body'] = 1 - np.clip(sum(weights.values()), 0, 1)

body_pivot = np.array([0, -0.1, 0.3])
nose = np.array([0, UA.min(), 0.25])

arm_data = bpy.data.armatures.new(NAME + '_Armature')
arm = bpy.data.objects.new(NAME + '_Armature', arm_data); scene.collection.objects.link(arm)
bpy.context.view_layer.objects.active = arm
bpy.ops.object.mode_set(mode='EDIT')
eb = arm_data.edit_bones
r = eb.new('Root'); r.head = Vector((0, -0.1, 0)); r.tail = Vector((0, -0.2, 0)); r.use_deform = False
b = eb.new('Body'); b.head = Vector(body_pivot); b.tail = Vector((0, -0.35, 0.3)); b.parent = r
nb = eb.new('Nose'); nb.head = Vector(nose); nb.tail = Vector(nose) + Vector((0, -0.05, 0)); nb.parent = b; nb.use_deform = False
for name in pivots:
    e = eb.new(name); e.head = Vector(pivots[name]); e.tail = Vector(tips[name]); e.parent = b
for e in eb: e.align_roll(Vector((0, 0, 1)))
bpy.ops.object.mode_set(mode='OBJECT')

groups = {name: obj.vertex_groups.new(name=name) for name in weights}
for name, w in weights.items():
    vw = w[uid]
    for value in np.unique(np.round(vw[vw > 0.001], 3)):
        idx = np.where(np.abs(np.round(vw, 3) - value) < 1e-6)[0].tolist()
        groups[name].add(idx, float(value), 'REPLACE')
obj.parent = arm
mod = obj.modifiers.new('Armature', 'ARMATURE'); mod.object = arm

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
mat.name = NAME

for o in scene.objects: o.select_set(True)
bpy.context.view_layer.objects.active = arm
bpy.ops.export_scene.fbx(filepath=str(ART / f'{NAME}.fbx'), use_selection=True, object_types={'ARMATURE', 'MESH'},
                         apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL', axis_forward='-Z', axis_up='Y',
                         add_leaf_bones=False, bake_anim=False, path_mode='RELATIVE', use_tspace=True)
shutil.copy2(SRC_GLB, SRC / f'{NAME}_source.glb')
rig = {'version': 1, 'body': 'Body', 'nose': 'Nose',
       'noseToBody': round(float(np.linalg.norm(nose - body_pivot)), 5), 'bodyHeight': float(body_pivot[2]),
       'legs': sorted(n for n in pivots if n.startswith('Leg')), 'wings': sorted(n for n in pivots if n.startswith('Wing'))}
(ART / f'{NAME}.rig.json').write_text(json.dumps(rig, indent=1), encoding='utf8')
bpy.ops.wm.save_as_mainfile(filepath=str(SRC / f'{NAME}_rig.blend'))
infl = np.array([len(v.groups) for v in me.vertices])
report = {'vertices': n, 'bones': ['Root', 'Body', 'Nose'] + list(pivots),
          'limb_vertices': {k: int((w[uid] > 0.5).sum()) for k, w in weights.items()},
          'max_influences': int(infl.max()), 'unweighted_vertices': int((infl == 0).sum())}
(SRC / 'rig_report.json').write_text(json.dumps(report, indent=2), encoding='utf8')
print('BEETLE RIGGED', json.dumps(report), flush=True)
