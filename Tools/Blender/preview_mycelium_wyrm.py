"""Preview sheets for the rigged Mycelium Wyrm (weights + Crawl/Ram poses).

Run after rig_mycelium_wyrm.py:
  blender.exe -b SourceArt/MyceliumWyrm/MyceliumWyrm_rig.blend --python Tools/Blender/preview_mycelium_wyrm.py
"""
import bpy, math, colorsys
from pathlib import Path
import numpy as np

scene = bpy.context.scene
obj = bpy.data.objects['MyceliumWyrm']
arm = bpy.data.objects['MyceliumWyrm_Armature']
OUT = Path(bpy.data.filepath).parent / 'previews'
OUT.mkdir(exist_ok=True)

# Weight colours: each bone a hue, blended by weight.
me = obj.data
names = [vg.name for vg in obj.vertex_groups]
pal = np.array([colorsys.hsv_to_rgb((i * 0.618) % 1, 0.75, 0.95) for i in range(len(names))])
cols = np.zeros((len(me.vertices), 4)); cols[:, 3] = 1
for v in me.vertices:
    for g in v.groups:
        cols[v.index, :3] += g.weight * pal[g.group]
attr = me.color_attributes.new('BoneWeights', 'FLOAT_COLOR', 'POINT')
attr.data.foreach_set('color', cols.ravel().astype(np.float32))
me.color_attributes.active_color = attr

scene.render.engine = 'BLENDER_WORKBENCH'
sh = scene.display.shading
sh.light = 'STUDIO'
scene.render.resolution_x, scene.render.resolution_y = 900, 420
scene.render.image_settings.file_format = 'PNG'
world = bpy.data.worlds.new('w'); world.color = (0.08, 0.08, 0.09); scene.world = world

cam = bpy.data.objects.new('cam', bpy.data.cameras.new('cam'))
scene.collection.objects.link(cam); scene.camera = cam
cam.data.type = 'ORTHO'; cam.data.ortho_scale = 1.4
YC = 0.17
def view(kind):
    if kind == 'top':
        cam.location = (0, YC, 3); cam.rotation_euler = (0, 0, math.radians(90))
    else:
        cam.location = (3, YC, 0.2); cam.rotation_euler = (math.radians(90), 0, math.radians(90))

for tr in arm.animation_data.nla_tracks:
    tr.mute = True
def pose(action, frame):
    arm.animation_data.action = bpy.data.actions[action] if action else None
    if not action:
        for pb in arm.pose.bones:
            pb.rotation_quaternion = (1, 0, 0, 0)
    scene.frame_set(frame)

def render(name):
    p = OUT / f'_{name}.png'
    scene.render.filepath = str(p)
    bpy.ops.render.render(write_still=True)
    img = bpy.data.images.load(str(p))
    px = np.array(img.pixels[:]).reshape(img.size[1], img.size[0], 4)
    bpy.data.images.remove(img); p.unlink()
    return px

def sheet(name, tiles):
    rows = [np.concatenate(r, 1) for r in tiles]
    px = np.concatenate(rows[::-1], 0)          # Blender images are bottom-up
    img = bpy.data.images.new(name, px.shape[1], px.shape[0])
    img.pixels = px.ravel(); img.filepath_raw = str(OUT / f'{name}.png'); img.file_format = 'PNG'
    img.save()

# 1. weights at rest
sh.color_type = 'VERTEX'
pose(None, 0)
view('side'); a = render('w_side'); view('top'); b = render('w_top')
sheet('weights', [[a], [b]])

# 2. crawl from above, 4 phases; 3. ram from the side
sh.color_type = 'TEXTURE'
tiles = []
for f in (0, 10, 20, 30):
    pose('Crawl', f); view('top'); tiles.append(render(f'c{f}'))
sheet('crawl_top', [tiles[:2], tiles[2:]])
tiles = []
for f in (0, 16, 22, 30):
    pose('Ram', f); view('side'); tiles.append(render(f'r{f}'))
sheet('ram_side', [tiles[:2], tiles[2:]])
tiles = []
for f in (0, 45):
    pose('Idle', f); view('side'); tiles.append(render(f'i{f}'))
sheet('idle_side', [tiles])
print('PREVIEWS', OUT, flush=True)
