"""Rig Karax, the Orbit Devourer, and his three minions (AstralEnemy.Karax / KaraxRig / KaraxMinionRig).

Run:
  blender.exe -b --factory-startup --python Tools/Blender/rig_karax.py -- <karax.fbx> <minions.glb> <project root>

Writes:
  Assets/Astral/Resources/Karax/          - Karax.fbx, Karax.rig.json, Textures/ (albedo, normal, metal/gloss, emission)
  Assets/Astral/Resources/KaraxMinions/   - KaraxHound.fbx, KaraxShield.fbx, KaraxCrystal.fbx (+ .rig.json), Textures/
  SourceArt/Karax/                        - sources, *_rig.blend, rig_report.json, preview_*.png

Karax is one fused surface (front = -Y): a stone dome, two claws in front, two eye stalks and ten walking legs.
Everything is found geometrically, from the ten feet that touch the ground:
  legs   - an axis is traced from each foot back under the dome; vertices near it (below the dome rim) follow it;
           each splits at its knee (the axis' highest point) into Leg_<i>_Upper / Leg_<i>_Lower, Leg_<i>_Tip marks the foot;
  claws  - the two big pieces outside the dome above the legs, with the arm back to a shoulder under the dome;
  eyes   - the stalks over the dome; shell plates - the lower sides of the dome (Shell_L/R hinge near the top, so
           the game can lift them and expose the core); Core / Flank_L / Flank_R / Front are weightless markers.
The minion sheet holds three crabs (hound, shield bearer with a separate shield claw, crystal bearer): every leg that
reaches the ground gets one bone at its hip (Leg_<i>, tip marker Leg_<i>_Tip), other limbs are Claw_<i>, the shield
piece is Shield and what rises above the crystal bearer's back is Crystal.
"""
import bpy, bmesh, sys, json, math, shutil
from pathlib import Path
import numpy as np
from mathutils import Vector, Matrix

argv = sys.argv[sys.argv.index('--') + 1:]
BOSS_SRC, SHEET_SRC, ROOT = Path(argv[0]).resolve(), Path(argv[1]).resolve(), Path(argv[2]).resolve()
RES = ROOT / 'Assets/Astral/Resources'
SRC = ROOT / 'SourceArt/Karax'
for d in (RES / 'Karax/Textures', RES / 'KaraxMinions/Textures', SRC / 'Textures'):
    d.mkdir(parents=True, exist_ok=True)
shutil.copy2(BOSS_SRC, SRC / 'Karax_source.fbx')
shutil.copy2(SHEET_SRC, SRC / 'KaraxMinions_source.glb')
report = {}


def smooth(x):
    x = np.clip(x, 0, 1)
    return x * x * (3 - 2 * x)


def load(path):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    if str(path).lower().endswith('.fbx'):
        bpy.ops.import_scene.fbx(filepath=str(path))
    else:
        bpy.ops.import_scene.gltf(filepath=str(path))
    scene = bpy.context.scene
    obj = [o for o in scene.objects if o.type == 'MESH'][0]
    mw = obj.matrix_world.copy(); obj.parent = None
    obj.data.transform(mw); obj.matrix_world = Matrix.Identity(4)
    for o in list(scene.objects):
        if o is not obj: bpy.data.objects.remove(o)
    return obj


def arrays(obj):
    me = obj.data; n = len(me.vertices)
    V = np.empty(n * 3, np.float32); me.vertices.foreach_get('co', V); V = V.reshape(-1, 3).astype(np.float64)
    key = np.round(V / 1e-5).astype(np.int64)
    _, uid = np.unique(key, axis=0, return_inverse=True); uid = uid.ravel()
    ev = np.empty(len(me.edges) * 2, np.int32); me.edges.foreach_get('vertices', ev)
    E = np.unique(np.sort(uid[ev.reshape(-1, 2)], 1), axis=0); E = E[E[:, 0] != E[:, 1]]
    nu = uid.max() + 1
    U = np.zeros((nu, 3)); np.add.at(U, uid, V); U /= np.bincount(uid, minlength=nu)[:, None]
    return V, uid, E, U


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
    if len(idx) == 0: return []
    roots = np.array([find(i) for i in idx])
    labels, counts = np.unique(roots, return_counts=True)
    return [idx[roots == labels[k]] for k in np.argsort(-counts)]


def polyline_distance(P, pts):
    """Distance from each point of P to the polyline pts, and the arc length (0..1) of the nearest point."""
    best = np.full(len(P), np.inf); along = np.zeros(len(P))
    lengths = [np.linalg.norm(pts[k + 1] - pts[k]) for k in range(len(pts) - 1)]
    total = max(sum(lengths), 1e-9); acc = 0
    for k in range(len(pts) - 1):
        a, b = pts[k], pts[k + 1]; ab = b - a; L = max(lengths[k], 1e-9)
        t = np.clip(((P - a) @ ab) / (L * L), 0, 1)
        d = np.linalg.norm(P - (a + t[:, None] * ab), axis=1)
        better = d < best
        best[better] = d[better]; along[better] = (acc + t[better] * L) / total
        acc += L
    return best, along


# ------------------------------------------------------------------ textures
def texture_roles(obj):
    roles = {}
    mat = obj.active_material
    for node in mat.node_tree.nodes:
        if node.type != 'TEX_IMAGE' or not node.image: continue
        name = node.image.name.lower()
        link = node.outputs['Color'].links[0] if node.outputs['Color'].links else None
        if 'normal' in name or (link and link.to_node.type == 'NORMAL_MAP'): role = 'Normal'
        elif 'rough' in name: role = 'Roughness'
        elif 'metal' in name: role = 'Metallic' if 'rough' not in name else 'MetallicRoughness'
        elif link and link.to_socket.name == 'Base Color': role = 'BaseColor'
        elif link and link.to_node.type == 'SEPARATE_COLOR' or (link and 'Metallic' in link.to_socket.name): role = 'MetallicRoughness'
        else: role = 'BaseColor' if 'BaseColor' not in roles else 'MetallicRoughness'
        roles[role] = node.image
    # glTF: one packed metallic-roughness image feeds a separate-colour node.
    for img in bpy.data.images:
        if img.size[0] == 0 or img in roles.values(): continue
        if 'MetallicRoughness' not in roles and 'Metallic' not in roles: roles['MetallicRoughness'] = img
    return roles


def pixels(img, size):
    copy = img.copy()
    if copy.size[0] != size: copy.scale(size, size)
    px = np.empty(size * size * 4, np.float32); copy.pixels.foreach_get(px)
    bpy.data.images.remove(copy)
    return px.reshape(-1, 4)


def save_png(px, size, path, alpha=False):
    img = bpy.data.images.new(path.stem, size, size, alpha=alpha)
    img.pixels.foreach_set(px.astype(np.float32).ravel())
    img.filepath_raw = str(path); img.file_format = 'PNG'; img.save()
    bpy.data.images.remove(img)


def save_jpg(px, size, path):
    img = bpy.data.images.new(path.stem, size, size)
    img.pixels.foreach_set(px.astype(np.float32).ravel())
    img.filepath_raw = str(path); img.file_format = 'JPEG'
    bpy.context.scene.render.image_settings.quality = 92
    img.save(); bpy.data.images.remove(img)


def export_textures(obj, out, prefix, size=2048):
    roles = texture_roles(obj)
    print(prefix, 'texture roles', {k: v.name for k, v in roles.items()})
    base = pixels(roles['BaseColor'], size)
    save_jpg(base, size, out / f'{prefix}_BaseColor.jpg')
    if 'Normal' in roles:
        save_jpg(pixels(roles['Normal'], size), size, out / f'{prefix}_Normal.jpg')
    # Unity Standard: metal in R, smoothness in A.
    if 'MetallicRoughness' in roles:
        mr = pixels(roles['MetallicRoughness'], size)
        metal, rough = mr[:, 2], mr[:, 1]
    else:
        metal = pixels(roles['Metallic'], size)[:, 0] if 'Metallic' in roles else np.zeros(len(base))
        rough = pixels(roles['Roughness'], size)[:, 0] if 'Roughness' in roles else np.full(len(base), .7)
    ms = np.stack([metal, metal, metal, 1 - rough], 1)
    save_png(ms, size, out / f'{prefix}_MetallicGloss.png', alpha=True)
    # Emission: the cosmic core seen through the cracks (saturated violet-blue and its stars).
    r_, g_, b_ = base[:, 0], base[:, 1], base[:, 2]
    violet = smooth((b_ - (r_ + g_) * .5 - .1) / .2) * smooth((b_ - .18) / .2)
    star = smooth((np.minimum(np.minimum(r_, g_), b_) - .8) / .15) * violet.reshape(size, size).astype(bool).ravel()
    glow = np.clip(np.stack([r_ * violet + star, g_ * violet + star, b_ * violet + star, np.ones_like(r_)], 1), 0, 1)
    save_png(glow, size, out / f'{prefix}_Emission.png')
    return roles


# ------------------------------------------------------------------ armature + export
def rip_rigid(obj, weights, groups):
    """Cut the fused surface along the border of each rigid limb (a set of bones) and make
    that limb's weights hard. The claws are fused to the dome rim and the front legs: a soft
    weight border stretched those faces into flat sheets whenever a claw rose or spread.
    Split edges let the limb move as one piece; the seam sits under the rim. Returns the
    weights for the new vertex list."""
    import bmesh
    me = obj.data
    nv = len(me.vertices)
    label = np.full(nv, -1)
    for gi, names in enumerate(groups):
        total = sum(weights[n] for n in names if n in weights)
        label[total > .5] = gi
    bm = bmesh.new(); bm.from_mesh(me)
    bm.verts.ensure_lookup_table(); bm.faces.ensure_lookup_table()
    orig = bm.verts.layers.int.new('orig'); flab = bm.faces.layers.int.new('lab')
    for v in bm.verts: v[orig] = v.index
    for f in bm.faces:
        ls = [int(label[v.index]) for v in f.verts]
        f[flab] = max(set(ls), key=ls.count) + 1
    cut = [e for e in bm.edges if len(e.link_faces) >= 2 and len({f[flab] for f in e.link_faces}) > 1]
    bmesh.ops.split_edges(bm, edges=cut)
    # Close both sides of each cut, so no hollow shows when the limb turns. Caps borrow their neighbours' texture.
    before = set(bm.faces)
    rim = [e for e in bm.edges if e.is_boundary]
    for group_label in sorted({f[flab] for f in bm.faces}):
        bmesh.ops.holes_fill(bm, edges=[e for e in rim if e.is_valid and e.is_boundary and e.link_faces[0][flab] == group_label], sides=0)
        for f in [f for f in bm.faces if f not in before]:
            if f[flab] == 0 and group_label: f[flab] = group_label
            for lp in f.loops:
                donor = next((l for l in lp.vert.link_loops if l.face in before), None)
                if donor:
                    for layer in bm.loops.layers.uv.values(): lp[layer].uv = donor[layer].uv.copy()
            before.add(f)
    bm.verts.ensure_lookup_table()
    o = np.array([v[orig] for v in bm.verts])
    vlab = np.full(len(bm.verts), -1)
    for v in bm.verts:
        ls = [f[flab] - 1 for f in v.link_faces]
        if ls: vlab[v.index] = max(set(ls), key=ls.count)
    bm.to_mesh(me); bm.free(); me.update()
    out = {k: w[o].copy() for k, w in weights.items()}
    grouped = {n for names in groups for n in names}
    for gi, names in enumerate(groups):
        mine = vlab == gi
        total = sum(out[n] for n in names if n in out)
        for k in out:
            if k in names: out[k][mine] = np.where(total[mine] > 1e-6, out[k][mine] / np.maximum(total[mine], 1e-6), 1.0 / len(names))
            else: out[k][mine] = 0
    rest = vlab < 0
    for k in grouped:
        if k in out: out[k][rest] = 0
    print(name_of(obj), 'rip_rigid: cut', len(cut), 'edges,', len(o) - nv, 'vertices added')
    return out


def name_of(o): return o.name


def build(obj, name, bones, weights, out, rig, markers, uid, rigid=None, finish=None):
    """bones: name -> (head, tail, parent). markers: weightless bones, same format.
    weights are per welded vertex (uid maps mesh vertices to them).
    rigid: optional list of bone-name sets that move as hard pieces (see rip_rigid)."""
    weights = {k: np.asarray(w, float)[uid] for k, w in weights.items()}
    if rigid: weights = rip_rigid(obj, weights, rigid)
    if finish: finish(obj, weights)
    scene = bpy.context.scene
    obj.name = obj.data.name = name
    arm_data = bpy.data.armatures.new(name + '_Armature')
    arm = bpy.data.objects.new(name + '_Armature', arm_data); scene.collection.objects.link(arm)
    bpy.context.view_layer.objects.active = arm
    bpy.ops.object.mode_set(mode='EDIT')
    eb = arm_data.edit_bones
    r = eb.new('Root'); r.head = Vector((0, 0, 0)); r.tail = Vector((0, 0.05, 0)); r.use_deform = False
    allb = list(bones.items()) + list(markers.items())
    for bname, (head, tail, parent) in allb:
        e = eb.new(bname); e.head = Vector(tuple(head)); e.tail = Vector(tuple(tail))
        if (e.tail - e.head).length < 1e-3: e.tail = e.head + Vector((0, 0, 0.02))
        e.use_deform = bname not in markers
    for bname, (head, tail, parent) in allb:
        eb[bname].parent = eb[parent] if parent and parent in eb else r
    for e in eb: e.align_roll(Vector((0, 0, 1)) if abs((e.tail - e.head).normalized().z) < .9 else Vector((0, -1, 0)))
    bpy.ops.object.mode_set(mode='OBJECT')
    total = np.clip(sum(w for k, w in weights.items() if k != 'Body'), 0, None)
    over = total > 1
    for k, w in weights.items():
        if k != 'Body': w[over] /= total[over]
    weights['Body'] = 1 - np.clip(sum(w for k, w in weights.items() if k != 'Body'), 0, 1)
    for bname, w in weights.items():
        g = obj.vertex_groups.new(name=bname)
        for value in np.unique(np.round(w[w > 0.002], 3)):
            g.add(np.where(np.abs(np.round(w, 3) - value) < 1e-6)[0].tolist(), float(value), 'REPLACE')
    obj.parent = arm
    obj.modifiers.new('Armature', 'ARMATURE').object = arm
    for o in scene.objects: o.select_set(o in (obj, arm))
    bpy.context.view_layer.objects.active = arm
    bpy.ops.export_scene.fbx(filepath=str(out / f'{name}.fbx'), use_selection=True, object_types={'ARMATURE', 'MESH'},
                             apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL', axis_forward='-Z', axis_up='Y',
                             add_leaf_bones=False, bake_anim=False, path_mode='STRIP', embed_textures=False, use_tspace=True)
    (out / f'{name}.rig.json').write_text(json.dumps(rig, indent=1), encoding='utf8')
    bpy.ops.wm.save_as_mainfile(filepath=str(SRC / f'{name}_rig.blend'))
    infl = np.array([len(v.groups) for v in obj.data.vertices])
    report[name] = {'vertices': len(obj.data.vertices), 'bones': ['Root'] + [b for b, _ in allb],
                    'weighted': {k: int((w > .5).sum()) for k, w in weights.items()},
                    'max_influences': int(infl.max()), 'unweighted_vertices': int((infl == 0).sum())}
    return arm


def preview(arm, name, poses, size):
    """Render the rig in a test pose (bone -> (axis, degrees)) to check the weights."""
    scene = bpy.context.scene
    bpy.context.view_layer.objects.active = arm
    bpy.ops.object.mode_set(mode='POSE')
    for bname, (axis, deg) in poses.items():
        pb = arm.pose.bones.get(bname)
        if pb: pb.rotation_mode = 'XYZ'; pb.rotation_euler = Vector(axis) * math.radians(deg)
    bpy.ops.object.mode_set(mode='OBJECT')
    scene.render.engine = 'BLENDER_EEVEE'
    scene.render.resolution_x = scene.render.resolution_y = 700
    w = bpy.data.worlds.new('w'); w.color = (.3, .3, .33); scene.world = w
    ld = bpy.data.lights.new('sun', 'SUN'); ld.energy = 4
    lo = bpy.data.objects.new('sun', ld); scene.collection.objects.link(lo); lo.rotation_euler = (.7, .2, .5)
    cd = bpy.data.cameras.new('cam'); co = bpy.data.objects.new('cam', cd); scene.collection.objects.link(co); scene.camera = co
    for i, (az, el) in enumerate([(30, 28), (200, 35)]):
        a, e = math.radians(az), math.radians(el); d = size * 2.2
        target = Vector((0, 0, size * .2))
        co.location = target + Vector((d * math.cos(e) * math.sin(a), -d * math.cos(e) * math.cos(a), d * math.sin(e)))
        co.rotation_euler = (target - co.location).to_track_quat('-Z', 'Y').to_euler()
        scene.render.filepath = str(SRC / f'preview_{name}_{i}.png'); bpy.ops.render.render(write_still=True)


def p3(v): return {'x': round(float(v[0]), 5), 'y': round(float(v[1]), 5), 'z': round(float(v[2]), 5)}


# ================================================================== Karax
obj = load(BOSS_SRC)
export_textures(obj, RES / 'Karax/Textures', 'Karax')
V, uid, E, U = arrays(obj); nu = len(U)
feet = [c for c in components(U[:, 2] < 0.02, E, nu) if len(c) > 3]
assert len(feet) == 10, f'expected ten feet, found {len(feet)}'
center = np.mean([U[c].mean(0) for c in feet], 0); center[2] = U[:, 2].min()
V -= center; U -= center
obj.data.vertices.foreach_set('co', V.astype(np.float32).ravel()); obj.data.update()
X, Y, Z = U[:, 0], U[:, 1], U[:, 2]
R = np.hypot(X, Y); TH = np.arctan2(Y, X)
height = float(Z.max())
DOME_R = 0.335          # the dome's rim (its radius from the feet centre)
DOME_LOW = 0.2          # legs live below this height outside the body
BODY_R = 0.23           # weights fade into the body inside this radius

# Eyes: the two stalks above the dome, in front.
top = (Z > 0.37) & (R < DOME_R - .02) & (Y < 0)
eyes = [c for c in components(top, E, nu) if len(c) > 40][:2]
assert len(eyes) == 2, f'expected two eye stalks, found {len(eyes)}'
eyes.sort(key=lambda c: X[c].mean())        # left (-X) first
eye_xy = [U[c][:, :2].mean(0) for c in eyes]
eye_top = [float(Z[c].max()) for c in eyes]

# Claws: the two big pieces outside the dome above the legs.
outside = (R > DOME_R) & (Z > DOME_LOW)
hands = [c for c in components(outside, E, nu) if len(c) > 200][:2]
assert len(hands) == 2, f'expected two claws, found {len(hands)}'
hands.sort(key=lambda c: X[c].mean())
import heapq
# Each claw is one piece from its pincer down to the narrowest neck that joins it to the rest of the crab.
# (The right claw's forearm is fused to the front leg, not to the body: guessing an arm by direction used to
# hand the middle of that leg to the claw.) The neck is a minimum cut over the mesh edges.
nbrs = [[] for _ in range(nu)]
for a_, b_ in E: nbrs[a_].append(int(b_)); nbrs[b_].append(int(a_))
def claw_piece(source, sink):
    flow = {}
    def reach(starts, ends, forward):
        prev = {int(v): -1 for v in starts}; queue = list(prev); k = 0
        while k < len(queue):
            v = queue[k]; k += 1
            for w_ in nbrs[v]:
                if w_ in prev: continue
                f = flow.get((v, w_), 0) if forward else flow.get((w_, v), 0)
                if f >= 1: continue
                prev[w_] = v; queue.append(w_)
                if ends is not None and ends[w_]: return prev, w_
        return prev, None
    while True:
        prev, v = reach(np.where(source)[0], sink, True)
        if v is None: break
        while prev[v] != -1:
            u = prev[v]; flow[(u, v)] = flow.get((u, v), 0) + 1; flow[(v, u)] = flow.get((v, u), 0) - 1; v = u
    rest, _ = reach(np.where(sink)[0], None, False)     # the cut closest to the body
    piece = np.ones(nu, bool); piece[list(rest)] = False
    return piece
claw_lines, pieces = [], []
for j, c in enumerate(hands):
    source = np.zeros(nu, bool); source[c] = True; source &= ~(R < DOME_R + .03)
    sink = (R < .24) | (Z > .3) & (R < DOME_R - .06)
    for f in feet: sink[f] = True
    sink[hands[1 - j]] = True; sink &= ~source
    piece = claw_piece(source, sink); pieces.append(piece)
    ring = np.array(sorted({int(a_ if piece[a_] else b_) for a_, b_ in E if piece[a_] != piece[b_]}))
    loops = components(np.isin(np.arange(nu), ring), E, nu)
    neck = U[loops[0]].mean(0)
    # Distance over the piece from its neck: sections along the limb, and the wrist as its slimmest section.
    gd = np.full(nu, np.inf); gd[loops[0]] = 0; hp = [(0.0, int(v)) for v in loops[0]]; heapq.heapify(hp)
    while hp:
        d0, v = heapq.heappop(hp)
        if d0 > gd[v]: continue
        for w_ in nbrs[v]:
            if not piece[w_]: continue
            L = d0 + float(np.linalg.norm(U[v] - U[w_]))
            if L < gd[w_]: gd[w_] = L; heapq.heappush(hp, (L, w_))
    span = gd[piece & np.isfinite(gd)].max()
    best = None
    for t in np.arange(.2, .5, .02):
        m = piece & (np.abs(gd - t * span) < .015)
        if m.sum() < 8: continue
        girth = float(np.linalg.norm(U[m] - U[m].mean(0), axis=1).mean())
        if best is None or girth < best[0]: best = (girth, t * span, U[m].mean(0))
    far_v = int(np.where(piece)[0][np.argmax(gd[piece & True])]) if np.isfinite(gd[piece]).all() else int(np.where(piece & (gd == span))[0][0])
    claw_lines.append({'neck': neck, 'wrist': best[2], 'wrist_d': best[1], 'far': U[far_v], 'gd': gd})
    print('CLAW', j, 'vertices', int(piece.sum()), 'neck loops', [len(k) for k in loops], 'neck', np.round(neck, 3), 'wrist', np.round(best[2], 3), 'far', np.round(U[far_v], 3))
in_claw = pieces[0] | pieces[1]

# Legs: trace an axis inward from each foot.
foot_pts = [U[c].mean(0) for c in feet]
order = np.argsort([((math.atan2(f[1], f[0]) + math.pi / 2) % (2 * math.pi)) for f in foot_pts])   # from the front, counter-clockwise
feet = [feet[k] for k in order]; foot_pts = [foot_pts[k] for k in order]
leg_lines, knees = [], []
for f in foot_pts:
    ang = math.atan2(f[1], f[0]); rf = math.hypot(f[0], f[1])
    near = (np.abs(((TH - ang + math.pi) % (2 * math.pi)) - math.pi) < math.radians(12)) & (Z < DOME_LOW) & ~in_claw
    pts = []
    for r in np.arange(BODY_R, rf, .025):
        m = near & (R >= r) & (R < r + .025)
        if m.sum() > 3: pts.append(U[m].mean(0))
    tip = np.array([f[0], f[1], 0.0])
    pts = [p for p in pts if np.linalg.norm(p[:2]) < rf - .015] + [tip]
    if len(pts) < 3: pts = [np.array([math.cos(ang) * BODY_R, math.sin(ang) * BODY_R, .14]), (pts[0] + tip) / 2, tip]
    pts = np.array(pts)
    inner = pts[1:-1]
    k = 1 + int(np.argmax(inner[:, 2])) if len(inner) else 1
    if k <= 1 or k >= len(pts) - 1: k = len(pts) // 2
    leg_lines.append(pts); knees.append(k)

# Distances of every outer vertex to each limb.
P = U
outer = R > BODY_R - .02
D = np.full((len(P), 12), np.inf); A = np.zeros((len(P), 12))
for i, pts in enumerate(leg_lines): D[outer, i], A[outer, i] = polyline_distance(P[outer], pts)
nearest = np.argmin(D, 1); dmin = D[np.arange(len(P)), nearest]
eye_w = []
for j, c in enumerate(eyes):
    lateral = np.linalg.norm(U[:, :2] - eye_xy[j], axis=1)
    eye_w.append(smooth((Z - .3) / .04) * smooth((.075 - lateral) / .02) * (Y < .05))
eyes_total = np.clip(eye_w[0] + eye_w[1], 0, 1)

weights, bones, markers = {}, {}, {}
leg_fade = smooth((R - BODY_R) / .05)
for i, pts in enumerate(leg_lines):
    mine = (nearest == i) & (dmin < .075) & (Z < DOME_LOW + .01) & outer & ~in_claw
    w = np.where(mine, leg_fade, 0.0) * (1 - eyes_total)
    k = knees[i]
    seg = [np.linalg.norm(pts[s + 1] - pts[s]) for s in range(len(pts) - 1)]
    kneet = sum(seg[:k]) / max(sum(seg), 1e-9)
    lower = smooth((A[:, i] - (kneet - .06)) / .12)
    weights[f'Leg_{i}_Upper'] = w * (1 - lower)
    weights[f'Leg_{i}_Lower'] = w * lower
    hip, knee, tip = pts[0], pts[k], pts[-1]
    bones[f'Leg_{i}_Upper'] = (hip, knee, 'Body')
    bones[f'Leg_{i}_Lower'] = (knee, tip, f'Leg_{i}_Upper')
    markers[f'Leg_{i}_Tip'] = (tip, tip + np.array([0, 0, .02]), f'Leg_{i}_Lower')
side = ['L', 'R']
for j, c in enumerate(claw_lines):
    # A hard piece with two joints: the arm turns at the neck, the hand bends at the wrist.
    hand = np.where(np.isfinite(c['gd']), smooth((c['gd'] - (c['wrist_d'] - .03)) / .06), 1.0)
    weights[f'Claw_{side[j]}_Arm'] = np.where(pieces[j], 1 - hand, 0.0)
    weights[f'Claw_{side[j]}_Hand'] = np.where(pieces[j], hand, 0.0)
    bones[f'Claw_{side[j]}_Arm'] = (c['neck'], c['wrist'], 'Body')
    bones[f'Claw_{side[j]}_Hand'] = (c['wrist'], c['far'], f'Claw_{side[j]}_Arm')
    markers[f'Claw_{side[j]}_Tip'] = (c['far'], c['far'] + np.array([0, 0, .02]), f'Claw_{side[j]}_Hand')
for j in range(2):
    weights[f'Eye_{side[j]}'] = eye_w[j]
    base = np.array([eye_xy[j][0], eye_xy[j][1], .3])
    bones[f'Eye_{side[j]}'] = (base, np.array([eye_xy[j][0], eye_xy[j][1], eye_top[j]]), 'Body')
# Shell plates: the lower sides of the dome, hinged near its top.
limbs = np.clip(sum(w for k, w in weights.items()), 0, 1)
# Only the dome's outer skin opens (its normals face out and up), never the underside where the legs hang.
nrm = np.empty(len(obj.data.vertices) * 3, np.float32); obj.data.vertices.foreach_get('normal', nrm); nrm = nrm.reshape(-1, 3)
N = np.zeros((nu, 3)); np.add.at(N, uid, nrm); N /= np.maximum(1e-9, np.linalg.norm(N, axis=1))[:, None]
radial = np.stack([X, Y, np.zeros_like(X)], 1) / np.maximum(1e-6, R)[:, None]
facing = (N * (radial * .6 + np.array([0, 0, .8]))).sum(1)
legs_near = np.min(D[:, :10], 1) < .07
dome = (R < DOME_R + .015) & (Z > .17) & (facing > .15) & ~legs_near
for j, s in enumerate((-1, 1)):
    w = dome * smooth((s * X - .1) / .12) * smooth((.315 - Z) / .07) * (1 - limbs)
    # The plate lifts with its own rim (side wall and lip): otherwise the skin peels away from
    # a rim that stays put and the wall between them stretches into a striped band.
    rim = (R > DOME_R - .07) & (R < DOME_R + .03) & (Z > .11) & (Z < .3) & (s * X > .17) & ~legs_near & (limbs < .5)
    weights[f'Shell_{side[j]}'] = np.maximum(w, rim * smooth((s * X - .17) / .07) * (1 - limbs))
    bones[f'Shell_{side[j]}'] = (np.array([s * .12, 0, .3]), np.array([s * .12, -.2, .3]), 'Body')
bones = {'Body': (np.array([0, 0, .13]), np.array([0, 0, .3]), None), **bones}
dome_top = float(np.percentile(Z[(R < .1)], 99))
markers['Front'] = (np.array([0, -DOME_R, .15]), np.array([0, -DOME_R - .03, .15]), 'Body')
markers['Core'] = (np.array([0, .02, .17]), np.array([0, .02, .2]), 'Body')
for j, s in enumerate((-1, 1)):
    markers[f'Flank_{side[j]}'] = (np.array([s * (DOME_R - .04), .02, .11]), np.array([s * (DOME_R - .04), .02, .14]), f'Shell_{side[j]}')
for name in list(bones):
    h, t, parent = bones[name]; bones[name] = (np.asarray(h, float), np.asarray(t, float), parent)

rig = {'version': 1, 'body': 'Body', 'front': 'Front', 'core': 'Core',
       'legsUpper': [f'Leg_{i}_Upper' for i in range(10)], 'legsLower': [f'Leg_{i}_Lower' for i in range(10)],
       'legTips': [f'Leg_{i}_Tip' for i in range(10)],
       'claws': ['Claw_L_Arm', 'Claw_R_Arm'], 'hands': ['Claw_L_Hand', 'Claw_R_Hand'], 'clawTips': ['Claw_L_Tip', 'Claw_R_Tip'], 'eyes': ['Eye_L', 'Eye_R'],
       'shells': ['Shell_L', 'Shell_R'], 'flanks': ['Flank_L', 'Flank_R'],
       'height': round(height, 5), 'domeRadius': DOME_R, 'domeTop': round(dome_top, 5),
       'span': round(float(max(np.ptp(X), np.ptp(Y))), 5), 'feet': [p3(f) for f in foot_pts]}
def core_skirt(obj, weights):
    """Under an opened plate the skin between its lip and the belly has to stretch. That strip is where the core
    shows, so it takes the cosmic core's texture instead of smeared stone."""
    import bmesh
    img = bpy.data.images.load(str(RES / 'Karax/Textures/Karax_Emission.png'))
    size = img.size[0]; px = np.empty(size * size * 4, np.float32); img.pixels.foreach_get(px)
    lum = px.reshape(size, size, 4)[:, :, :3].mean(2); n = 96
    acc = np.pad(lum.cumsum(0).cumsum(1), ((1, 0), (1, 0)))
    block = acc[n:, n:] - acc[:-n, n:] - acc[n:, :-n] + acc[:-n, :-n]
    by, bx = np.unravel_index(np.argmax(block), block.shape)
    u0, v0, w = (bx + 6) / size, (by + 6) / size, (n - 12) / size
    bm = bmesh.new(); bm.from_mesh(obj.data); uv = bm.loops.layers.uv.active; count = 0
    sw = weights['Shell_L'] + weights['Shell_R']
    for f in bm.faces:
        ws = [sw[v.index] for v in f.verts]
        # Only the hidden side: the shell's outer skin faces up and out and keeps its stone.
        if max(ws) - min(ws) < .12 or f.calc_center_median().z > .235 or f.normal.z > -.05: continue
        count += 1
        for lp in f.loops:
            c = lp.vert.co; a = (math.atan2(c.y, c.x) / math.pi * 5) % 2; a = a if a < 1 else 2 - a
            lp[uv].uv = (u0 + w * a, v0 + w * float(sw[lp.vert.index]))
    bm.to_mesh(obj.data); bm.free()
    print('core skirt faces', count, 'texture block mean', float(block.max() / n / n))


arm = build(obj, 'Karax', bones, weights, RES / 'Karax', rig, markers, uid,
            rigid=[('Claw_L_Arm', 'Claw_L_Hand'), ('Claw_R_Arm', 'Claw_R_Hand')], finish=core_skirt)
report['Karax']['knees'] = knees
preview(arm, 'Karax', {'Shell_L': ((0, 1, 0), -28), 'Shell_R': ((0, 1, 0), 28), 'Claw_L_Arm': ((1, 0, 1), 24), 'Claw_L_Hand': ((1, 0, 0), 32), 'Claw_R_Arm': ((1, 0, -1), 24), 'Claw_R_Hand': ((0, 0, 1), 30),
                       'Leg_2_Upper': ((1, 0, 0), 25), 'Leg_7_Upper': ((1, 0, 0), -25), 'Eye_R': ((1, 0, 0), 25)}, .6)


# ================================================================== minions
sheet = load(SHEET_SRC)
export_textures(sheet, RES / 'KaraxMinions/Textures', 'KaraxMinions')
V0, uid0, E0, U0 = arrays(sheet); nu0 = len(U0)
islands = [c for c in components(np.ones(nu0, bool), E0, nu0) if len(c) > 100]
islands.sort(key=lambda c: U0[c, 0].mean())
assert len(islands) == 4, f'expected four sheet pieces, found {len(islands)}'
# Left to right: hound, shield claw, shield bearer, crystal bearer.
hound, shield_claw, shield_body, crystal = islands
pieces = {'KaraxHound': ([hound], None), 'KaraxShield': ([shield_body, shield_claw], shield_claw), 'KaraxCrystal': ([crystal], None)}

for name, (members, extra_piece) in pieces.items():
    obj = load(SHEET_SRC)
    V, uid, E, U = arrays(obj)
    keep = np.zeros(len(U), bool)
    for c in members: keep[c] = True
    bm = bmesh.new(); bm.from_mesh(obj.data); bm.verts.ensure_lookup_table()
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not keep[uid[v.index]]], context='VERTS')
    bm.to_mesh(obj.data); bm.free()
    V, uid, E, U = arrays(obj); nu = len(U)
    main = components(np.ones(nu, bool), E, nu)[0]
    is_main = np.zeros(nu, bool); is_main[main] = True
    feetm = [c for c in components(is_main & (U[:, 2] < U[is_main, 2].min() + .012), E, nu) if len(c) >= 2]
    ctr = np.mean([U[c].mean(0) for c in feetm], 0) if feetm else U[main].mean(0)
    ctr[2] = U[main, 2].min()
    V -= ctr; U -= ctr
    obj.data.vertices.foreach_set('co', V.astype(np.float32).ravel()); obj.data.update()
    X, Y, Z = U[:, 0], U[:, 1], U[:, 2]
    R = np.hypot(X, Y)
    top = float(np.percentile(Z[is_main], 99.5))
    shell_top = float(np.percentile(Z[is_main & (R < np.percentile(R[is_main], 30))], 97))
    mid = is_main & (Z > .45 * shell_top) & (Z < .8 * shell_top)
    body_r = float(np.percentile(R[mid], 80))
    weights, bones, markers = {}, {}, {}
    rigx = {}
    # The crystal: everything well above the back.
    if name == 'KaraxCrystal':
        crys = smooth((Z - (shell_top + .01)) / .03) * is_main
        weights['Crystal'] = crys
        cc = U[crys > .9]
        base = cc[np.argmin(cc[:, 2])] if len(cc) else np.array([0, 0, shell_top])
        tipc = cc[np.argmax(cc[:, 2])] if len(cc) else np.array([0, 0, top])
        bones['Crystal'] = (np.array([base[0], base[1], shell_top]), tipc, 'Body')
        rigx['crystalTop'] = p3(tipc)
    else:
        crys = np.zeros(nu)
    # Legs: an axis traced inward from each foot, split at its knee (the axis' highest point).
    TH = np.arctan2(Y, X)
    feet = [c for c in components(is_main & (Z < .012), E, nu) if len(c) >= 2]
    feet.sort(key=lambda c: (math.atan2(Y[c].mean(), X[c].mean()) + math.pi / 2) % (2 * math.pi))
    zone = is_main & (crys < .5) & (Z < shell_top * .8)
    hip_r = body_r * .55
    lines, knees = [], []
    for c in feet:
        f = U[c].mean(0); ang = math.atan2(f[1], f[0]); rf = math.hypot(f[0], f[1])
        near = zone & (np.abs(((TH - ang + math.pi) % (2 * math.pi)) - math.pi) < math.radians(14))
        step = max(.006, (rf - hip_r) / 9)
        pts = []
        for r in np.arange(hip_r, rf - step * .5, step):
            m = near & (R >= r) & (R < r + step)
            if m.sum() > 3: pts.append(U[m].mean(0))
        tip = np.array([f[0], f[1], 0.0])
        pts = [p for p in pts if np.linalg.norm(p[:2]) < rf - .008] + [tip]
        if len(pts) < 3:
            h0 = np.array([math.cos(ang) * hip_r, math.sin(ang) * hip_r, shell_top * .4])
            pts = [h0, (h0 + tip) / 2 + np.array([0, 0, .03]), tip]
        pts = np.array(pts)
        # The knee: the bend's apex, farthest from the straight line hip-foot (outside the inner third).
        ab = pts[-1] - pts[0]; ab /= max(1e-6, np.linalg.norm(ab))
        off = np.linalg.norm((pts - pts[0]) - np.outer((pts - pts[0]) @ ab, ab), axis=1)
        off[:max(1, len(pts) // 3)] = -1; off[-1] = -1
        k = int(np.argmax(off)) if len(pts) > 2 else 1
        if k <= 0 or k >= len(pts) - 1: k = len(pts) // 2
        lines.append(pts); knees.append(k)
    # Claws: limb pieces in front that never reach the ground.
    limb_zone = is_main & (R > body_r * .85) & (Z < shell_top * .6) & (crys < .5)
    cand = [c for c in components(limb_zone, E, nu) if len(c) > 40 and Z[c].min() >= .012]
    claw_lines = []
    for c in cand:
        if len(lines):
            d = min(polyline_distance(U[c], l)[0].mean() for l in lines)
            if d < .02: continue
        inner = U[c[R[c] < np.percentile(R[c], 15)]].mean(0)
        far = U[c[np.argmax(R[c])]]
        mid = U[c].mean(0)
        hipc = inner * (hip_r / max(1e-4, np.linalg.norm(inner[:2])))
        hipc[2] = inner[2]
        claw_lines.append((np.array([hipc, inner, mid, far]), c))
    claw_lines.sort(key=lambda t: t[0][-1][0])
    allines = lines + [l for l, _ in claw_lines]
    outer = zone & (R > hip_r * .9)
    D = np.full((nu, max(1, len(allines))), np.inf); A = np.zeros_like(D)
    for i, l in enumerate(allines): D[outer, i], A[outer, i] = polyline_distance(U[outer], l)
    nearest = np.argmin(D, 1); dmin = D[np.arange(nu), nearest]
    fade = smooth((R - hip_r) / (body_r * .3))
    thick = .03 * max(.6, shell_top / .2)
    names, lowers_, tips = [], [], []
    for i, pts in enumerate(lines):
        mine = (nearest == i) & (dmin < thick) & outer
        w = np.where(mine, fade, 0.0)
        k = knees[i]
        seg = [np.linalg.norm(pts[t + 1] - pts[t]) for t in range(len(pts) - 1)]
        kt = sum(seg[:k]) / max(sum(seg), 1e-9)
        low = smooth((A[:, i] - (kt - .07)) / .14)
        up, lo = f'Leg_{i}_Upper', f'Leg_{i}_Lower'
        weights[up] = w * (1 - low); weights[lo] = w * low
        bones[up] = (pts[0], pts[k], 'Body'); bones[lo] = (pts[k], pts[-1], up)
        markers[f'Leg_{i}_Tip'] = (pts[-1], pts[-1] + np.array([0, 0, .01]), lo)
        names.append(up); lowers_.append(lo); tips.append(f'Leg_{i}_Tip')
    cnames, ctips = [], []
    for j, (pts, c) in enumerate(claw_lines):
        i = len(lines) + j
        mine = ((nearest == i) & (dmin < thick * 1.3) & outer) | np.isin(np.arange(nu), c)
        bn = f'Claw_{j}'
        weights[bn] = np.where(mine, fade, 0.0)
        bones[bn] = (pts[0], pts[-1], 'Body')
        markers[bn + '_Tip'] = (pts[-1], pts[-1] + np.array([0, 0, .01]), bn)
        cnames.append(bn); ctips.append(bn + '_Tip')
    if extra_piece is not None:
        sh = ~is_main
        weights['Shield'] = sh.astype(float)
        sc = U[sh]
        # Hinged at its point nearest the body axis.
        hinge = sc[np.argmin(np.hypot(sc[:, 0], sc[:, 1]))]
        bones['Shield'] = (hinge, sc.mean(0), 'Body')
        rigx['shieldCenter'] = p3(sc.mean(0))
    bones = {'Body': (np.array([0, 0, shell_top * .45]), np.array([0, 0, shell_top]), None), **bones}
    markers['Front'] = (np.array([0, -body_r, shell_top * .45]), np.array([0, -body_r - .02, shell_top * .45]), 'Body')
    rig = {'version': 2, 'body': 'Body', 'front': 'Front', 'legs': names, 'legsLower': lowers_, 'legTips': tips, 'claws': cnames, 'clawTips': ctips,
           'shield': 'Shield' if extra_piece is not None else '', 'crystal': 'Crystal' if name == 'KaraxCrystal' else '',
           'height': round(top, 5), 'shellTop': round(shell_top, 5), 'bodyRadius': round(body_r, 5),
           'span': round(float(max(np.ptp(X[is_main]), np.ptp(Y[is_main]))), 5), **rigx}
    for k in list(bones):
        h, t, parent = bones[k]; bones[k] = (np.asarray(h, float), np.asarray(t, float), parent)
    arm = build(obj, name, bones, weights, RES / 'KaraxMinions', rig, markers, uid)
    report[name]['legs'] = len(names); report[name]['claws'] = len(cnames); report[name]['bodyRadius'] = body_r
    pose = {n: ((1, 0, 0), 25 if i % 2 else -25) for i, n in enumerate(names)}
    pose.update({n: ((1, 0, 0), -35) for n in lowers_})
    if extra_piece is not None: pose['Shield'] = ((0, 0, 1), 35)
    if name == 'KaraxCrystal': pose['Crystal'] = ((1, 0, 0), 20)
    preview(arm, name, pose, .25)

(SRC / 'rig_report.json').write_text(json.dumps(report, indent=2), encoding='utf8')
print('KARAX RIGGED', json.dumps(report), flush=True)
