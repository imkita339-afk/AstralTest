"""Reopen actual .blend, validate FBX, render plain-light orthographic/game views.

Animations are native-geometry previews of the runtime phase poses, not game captures.
"""
import bpy, math, json,sys
from pathlib import Path
from mathutils import Vector,Quaternion

ROOT=Path(__file__).resolve().parents[2]
QUICK='--quick' in sys.argv
ART=ROOT/'Assets/Astral/Art/Enemies/Cemetery/v2'
PRE=ROOT/'Docs/Previews/CemeteryEnemies/Rework-v2'
SRC=ROOT/'Docs/Models/CemeteryEnemies/Rework-v2'
bpy.ops.wm.open_mainfile(filepath=str(SRC/'CemeteryEnemies-v2.blend'))
scene=bpy.context.scene
originals=[bpy.data.objects.get(id) for id in ('flying-star','energy-cube','star-slime')]
assert all(originals),'All three source meshes must reopen'
for o in originals:o.hide_render=True;o.hide_set(True)
scene.render.engine='CYCLES';scene.cycles.samples=32
try:
    prefs=bpy.context.preferences.addons['cycles'].preferences;prefs.compute_device_type='OPTIX';prefs.get_devices()
    for d in prefs.devices:d.use=d.type=='OPTIX'
    if any(d.use for d in prefs.devices):scene.cycles.device='GPU'
except Exception:pass
scene.view_settings.view_transform='AgX'
scene.world.use_nodes=True;scene.world.node_tree.nodes['Background'].inputs[0].default_value=(.20,.22,.27,1)
scene.world.node_tree.nodes['Background'].inputs[1].default_value=.3
scene.render.resolution_x=760;scene.render.resolution_y=700;scene.render.resolution_percentage=100
scene.render.image_settings.file_format='PNG';scene.render.film_transparent=False

def plain(name,color,rough=.7):
    m=bpy.data.materials.new(name);m.diffuse_color=(*color,1);m.use_nodes=True
    bs=m.node_tree.nodes.get('Principled BSDF');bs.inputs['Base Color'].default_value=(*color,1);bs.inputs['Roughness'].default_value=rough
    return m
floor_mat=plain('Neutral studio slate',(.10,.115,.14))
clay_mat=plain('Geometry proof - neutral clay',(.37,.34,.31),.57)
bpy.ops.mesh.primitive_plane_add(size=200,location=(0,0,-.008));floor=bpy.context.object;floor.name='Preview ground';floor.data.materials.append(floor_mat)
def area(name,location,power,size,color):
    d=bpy.data.lights.new(name,'AREA');d.energy=power;d.shape='DISK';d.size=size;d.color=color
    o=bpy.data.objects.new(name,d);scene.collection.objects.link(o);o.location=location;o.rotation_euler=(Vector((0,0,.4))-o.location).to_track_quat('-Z','Y').to_euler();return o
lights=[area('Large neutral key',(2,-3,4),160,4,(1,.95,.88)),area('Soft cool fill',(-3,-1,2),80,3,(.76,.84,1)),area('Separation',(1,3,3),140,3,(.9,.84,1))]
d=bpy.data.cameras.new('Verification camera');camera=bpy.data.objects.new('Verification camera',d);scene.collection.objects.link(camera);scene.camera=camera
d.sensor_fit='VERTICAL';d.sensor_height=36;d.sensor_width=36
def aim(loc,target,ortho=None):
    camera.location=loc;camera.rotation_euler=(Vector(target)-camera.location).to_track_quat('-Z','Y').to_euler()
    d.type='ORTHO' if ortho else 'PERSP'
    if ortho:d.ortho_scale=ortho
    else:d.lens=28.25;d.sensor_width=36
def render(name):
    scene.render.filepath=str(PRE/name);bpy.ops.render.render(write_still=True);print('CEMETERY PREVIEW',name,flush=True)

models={};infos={}
for original in originals:
    id=original.name;info=json.loads((ART/(id+'.mesh.json')).read_text());infos[id]=info
    root=bpy.data.objects.new(id+' preview',None);scene.collection.objects.link(root)
    for p in info['parts']:
        def cv(v):return (v[0],-v[2],v[1])
        verts=[cv(v) for v in p['positions']]
        # Inverse of the proper axis rotation preserves winding as well.
        faces=[tuple(p['indices'][j+k] for k in (0,1,2)) for j in range(0,len(p['indices']),3)]
        mesh=bpy.data.meshes.new(p['name']);mesh.from_pydata(verts,[],faces);mesh.update()
        uv=mesh.uv_layers.new()
        for poly in mesh.polygons:
            poly.use_smooth=True
            for li in poly.loop_indices:uv.data[li].uv=p['uv'][mesh.loops[li].vertex_index]
        mesh.normals_split_custom_set([cv(p['normals'][loop.vertex_index]) for loop in mesh.loops])
        obj=bpy.data.objects.new(p['name'],mesh);scene.collection.objects.link(obj);obj.parent=root;obj.location=cv(p['pivot']);obj.data.materials.append(original.data.materials[0])
        obj['neutral']=list(obj.location)
    models[id]=root
    # Actual FBX roundtrip; no procedural placeholders or studio geometry in export.
    before=set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=str(ART/(id+'.fbx')))
    imported=set(bpy.data.objects)-before
    assert any(o.type=='MESH' and len(o.data.polygons)>100 for o in imported)
    assert not any(o.type in {'LIGHT','CAMERA'} for o in imported)
    for o in imported:bpy.data.objects.remove(o,do_unlink=True)
def visibility(only=None):
    for id,root in models.items():
        for o in root.children:o.hide_render=only is not None and id!=only
def reset():
    for root in models.values():
        root.location=(0,0,0);root.rotation_euler=(0,0,0);root.scale=(1,1,1)
        for o in root.children:o.rotation_mode='XYZ';o.location=o['neutral'];o.rotation_euler=(0,0,0)

for id,root in models.items():
    reset();visibility(id)
    height=.46 if id=='star-slime' else 1.0
    target=(0,0,height*.48)
    aim((0,-3,height*.48),target,1.28);render(id+'-front.png')
    aim((3,0,height*.48),target,1.28);render(id+'-side.png')
    aim((1.9,-2.8,1.75),target,1.65 if id=='energy-cube' else 1.35);render(id+'-three-quarter.png')
    saved_materials=[o.data.materials[0] for o in root.children]
    for o in root.children:o.data.materials[0]=clay_mat
    render(id+'-clay.png')
    for o,material in zip(root.children,saved_materials):o.data.materials[0]=material
    # Same model, ordinary lighting; turning emission off still leaves the silhouette.
    bs=root.children[0].data.materials[0].node_tree.nodes.get('Principled BSDF');old=bs.inputs['Emission Strength'].default_value;bs.inputs['Emission Strength'].default_value=0
    render(id+'-unlit-emission.png');bs.inputs['Emission Strength'].default_value=old
    aim((0,3,height*.48),target,1.28);render(id+'-back.png')
    # Reproduce OrbitCamera default pitch=22, FOV=65, offset=(.55,.25,-6).
    reset();root.scale=(2.4,)*3 if id=='flying-star' else (1.5,)*3 if id=='energy-cube' else (1.8,)*3
    root.location=(0,-3,.25 if id=='flying-star' else 0);root.rotation_euler.z=math.pi
    pitch=math.radians(22)
    camera.location=(.55,6*math.cos(pitch)-.25*math.sin(pitch),1.25+.25*math.cos(pitch)+6*math.sin(pitch))
    camera.rotation_euler=Vector((0,-math.cos(pitch),-math.sin(pitch))).to_track_quat('-Z','Y').to_euler()
    d.type='PERSP';d.angle=math.radians(65)
    scene.render.resolution_x=1280;scene.render.resolution_y=720
    render(id+'-game-camera.png')
    scene.render.resolution_x=760;scene.render.resolution_y=700

reset();visibility()
# One shared, accurately scaled gameplay-camera lineup with a 1.8m height reference.
for x,(id,root) in zip((3.4,0,-3.4),models.items()):
    size={'flying-star':2.4,'energy-cube':1.5,'star-slime':1.8}[id]
    root.scale=(size,)*3;root.location=(x,-4,.25 if id=='flying-star' else 0);root.rotation_euler.z=math.pi
scene.render.resolution_x=1600;scene.render.resolution_y=900
camera.location=(.55,6*math.cos(pitch)-.25*math.sin(pitch),1.25+.25*math.cos(pitch)+6*math.sin(pitch));camera.rotation_euler=Vector((0,-math.cos(pitch),-math.sin(pitch))).to_track_quat('-Z','Y').to_euler();d.angle=math.radians(65)
render('game-camera-lineup.png')

# Phase-pose loops: 1 s idle, 1 s anticipation, 0.2 s release, 0.8 s recovery.
scene.render.resolution_x=560;scene.render.resolution_y=490;scene.cycles.samples=12
animation_stats={}
for id,root in ([] if QUICK else models.items()):
    reset();visibility(id);aim((1.9,-2.8,1.7),(0,0,.30 if id=='star-slime' else .48),1.38)
    frame_dir=PRE/(id+'-frames');frame_dir.mkdir(exist_ok=True)
    for frame in range(36):
        t=frame/12;charge=0 if t<1 else min(1,(t-1)/.9) if t<1.9 else 0;kick=max(0,1-(t-1.9)*3.5) if t>=1.9 else 0
        if id=='flying-star':
            root.location.z=.022*math.sin(t*1.7)+.018*charge
            root.rotation_euler=(Quaternion((1,0,0),math.radians(math.sin(t*1.1)*2+kick*6))@Quaternion((0,1,0),math.radians(-math.sin(t*.8)*2))).to_euler()
            for o in root.children:
                if o.name.startswith('Ray_'):
                    index=int(o.name.split('_')[1].split('.')[0]);axis=(Vector(o['neutral'])-Vector((0,0,.505))).cross(Vector((0,-1,0))).normalized()
                    o.rotation_euler=Quaternion(axis,math.radians(math.sin(t*1.8-index*.75)*2.4-charge*5.5+kick*8)).to_euler();o.location.y=o['neutral'][1]+charge*.009-kick*.011
        elif id=='energy-cube':
            root.rotation_euler.x=math.radians(-charge*5+kick*6)
            for o in root.children:
                if o.name.startswith('Plate_'):
                    neutral=Vector(o['neutral']);out=(neutral-Vector((0,0,.5))).normalized();o.location=neutral+out*(.0012*math.sin(t*1.2)+charge*.012-kick*.004)
        else:
            breath=math.sin(t*1.55)*.016;root.scale=(1+charge*.09+kick*.13-breath,1+charge*.075+kick*.11,1-charge*.23-kick*.2+breath)
        render(id+'-frames/%03d.png'%frame)
    animation_stats[id]={'frames':36,'fps':12,'duration_seconds':3,'poses':'idle / anticipation / release / recovery'}
reset();visibility();bpy.ops.wm.save_as_mainfile(filepath=str(SRC/'CemeteryEnemyPreview-v2.blend'))
(PRE/'verification.json').write_text(json.dumps({'blend_reopened':True,'fbx_roundtrip_all_three':True,'native_game_meshes_rendered':True,'game_camera':{'vertical_fov':65,'pitch':22,'offset':[.55,.25,-6],'enemy_distance_from_player':3},'normal_studio_lighting':True,'bloom':False,'animations':animation_stats,'unity_launched':False},indent=2),encoding='utf8')
print('CEMETERY VERIFIED',flush=True)
