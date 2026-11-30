"""Cut the Mushroom Eye and the Coil Robot out of the AI-generated creature sheet and rig them.

Run:
  blender.exe -b --factory-startup --python Tools/Blender/rig_sheet_creatures.py -- <sheet.glb> <project root>

The sheet holds four creatures in one mesh (beetle, cleaner crab, mushroom eye, coil robot) that share
one texture atlas. Pieces are found by welding vertices by position (the import splits UV seams).
Writes, for <Id> in MushroomEye and CoilRobot:
  Assets/Astral/Resources/<Id>/<Id>.fbx, <Id>.rig.json   - loaded by AuthoredCreatureRig
  Assets/Astral/Resources/CreatureSheet/Textures/         - the shared atlas (albedo, normal, metal/smoothness)
  SourceArt/CreatureSheet/                                - source copy, <Id>_rig.blend, rig_report.json

Mushroom Eye bones: Body (soil, roots, trunk), Cap (bends from the top of the trunk), Eye (the eyeball,
found by its orange iris in the albedo), Bomb (the separate spore bomb); Front marks the eye's side.
Coil Robot bones: Body, Leg_<n> for every leg reaching the ground (outside the body radius); Front marks the core window.
"""
import bpy, bmesh, sys, json, math, shutil
from pathlib import Path
import numpy as np
from mathutils import Vector

argv = sys.argv[sys.argv.index('--') + 1:]
SRC_GLB, ROOT = Path(argv[0]), Path(argv[1])
RES = ROOT / 'Assets/Astral/Resources'
TEX = RES / 'CreatureSheet/Textures'
SRC = ROOT / 'SourceArt/CreatureSheet'
for d in (TEX, SRC / 'Textures'):
    d.mkdir(parents=True, exist_ok=True)
shutil.copy2(SRC_GLB, SRC / 'CreatureSheet_source.glb')
report = {}

def load():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=str(SRC_GLB))
    return [o for o in bpy.context.scene.objects if o.type == 'MESH'][0]

def arrays(obj):
    me = obj.data; n = len(me.vertices)
    V = np.empty(n * 3, np.float32); me.vertices.foreach_get('co', V); V = V.reshape(-1, 3)
    key = np.round(V / 1e-5).astype(np.int64)
    _, uid = np.unique(key, axis=0, return_inverse=True); uid = uid.ravel()
    ev = np.empty(len(me.edges) * 2, np.int32); me.edges.foreach_get('vertices', ev)
    E = np.unique(np.sort(uid[ev.reshape(-1, 2)], 1), axis=0); E = E[E[:, 0] != E[:, 1]]
    return V, uid, E

def components(mask, E, nu):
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

def isolate(obj, keep):
    """Delete every vertex not in keep (bool per vertex), then move the creature's footprint to the origin."""
    bm = bmesh.new(); bm.from_mesh(obj.data); bm.verts.ensure_lookup_table()
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not keep[v.index]], context='VERTS')
    bm.to_mesh(obj.data); bm.free()

def texture_roles(obj):
    roles = {}
    for node in obj.active_material.node_tree.nodes:
        if node.type != 'TEX_IMAGE' or not node.image: continue
        link = node.outputs['Color'].links[0] if node.outputs['Color'].links else None
        role = 'BaseColor' if link and link.to_socket.name == 'Base Color' else 'Normal' if link and link.to_node.type == 'NORMAL_MAP' else 'MetallicRoughness'
        roles[role] = node.image
    return roles

def export_textures(obj):
    roles = texture_roles(obj)
    for role, img in roles.items():
        data = img.packed_file.data if img.packed_file else Path(bpy.path.abspath(img.filepath)).read_bytes()
        (SRC / 'Textures' / f'CreatureSheet_{role}.jpg').write_bytes(data)
        if role != 'MetallicRoughness':
            (TEX / f'CreatureSheet_{role}.jpg').write_bytes(data)
        else:
            img.scale(2048, 2048)
            px = np.array(img.pixels[:], dtype=np.float32).reshape(-1, 4)
            out = np.zeros_like(px); out[:, 0] = out[:, 1] = out[:, 2] = px[:, 2]; out[:, 3] = 1 - px[:, 1]
            ms = bpy.data.images.new('CreatureSheet_MetallicSmoothness', 2048, 2048, alpha=True); ms.pixels = out.ravel()
            ms.filepath_raw = str(TEX / 'CreatureSheet_MetallicSmoothness.png'); ms.file_format = 'PNG'; ms.save()

def vertex_albedo(obj):
    """Albedo colour under each vertex (from its first loop's UV)."""
    me = obj.data; img = texture_roles(obj)['BaseColor']
    w, h = img.size; px = np.array(img.pixels[:], dtype=np.float32).reshape(h, w, 4)
    uv = np.empty(len(me.loops) * 2, np.float32); me.uv_layers.active.data.foreach_get('uv', uv); uv = uv.reshape(-1, 2)
    li = np.empty(len(me.loops), np.int32); me.loops.foreach_get('vertex_index', li)
    per = np.zeros((len(me.vertices), 2)); per[li] = uv
    x = np.clip((per[:, 0] % 1) * w, 0, w - 1).astype(int); y = np.clip((per[:, 1] % 1) * h, 0, h - 1).astype(int)
    return px[y, x, :3]

def build(obj, name, bones, weights, markers, extra):
    """bones: name -> (head, tail, parent); weights: name -> per-vertex weight; markers: non-deforming bones."""
    scene = bpy.context.scene
    obj.name = obj.data.name = name
    arm_data = bpy.data.armatures.new(name + '_Armature')
    arm = bpy.data.objects.new(name + '_Armature', arm_data); scene.collection.objects.link(arm)
    bpy.context.view_layer.objects.active = arm
    bpy.ops.object.mode_set(mode='EDIT')
    eb = arm_data.edit_bones
    r = eb.new('Root'); r.head = Vector((0, 0, 0)); r.tail = Vector((0, -0.05, 0)); r.use_deform = False
    for bname, (head, tail, parent) in list(bones.items()) + [(k, (*v, 'Body')) for k, v in markers.items()]:
        e = eb.new(bname); e.head = Vector(head); e.tail = Vector(tail)
        e.parent = eb[parent] if parent in eb else r
        e.use_deform = bname not in markers
    for e in eb: e.align_roll(Vector((0, 0, 1)))
    bpy.ops.object.mode_set(mode='OBJECT')
    total = np.clip(sum(w for k, w in weights.items() if k != 'Body'), 0, 1)
    weights['Body'] = 1 - total
    for bname, w in weights.items():
        g = obj.vertex_groups.new(name=bname)
        for value in np.unique(np.round(w[w > 0.001], 3)):
            g.add(np.where(np.abs(np.round(w, 3) - value) < 1e-6)[0].tolist(), float(value), 'REPLACE')
    obj.parent = arm
    obj.modifiers.new('Armature', 'ARMATURE').object = arm
    obj.active_material.name = 'CreatureSheet'
    out = RES / name; out.mkdir(parents=True, exist_ok=True)
    for o in scene.objects: o.select_set(o in (obj, arm))
    bpy.context.view_layer.objects.active = arm
    bpy.ops.export_scene.fbx(filepath=str(out / f'{name}.fbx'), use_selection=True, object_types={'ARMATURE', 'MESH'},
                             apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL', axis_forward='-Z', axis_up='Y',
                             add_leaf_bones=False, bake_anim=False, path_mode='STRIP', embed_textures=False, use_tspace=True)
    body, front = Vector(bones['Body'][0]), Vector(markers['Front'][0])
    rig = {'version': 1, 'body': 'Body', 'front': 'Front', 'frontToBody': round((front - body).length, 5),
           'bodyHeight': round(body.z, 5), **extra}
    (out / f'{name}.rig.json').write_text(json.dumps(rig, indent=1), encoding='utf8')
    bpy.ops.wm.save_as_mainfile(filepath=str(SRC / f'{name}_rig.blend'))
    infl = np.array([len(v.groups) for v in obj.data.vertices])
    report[name] = {'vertices': len(obj.data.vertices), 'bones': ['Root'] + list(bones) + list(markers),
                    'weighted': {k: int((w > .5).sum()) for k, w in weights.items()},
                    'max_influences': int(infl.max()), 'unweighted_vertices': int((infl == 0).sum()), **extra}

def smooth(t): t = np.clip(t, 0, 1); return t * t * (3 - 2 * t)

# ---------------------------------------------------------------- pieces of the sheet
obj = load()
export_textures(obj)
V, uid, E = arrays(obj); nu = uid.max() + 1
U = np.zeros((nu, 3)); np.add.at(U, uid, V); U /= np.bincount(uid, minlength=nu)[:, None]
islands = components(np.ones(nu, bool), E, nu)
def box(c): return U[c].min(0), U[c].max(0)
# Blender coordinates: x = sheet x, y = -sheet z (front of the sheet is -y), z = up.
mushroom = [c for c in islands if box(c)[0][0] > 0.05 and box(c)[0][2] > 0.3 and box(c)[1][0] < 0.45]
bomb = [c for c in islands if box(c)[0][0] > 0.46 and box(c)[0][2] > 0.3]
coil = [c for c in islands if box(c)[0][0] > 0.1 and box(c)[1][2] < 0.31]
assert len(mushroom) == 1 and len(bomb) == 1 and coil, (len(mushroom), len(bomb), len(coil))
pieces = {'MushroomEye': (np.concatenate([mushroom[0], bomb[0]]), mushroom[0]), 'CoilRobot': (np.concatenate(coil), coil[0])}

for name, (members, main) in pieces.items():
    obj = load()
    V, uid, E = arrays(obj)
    keep_u = np.zeros(nu, bool); keep_u[members] = True
    isolate(obj, keep_u[uid])
    V, uid, E = arrays(obj); nu2 = uid.max() + 1
    # Footprint of the main body at the origin, standing on z=0.
    mainmask = np.zeros(len(V), bool)
    main_u = np.zeros(nu, bool); main_u[main] = True
    # Re-identify the main body after deletion by position inside its old box.
    lo, hi = U[main].min(0) - 1e-4, U[main].max(0) + 1e-4
    mainmask = np.all((V >= lo) & (V <= hi), 1)
    shift = np.array([(V[mainmask, 0].min() + V[mainmask, 0].max()) / 2, (V[mainmask, 1].min() + V[mainmask, 1].max()) / 2, V[mainmask, 2].min()])
    V = V - shift
    obj.data.vertices.foreach_set('co', V.ravel()); obj.data.update()
    W_, D_, H_ = V[:, 0], V[:, 1], V[:, 2]    # across, depth (front is -y), up
    top = H_[mainmask].max()
    weights, bones, markers, extra = {}, {}, {}, {}

    if name == 'MushroomEye':
        # Bomb: everything outside the main body's box.
        bombw = (~mainmask).astype(float)
        bc = V[bombw > 0].mean(0)
        weights['Bomb'] = bombw
        # Eye: the orange iris in the albedo marks the eyeball's front.
        rgb = vertex_albedo(obj)
        orange = mainmask & (rgb[:, 0] > .55) & (rgb[:, 1] > .2) & (rgb[:, 1] < .6) & (rgb[:, 2] < .25)
        iris = V[orange]
        eye_c = np.array([np.median(iris[:, 0]), np.median(iris[:, 1]), np.median(iris[:, 2])])
        # The iris has few vertices (its detail is in the texture), so the ball's size comes from the
        # sheet's proportions: about a tenth of the mushroom's height. Its centre sits behind the iris.
        eye_r = .105 * float(top)
        front_most = V[mainmask & (np.linalg.norm(V[:, [0, 2]] - eye_c[[0, 2]], axis=1) < eye_r * .5), 1].min()
        eye_center = np.array([eye_c[0], front_most + eye_r, eye_c[2]])
        # Refine: least-squares sphere through the vertices lying on the current sphere's surface.
        for _ in range(8):
            d = np.linalg.norm(V - eye_center, axis=1)
            shell = mainmask & (np.abs(d - eye_r) < eye_r * .22) & (V[:, 1] < eye_center[1] + eye_r * .2)
            if shell.sum() < 12: break
            P = V[shell].astype(np.float64)
            M = np.c_[2 * P, np.ones(len(P))]
            sol = np.linalg.lstsq(M, (P * P).sum(1), rcond=None)[0]
            eye_center = sol[:3]; eye_r = float(np.sqrt(max(sol[3] + (sol[:3] ** 2).sum(), 1e-8)))
        dist = np.linalg.norm(V - eye_center, axis=1)
        weights['Eye'] = mainmask * smooth((eye_r * 1.08 - dist) / (eye_r * .12)) * (D_ < eye_center[1] + eye_r * .5)
        # Cap: the wide top. Its underside is where the cross-section suddenly widens.
        zs = np.linspace(0.05 * top, top, 60); widths = []
        for z in zs:
            m = mainmask & (np.abs(H_ - z) < top / 60)
            widths.append(np.ptp(W_[m]) if m.sum() > 5 else 0)
        widths = np.array(widths)
        trunk = np.median(widths[(zs > .3 * top) & (zs < .55 * top)])
        cap_z = float(zs[np.argmax((widths > trunk * 1.8) & (zs > .45 * top))])
        weights['Cap'] = mainmask * smooth((H_ - (cap_z - .06 * top)) / (.08 * top)) * (1 - weights['Eye'])
        bones['Body'] = ((0, 0, .25 * top), (0, 0, .5 * top), 'Root')
        bones['Cap'] = ((0, 0, cap_z - .03 * top), (0, 0, top), 'Body')
        bones['Eye'] = (tuple(eye_center), tuple(eye_center + np.array([0, -eye_r, 0])), 'Body')
        bones['Bomb'] = (tuple(bc), tuple(bc + np.array([0, 0, .03])), 'Cap')
        markers['Front'] = ((0, eye_c[1], .25 * top), (0, eye_c[1] - .03, .25 * top))
        extra = {'cap': 'Cap', 'eye': 'Eye', 'bomb': 'Bomb', 'height': round(float(top), 5),
                 'eyeRadius': round(eye_r, 5), 'irisVertices': int(orange.sum())}
    else:
        # Legs: the pieces outside the body's radius below its waist that reach the ground.
        radial = np.hypot(W_, D_)
        mid = mainmask & (H_ > .35 * top) & (H_ < .6 * top)
        body_r = float(np.percentile(radial[mid], 90))
        leg_u = np.zeros(nu2, bool)
        Ur = np.zeros((nu2, 3)); np.add.at(Ur, uid, V); Ur /= np.bincount(uid, minlength=nu2)[:, None]
        rr = np.hypot(Ur[:, 0], Ur[:, 1])
        legs = [c for c in components((rr > body_r * .78) & (Ur[:, 2] < .45 * top), E, nu2) if Ur[c, 2].min() < .03 * top]
        legs.sort(key=lambda c: math.atan2(Ur[c, 0].mean(), -Ur[c, 1].mean()))
        names = []
        for i, c in enumerate(legs):
            bname = f'Leg_{i + 1}'; names.append(bname)
            w = np.zeros(nu2); w[c] = smooth((rr[c] - body_r * .78) / (body_r * .25))
            weights[bname] = w[uid]
            hip = Ur[c[rr[c] < body_r * .95]].mean(0) if (rr[c] < body_r * .95).any() else Ur[c].mean(0)
            foot = Ur[c[Ur[c, 2] < .05 * top]].mean(0)
            bones[bname] = (tuple(hip), tuple(foot), 'Body')
        bones = {'Body': ((0, 0, .45 * top), (0, 0, .8 * top), 'Root'), **bones}
        markers['Front'] = ((0, -body_r, .45 * top), (0, -body_r - .03, .45 * top))
        extra = {'legs': names, 'height': round(float(top), 5), 'bodyRadius': round(body_r, 5)}
    build(obj, name, bones, weights, markers, extra)

(SRC / 'rig_report.json').write_text(json.dumps(report, indent=2), encoding='utf8')
print('SHEET RIGGED', json.dumps(report), flush=True)
