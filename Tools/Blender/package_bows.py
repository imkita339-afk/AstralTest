"""Package the two bow sheets (seven unstrung bows) for the game.

Run:
  blender.exe -b --factory-startup --python Tools/Blender/package_bows.py -- <sheet A.glb> <sheet B.glb> <project root>

Every sheet is one static mesh with the bows standing side by side in the XZ plane, the belly (string side) toward +X:
  sheet A  Star (I) · Volley (II) · Hail (II) · Barrier (III)
  sheet B  Well (III) · Chase (III) · Glade (III)
Each bow becomes its own mesh with the origin at the leather grip and the arrow direction toward Blender -Y (Unity +Z).
All bows are scaled to their height in metres here, so the game uses them at scale 1.

Writes:
  Assets/Astral/Resources/Bows/  Bows.fbx, Bows.rig.json (string ends per bow), Textures/BowsA_*, BowsB_*
  SourceArt/Bows/                source copies and previews/
"""
import bpy, bmesh, sys, json, math, shutil
from pathlib import Path
import numpy as np
from mathutils import Vector, Matrix

argv = sys.argv[sys.argv.index('--') + 1:]
SHEETS, ROOT = [Path(argv[0]), Path(argv[1])], Path(argv[2])
ART, SRC = ROOT / 'Assets/Astral/Resources/Bows', ROOT / 'SourceArt/Bows'
for d in (ART / 'Textures', SRC / 'previews'): d.mkdir(parents=True, exist_ok=True)
MAX_TRIS = 8500
# name, height in metres, grip centre as a share of the bow's height (bottom = 0)
LAYOUT = [[('Star', 1.42, .478), ('Volley', 1.52, .452), ('Hail', 1.62, .505), ('Barrier', 1.5, .455)],
          [('Well', 1.46, .42), ('Chase', 1.62, .42), ('Glade', 1.56, .452)]]

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
rig, finished = {'version': 1, 'bows': []}, []

def open_edges(mesh):
    bm = bmesh.new(); bm.from_mesh(mesh); n = sum(1 for e in bm.edges if len(e.link_faces) == 1); bm.free(); return n

for sheet, (path, layout) in enumerate(zip(SHEETS, LAYOUT)):
    tag = 'Bows' + 'AB'[sheet]
    known = set(scene.objects)
    bpy.ops.import_scene.gltf(filepath=str(path))
    fresh = [o for o in scene.objects if o not in known]
    source = next(o for o in fresh if o.type == 'MESH')
    mw = source.matrix_world.copy(); source.parent = None
    source.data.transform(mw); source.matrix_world = Matrix.Identity(4)
    for o in fresh:
        if o is not source: bpy.data.objects.remove(o)
    mat = source.active_material; mat.name = tag
    for node in mat.node_tree.nodes:
        if node.type != 'TEX_IMAGE' or not node.image: continue
        link = node.outputs['Color'].links[0] if node.outputs['Color'].links else None
        role = 'BaseColor' if link and link.to_socket.name == 'Base Color' else 'Normal' if link and link.to_node.type == 'NORMAL_MAP' else 'MetalSmooth'
        img = node.image
        if role != 'MetalSmooth':
            (ART / 'Textures' / f'{tag}_{role}.jpg').write_bytes(img.packed_file.data)
            continue
        if img.size[0] > 1024: img.scale(1024, 1024)
        w, h = img.size
        px = np.empty(w * h * 4, np.float32); img.pixels.foreach_get(px); px = px.reshape(-1, 4)
        out = np.zeros_like(px); out[:, 0] = out[:, 1] = out[:, 2] = px[:, 2]; out[:, 3] = 1 - px[:, 1]
        ms = bpy.data.images.new(f'{tag}_MetalSmooth', w, h, alpha=True); ms.colorspace_settings.name = 'Non-Color'
        ms.pixels.foreach_set(out.ravel()); ms.filepath_raw = str(ART / 'Textures' / f'{tag}_MetalSmooth.png'); ms.file_format = 'PNG'; ms.save()

    # glTF cuts the surface open along every texture seam: weld before splitting and simplifying.
    bm = bmesh.new(); bm.from_mesh(source.data); bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6); bm.to_mesh(source.data); bm.free()
    bpy.ops.object.select_all(action='DESELECT'); source.select_set(True); bpy.context.view_layer.objects.active = source
    others = set(scene.objects) - {source}
    bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT'); bpy.ops.mesh.separate(type='LOOSE'); bpy.ops.object.mode_set(mode='OBJECT')
    parts = [o for o in scene.objects if o not in others]
    spans = []
    for o in parts:
        v = np.array([tuple(c) for c in o.bound_box]); spans.append([float(v[:, 0].min()), float(v[:, 0].max()), [o]])
    # Bows stand apart: merge parts whose X spans overlap.
    spans.sort(key=lambda s: s[0]); groups = []
    for s in spans:
        if groups and s[0] < groups[-1][1]: groups[-1][1] = max(groups[-1][1], s[1]); groups[-1][2] += s[2]
        else: groups.append(s)
    print('SHEET', tag, 'parts', len(parts), 'groups', [(round(g[0], 3), round(g[1], 3)) for g in groups])
    assert len(groups) == len(layout), 'unexpected number of bows on the sheet'

    for (name, height, grip), (_, _, members) in zip(layout, groups):
        bpy.ops.object.select_all(action='DESELECT')
        for o in members: o.select_set(True)
        bpy.context.view_layer.objects.active = members[0]
        if len(members) > 1: bpy.ops.object.join()
        o = bpy.context.view_layer.objects.active; o.name = o.data.name = name
        V = np.array([tuple(v.co) for v in o.data.vertices]); lo, hi = V.min(0), V.max(0); size = hi[2] - lo[2]
        gz = lo[2] + size * grip
        band = V[np.abs(V[:, 2] - gz) < size * .02]; gx = float((band[:, 0].min() + band[:, 0].max()) / 2)
        scale = height / size
        # arrow direction -X -> -Y, like the firearms
        o.data.transform(Matrix.Scale(scale, 4) @ Matrix.Rotation(math.radians(90), 4, 'Z') @ Matrix.Translation((-gx, 0, -gz)))
        before = sum(len(p.vertices) - 2 for p in o.data.polygons)
        o.data.polygons.foreach_set('use_smooth', [True] * len(o.data.polygons))
        if before > MAX_TRIS:
            full = o.copy(); full.data = o.data.copy(); scene.collection.objects.link(full)
            mod = o.modifiers.new('decimate', 'DECIMATE'); mod.ratio = MAX_TRIS / before; mod.use_collapse_triangulate = True
            bpy.ops.object.modifier_apply(modifier=mod.name)
            dt = o.modifiers.new('normals', 'DATA_TRANSFER'); dt.object = full; dt.use_loop_data = True
            dt.data_types_loops = {'CUSTOM_NORMAL'}; dt.loop_mapping = 'POLYINTERP_NEAREST'
            bpy.ops.object.modifier_apply(modifier=dt.name); bpy.data.objects.remove(full)
        V = np.array([tuple(v.co) for v in o.data.vertices])
        unity = lambda p: [round(float(-p[0]), 4), round(float(p[2]), 4), round(float(-p[1]), 4)]
        # The string runs between the rearmost point of the upper and the lower limb.
        top, bottom = V[V[:, 2] > 0], V[V[:, 2] < 0]
        rig['bows'].append({'name': name, 'sheet': sheet, 'top': unity(top[top[:, 1].argmax()]), 'bottom': unity(bottom[bottom[:, 1].argmax()]),
                            'front': round(float(-V[:, 1].min()), 4), 'triangles': sum(len(p.vertices) - 2 for p in o.data.polygons), 'open': open_edges(o.data)})
        finished.append(o)
    shutil.copy2(path, SRC / f'{tag}_source.glb')

bpy.ops.object.select_all(action='DESELECT')
for o in finished: o.select_set(True)
bpy.context.view_layer.objects.active = finished[0]
bpy.ops.export_scene.fbx(filepath=str(ART / 'Bows.fbx'), use_selection=True, object_types={'MESH'}, apply_unit_scale=True,
                         apply_scale_options='FBX_SCALE_ALL', axis_forward='-Z', axis_up='Y', bake_space_transform=True, bake_anim=False,
                         path_mode='STRIP', embed_textures=False, use_tspace=True)
(ART / 'Bows.rig.json').write_text(json.dumps(rig, indent=1), encoding='utf8')

# preview: all bows from the side, with the string and grip marked
curve = []
for i, o in enumerate(finished):
    o.location = (0, i * .95, 0); r = rig['bows'][i]

    c = bpy.data.curves.new('s', 'CURVE'); c.dimensions = '3D'; c.bevel_depth = .006; s = c.splines.new('POLY'); s.points.add(1)
    for k, p in enumerate((r['top'], r['bottom'])): s.points[k].co = (-p[0], -p[2] + i * .95, p[1], 1)
    scene.collection.objects.link(bpy.data.objects.new('s', c))
    bpy.ops.mesh.primitive_uv_sphere_add(radius=.03, location=(.1, i * .95, 0))
cam = bpy.data.cameras.new('c'); cam.type = 'ORTHO'; cam.ortho_scale = 7.2; co = bpy.data.objects.new('c', cam); scene.collection.objects.link(co); scene.camera = co
co.location = (6, .95 * 3 + .1, 0); co.rotation_euler = (math.pi / 2, 0, math.pi / 2)
scene.render.engine = 'BLENDER_WORKBENCH'; scene.display.shading.light = 'STUDIO'; scene.display.shading.color_type = 'TEXTURE'
scene.render.resolution_x, scene.render.resolution_y = 1800, 480; scene.render.film_transparent = False
scene.render.filepath = str(SRC / 'previews/bows.png'); bpy.ops.render.render(write_still=True)
print('BOWS PACKAGED', json.dumps(rig), flush=True)
