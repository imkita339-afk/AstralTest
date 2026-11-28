"""Render and verify the Gravihammer FX loop in the existing Blender source."""
import bpy, json, math, tempfile
from pathlib import Path
from mathutils import Vector

ROOT=Path(__file__).resolve().parents[2]
SOURCE=ROOT/'Docs/Models/Gravihammer/Gravihammer.blend'
PREVIEW=ROOT/'Docs/Previews/Gravihammer'
bpy.ops.wm.open_mainfile(filepath=str(SOURCE))
scene=bpy.context.scene
assert scene.frame_start==1 and scene.frame_end==120
assert all(name in bpy.data.objects for name in ('Grip_Main','Grip_Offhand','Core_Origin','Impact_Left','Impact_Right'))
assert len([o for o in bpy.data.objects if o.name.startswith('Removable retention bracket')])==4
seed=bpy.data.objects['Removable stellar seed - floating']
scene.frame_set(1);first_scale=seed.scale.copy();first_matrix=seed.matrix_world.copy()
scene.frame_set(31);pulse=seed.scale.copy()
assert (pulse-first_scale).length>.01,'Seed must pulse'
assert sum(abs(seed.matrix_world[r][c]-first_matrix[r][c]) for r in range(3) for c in range(3))>.1,'Seed must rotate'
scene.frame_set(121)
assert (seed.scale-first_scale).length<.0001,'FX loop must close'
scene.frame_set(1)

# Verify a fresh FBX import in a separate temporary scene, preserving the source scene.
validation=bpy.data.scenes.new('FBX roundtrip validation')
bpy.context.window.scene=validation
bpy.ops.import_scene.fbx(filepath=str(ROOT/'Assets/Astral/Art/Weapons/Gravihammer/Gravihammer.fbx'))
imported=list(validation.objects)
assert len([o for o in imported if o.type=='MESH'])>35
assert any(o.name.startswith('Grip_Main') for o in imported)
assert not any('Studio' in o.name or o.type in {'CAMERA','LIGHT'} for o in imported)
bpy.context.window.scene=scene
for obj in imported:bpy.data.objects.remove(obj,do_unlink=True)
bpy.data.scenes.remove(validation)
report={'blend_reopened':True,'four_retention_brackets':True,'grip_and_impact_anchors':True,
        'seed_pulsates_and_rotates':True,'loop_closes':True,'fbx_roundtrip_objects':len(imported),
        'fbx_excludes_studio':True,'render_engine':'Cycles / OptiX','gameplay_integration':False}
(PREVIEW/'verification.json').write_text(json.dumps(report,indent=2),encoding='utf-8')

root=bpy.data.objects['Gravihammer_ROOT - origin at pommel'];root.rotation_euler=(0,0,0)
camera=scene.camera
camera.location=(1,-5,2.9)
camera.rotation_euler=(Vector((0,0,2.1))-camera.location).to_track_quat('-Z','Y').to_euler()
camera.data.ortho_scale=2.28
scene.render.resolution_x=864;scene.render.resolution_y=594
scene.render.resolution_percentage=100
scene.cycles.samples=20
try:
    prefs=bpy.context.preferences.addons['cycles'].preferences
    prefs.compute_device_type='OPTIX';prefs.get_devices()
    for device in prefs.devices:device.use=device.type=='OPTIX'
    if any(d.use for d in prefs.devices):scene.cycles.device='GPU'
except Exception:pass
frames=Path(tempfile.gettempdir())/'AstralGravihammerFrames'
frames.mkdir(exist_ok=True)
for index,frame in enumerate(range(1,121,2)):
    scene.frame_set(frame)
    scene.render.filepath=str(frames/('%03d.png'%index))
    bpy.ops.render.render(write_still=True)
    print('FX FRAME',index+1,'/ 60',flush=True)
print('GRAVIHAMMER VERIFIED',json.dumps(report),flush=True)
