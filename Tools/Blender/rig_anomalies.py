"""Rig the three anomalies of the waste chute: the Bent, the Watcher and the Maw (AnomalyRig / AnomalyVisual).

Run:
  blender.exe -b --factory-startup --python Tools/Blender/rig_anomalies.py -- <bent.glb> <maw.glb> <watcher.glb> <project root>

Writes:
  Assets/Astral/Resources/Anomalies/  - Bent.fbx, Watcher.fbx, Maw.fbx, Textures/ (albedo, normal, metal/gloss, emission)
  SourceArt/Anomalies/                - sources, *_rig.blend, preview_*.png, rig_report.json

Every model faces -Y. Joints are placed by hand and moved to the middle of the limb they sit in; weights are Blender's
bone heat over the welded mesh. The Bent's long arm hangs flat under the chest (three sibling bones) so the game can
stretch it. The Maw's mouth is cut open along the line where its teeth meet, gets a throat behind it (its own
material slot) and two rows of teeth that show when the jaw drops.
"""
import bpy, bmesh, sys, json, math, shutil
from pathlib import Path
import numpy as np
from mathutils import Vector, Matrix, kdtree

argv = sys.argv[sys.argv.index('--') + 1:]
BENT, MAW, WATCHER, ROOT = (Path(a).resolve() for a in argv[:4])
OUT = ROOT / 'Assets/Astral/Resources/Anomalies'
SRC = ROOT / 'SourceArt/Anomalies'
for d in (OUT / 'Textures', SRC): d.mkdir(parents=True, exist_ok=True)
for f, n in ((BENT, 'Bent'), (MAW, 'Maw'), (WATCHER, 'Watcher')): shutil.copy2(f, SRC / f'{n}_source.glb')
TRIS = 30000
report = {}


def smooth(x):
    x = np.clip(x, 0, 1)
    return x * x * (3 - 2 * x)


def load(path):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=str(path))
    scene = bpy.context.scene
    obj = [o for o in scene.objects if o.type == 'MESH'][0]
    mw = obj.matrix_world.copy(); obj.parent = None
    obj.data.transform(mw); obj.matrix_world = Matrix.Identity(4)
    for o in list(scene.objects):
        if o is not obj: bpy.data.objects.remove(o)
    bm = bmesh.new(); bm.from_mesh(obj.data)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)   # the sheet comes cut along every UV seam
    seen, parts = set(), []
    for v in bm.verts:
        if v in seen: continue
        stack, part = [v], []; seen.add(v)
        while stack:
            x = stack.pop(); part.append(x)
            for e in x.link_edges:
                o = e.other_vert(x)
                if o not in seen: seen.add(o); stack.append(o)
        parts.append(part)
    parts.sort(key=len, reverse=True)
    loose = [v for p in parts[1:] for v in p]                  # crumbs floating off the tail
    if loose: bmesh.ops.delete(bm, geom=loose, context='VERTS')
    for f in bm.faces: f.smooth = True
    bm.to_mesh(obj.data); bm.free()
    if 'custom_normal' in obj.data.attributes: obj.data.attributes.remove(obj.data.attributes['custom_normal'])
    return obj


def decimate(obj, tris):
    n = sum(len(p.vertices) - 2 for p in obj.data.polygons)
    if n > tris:
        m = obj.modifiers.new('d', 'DECIMATE'); m.ratio = tris / n; m.use_collapse_triangulate = True
        bpy.context.view_layer.objects.active = obj
        bpy.ops.object.modifier_apply(modifier='d')
    return n


# ------------------------------------------------------------------ textures
def pixels(img, size):
    c = img.copy()
    if c.size[0] != size: c.scale(size, size)
    px = np.empty(size * size * 4, np.float32); c.pixels.foreach_get(px); bpy.data.images.remove(c)
    return px.reshape(-1, 4)


def save(px, size, path, alpha=False):
    img = bpy.data.images.new(path.stem, size, size, alpha=alpha)
    img.pixels.foreach_set(px.astype(np.float32).ravel()); img.filepath_raw = str(path)
    img.file_format = 'PNG' if path.suffix == '.png' else 'JPEG'
    bpy.context.scene.render.image_settings.quality = 92
    img.save(); bpy.data.images.remove(img)


def textures(obj, name, glow):
    nodes = obj.active_material.node_tree.nodes; role = {}
    for node in nodes:
        if node.type != 'TEX_IMAGE' or not node.image: continue
        link = node.outputs['Color'].links[0] if node.outputs['Color'].links else None
        t = link.to_node.type if link else ''
        role['normal' if t == 'NORMAL_MAP' else 'mr' if t in ('SEPARATE_COLOR', 'SEPRGB') else 'base'] = node.image
    base = pixels(role['base'], 2048)
    save(base, 2048, OUT / f'Textures/{name}_BaseColor.jpg')
    save(pixels(role['normal'], 2048), 2048, OUT / f'Textures/{name}_Normal.jpg')
    mr = pixels(role['mr'], 1024)
    save(np.stack([mr[:, 2]] * 3 + [1 - mr[:, 1]], 1), 1024, OUT / f'Textures/{name}_MetalGloss.png', True)
    b = pixels(role['base'], 1024); r_, g_, b_ = b[:, 0], b[:, 1], b[:, 2]
    k = glow(r_, g_, b_)[:, None]
    save(np.concatenate([b[:, :3] * k, np.ones((len(b), 1))], 1), 1024, OUT / f'Textures/{name}_Emission.png')
    print(name, 'glow share', float((k > .5).mean()))
    return base


# ------------------------------------------------------------------ rig
def middle(P, p, r, steps=3):
    """Move a joint to the middle of the limb around it."""
    p = np.array(p, float)
    for _ in range(steps):
        m = np.linalg.norm(P - p, axis=1) < r
        if m.sum() > 6: p = (P[m].min(0) + P[m].max(0)) / 2 * .5 + P[m].mean(0) * .5
    return p


def build(obj, name, bones, markers, fix=None, whole=None):
    """bones: name -> (head, tail, parent). markers: name -> (point, parent), weightless.
    whole: the same surface before it was cut; bone heat needs a closed mesh, so it runs there and is carried over."""
    scene = bpy.context.scene
    obj.name = obj.data.name = name
    ad = bpy.data.armatures.new(name + '_Armature'); arm = bpy.data.objects.new(name + '_Armature', ad)
    scene.collection.objects.link(arm)
    for o in scene.objects: o.select_set(False)
    bpy.context.view_layer.objects.active = arm
    bpy.ops.object.mode_set(mode='EDIT')
    eb = ad.edit_bones
    root = eb.new('Root'); root.head = (0, 0, 0); root.tail = (0, .05, 0); root.use_deform = False
    for b, (h, t, p) in bones.items():
        e = eb.new(b); e.head = Vector(tuple(h)); e.tail = Vector(tuple(t))
    for b, (p, parent) in markers.items():
        e = eb.new(b); e.head = Vector(tuple(p)); e.tail = e.head + Vector((0, 0, .02)); e.use_deform = False
    for b, (h, t, p) in bones.items(): eb[b].parent = eb[p] if p else root
    for b, (p, parent) in markers.items(): eb[b].parent = eb[parent]
    bpy.ops.object.mode_set(mode='OBJECT')
    source = whole or obj
    source.select_set(True); arm.select_set(True)
    bpy.context.view_layer.objects.active = arm
    bpy.ops.object.parent_set(type='ARMATURE_AUTO')
    nv = len(source.data.vertices)
    W = {b: np.zeros(nv) for b in bones}
    index = {g.index: g.name for g in source.vertex_groups}
    for v in source.data.vertices:
        for g in v.groups:
            if index[g.group] in W: W[index[g.group]][v.index] = g.weight
    if whole:
        tree = kdtree.KDTree(nv)
        for v in source.data.vertices: tree.insert(v.co, v.index)
        tree.balance()
        near = np.array([tree.find(v.co)[1] for v in obj.data.vertices])
        W = {b: w[near] for b, w in W.items()}
        bpy.data.objects.remove(whole); nv = len(obj.data.vertices)
        obj.parent = arm; obj.modifiers.new('Armature', 'ARMATURE').object = arm
    P = np.array([v.co[:] for v in obj.data.vertices])
    total = sum(W.values()); lost = total < .01
    print(name, 'vertices', nv, 'without heat', int(lost.sum()))
    if lost.any():
        mid = np.array([(np.array(h) + np.array(t)) / 2 for h, t, _ in bones.values()]); names = list(bones)
        near = np.argmin(np.linalg.norm(P[lost][:, None] - mid[None], axis=2), 1)
        for i, k in zip(np.where(lost)[0], near): W[names[k]][i] = 1
    if fix: fix(P, W)
    # Four strongest bones, normalised.
    M = np.stack([W[b] for b in bones], 1); order = np.argsort(-M, 1)
    for k in range(4, M.shape[1]): M[np.arange(nv), order[:, k]] = 0
    M[M < .01] = 0; M /= np.maximum(M.sum(1), 1e-6)[:, None]
    obj.vertex_groups.clear()
    for j, b in enumerate(bones):
        g = obj.vertex_groups.new(name=b)
        for value in np.unique(np.round(M[:, j][M[:, j] > .004], 3)):
            g.add(np.where(np.abs(np.round(M[:, j], 3) - value) < 1e-6)[0].tolist(), float(value), 'REPLACE')
    for o in scene.objects: o.select_set(o in (obj, arm))
    bpy.context.view_layer.objects.active = arm
    bpy.ops.export_scene.fbx(filepath=str(OUT / f'{name}.fbx'), use_selection=True, object_types={'ARMATURE', 'MESH'},
                             apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL', axis_forward='-Z', axis_up='Y',
                             add_leaf_bones=False, bake_anim=False, path_mode='STRIP', embed_textures=False, use_tspace=True)
    bpy.ops.wm.save_as_mainfile(filepath=str(SRC / f'{name}_rig.blend'))
    report[name] = {'vertices': nv, 'triangles': sum(len(p.vertices) - 2 for p in obj.data.polygons), 'bones': list(bones),
                    'height': float(P[:, 2].max()), 'weighted': {b: int((M[:, j] > .5).sum()) for j, b in enumerate(bones)}}
    return arm


def preview(arm, name, poses, views, size):
    """poses: bone -> (world axis, degrees). Renders the rest pose and the test pose."""
    scene = bpy.context.scene
    scene.render.engine = 'BLENDER_EEVEE'; scene.render.resolution_x = scene.render.resolution_y = 640
    w = bpy.data.worlds.new('w'); scene.world = w; w.use_nodes = True
    if 'Background' in w.node_tree.nodes: w.node_tree.nodes['Background'].inputs[0].default_value = (.6, .6, .62, 1)
    ld = bpy.data.lights.new('sun', 'SUN'); ld.energy = 3.5
    lo = bpy.data.objects.new('sun', ld); scene.collection.objects.link(lo); lo.rotation_euler = (.9, .2, .5)
    cd = bpy.data.cameras.new('cam'); co = bpy.data.objects.new('cam', cd); scene.collection.objects.link(co); scene.camera = co
    cd.type = 'ORTHO'; cd.ortho_scale = size * 1.5
    bpy.context.view_layer.objects.active = arm; bpy.ops.object.mode_set(mode='POSE')
    for step in range(2):
        if step:
            for b, (axis, deg) in poses.items():
                pb = arm.pose.bones[b]; R = Matrix.Rotation(math.radians(deg), 4, Vector(axis))
                h = pb.matrix.to_translation()
                pb.matrix = Matrix.Translation(h) @ R @ Matrix.Translation(-h) @ pb.matrix
                bpy.context.view_layer.update()
        for i, (az, el) in enumerate(views):
            a, e = math.radians(az), math.radians(el); d = size * 3; t = Vector((0, 0, size * .5 if name != 'Maw' else size * .22))
            co.location = t + Vector((d * math.cos(e) * math.sin(a), -d * math.cos(e) * math.cos(a), d * math.sin(e)))
            co.rotation_euler = (t - co.location).to_track_quat('-Z', 'Y').to_euler()
            scene.render.filepath = str(SRC / f'preview_{name}_{step}{i}.png'); bpy.ops.render.render(write_still=True)
    bpy.ops.object.mode_set(mode='OBJECT')


def verts(obj): return np.array([v.co[:] for v in obj.data.vertices])


# ================================================================== the Bent
def rig_bent():
    obj = load(BENT); textures(obj, 'Bent', lambda r, g, b: np.zeros_like(r)); decimate(obj, TRIS); P = verts(obj)
    m = lambda p, r=.04: middle(P, p, r)
    shoulder, elbow, wrist = m((-.05, -.1, .67), .03), m((-.141, -.105, .4985)), m((-.261, -.18, .221), .03)
    tipR = P[(P[:, 0] < -.2) & (P[:, 2] < .12)].mean(0)
    s2, e2, w2 = np.array((.14, .09, .7)), m((.285, .112, .655), .035), m((.261, .126, .844), .03)
    hand2 = P[(P[:, 0] > .09) & (P[:, 0] < .24) & (P[:, 2] > .8) & (P[:, 2] < .91) & (P[:, 1] > .03)].mean(0)
    B = {'Pelvis': ((.057, .13, .45), (.06, .145, .53), None), 'Spine': ((.06, .145, .53), (.075, .15, .64), 'Pelvis'),
         'Back': ((.075, .15, .64), (.055, .08, .74), 'Spine'), 'Chest': ((.055, .08, .74), (-.02, -.07, .77), 'Back'),
         'Head': ((-.03, -.1, .79), (-.065, -.2, .77), 'Chest'), 'Crest': ((-.01, -.08, .86), (.15, .13, .965), 'Head'),
         'Veil': ((-.1, -.12, .82), (-.25, -.13, .745), 'Head'),
         'Long_Upper': (shoulder, elbow, 'Chest'), 'Long_Lower': (elbow, wrist, 'Chest'), 'Long_Hand': (wrist, (-.284, -.194, .145), 'Chest'),
         'Curl_Upper': (s2, e2, 'Back'), 'Curl_Lower': (e2, w2, 'Curl_Upper'), 'Curl_Hand': (w2, hand2, 'Curl_Lower')}
    # The long hand draws in the air: four fingers of two joints, the first is the one he points with.
    fingers = (((-.290, -.216, .128), (-.297, -.238, .072), (-.281, -.212, .010)), ((-.307, -.198, .128), (-.335, -.205, .066), (-.330, -.185, .012)),
               ((-.260, -.203, .128), (-.247, -.213, .080), (-.242, -.203, .038)), ((-.296, -.168, .128), (-.305, -.162, .080), (-.298, -.165, .048)))
    for i, (root, joint, end) in enumerate(fingers):
        B[f'Finger_{i}_A'] = (root, joint, 'Long_Hand'); B[f'Finger_{i}_B'] = (joint, end, f'Finger_{i}_A')
    for s, hip, knee, ankle, toe in (('R', (.016, .115, .455), (-.02, -.005, .3), (-.026, .1, .073), (-.036, .03, .012)),
                                     ('L', (.1, .115, .455), (.128, -.005, .3), (.127, .1, .073), (.15, .03, .012))):
        k, a = m(knee), m(ankle, .03)
        B[f'Leg_{s}_Upper'] = (hip, k, 'Pelvis'); B[f'Leg_{s}_Lower'] = (k, a, f'Leg_{s}_Upper'); B[f'Foot_{s}'] = (a, toe, f'Leg_{s}_Lower')
    M = {'Long_Tip': (tipR * [1, 1, 0] + [0, 0, .02], 'Long_Hand'), 'Curl_Tip': (hand2, 'Curl_Hand'), 'Flank': ((.075, .07, .62), 'Spine'),
         'Front': ((.057, -.17, .45), 'Root'), 'Face': ((-.0645, -.2, .77), 'Head')}
    for i, f in enumerate(fingers): M[f'Finger_{i}_Tip'] = (f[2], f'Finger_{i}_B')
    arm = build(obj, 'Bent', B, {k: v for k, v in M.items() if v[1] != 'Root'})
    preview(arm, 'Bent', {'Spine': ((0, 0, 1), 18), 'Back': ((1, 0, 0), 20), 'Head': ((0, 1, 0), -20), 'Long_Upper': ((1, 0, 0), -60),
                          'Curl_Upper': ((0, 1, 0), 35), 'Curl_Lower': ((0, 1, 0), -60), 'Leg_L_Upper': ((1, 0, 0), -30), 'Leg_L_Lower': ((1, 0, 0), 45), 'Crest': ((1, 0, 0), 20)},
            [(0, 5), (60, 10), (150, 10)], 1)


# ================================================================== the Watcher
def rig_watcher():
    white = lambda r, g, b: smooth((np.minimum(np.minimum(r, g), b) - .5) / .2)
    obj = load(WATCHER); textures(obj, 'Watcher', white); decimate(obj, TRIS); P = verts(obj)
    m = lambda p, r=.03: middle(P, p, r)
    B = {'Pelvis': ((0, .02, .3), (0, .02, .52), None), 'Spine': ((0, .02, .52), (0, .025, .76), 'Pelvis'),
         'Chest': ((0, .025, .76), (0, .02, .98), 'Spine'), 'Head': ((0, .0, 1.0), (0, -.03, 1.15), 'Chest')}
    M = {'Face': ((0, -.1, 1.09), 'Head'), 'Core': ((0, -.02, .62), 'Spine')}
    for s, x in (('R', -1), ('L', 1)):
        elbow, wrist = m((x * .195, -.03, .5)), m((x * .181, -.055, .389), .02)
        tip = P[(P[:, 0] * x > .12) & (P[:, 2] < .27) & (P[:, 2] > .2)].mean(0)
        B[f'Arm_{s}_Upper'] = ((x * .17, .01, .93), elbow, 'Chest'); B[f'Arm_{s}_Lower'] = (elbow, wrist, f'Arm_{s}_Upper'); B[f'Hand_{s}'] = (wrist, tip, f'Arm_{s}_Lower')
        M[f'Tip_{s}'] = (tip, f'Hand_{s}')
        hip, knee, ankle = (x * .04, .012, .3), m((x * .035, .015, .22), .02), m((x * .036, .016, .035), .02)
        B[f'Leg_{s}_Upper'] = (hip, knee, 'Pelvis'); B[f'Leg_{s}_Lower'] = (knee, ankle, f'Leg_{s}_Upper')
        M[f'Foot_{s}'] = ((ankle[0], ankle[1], 0), f'Leg_{s}_Lower')
        B[f'Hem_{s}'] = ((x * .09, .01, .46), (x * .085, .01, .22), 'Pelvis')
    arm = build(obj, 'Watcher', B, M)
    preview(arm, 'Watcher', {'Head': ((0, 1, 0), 25), 'Arm_R_Upper': ((0, 1, 0), 55), 'Arm_R_Lower': ((0, 1, 0), 50), 'Arm_L_Upper': ((1, 0, 0), -70),
                             'Spine': ((0, 0, 1), 15), 'Chest': ((1, 0, 0), 12), 'Leg_L_Upper': ((1, 0, 0), -25), 'Hem_R': ((0, 1, 0), 20)}, [(0, 5), (60, 10), (180, 10)], 1.2)


# ================================================================== the Maw
BITE, CURVE, CORNER = .1125, 1.75, -.205     # the line where the teeth meet: z = BITE + CURVE x^2, open in front of y = CORNER


def open_mouth(obj):
    """Cut the mouth along its teeth, line it with a throat and grow two rows of teeth behind the lips."""
    me = obj.data; bm = bmesh.new(); bm.from_mesh(me); uv = bm.loops.layers.uv.active
    tag = bm.verts.layers.int.new('mouth')            # 1 upper lip, 2 lower lip, 3 throat, 4 upper teeth, 5 lower teeth, 6 corner
    img = next(n.image for n in obj.active_material.node_tree.nodes if n.type == 'TEX_IMAGE' and n.image and n.outputs['Color'].links and n.outputs['Color'].links[0].to_socket.name == 'Base Color')
    size = img.size[0]; px = np.empty(size * size * 4, np.float32); img.pixels.foreach_get(px); px = px.reshape(size, size, 4)
    for v in bm.verts: v.co.z -= CURVE * v.co.x ** 2
    front = [f for f in bm.faces if f.calc_center_median().y < CORNER + .03 and abs(f.calc_center_median().z - BITE) < .05]
    geom = list({v for f in front for v in f.verts}) + list({e for f in front for e in f.edges}) + front
    cut = bmesh.ops.bisect_plane(bm, geom=geom, dist=1e-6, plane_co=(0, 0, BITE), plane_no=(0, 0, 1))['geom_cut']
    edges = [e for e in cut if isinstance(e, bmesh.types.BMEdge) and all(v.co.y < CORNER for v in e.verts)]
    for v in bm.verts: v.co.z += CURVE * v.co.x ** 2
    # One chain from cheek to cheek, the outermost one.
    link = {}
    for e in edges:
        for v in e.verts: link.setdefault(v, []).append(e)
    chains, used = [], set()
    for start in [v for v, es in link.items() if len(es) == 1]:
        if start in used: continue
        chain = [start]; used.add(start)
        while True:
            nxt = next((e.other_vert(chain[-1]) for e in link[chain[-1]] if e.other_vert(chain[-1]) not in used), None)
            if nxt is None: break
            chain.append(nxt); used.add(nxt)
        chains.append(chain)
    chain = max(chains, key=lambda c: abs(c[0].co.x - c[-1].co.x) * 10 + len(c))
    if chain[0].co.x > chain[-1].co.x: chain.reverse()
    print('MOUTH chains', [len(c) for c in chains], 'from', tuple(round(k, 3) for k in chain[0].co), 'to', tuple(round(k, 3) for k in chain[-1].co))
    keep = [v.co.copy() for v in chain]; line = {tuple(round(k, 6) for k in c) for c in keep}
    # The teeth are a thin plate of their own in front of the face: both layers part along the cut.
    bmesh.ops.split_edges(bm, edges=edges)
    def side(v):
        zs = [f.calc_center_median() for f in v.link_faces]
        return np.mean([z.z - CURVE * z.x ** 2 for z in zs]) > BITE
    seam = [v for v in bm.verts if v.co.y < CORNER and abs(v.co.z - CURVE * v.co.x ** 2 - BITE) < 1e-5 and any(e.is_boundary for e in v.link_edges)]
    for v in seam: v[tag] = 1 if side(v) else 2
    rows = {True: [], False: []}
    for c in keep:
        here = [v for v in bm.verts if (v.co - c).length < 1e-6]
        for up in (True, False):
            pick = [v for v in here if side(v) == up] or here
            rows[up].append(pick[0])
    for up, row in rows.items():
        for v in row: v[tag] = 1 if up else 2
    print('MOUTH split', len(keep), 'doubled', sum(a is not b for a, b in zip(rows[True], rows[False])),
          'span z', round(min(c.z - CURVE * c.x ** 2 for c in keep), 4), round(max(c.z - CURVE * c.x ** 2 for c in keep), 4), 'open', sum(e.is_boundary for e in bm.edges))
    for k in (0, -1):
        for up in rows: rows[up][k][tag] = 6
    # A texel of clean tooth, taken from the brightest face of the bite.
    best = (0, (0, 0))
    for v in rows[True][3:-3]:
        for lp in v.link_loops:
            u, w = lp[uv].uv; c = px[int(w % 1 * (size - 1)), int(u % 1 * (size - 1)), :3].min()
            if c > best[0]: best = (c, (u, w))
    tooth_uv = best[1]
    plate = [e for e in bm.edges if e.is_boundary and not all(tuple(round(k, 6) for k in v.co) in line for v in e.verts)]
    caps = bmesh.ops.holes_fill(bm, edges=plate, sides=0)['faces']
    for f in caps:
        for lp in f.loops: lp[uv].uv = tooth_uv
    if caps: bmesh.ops.triangulate(bm, faces=caps, ngon_method='EAR_CLIP')
    print('MOUTH plate edges', len(plate), 'caps', len(caps))
    deep = bm.verts.new((0, -.06, .17)); deep[tag] = 3
    n = len(keep); inner = {}
    for up in (True, False):
        ring = []
        for i, c in enumerate(keep):
            if i in (0, n - 1) and not up: ring.append(inner[True][i]); continue
            t = Vector((c.x * .62, c.y * .62 - .06, c.z + (.035 if up else -.035) * math.sin(math.pi * i / (n - 1)) + .01))
            v = bm.verts.new(t); v[tag] = 6 if i in (0, n - 1) else (4 if up else 5); ring.append(v)
        inner[up] = ring
    def face(vs, mat, u=None):
        vs = list(dict.fromkeys(vs))
        if len(vs) < 3: return
        try: f = bm.faces.new(vs)
        except ValueError: return
        f.material_index = mat; f.smooth = True
        for lp in f.loops: lp[uv].uv = u or (.5, .5)
    for up in (True, False):
        for i in range(n - 1):
            a, b, c, d = rows[up][i], rows[up][i + 1], inner[up][i + 1], inner[up][i]
            quad = [a, b, c, d] if up else [b, a, d, c]
            face(quad, 1)
            face([d, c, deep] if up else [c, d, deep], 1)
    # Teeth: cones along both lips, set inside the mouth so a closed bite hides them.
    length = [0]
    for i in range(1, n): length.append(length[-1] + (keep[i] - keep[i - 1]).length)
    count = 34
    for up in (True, False):
        for k in range(count):
            s = (k + (.5 if up else 1)) / count * length[-1]
            i = max(1, min(n - 1, int(np.searchsorted(length, s))))
            t = (s - length[i - 1]) / max(1e-6, length[i] - length[i - 1]); c = keep[i - 1].lerp(keep[i], min(1, max(0, t)))
            along = (keep[i] - keep[i - 1]).normalized(); inward = Vector((-c.x, -.02 - c.y, 0)).normalized()
            mid = math.sin(math.pi * s / length[-1]); big = (.018 + .038 * mid) * (1.25 if k % 3 == 1 else .85); r = .0055 + .005 * mid
            base = c + inward * .011 + Vector((0, 0, .012 if up else -.012)); tip = base + Vector((0, 0, -big if up else big)) + inward * .008
            ringv = []
            for q in range(5):
                a = q / 5 * 2 * math.pi; v = bm.verts.new(base + along * math.cos(a) * r + inward * math.sin(a) * r); v[tag] = 4 if up else 5; ringv.append(v)
            tv = bm.verts.new(tip); tv[tag] = 4 if up else 5
            for q in range(5): face([ringv[q], ringv[(q + 1) % 5], tv], 0, tooth_uv)
    bmesh.ops.recalc_face_normals(bm, faces=[f for f in bm.faces if f.material_index == 0 and all(v[tag] in (4, 5) for v in f.verts)])
    # The throat is seen from inside the mouth: its faces look at the bite.
    for f in bm.faces:
        if f.material_index == 1:
            c = f.calc_center_median(); f.normal_update()
            mid = Vector((c.x * .8, -.3, BITE + CURVE * c.x ** 2))
            if f.normal.dot(mid - c) < 0: f.normal_flip()
    bm.to_mesh(me)
    tags = np.array([v[tag] for v in bm.verts]); bm.free()
    me.materials.append(bpy.data.materials.new('Throat'))
    me.update()
    return tags


def rig_maw():
    blue = lambda r, g, b: np.maximum(smooth((b - r - .12) / .14) * smooth((b - .3) / .2), .22 * smooth((np.minimum(np.minimum(r, g), b) - .6) / .15))
    obj = load(MAW); textures(obj, 'Maw', blue); decimate(obj, TRIS - 2500)
    whole = obj.copy(); whole.data = obj.data.copy(); bpy.context.scene.collection.objects.link(whole)
    tags = open_mouth(obj); P = verts(obj); body = P[tags == 0]
    m = lambda p, r=.05: middle(body, p, r)
    A = [np.array((.0, .3, .21)), m((.08, .42, .24)), m((.12, .51, .318)), m((.17, .585, .426), .04), m((.147, .574, .512), .035), m((.07, .5, .562), .035)]
    C = [np.array((.03, .16, .33)), m((.035, .273, .398), .03), m((.06, .38, .411), .03), m((.09, .48, .415), .03)]
    B = {'Body': ((0, 0, .23), (0, .16, .23), None), 'Head': ((0, 0, .25), (0, -.42, .24), 'Body'), 'Jaw': ((0, -.16, .14), (0, -.4, .04), 'Head'),
         'Rear': ((0, .16, .23), A[0], 'Body')}
    for i in range(5): B[f'Tail_{i}'] = (A[i], A[i + 1], f'Tail_{i-1}' if i else 'Rear')
    for i in range(3): B[f'Whip_{i}'] = (C[i], C[i + 1], f'Whip_{i-1}' if i else 'Body')
    M = {'Throat': ((0, -.2, .12), 'Head'), 'Nose': ((0, -.49, .2), 'Head'), 'Tail_Tip': (A[5], 'Tail_4')}

    def fix(P, W):
        z0 = BITE + CURVE * P[:, 0] ** 2
        below = np.where(tags == 0, P[:, 2] < z0, False)
        hinge = smooth((-.13 - P[:, 1]) / .085)                       # the jaw takes over in front of the cheeks
        under = smooth((z0 - P[:, 2] + .004 + np.clip((P[:, 1] + .21) * .0, 0, 1)) / .004)
        jaw = np.where(below, hinge, 0.0)
        # Behind the corner of the mouth the cheek blends instead of tearing.
        back = P[:, 1] > CORNER
        jaw = np.where(back & (tags == 0), hinge * smooth((z0 - P[:, 2] + .035) / .07), jaw)
        jaw[(tags == 2) | (tags == 5)] = 1; jaw[(tags == 1) | (tags == 4)] = 0; jaw[tags == 6] = .45; jaw[tags == 3] = .3
        head = P[:, 1] < -.1
        own = tags > 0
        for b in W:
            if b == 'Jaw': continue
            W[b] = np.where(own, 1.0 if b == 'Head' else 0.0, W[b])
        rest = sum(W[b] for b in W if b != 'Jaw'); none = rest < .01
        W['Head'][none] = 1; rest = np.maximum(sum(W[b] for b in W if b != 'Jaw'), 1e-6)
        for b in W:
            if b != 'Jaw': W[b] = W[b] / rest * (1 - jaw)
        W['Jaw'] = jaw

    arm = build(obj, 'Maw', B, M, fix, whole)
    preview(arm, 'Maw', {'Jaw': ((1, 0, 0), 38), 'Head': ((1, 0, 0), -12), 'Tail_0': ((0, 0, 1), 20), 'Tail_2': ((0, 0, 1), 25), 'Whip_1': ((1, 0, 0), 30), 'Rear': ((0, 0, 1), 15)},
            [(0, 0), (90, 5), (35, 10)], .9)


only = argv[4:] or ['Bent', 'Watcher', 'Maw']
for n, f in (('Bent', rig_bent), ('Watcher', rig_watcher), ('Maw', rig_maw)):
    if n in only: f()
(SRC / 'rig_report.json').write_text(json.dumps(report, indent=1), encoding='utf8')
print('ANOMALIES RIGGED', json.dumps({k: (v['vertices'], v['triangles'], v['height']) for k, v in report.items()}), flush=True)
