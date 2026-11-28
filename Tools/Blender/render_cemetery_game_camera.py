"""Refresh just the gameplay-camera captures in the authored preview scene."""
import bpy,math,json
from pathlib import Path
from mathutils import Vector
ROOT=Path(__file__).resolve().parents[2]
PRE=ROOT/'Docs/Previews/CemeteryEnemies'
SOURCE=ROOT/'Docs/Models/CemeteryEnemies/CemeteryEnemyPreview.blend'
bpy.ops.wm.open_mainfile(filepath=str(SOURCE))
scene=bpy.context.scene;camera=scene.camera;d=camera.data
scene.cycles.samples=24
try:
    prefs=bpy.context.preferences.addons['cycles'].preferences;prefs.compute_device_type='OPTIX';prefs.get_devices()
    for device in prefs.devices:device.use=device.type=='OPTIX'
    if any(device.use for device in prefs.devices):scene.cycles.device='GPU'
except Exception:pass
models={id:bpy.data.objects[id+' preview'] for id in ('flying-star','energy-cube','star-slime')}
pitch=math.radians(22)
camera.location=(.55,6*math.cos(pitch)-.25*math.sin(pitch),1.25+.25*math.cos(pitch)+6*math.sin(pitch))
camera.rotation_euler=Vector((0,-math.cos(pitch),-math.sin(pitch))).to_track_quat('-Z','Y').to_euler()
camera.data.type='PERSP';d.sensor_fit='VERTICAL';d.sensor_height=d.sensor_width=36;d.angle=math.radians(65)
up=camera.rotation_euler.to_quaternion()@Vector((0,1,0));forward=camera.rotation_euler.to_quaternion()@Vector((0,0,-1))
assert up.z>.9 and forward.y<-.9 and forward.z<0,'Game camera must look down with world-up upright'
def setup(only,lineup=False):
    for i,(id,root) in enumerate(models.items()):
        size={'flying-star':2.4,'energy-cube':1.5,'star-slime':1.8}[id]
        root.scale=(size,)*3;root.rotation_euler=(0,0,math.pi)
        root.location=((3.4,0,-3.4)[i] if lineup else 0,-4 if lineup else -3,.25 if id=='flying-star' else 0)
        for o in root.children:o.hide_render=only is not None and only!=id;o.location=o['neutral'];o.rotation_euler=(0,0,0)
def render(name,width,height):
    scene.render.resolution_x=width;scene.render.resolution_y=height;scene.render.resolution_percentage=100
    scene.render.filepath=str(PRE/name);bpy.ops.render.render(write_still=True)
for id in models:setup(id);render(id+'-game-camera.png',1280,720)
setup(None,True);render('game-camera-lineup.png',1600,900)
report=json.loads((PRE/'verification.json').read_text());report['game_camera']['upright_world_up_verified']=True
(PRE/'verification.json').write_text(json.dumps(report,indent=2),encoding='utf8')
bpy.ops.wm.save_as_mainfile(filepath=str(SOURCE))
print('UPRIGHT GAME CAMERA VERIFIED',flush=True)
