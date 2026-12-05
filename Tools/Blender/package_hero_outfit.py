"""Package the hero's outfit (robe with cape, two gloves, two boots) for the game.

Run:
  blender.exe -b --factory-startup --python Tools/Blender/package_hero_outfit.py -- <source.glb> <project root>

The source is one static glTF mesh of a headless figure in T-pose standing on the origin, facing glTF +Z:
a robe with a cape, two gloves floating at the sides and two boots. The head is not part of it: the game
keeps the nebula head of NebulaHeroVisual and puts it on the collar.

Each part becomes its own mesh object:
  Robe          origin at the top centre of the collar
  Hand0, Hand1  origin at the centre of the glove (Hand0 is on the Unity -X side, like hands[0])
  Foot0, Foot1  origin at the centre of the sole (Foot0 on Unity -X, like feet[0])
Unity +Y up, +Z forward. Positions in HeroOutfit.rig.json are in source units, Unity axes, measured from the
point between the soles, so the game can rebuild the T-pose layout and scale it.

Writes:
  Assets/Astral/Resources/HeroOutfit/  HeroOutfit.fbx, HeroOutfit.rig.json, Textures/ (BaseColor, Normal, MetalSmooth)
  SourceArt/HeroOutfit/                source copy, HeroOutfit.blend, Textures/, previews/
"""
import bpy, bmesh, sys, json, math, shutil
from pathlib import Path
import numpy as np
from mathutils import Vector, Matrix
sys.path.insert(0, str(Path(__file__).resolve().parent))
from hero_glove_shapes import add_finger_shapes

argv = sys.argv[sys.argv.index('--') + 1:]
SRC_GLB, ROOT = Path(argv[0]), Path(argv[1])
NAME = 'HeroOutfit'
ART = ROOT / 'Assets/Astral/Resources' / NAME
SRC = ROOT / 'SourceArt' / NAME
for d in (ART / 'Textures', SRC / 'Textures', SRC / 'previews'):
    d.mkdir(parents=True, exist_ok=True)
# Triangle budgets per part. The hero is on screen all the time, but there are at most four of them.
BUDGET = {'Robe': 14000, 'Hand0': 2200, 'Hand1': 2200, 'Foot0': 2400, 'Foot1': 2400}

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
bpy.ops.import_scene.gltf(filepath=str(SRC_GLB))
source = [o for o in scene.objects if o.type == 'MESH'][0]
mw = source.matrix_world.copy(); source.parent = None
source.data.transform(mw); source.matrix_world = Matrix.Identity(4)
for o in list(scene.objects):
    if o is not source: bpy.data.objects.remove(o)

# Textures: base colour and normal as shipped; glTF metallic (B) / roughness (G) become
# Unity Standard metallic (R) / smoothness (A).
mat = source.active_material
for node in mat.node_tree.nodes:
    if node.type != 'TEX_IMAGE' or not node.image: continue
    link = node.outputs['Color'].links[0] if node.outputs['Color'].links else None
    target = link.to_node if link else None
    role = 'BaseColor' if link and link.to_socket.name == 'Base Color' else 'Normal' if target and target.type == 'NORMAL_MAP' else 'MetallicRoughness'
    img = node.image
    data = img.packed_file.data if img.packed_file else Path(bpy.path.abspath(img.filepath)).read_bytes()
    (SRC / 'Textures' / f'{NAME}_{role}.jpg').write_bytes(data)
    if role != 'MetallicRoughness':
        (ART / 'Textures' / f'{NAME}_{role}.jpg').write_bytes(data)
        continue
    w, h = img.size
    px = np.empty(w * h * 4, np.float32); img.pixels.foreach_get(px); px = px.reshape(-1, 4)
    out = np.zeros_like(px)
    out[:, 0] = out[:, 1] = out[:, 2] = px[:, 2]
    out[:, 3] = 1 - px[:, 1]
    ms = bpy.data.images.new(f'{NAME}_MetalSmooth', w, h, alpha=True)
    ms.colorspace_settings.name = 'Non-Color'
    ms.pixels.foreach_set(out.ravel())
    ms.filepath_raw = str(ART / 'Textures' / f'{NAME}_MetalSmooth.png'); ms.file_format = 'PNG'; ms.save()
    print('TEXTURE', role, w, h, 'metal mean', float(px[:, 2].mean()), 'rough mean', float(px[:, 1].mean()))
mat.name = NAME

def open_edges(mesh):
    bm = bmesh.new(); bm.from_mesh(mesh); n = sum(1 for e in bm.edges if len(e.link_faces) == 1); bm.free(); return n

# glTF stores one vertex per UV corner, so the surface arrives cut open along every texture seam.
# Weld it first: simplifying a cut surface shrinks each flap on its own and leaves holes.
bm = bmesh.new(); bm.from_mesh(source.data)
bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6)
bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.calc_area() < 1e-12], context='FACES')
bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context='VERTS')
bm.to_mesh(source.data); bm.free(); source.data.update()
print('WELD open edges', open_edges(source.data))

bpy.context.view_layer.objects.active = source; source.select_set(True)
bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT')
bpy.ops.mesh.separate(type='LOOSE'); bpy.ops.object.mode_set(mode='OBJECT')
loose = [o for o in scene.objects if o.type == 'MESH']

def verts(o):
    V = np.empty(len(o.data.vertices) * 3, np.float32); o.data.vertices.foreach_get('co', V); return V.reshape(-1, 3)

# Blender (x, y, z) from glTF: (x, -z, y). Unity (-x, z, -y). Classify every loose piece by where it sits.
def classify(o):
    V = verts(o); c = (V.min(0) + V.max(0)) / 2
    if c[2] < 0.16: return 'Foot0' if c[0] > 0 else 'Foot1'
    if abs(c[0]) > 0.33: return 'Hand0' if c[0] > 0 else 'Hand1'
    return 'Robe'
groups = {}
for o in loose:
    if len(o.data.vertices) < 16: bpy.data.objects.remove(o); continue
    groups.setdefault(classify(o), []).append(o)
assert set(groups) == set(BUDGET), f'unexpected parts {sorted(groups)}'

unity = lambda p: [round(float(-p[0]), 5), round(float(p[2]), 5), round(float(-p[1]), 5)]
rig = {'version': 1, 'parts': []}
objects = []
for name in BUDGET:
    bpy.ops.object.select_all(action='DESELECT')
    for p in groups[name]: p.select_set(True)
    bpy.context.view_layer.objects.active = groups[name][0]
    if len(groups[name]) > 1: bpy.ops.object.join()
    o = bpy.context.view_layer.objects.active
    o.name = o.data.name = name
    V = verts(o); lo, hi = V.min(0), V.max(0); c = (lo + hi) / 2
    if name == 'Robe': pivot = Vector((0.0, float(c[1]), float(hi[2])))
    elif name.startswith('Foot'): pivot = Vector((float(c[0]), float(c[1]), float(lo[2])))
    else: pivot = Vector(c.tolist())
    o.data.transform(Matrix.Translation(-pivot)); o.matrix_world = Matrix.Identity(4); o.data.update()
    before = len(o.data.polygons)
    o.data.polygons.foreach_set('use_smooth', [True] * len(o.data.polygons))
    if before > BUDGET[name]:
        full = o.copy(); full.data = o.data.copy(); scene.collection.objects.link(full)
        mod = o.modifiers.new('decimate', 'DECIMATE'); mod.decimate_type = 'COLLAPSE'; mod.ratio = BUDGET[name] / before
        mod.use_collapse_triangulate = True
        bpy.ops.object.modifier_apply(modifier=mod.name)
        # The normal map was baked against the dense surface: keep its shading normals.
        dt = o.modifiers.new('normals', 'DATA_TRANSFER'); dt.object = full
        dt.use_loop_data = True; dt.data_types_loops = {'CUSTOM_NORMAL'}; dt.loop_mapping = 'POLYINTERP_NEAREST'
        bpy.ops.object.modifier_apply(modifier=dt.name)
        bpy.data.objects.remove(full)
    lo2, hi2 = lo - np.array(pivot), hi - np.array(pivot)
    # Unity bounds relative to the pivot (x flips, Blender y becomes -z).
    ulo = [-hi2[0], lo2[2], -hi2[1]]; uhi = [-lo2[0], hi2[2], -lo2[1]]
    rig['parts'].append({'name': name, 'pivot': unity(pivot), 'min': [round(float(x), 5) for x in ulo], 'max': [round(float(x), 5) for x in uhi],
                         'tris_before': before, 'tris': len(o.data.polygons), 'open_edges': open_edges(o.data)})
    if name.startswith('Hand'):
        add_finger_shapes(o)
    objects.append(o)

bpy.ops.object.select_all(action='DESELECT')
for o in objects: o.select_set(True)
bpy.context.view_layer.objects.active = objects[0]
bpy.ops.export_scene.fbx(filepath=str(ART / f'{NAME}.fbx'), use_selection=True, object_types={'MESH'},
                         apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL', axis_forward='-Z', axis_up='Y',
                         bake_space_transform=True, use_mesh_modifiers=False, add_leaf_bones=False, bake_anim=False, path_mode='STRIP', embed_textures=False, use_tspace=True)
(ART / f'{NAME}.rig.json').write_text(json.dumps(rig, indent=1), encoding='utf8')
shutil.copy2(SRC_GLB, SRC / f'{NAME}_source.glb')

# Previews in the T-pose layout, front and back.
for o in objects:
    p = next(r for r in rig['parts'] if r['name'] == o.name)['pivot']
    o.location = Vector((-p[0], -p[2], p[1]))
cam = bpy.data.objects.new('cam', bpy.data.cameras.new('cam')); scene.collection.objects.link(cam); scene.camera = cam
cam.data.type = 'ORTHO'; cam.data.ortho_scale = 1.3
scene.render.engine = 'BLENDER_WORKBENCH'
scene.display.shading.light = 'STUDIO'; scene.display.shading.color_type = 'TEXTURE'
scene.render.resolution_x = scene.render.resolution_y = 800
for label, d in (('front', Vector((0, -1, 0))), ('back', Vector((0, 1, 0))), ('side', Vector((1, -0.15, 0)).normalized())):
    target = Vector((0, 0, 0.32)); cam.location = target + d * 3
    cam.rotation_euler = (-d).to_track_quat('-Z', 'Y').to_euler()
    scene.render.filepath = str(SRC / 'previews' / f'{label}.png'); bpy.ops.render.render(write_still=True)
bpy.ops.wm.save_as_mainfile(filepath=str(SRC / f'{NAME}.blend'))
print('HERO_OUTFIT_PACKAGED', json.dumps(rig), flush=True)
