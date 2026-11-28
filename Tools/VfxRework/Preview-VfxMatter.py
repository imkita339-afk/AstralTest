"""Blender review of the SAME Shapes.json used by Unity and corresponding phase poses.
This is an explicitly labelled material/geometry study, never a game capture.
It writes only this VFX report's review directory, and never starts Unity.
"""
import bpy, math, json, sys
from pathlib import Path
from mathutils import Vector

ROOT=Path(__file__).resolve().parents[2]
OUT=ROOT/'Docs/Reports/2026-11-24/VfxRework/Preview'
OUT.mkdir(parents=True,exist_ok=True)
QUICK='--stills' in sys.argv
MARS_ONLY='--mars-only' in sys.argv
lib=json.loads((ROOT/'Assets/Astral/Resources/PlanetVfxV2/Shapes.json').read_text())
bpy.ops.object.select_all(action='SELECT');bpy.ops.object.delete(use_global=False)
scene=bpy.context.scene
scene.render.engine='CYCLES';scene.cycles.samples=16
try:
    prefs=bpy.context.preferences.addons['cycles'].preferences;prefs.compute_device_type='OPTIX';prefs.get_devices()
    for device in prefs.devices:device.use=device.type=='OPTIX'
    if any(device.use for device in prefs.devices):scene.cycles.device='GPU'
except Exception: pass
scene.render.resolution_x=800;scene.render.resolution_y=600;scene.render.resolution_percentage=100
scene.render.image_settings.file_format='PNG';scene.render.film_transparent=False
scene.view_settings.view_transform='AgX'
scene.world.use_nodes=True
scene.world.node_tree.nodes['Background'].inputs[0].default_value=(.18,.20,.27,1)
scene.world.node_tree.nodes['Background'].inputs[1].default_value=.35

def cv(p):return (p[0],-p[2],p[1])
def plain(name,color,metal=0,rough=.6,emission=0):
    m=bpy.data.materials.new(name);m.use_nodes=True;b=m.node_tree.nodes.get('Principled BSDF')
    b.inputs['Base Color'].default_value=(*color,1);b.inputs['Roughness'].default_value=rough;b.inputs['Metallic'].default_value=metal
    b.inputs['Emission Color'].default_value=(*color,1);b.inputs['Emission Strength'].default_value=emission
    return m
materials={
 'mineral':plain('Charcoal mineral',(.10,.062,.084),.15,.6),
 'bevel':plain('Silver bevel',(.47,.51,.57),.62,.3),
 'bronze':plain('Oxidized bronze',(.30,.18,.105),.7,.48),
 'ember':plain('Narrow ember inlay',(.96,.31,.095),0,.45,1.8),
 'ice':plain('Cold faceted matter',(.42,.64,.84),.12,.28,.17),
 'water':plain('Water droplets',(.46,.76,.93),.10,.25,.18),
 'earth':plain('Earth comet',(.48,.88,.77),.15,.35,.48),
 'ash':plain('Violet ash',(.22,.13,.28),.1,.8),
 'fear':plain('Fear mineral',(.35,.14,.29),.1,.5,.16),
}
def flow_material(name,color,mode=0):
    m=bpy.data.materials.new(name);m.use_nodes=True
    n=m.node_tree.nodes;l=m.node_tree.links;n.clear()
    out=n.new('ShaderNodeOutputMaterial');mix=n.new('ShaderNodeMixShader');transparent=n.new('ShaderNodeBsdfTransparent');em=n.new('ShaderNodeEmission')
    em.inputs['Color'].default_value=(*color,1);em.inputs['Strength'].default_value=.8
    tex=n.new('ShaderNodeTexCoord');sep=n.new('ShaderNodeSeparateXYZ');l.new(tex.outputs['UV'],sep.inputs[0])
    sub=n.new('ShaderNodeMath');sub.operation='SUBTRACT';sub.inputs[1].default_value=.5;l.new(sep.outputs['Y'],sub.inputs[0])
    absolute=n.new('ShaderNodeMath');absolute.operation='ABSOLUTE';l.new(sub.outputs[0],absolute.inputs[0])
    mul=n.new('ShaderNodeMath');mul.operation='MULTIPLY';mul.inputs[1].default_value=-2;l.new(absolute.outputs[0],mul.inputs[0])
    add=n.new('ShaderNodeMath');add.operation='ADD';add.inputs[1].default_value=1;l.new(mul.outputs[0],add.inputs[0])
    noise=n.new('ShaderNodeTexNoise');noise.inputs['Scale'].default_value=9;noise.inputs['Detail'].default_value=2;l.new(tex.outputs['UV'],noise.inputs['Vector'])
    a=n.new('ShaderNodeMath');a.operation='MULTIPLY';l.new(add.outputs[0],a.inputs[0]);l.new(noise.outputs['Fac'],a.inputs[1])
    gain=n.new('ShaderNodeMath');gain.operation='MULTIPLY';gain.inputs[1].default_value=.72 if mode==0 else 1;l.new(a.outputs[0],gain.inputs[0])
    l.new(gain.outputs[0],mix.inputs[0]);l.new(transparent.outputs[0],mix.inputs[1]);l.new(em.outputs[0],mix.inputs[2]);l.new(mix.outputs[0],out.inputs['Surface'])
    return m
flows={
 'ember':flow_material('Molten seam',(.96,.43,.27),1),
 'dark':flow_material('Ground recess',(.035,.019,.027)),
 'moon':flow_material('Cold vapor',(.73,.81,1),1),
 'cloud':flow_material('Pluto folded vapor',(.50,.30,.66)),
 'water':flow_material('Neptune crest',(.36,.68,.96),1),
 'earth':flow_material('Earth comet mantle',(.43,.89,.72),1),
 'fear':flow_material('Fear torn mantle',(.83,.51,.62),1),
}

meshes={}
for shape in lib['shapes']:
    parts=[]
    for part in shape['parts']:
        verts=[cv((v['x'],v['y'],v['z'])) for v in part['vertices']]
        faces=[part['triangles'][i:i+3] for i in range(0,len(part['triangles']),3)]
        mesh=bpy.data.meshes.new(shape['id']+'/'+part['name']);mesh.from_pydata(verts,[],faces);mesh.update()
        layer=mesh.uv_layers.new(name='UVMap')
        for poly in mesh.polygons:
            for loop in poly.loop_indices:
                uv=part['uv'][mesh.loops[loop].vertex_index];layer.data[loop].uv=(uv['x'],uv['y'])
        parts.append((part['name'],mesh))
    meshes[shape['id']]=parts

actors=[]
def clear():
    for o in actors:
        mesh=o.data if o.type=='MESH' and o.get('dynamic') else None
        bpy.data.objects.remove(o,do_unlink=True)
        if mesh and mesh.users==0:bpy.data.meshes.remove(mesh)
    actors.clear()
def shape(id,p=(0,0,0),scale=1,turn=0,override=None,tilt=0):
    for name,mesh in meshes[id]:
        o=bpy.data.objects.new(id+'/'+name,mesh);scene.collection.objects.link(o);actors.append(o)
        o.location=cv(p);o.scale=(scale,scale,scale) if isinstance(scale,(int,float)) else cvscale(scale)
        o.rotation_euler=(math.radians(tilt),0,turn)
        if len(mesh.materials)==0:mesh.materials.append(materials.get(name,materials['mineral']))
        o.material_slots[0].link='OBJECT';o.material_slots[0].material=materials[override or name]
def cvscale(s):return (s[0],s[2],s[1])
def strip(name,points,widths,material):
    verts=[];uv=[]
    for i,(p,w) in enumerate(zip(points,widths)):
        verts.extend([cv(tuple(p[k]-w[k] for k in range(3))),cv(tuple(p[k]+w[k] for k in range(3)))])
        uv.extend([(i/(len(points)-1),0),(i/(len(points)-1),1)])
    faces=[(i*2,i*2+1,i*2+3,i*2+2) for i in range(len(points)-1)]
    mesh=bpy.data.meshes.new(name);mesh.from_pydata(verts,[],faces);mesh.update();layer=mesh.uv_layers.new(name='UVMap')
    for poly in mesh.polygons:
        for loop in poly.loop_indices:layer.data[loop].uv=uv[mesh.loops[loop].vertex_index]
    o=bpy.data.objects.new(name,mesh);scene.collection.objects.link(o);mesh.materials.append(flows[material]);o['dynamic']=True;actors.append(o)
    return o
def ring(radius,width,material,lift=.04):
    points=[];widths=[]
    for j in range(65):
        a=j/64*math.tau;points.append((math.cos(a)*(radius-width/2),lift,math.sin(a)*(radius-width/2)));widths.append((math.cos(a)*width/2,0,math.sin(a)*width/2))
    return strip('Area surface',points,widths,material)
def arc(radius,start,sweep,width,lift,material):
    pts=[];ws=[]
    for j in range(33):
        t=j/32;a=start+t*sweep;e=max(0,math.sin(t*math.pi))**.7
        pts.append((math.cos(a)*radius,lift,math.sin(a)*radius));ws.append((math.cos(a)*width/2*e,0,math.sin(a)*width/2*e))
    strip('Material arc',pts,ws,material)

floor_material=plain('Neutral review floor',(.12,.135,.17),0,.85)
bpy.ops.mesh.primitive_plane_add(size=200,location=(0,0,-.035));floor=bpy.context.object;floor.data.materials.append(floor_material)
def area(name,point,power,size,color):
    d=bpy.data.lights.new(name,'AREA');d.energy=power;d.shape='DISK';d.size=size;d.color=color
    o=bpy.data.objects.new(name,d);scene.collection.objects.link(o);o.location=point;o.rotation_euler=(Vector((0,0,.5))-o.location).to_track_quat('-Z','Y').to_euler()
area('Neutral large key',(-3,-4,6),450,5,(1,.92,.83));area('Cool fill',(4,-1,3),240,4,(.74,.85,1));area('Separation',(0,5,5),400,4,(.78,.77,1))
camdata=bpy.data.cameras.new('Review camera');cam=bpy.data.objects.new('Review camera',camdata);scene.collection.objects.link(cam);scene.camera=cam
def camera(point=(4.5,-6.5,5.5),target=(0,0,.7),ortho=6.8):
    cam.location=point;cam.rotation_euler=(Vector(target)-cam.location).to_track_quat('-Z','Y').to_euler();camdata.type='ORTHO';camdata.ortho_scale=ortho
camera()
def render(name):
    scene.render.filepath=str(OUT/name);bpy.ops.render.render(write_still=True);print('VFX PREVIEW',name,flush=True)

def mars(age,reduced=False):
    clear();radius=1.8;warning=min(1,age);t=age-1
    if age>2.2:return
    if t<.4:ring(radius,.18,'dark');ring(radius,.075,'ember',.052)
    roots=[]
    for i in range(7):
        a=i*2.399963;r=0 if i==0 else radius*.74*math.sqrt(i/6);roots.append((math.cos(a)*r,.035,math.sin(a)*r))
    for i in range(14):
        root=roots[i//2];a=i*2.399963+.4;axis=(math.cos(a),0,math.sin(a));side=(-math.sin(a),0,math.cos(a));growth=1 if t>=0 or reduced else .35+.65*warning
        pts=[];ws=[];hot=[]
        for j in range(17):
            s=j/16;e=math.sin(s*math.pi)
            p=[root[k]+axis[k]*(s-.4)*radius*.55*growth+side[k]*math.sin(s*19+i*7)*.045 for k in range(3)];p[1]=.035
            pts.append(tuple(p));ws.append(tuple(n*.10*e for n in side));hot.append(tuple(n*.025*e for n in side))
        strip('Recess',pts,ws,'dark')
        if t<.8:strip('Molten split',[(p[0],p[1]+.012,p[2]) for p in pts],hot,'ember')
    if t<0:return
    rise=1 if reduced else 1-(1-min(1,t/.095))**3 if t<.74 else 1-(1-(1-min(1,(t-.74)/.4))**3)
    for i,p in enumerate(roots):
        scale=.91+.19*abs(math.sin(i*4.7));pos=(p[0],p[1]-2.35*scale*(1-rise),p[2]);shape('mars-lance',pos,scale,i*2.399963,tilt=math.sin(i*4)*6)
        if t<.65 and not reduced:
            a=i*2.399963;e=1-(1-min(1,t/.65))**3
            shape('mineral-chip',(p[0]+math.cos(a)*.6*e,p[1]+max(0,.8*t-1.3*t*t),p[2]+math.sin(a)*.6*e),.45,i*.5,override='mineral')

def moon(age):
    clear();radius=3;enter=1-(1-min(1,age/.22))**3
    ring(radius,.24,'dark');ring(radius,.07,'moon',.08)
    for i in range(18):
        a=i*math.tau/18;s=(.65+.35*math.sin(i*1.7)**2)*enter
        shape('frost-shard',(math.cos(a)*radius*.87,.025,math.sin(a)*radius*.87),(.8*s,1.2*s,.7*s),a,override='ice',tilt=18)
    for i in range(5):arc(radius*(.76+i*.025),i*1.27,1,.24,.08+(1-enter)*.65,'moon')

def wave(t):
    clear();radius=2.2;r=max(.08,radius*(1-(1-t)**3));ring(radius,.18,'dark')
    pts=[];ws=[]
    for j in range(65):
        a=j/64*math.tau;crest=.25+.08*math.sin(a*7+t*4);rad=(math.cos(a),0,math.sin(a))
        pts.append((rad[0]*max(0,r-.12),crest,rad[2]*max(0,r-.12)));ws.append((rad[0]*.10,crest*.7,rad[2]*.10))
    strip('Water crest',pts,ws,'water')
    for i in range(5):arc(r*(.65+i*.06),i*1.35,1,.16,.12+i*.025,'water')
    for i in range(10):
        a=i*2.399;shape('frost-shard',(math.cos(a)*r*.85,.15+math.sin(t*math.pi)*(.4+i%3*.16),math.sin(a)*r*.85),(.21,.4,.2),a,override='water',tilt=35)

def pluto(age):
    clear();r=2;ring(r,.25,'dark');ring(r,.055,'cloud',.09)
    for i in range(5):
        pts=[];ws=[]
        for j in range(33):
            s=j/32;a=i*1.39+s*1.7+age*(.09 if i%2==0 else -.06);radius=r*(.3+i*.105)
            pts.append((math.cos(a)*radius,.15+math.sin(s*math.pi)*.32,math.sin(a)*radius));ws.append((0,.19*math.sin(s*math.pi),0))
        strip('Low rolled vapor',pts,ws,'cloud')
    for i in range(10):
        a=i*2.399+age*.03;radius=r*(.3+.04*i)
        shape('mineral-chip',(math.cos(a)*radius,.08+(age*.07+i*.16)%.4,math.sin(a)*radius),.13,a,override='ash')

# Geometry/material proof before the animation. No glow postprocess is used here.
clear();camera((3,-4,2.8),(0,0,1.05),3.2);shape('mars-lance');render('lance-material-neutral.png')
camera()
for name,fn in [('Mars-prepare',lambda:mars(.78)),('Mars-action',lambda:mars(1.18)),('Mars-fade',lambda:mars(2.02)),('Mars-reduced',lambda:mars(1.2,True)),('Moon',lambda:moon(.4)),('Neptune',lambda:wave(.42)),('Pluto',lambda:pluto(1.2))]:
    fn();render(name+'.png')
if not QUICK:
    jobs=[('Mars',30,1/12,mars)] if MARS_ONLY else [('Mars',36,1/15,mars),('Moon',24,1/12,moon),('Pluto',36,1/10,pluto)]
    for id,count,step,fn in jobs:
        (OUT/(id+'-frames')).mkdir(exist_ok=True)
        for frame in range(count):fn(frame*step);render(id+'-frames/frame-'+str(frame).zfill(3)+'.png')
clear();camera((3,-4,2.8),(0,0,1.05),3.2);shape('mars-lance')
bpy.ops.wm.save_as_mainfile(filepath=str(OUT/'VfxMatter-review.blend'))
(OUT/'provenance.json').write_text(json.dumps({'type':'Blender native geometry review, not Unity gameplay','meshSource':'Assets/Astral/Resources/PlanetVfxV2/Shapes.json','script':'Tools/VfxRework/Preview-VfxMatter.py','materialCaveat':'Blender node approximation of Unity matter shaders; cloud sheet and postprocessing must be viewed in the integrated player','frames':'Mars 0..2.33s, Moon 0..1.92s, Pluto 0..3.5s'},indent=2),encoding='utf-8')
print('VFX PREVIEW COMPLETE',flush=True)
