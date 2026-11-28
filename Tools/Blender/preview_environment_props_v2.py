"""Neutral previews reconstructed from shipped game geometry and material maps.

These are Blender validation renders, explicitly NOT Unity gameplay captures.
--quick renders the three principal reference comparisons; default renders all 13.
"""
import bpy, json, math, sys
from pathlib import Path
from mathutils import Vector
from bpy_extras.object_utils import world_to_camera_view

ROOT=Path(__file__).resolve().parents[2]
ART=ROOT/'Assets/Astral/Art/Environment/Props-v2'
SRC=ROOT/'Docs/Models/EnvironmentProps-v2'
OUT=ROOT/'Docs/Previews/EnvironmentProps-v2'
OUT.mkdir(parents=True,exist_ok=True)
bpy.ops.wm.open_mainfile(filepath=str(SRC/'EnvironmentProps-v2.blend'))
scene=bpy.context.scene
for col in scene.collection.children:col.hide_render=True
scene.render.engine='CYCLES';scene.cycles.samples=20;scene.cycles.use_denoising=True
try:
    prefs=bpy.context.preferences.addons['cycles'].preferences;prefs.compute_device_type='OPTIX';prefs.get_devices()
    for device in prefs.devices:device.use=device.type=='OPTIX'
    if any(device.use for device in prefs.devices):scene.cycles.device='GPU'
except Exception:pass
scene.view_settings.view_transform='AgX'
scene.world.use_nodes=True
scene.world.node_tree.nodes['Background'].inputs['Color'].default_value=(.35,.39,.45,1)
scene.world.node_tree.nodes['Background'].inputs['Strength'].default_value=.55
scene.render.resolution_x=960;scene.render.resolution_y=800;scene.render.resolution_percentage=100
scene.render.image_settings.file_format='PNG';scene.render.film_transparent=False
# No compositor bloom, no particle systems, emission disabled for form assessment.
for m in bpy.data.materials:
    if m.use_nodes:
        bs=m.node_tree.nodes.get('Principled BSDF')
        if bs:bs.inputs['Emission Strength'].default_value=0


def plain(name,color):
    mat=bpy.data.materials.new(name);mat.use_nodes=True
    mat.node_tree.nodes['Principled BSDF'].inputs['Base Color'].default_value=(*color,1)
    mat.node_tree.nodes['Principled BSDF'].inputs['Roughness'].default_value=.78
    return mat


floor_mat=plain('Neutral validation ground',(.24,.26,.29))
clay_mat=plain('Geometry comparison clay',(.42,.45,.49))
bpy.ops.mesh.primitive_plane_add(size=250,location=(0,0,-.025));floor=bpy.context.object;floor.data.materials.append(floor_mat)
for collection in list(floor.users_collection):collection.objects.unlink(floor)
scene.collection.objects.link(floor)
floor.name='Preview ground / not exported'


def area(name,p,power,size):
    data=bpy.data.lights.new(name,'AREA');data.energy=power;data.shape='DISK';data.size=size
    ob=bpy.data.objects.new(name,data);scene.collection.objects.link(ob);ob.location=p
    ob.rotation_euler=(Vector((0,0,2))-ob.location).to_track_quat('-Z','Y').to_euler()
    return ob


area('Neutral large key',(4,-6,12),1800,9)
area('Neutral fill',(-6,-2,7),850,8)
area('Neutral separation',(2,7,10),1400,7)
camdata=bpy.data.cameras.new('Validation camera');camera=bpy.data.objects.new('Validation camera',camdata)
scene.collection.objects.link(camera);scene.camera=camera
manifest=json.loads((ART/'manifest.json').read_text());models={};info={}


def cv(v):return (v[0],-v[2],v[1])


for family in manifest['families']:
    id=family['id'];data=json.loads((ART/'Models'/(id+'.mesh.json')).read_text());info[id]=data
    root=bpy.data.objects.new(id+' / native mesh preview',None);scene.collection.objects.link(root)
    for part in data['parts']:
        vertices=[cv(v) for v in part['positions']]
        # The coordinate map is a proper rotation (det +1). Do not undo native
        # winding in previews: that previously hid the GPU culling defect.
        faces=[tuple(part['indices'][i+k] for k in (0,1,2)) for i in range(0,len(part['indices']),3)]
        mesh=bpy.data.meshes.new(part['name']);mesh.from_pydata(vertices,[],faces);mesh.validate(clean_customdata=False);mesh.update(calc_edges=True)
        uv=mesh.uv_layers.new(name='SurfaceMeters')
        for face in mesh.polygons:
            face.use_smooth=True
            for li in face.loop_indices:uv.data[li].uv=part['uv'][mesh.loops[li].vertex_index]
        print('LOADING NATIVE PART',id,part['name'],len(vertices),len(faces),flush=True)
        mesh.normals_split_custom_set_from_vertices([cv(n) for n in part['normals']])
        ob=bpy.data.objects.new(part['name'],mesh);scene.collection.objects.link(ob);ob.parent=root
        ob.data.materials.append(bpy.data.materials[part['material']])
    models[id]=root


def visibility(only):
    for id,root in models.items():
        root.location=(0,0,0);root.rotation_euler=(0,0,0)
        for ob in root.children:ob.hide_render=id!=only


def aim(location,target,span):
    camera.location=location;camera.rotation_euler=(Vector(target)-camera.location).to_track_quat('-Z','Y').to_euler()
    camdata.type='ORTHO';camdata.ortho_scale=span;camdata.clip_end=400


def fit_current(id,margin=1.14):
    # Fit actual corners after camera rotation: ortho_scale is horizontal for AUTO.
    bpy.context.view_layer.update();points=[]
    inverse=camera.matrix_world.inverted()
    for ob in models[id].children:
        points.extend(inverse@(ob.matrix_world@Vector(corner)) for corner in ob.bound_box)
    lo=[min(p[k] for p in points) for k in range(2)];hi=[max(p[k] for p in points) for k in range(2)]
    local_offset=Vector(((lo[0]+hi[0])*.5,(lo[1]+hi[1])*.5,0))
    camera.location+=camera.rotation_euler.to_quaternion()@local_offset
    camdata.sensor_fit='HORIZONTAL';camdata.ortho_scale=max(hi[0]-lo[0],(hi[1]-lo[1])*1.2)*margin


def render(name,width=960,height=800):
    scene.render.resolution_x=width;scene.render.resolution_y=height;scene.render.filepath=str(OUT/name)
    bpy.ops.render.render(write_still=True);print('ENVIRONMENT PREVIEW',name,flush=True)


quick='--quick' in sys.argv
game_only='--game-only' in sys.argv
game_depths={}
selected=None
if '--families' in sys.argv:selected=sys.argv[sys.argv.index('--families')+1].split(',')
ids=selected if selected else (['Sarcophagus','GiantMushroom','BrokenDuct'] if quick else list(models))
for id in ids:
    visibility(id);w,d,h=info[id]['dimensions_blender'];target=(0,0,h*.43)
    # Initial estimate; fit_current solves the projected ortho frame explicitly.
    span=max(h*1.23,w*1.00,d*.98)+.3
    camera_height=h*.52 if id=='GiantMushroom' else target[2]+math.hypot(w*1.15,d*1.6)*.48
    if not game_only:
        aim((w*1.15,-d*1.6,camera_height),target,span);fit_current(id)
        render(id+'-three-quarter.png')
    if not quick and not game_only:
        aim((0,-max(w,h)*3,h*.5),(0,0,h*.5),1);fit_current(id);render(id+'-front.png')
        aim((max(d,h)*3,0,h*.5),(0,0,h*.5),1);fit_current(id);render(id+'-side.png')
        if id in ('StellarRemnant','CrystalCluster','Sarcophagus','ScrapHeap'):
            aim((0,0,max(w,d)*3),(0,0,0),1);fit_current(id);render(id+'-top.png')
        if id in ('GiantMushroom','MushroomCluster','MyceliumRock'):
            aim((w*.9,-d*1.3,h*.26),(0,0,h*.58),1);fit_current(id)
            floor.hide_render=True;render(id+'-underside.png');floor.hide_render=False
    if not quick:
        # Precisely reproduce OrbitCamera's default transform/FOV. Subject is placed
        # at a documented distance to fit tall props, without changing the camera.
        pitch=math.radians(22);camdata.type='PERSP';camdata.sensor_fit='VERTICAL';camdata.sensor_height=36
        camdata.lens=36/(2*math.tan(math.radians(65)*.5))
        camera.location=(.55,6*math.cos(pitch)-.25*math.sin(pitch),1.25+.25*math.cos(pitch)+6*math.sin(pitch))
        camera.rotation_euler=Vector((0,-math.cos(pitch),-math.sin(pitch))).to_track_quat('-Z','Y').to_euler()
        scene.render.resolution_x=1280;scene.render.resolution_y=720
        depth=max(4,h*2.2);models[id].rotation_euler.z=math.pi
        for attempt in range(40):
            models[id].location=(0,-depth,0);bpy.context.view_layer.update()
            points=[world_to_camera_view(scene,camera,ob.matrix_world@Vector(corner)) for ob in models[id].children for corner in ob.bound_box]
            if all(.04<p.x<.96 and .04<p.y<.96 and p.z>0 for p in points):break
            depth*=1.10
        else:raise RuntimeError('Could not fit OrbitCamera proof '+id)
        game_depths[id]=depth
        render(id+'-game-camera-blender.png',1280,720)

# Three honest old/new geometry pairs use the exact same camera, clay and lights.
if not quick and not selected and not game_only:
    for id in ('Sarcophagus','StellarRemnant','GiantMushroom','BrokenDuct','WasteTank','ScrapHeap'):
        visibility(id);w,d,h=info[id]['dimensions_blender'];span=max(h*1.23,w,d*.98)+.3
        ch=h*.52 if id=='GiantMushroom' else h*.43+math.hypot(w*1.15,d*1.6)*.48
        aim((w*1.15,-d*1.6,ch),(0,0,h*.43),span);fit_current(id)
        old_materials=[]
        for ob in models[id].children:
            old_materials.append((ob,list(ob.data.materials)));ob.data.materials.clear();ob.data.materials.append(clay_mat)
        render(id+'-after-clay.png')
        for ob,mats in old_materials:
            ob.data.materials.clear()
            for mat in mats:ob.data.materials.append(mat)
        visibility(None);before=set(bpy.data.objects)
        bpy.ops.import_scene.fbx(filepath=str(ROOT/'Assets/Astral/Art/Environment/Models'/(id+'.fbx')))
        imported=set(bpy.data.objects)-before
        for ob in imported:
            for collection in list(ob.users_collection):collection.objects.unlink(ob)
            scene.collection.objects.link(ob)
            if ob.type=='MESH':ob.data.materials.clear();ob.data.materials.append(clay_mat)
        render(id+'-before-clay.png')
        for ob in imported:bpy.data.objects.remove(ob,do_unlink=True)
if not quick:
    visibility(None)
    bpy.ops.wm.save_as_mainfile(filepath=str(SRC/'EnvironmentProps-v2-Preview.blend'))
    proof={'source':'actual exported native geometry and shared runtime texture maps',
           'renderer':'Blender Cycles, neutral studio, no emission/bloom/particles',
           'unity_gameplay_capture':False,'camera':{'pitch':22,'vertical_fov':65,'offset_unity':[.55,.25,-6],'pivot_height':1.25,
             'subject_depth_blender':game_depths,'subject_bounds_inside_frame_with_margin':True},
           'families_rendered':list(models),'views':['three-quarter','front','side','game-camera-blender'],
           'legacy_vs_new_clay':['Sarcophagus','StellarRemnant','GiantMushroom','BrokenDuct','WasteTank','ScrapHeap']}
    (OUT/'render-verification.json').write_text(json.dumps(proof,indent=2)+'\n')
print('ENVIRONMENT V2 PREVIEWS COMPLETE',flush=True)
