"""Sculpted reference-based rework. Blender 5.3; NEVER starts Unity.

v1 is explicitly rejected. This version changes geometry, topology, plate layout,
volume, UVs and PBR materials; no gameplay/collider assets are edited.
"""
import bpy, bmesh, math, random, json, os, sys, tempfile
from pathlib import Path
from mathutils import Vector, noise
from mathutils.bvhtree import BVHTree
sys.path.insert(0,str(Path(__file__).resolve().parent))
from fix_cemetery_winding_v2 import align_part,WINDING_REVISION
sys.path.insert(0,str(Path(tempfile.gettempdir())/'AstralBlenderV2Deps'))
import numpy as np
from skimage.measure import marching_cubes

ROOT=Path(__file__).resolve().parents[2]
ART=ROOT/'Assets/Astral/Art/Enemies/Cemetery/v2'
SRC=ROOT/'Docs/Models/CemeteryEnemies/Rework-v2'
PRE=ROOT/'Docs/Previews/CemeteryEnemies/Rework-v2'
for d in (ART,SRC,PRE):d.mkdir(parents=True,exist_ok=True)
bpy.ops.object.select_all(action='SELECT');bpy.ops.object.delete(use_global=False)
random.seed(24112402)
scene=bpy.context.scene;scene.render.engine='CYCLES';scene.cycles.samples=16
scene.render.bake.margin=12
try:
    prefs=bpy.context.preferences.addons['cycles'].preferences;prefs.compute_device_type='OPTIX';prefs.get_devices()
    for device in prefs.devices:device.use=device.type=='OPTIX'
    if any(d.use for d in prefs.devices):scene.cycles.device='GPU'
except Exception:pass
scene.view_settings.view_transform='AgX'
current=None;PIVOTS={};M={}

def node(m,t,name=None):
    n=m.node_tree.nodes.new(t)
    if name:n.label=name
    return n
def link(m,a,b):m.node_tree.links.new(a,b)
def ramp(m,source,stops):
    r=node(m,'ShaderNodeValToRGB')
    for e in list(r.color_ramp.elements)[2:]:r.color_ramp.elements.remove(e)
    for i,(p,c) in enumerate(stops):
        e=r.color_ramp.elements[i] if i<2 else r.color_ramp.elements.new(p)
        e.position=p;e.color=(*c,1)
    link(m,source,r.inputs[0]);return r.outputs[0]
def mathnode(m,op,a,b):
    n=node(m,'ShaderNodeMath');n.operation=op
    for s,v in zip(n.inputs,(a,b)):
        if isinstance(v,(int,float)):s.default_value=v
        else:link(m,v,s)
    return n.outputs[0]
def color_mix(m,factor,a,b):
    n=node(m,'ShaderNodeMixRGB')
    if isinstance(factor,(int,float)):n.inputs[0].default_value=factor
    else:link(m,factor,n.inputs[0])
    for s,v in zip((n.inputs[1],n.inputs[2]),(a,b)):
        if isinstance(v,tuple):s.default_value=(*v,1)
        else:link(m,v,s)
    return n.outputs[0]
def base_material(name,color,rough=.4,emission=0):
    m=bpy.data.materials.new(name);m.use_nodes=True;m.diffuse_color=(*color,1)
    bs=m.node_tree.nodes.get('Principled BSDF');bs.inputs['Base Color'].default_value=(*color,1)
    bs.inputs['Roughness'].default_value=rough;bs.inputs['Emission Color'].default_value=(*color,1)
    bs.inputs['Emission Strength'].default_value=emission
    M[name]=m;return m,bs

def nebula(name,slime=False):
    m,bs=base_material(name,(.23,.065,.43),.27 if slime else .36)
    bs.inputs['Coat Weight'].default_value=.12 if slime else .16
    coord=node(m,'ShaderNodeTexCoord');tex=node(m,'ShaderNodeTexNoise')
    tex.inputs['Scale'].default_value=6 if slime else 9;tex.inputs['Detail'].default_value=5 if slime else 4
    tex.inputs['Roughness'].default_value=.66 if slime else .72;tex.inputs['Distortion'].default_value=.32 if slime else 1.3
    link(m,coord.outputs['Object'],tex.inputs['Vector'])
    palette=[(.18,(.014,.004,.037)),(.80,(.20,.040,.37)),(.45,(.055,.010,.13)),(.64,(.115,.022,.245))] if slime else [(.18,(.025,.007,.065)),(.78,(.48,.15,.69)),(.45,(.12,.025,.26)),(.61,(.29,.07,.49))]
    colors=ramp(m,tex.outputs['Fac'],palette)
    speck=node(m,'ShaderNodeTexVoronoi');speck.inputs['Scale'].default_value=127
    link(m,coord.outputs['Object'],speck.inputs['Vector'])
    stars=mathnode(m,'LESS_THAN',speck.outputs['Distance'],.065 if slime else .075)
    base=color_mix(m,stars,colors,(.77,.55,.9))
    link(m,base,bs.inputs['Base Color'])
    fine=node(m,'ShaderNodeTexNoise');fine.inputs['Scale'].default_value=52;fine.inputs['Detail'].default_value=3
    link(m,coord.outputs['Object'],fine.inputs['Vector'])
    bump=node(m,'ShaderNodeBump');bump.inputs['Strength'].default_value=.14 if slime else .22;bump.inputs['Distance'].default_value=.0014 if slime else .003
    link(m,fine.outputs['Fac'],bump.inputs['Height']);link(m,bump.outputs[0],bs.inputs['Normal'])
    # Local stellar inclusions, plus a very faint body contribution. Shape is lit
    # by normal lighting; this is not a fullbright surface or a replacement for it.
    emission=color_mix(m,stars,(.007,.0018,.018),(.22,.095,.32))
    if slime:
        distance=node(m,'ShaderNodeVectorMath');distance.operation='DISTANCE';distance.inputs[1].default_value=(-.065,-.292,.164)
        link(m,coord.outputs['Object'],distance.inputs[0])
        fall=node(m,'ShaderNodeMapRange');fall.clamp=True
        fall.inputs['From Min'].default_value=.004;fall.inputs['From Max'].default_value=.082
        fall.inputs['To Min'].default_value=.8;fall.inputs['To Max'].default_value=0
        link(m,distance.outputs['Value'],fall.inputs['Value'])
        # A faint warm spiral under the opaque skin, not a protruding eye/lens.
        relative=node(m,'ShaderNodeVectorMath');relative.operation='SUBTRACT';relative.inputs[1].default_value=(-.065,-.292,.164)
        link(m,coord.outputs['Object'],relative.inputs[0]);separate=node(m,'ShaderNodeSeparateXYZ');link(m,relative.outputs[0],separate.inputs[0])
        angle=mathnode(m,'ARCTAN2',separate.outputs['Z'],separate.outputs['X'])
        radius=mathnode(m,'SQRT',mathnode(m,'ADD',mathnode(m,'MULTIPLY',separate.outputs['X'],separate.outputs['X']),mathnode(m,'MULTIPLY',separate.outputs['Z'],separate.outputs['Z'])),0)
        phase=mathnode(m,'SINE',mathnode(m,'ADD',angle,mathnode(m,'MULTIPLY',radius,180)),0)
        swirl=mathnode(m,'MULTIPLY',mathnode(m,'POWER',mathnode(m,'MAXIMUM',phase,0),3),fall.outputs[0])
        base=color_mix(m,mathnode(m,'MULTIPLY',swirl,.7),base,(.36,.085,.025));link(m,base,bs.inputs['Base Color'])
        emission=color_mix(m,swirl,emission,(.28,.05,.006))
    link(m,emission,bs.inputs['Emission Color']);bs.inputs['Emission Strength'].default_value=1
    return m

nebula('Stellar flesh');nebula('Dying stellar gel',True)
m,bs=base_material('Basalt shell',(.23,.18,.29),.78)
coord=node(m,'ShaderNodeTexCoord');tex=node(m,'ShaderNodeTexNoise');tex.inputs['Scale'].default_value=18;tex.inputs['Detail'].default_value=4
link(m,coord.outputs['Object'],tex.inputs['Vector'])
base=ramp(m,tex.outputs['Fac'],[(.14,(.075,.058,.105)),(.84,(.34,.265,.40)),(.49,(.20,.155,.255))])
warp=node(m,'ShaderNodeVectorMath');warp.operation='SCALE';warp.inputs['Scale'].default_value=.085
link(m,tex.outputs['Color'],warp.inputs[0]);add=node(m,'ShaderNodeVectorMath');add.operation='ADD'
link(m,coord.outputs['Object'],add.inputs[0]);link(m,warp.outputs[0],add.inputs[1])
vor=node(m,'ShaderNodeTexVoronoi');vor.feature='DISTANCE_TO_EDGE';vor.inputs['Scale'].default_value=5.8
link(m,add.outputs[0],vor.inputs['Vector'])
crack=ramp(m,vor.outputs['Distance'],[(.0,(1,1,1)),(.018,(0,0,0)),(.004,(.9,.9,.9))])
color=color_mix(m,crack,base,(.055,.022,.018));link(m,color,bs.inputs['Base Color'])
# Sparse fine thermal cracks are subdued; the real seams are gaps in geometry.
heat=mathnode(m,'MULTIPLY',crack,.17)
em=color_mix(m,heat,(0,0,0),(.85,.22,.028));link(m,em,bs.inputs['Emission Color']);bs.inputs['Emission Strength'].default_value=1
bump=node(m,'ShaderNodeBump');bump.inputs['Strength'].default_value=.52;bump.inputs['Distance'].default_value=.008
height=mathnode(m,'SUBTRACT',mathnode(m,'MULTIPLY',tex.outputs['Fac'],.3),mathnode(m,'MULTIPLY',crack,.65))
link(m,height,bump.inputs['Height']);link(m,bump.outputs[0],bs.inputs['Normal'])
base_material('Cooled interior',(.065,.039,.087),.7)
base_material('Violet crest',(.35,.085,.58),.3,.025)
base_material('Fissure wall',(.16,.028,.025),.65)
base_material('Deep molten amber',(.80,.09,.006),.3,.85)
base_material('Molten amber',(.98,.31,.035),.25,1)
base_material('Hot stellar seed',(1,.76,.27),.23,1)
base_material('Weak buried coal',(.20,.045,.009),.5,.13)

def select_only(o):
    bpy.ops.object.select_all(action='DESELECT');o.select_set(True);bpy.context.view_layer.objects.active=o
def recalc(o):
    bm=bmesh.new();bm.from_mesh(o.data);bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces));bm.to_mesh(o.data);bm.free();o.data.update()
def register(o,name,material,part=None):
    o.name=name;o['part']=part or name
    for c in list(o.users_collection):c.objects.unlink(o)
    current.objects.link(o)
    if material:o.data.materials.append(M[material])
    return o
def mesh(name,verts,faces,material,part=None,smooth=True):
    d=bpy.data.meshes.new(name);d.from_pydata(verts,[],faces);d.update()
    o=bpy.data.objects.new(name,d);current.objects.link(o);o['part']=part or name
    if material:d.materials.append(M[material])
    recalc(o)
    for p in d.polygons:p.use_smooth=smooth
    return o
def sphere(name,p,scale,material,part=None,segments=40,rings=24):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=segments,ring_count=rings,location=p)
    o=bpy.context.object;o.scale=scale;bpy.ops.object.transform_apply(location=False,rotation=False,scale=True)
    for f in o.data.polygons:f.use_smooth=True
    return register(o,name,material,part)
def join_objects(objects,name):
    bpy.ops.object.select_all(action='DESELECT')
    for o in objects:o.select_set(True)
    bpy.context.view_layer.objects.active=objects[0];bpy.ops.object.join();o=bpy.context.object;o.name=name
    bpy.ops.object.transform_apply(location=True,rotation=True,scale=True);return o
def weld_volume(objects,name,part,material,voxel=.006,ratio=.35,smooth=3):
    o=join_objects(objects,name);o.data.remesh_voxel_size=voxel;select_only(o);bpy.ops.object.voxel_remesh()
    mod=o.modifiers.new('Soft welded mass','SMOOTH');mod.factor=.65;mod.iterations=smooth;bpy.ops.object.modifier_apply(modifier=mod.name)
    mod=o.modifiers.new('Game topology','DECIMATE');mod.ratio=ratio;bpy.ops.object.modifier_apply(modifier=mod.name)
    o.data.materials.clear();o.data.materials.append(M[material]);o['part']=part
    for p in o.data.polygons:p.use_smooth=True
    recalc(o);return o
def ribbon(name,sampler,start,end,width,material,part,segments=80):
    verts=[];faces=[]
    for j in range(segments):
        t=start+(end-start)*j/(segments-1);w=width(t)
        for side in (-1,1):verts.append(tuple(sampler(t,side*w)))
    for j in range(segments-1):faces.append((j*2,j*2+1,j*2+3,j*2+2))
    o=mesh(name,verts,faces,material,part)
    if sum(f.normal.y for f in o.data.polygons)>0:
        bm=bmesh.new();bm.from_mesh(o.data);bmesh.ops.reverse_faces(bm,faces=list(bm.faces));bm.to_mesh(o.data);bm.free()
    return o
def tube(name,points,radii,material,part,sections=8):
    verts=[];faces=[]
    for j,p in enumerate(points):
        tan=(Vector(points[min(j+1,len(points)-1)])-Vector(points[max(0,j-1)])).normalized()
        side=tan.cross(Vector((0,1,0))).normalized()
        if side.length<.1:side=tan.cross(Vector((1,0,0))).normalized()
        up=tan.cross(side).normalized();r=radii[j] if isinstance(radii,list) else radii
        for k in range(sections):verts.append(tuple(Vector(p)+r*(side*math.cos(k*math.tau/sections)+up*math.sin(k*math.tau/sections))))
    for j in range(len(points)-1):
        for k in range(sections):faces.append((j*sections+k,j*sections+(k+1)%sections,(j+1)*sections+(k+1)%sections,(j+1)*sections+k))
    faces.extend([tuple(range(sections-1,-1,-1)),tuple((len(points)-1)*sections+k for k in range(sections))])
    return mesh(name,verts,faces,material,part)

def build_star():
    center=Vector((0,0,.505))
    # A fluted organic heart with a blind carved socket, not a round button.
    heart=sphere('Fluted spiral heart',center,(.216,.122,.216),'Stellar flesh','Heart',64,40)
    for v in heart.data.vertices:
        p=v.co;a=math.atan2(p.z,p.x);r=math.hypot(p.x,p.z)
        f=1+.10*math.sin(a*5-r*22)+.035*math.sin(a*9+r*30)
        p.x*=f;p.z*=f;p.y*=1+.09*math.cos(a*5-r*23)
    select_only(heart)
    bpy.ops.mesh.primitive_cylinder_add(vertices=64,radius=.074,depth=.18,location=(.007,-.168,.505),rotation=(math.pi/2,0,0))
    cutter=bpy.context.object;select_only(heart);mod=heart.modifiers.new('Recessed aperture cavity','BOOLEAN');mod.operation='DIFFERENCE';mod.object=cutter
    bpy.ops.object.modifier_apply(modifier=mod.name);bpy.data.objects.remove(cutter,do_unlink=True);recalc(heart)
    # Broad twisted fleshy rays. The curved tips follow the reference's clockwise
    # sweep; cross-sections carry three actual crests, not painted stripes.
    for k in range(5):
        a=math.pi/2+k*math.tau/5;part='Ray_%d'%k;PIVOTS[part]=(.13*math.cos(a+.19),0,.505+.13*math.sin(a+.19))
        def curve(t):
            angle=a+.19-.20*t-.70*t**3;r=.11+.41*t
            return center+Vector((r*math.cos(angle),.012*math.sin(t*math.pi),r*math.sin(angle)))
        def point(t,phi):
            c=curve(t);tangent=(curve(min(1,t+.001))-curve(max(0,t-.001))).normalized()
            side=Vector((-tangent.z,0,tangent.x)).normalized()
            width=.16*max(0,1-t)**.70*math.sin(math.pi*(.12+.88*t))**.60+.0007
            depth=width*(.84+.06*math.sin(t*6))
            fold=1+.19*math.cos(phi*3+t*6.5)+.055*math.cos(phi*5-t*13)
            for branch in range(3):
                path=-math.pi/2+(branch-1)*.54+.17*math.sin(t*19+branch*1.7)+.055*math.sin(t*47)
                delta=(phi-path+math.pi)%math.tau-math.pi
                fold-=.06*math.exp(-(delta/.12)**2)
            return c+side*(math.cos(phi)*width*fold)+Vector((0,math.sin(phi)*depth*fold,0))
        verts=[];faces=[];nr=32;nt=40
        for j in range(nt):
            for q in range(nr):verts.append(tuple(point(j/(nt-1),q*math.tau/nr)))
        for j in range(nt-1):
            for q in range(nr):faces.append((j*nr+q,j*nr+(q+1)%nr,(j+1)*nr+(q+1)%nr,(j+1)*nr+q))
        faces.extend([tuple(range(nr-1,-1,-1)),tuple((nt-1)*nr+q for q in range(nr))])
        ray=mesh('Twisted ray %d'%k,verts,faces,'Stellar flesh',part)
        surface=BVHTree.FromObject(ray,bpy.context.evaluated_depsgraph_get())
        for branch in range(3):
            def path(t,offset,b=branch,lift=.0008):
                angle=-math.pi/2+(b-1)*.54+.17*math.sin(t*19+b*1.7)+.055*math.sin(t*47)
                p=point(t,angle+offset);c=curve(t);direction=(p-c).normalized()
                hit=surface.ray_cast(c,direction,1)[0]
                # Project onto the actual game triangles: analytic grooves may
                # otherwise sink below the tessellated skin and flicker/disappear.
                return (hit if hit is not None else p)+direction*lift
            # The wider red-brown depression and narrow irregular molten centre
            # together read as a branching fissure, not an orange cable.
            end=.88 if branch==1 else .64
            ribbon('Ray fissure wall',lambda t,w:path(t,w,lift=.0003),.04,end,lambda t:.060*(.4+math.sin(t*8)**2),'Fissure wall',part)
            ribbon('Ray molten branching seam',lambda t,w:path(t,w,lift=.0010),.04,end,lambda t:.036*(.2+math.sin(t*12+.4)**2),'Molten amber',part)
        # Raised violet flow line curls out of the heart and into the ray.
        pts=[tuple(point(.05+j*.019,-.45+.12*math.sin(j*.4))) for j in range(40)]
        tube('Raised flowing crest',pts,[.004*math.sin(math.pi*j/39)**.7+.0004 for j in range(40)],'Violet crest',part,8)
    # Five spiralling folds wrap the central mass on BOTH sides; only the front
    # contains a laser aperture. The rear never acquires a second lens.
    for back in (False,True):
        for k in range(5):
            pts=[];radii=[]
            for j in range(44):
                t=j/43;r=.078+.112*t;angle=k*math.tau/5+.96*(1-t)
                f=1+.10*math.sin(angle*5-r*22)+.035*math.sin(angle*9+r*30)
                y=math.sqrt(max(.0001,1-(r/(.216*f))**2))*.122*(1+.09*math.cos(angle*5-r*23))
                pts.append((math.cos(angle)*r,y*(1 if back else -1),.505+math.sin(angle)*r))
                radii.append(.006*math.sin(math.pi*(.1+.9*t))+.0006)
            tube('Spiral dermal fold',pts,radii,'Stellar flesh','Heart',8)
    # Sculpted undulating socket lip. Low and recessed, with warm inner lining.
    for radius,minor,material,y in ((.077,.008,'Violet crest',-.122),(.063,.003,'Molten amber',-.133),(.049,.0018,'Hot stellar seed',-.122)):
        pts=[(radius*(1+.035*math.sin(a*5))*math.cos(a)+.007,y+.002*math.sin(a*5),.505+radius*(1+.035*math.sin(a*5))*math.sin(a)) for a in [j*math.tau/80 for j in range(81)]]
        tube('Recessed aperture lip',pts,minor,material,'Aperture',8)
    sphere('Recessed luminous lens',(.007,-.108,.505),(.049,.012,.049),'Hot stellar seed','Aperture',40,20)
    PIVOTS['Aperture']=(.007,0,.505)

def build_cube():
    center=Vector((0,0,.5));parts={i:[] for i in range(8)}
    axes=[('front',Vector((1,0,0)),Vector((0,0,1)),Vector((0,-1,0))),
          ('right',Vector((0,1,0)),Vector((0,0,1)),Vector((1,0,0))),
          ('back',Vector((-1,0,0)),Vector((0,0,1)),Vector((0,1,0))),
          ('left',Vector((0,-1,0)),Vector((0,0,1)),Vector((-1,0,0))),
          ('top',Vector((1,0,0)),Vector((0,1,0)),Vector((0,0,1))),
          ('bottom',Vector((1,0,0)),Vector((0,-1,0)),Vector((0,0,-1)))]
    def chunk(p):return (4 if p.x>0 else 0)+(2 if p.y>0 else 0)+(1 if p.z>.5 else 0)
    for face_index,(face,u,v,n) in enumerate(axes):
        gx=[-.487,-.245,.245,.487];gy=[-.487,-.145,.165,.487]
        if face=='front':rects=[(gx[x],gy[y],gx[x+1],gy[y+1]) for x in range(3) for y in range(3) if (x,y)!=(1,1)]
        else:
            # Different but fixed plate maps on the closed sides. Large slabs
            # bridge the midpoint instead of exposing a uniform open cross.
            rects=[(-.487,-.487,-.245,-.15),(-.487,-.15,-.245,.19),(-.487,.19,-.245,.487),
                   (-.245,-.487,.16,-.15),(.16,-.487,.487,-.15),(-.245,-.15,.487,.487)]
            if face in ('top','back'):
                rects[-1]=(-.245,-.15,.487,.18);rects.append((-.245,.18,.487,.487))
        for tile,(x0,y0,x1,y1) in enumerate(rects):
            gap=.0065;x0+=gap;y0+=gap;x1-=gap;y1-=gap
            corners=[random.uniform(.014,.030) for _ in range(4)]
            c0,c1,c2,c3=corners
            poly=[(x0+c0,y0),(x1-c1,y0),(x1,y0+c1),(x1,y1-c2),(x1-c2,y1),(x0+c3,y1),(x0,y1-c3),(x0,y0+c0)]
            # Add small edge breaks to the polygon, rather than stamped round holes.
            outline=[]
            for j,p in enumerate(poly):
                outline.append(p)
                q=poly[(j+1)%len(poly)]
                if math.dist(p,q)>.14:
                    t=.37+.13*random.random();outline.append((p[0]+(q[0]-p[0])*t+random.uniform(-.003,.003),p[1]+(q[1]-p[1])*t+random.uniform(-.003,.003)))
            depth=random.uniform(.073,.098);offset=random.uniform(-.003,.003)
            verts=[tuple(center+u*x+v*y+n*(.487+offset-s)) for s in (0,depth) for x,y in outline]
            count=len(outline);faces=[tuple(range(count)),tuple(range(count*2-1,count-1,-1))]
            faces.extend((j,(j+1)%count,(j+1)%count+count,j+count) for j in range(count))
            pos=center+u*((x0+x1)/2)+v*((y0+y1)/2)+n*.44;k=chunk(pos);part='Plate_%d'%k
            o=mesh(face+' carved slab %d'%tile,verts,faces,'Basalt shell',part,False)
            select_only(o);bevel=o.modifiers.new('Broken stone arris','BEVEL');bevel.width=.006;bevel.segments=2
            bpy.ops.object.modifier_apply(modifier=bevel.name)
            # A chunky concealed internal rib anchors each tile to its corner.
            anchor=Vector((.365 if k&4 else -.365,.365 if k&2 else -.365,.5+(.365 if k&1 else -.365)))
            underside=pos-n*.035
            bridge=tube('Inner supporting stone rib',[tuple(anchor),tuple(underside)],[.047,.043],'Basalt shell',part,8)
            parts[k].extend((o,bridge))
    for k,objects in parts.items():
        # The shell group is an actual connected rigid corner mass, not untouched
        # primitive boxes. Plate divisions and window remain genuine geometry.
        o=weld_volume(objects,'Chiseled corner mass %d'%k,'Plate_%d'%k,'Basalt shell',.0048,.04,1)
        for vertex in o.data.vertices:
            p=vertex.co;amount=.0015*noise.noise_vector(p*67).x
            vertex.co+=vertex.normal*amount
        recalc(o);PIVOTS['Plate_%d'%k]=(.33 if k&4 else -.33,.33 if k&2 else -.33,.5+(.33 if k&1 else -.33))
        o.data.materials.append(M['Cooled interior'])
        for face in o.data.polygons:
            p=face.center
            if max(abs(p.x),abs(p.y),abs(p.z-.5))<.435:face.material_index=1
    # One genuinely three-dimensional swirled star, deep within the shell.
    o=sphere('Imprisoned stellar mass',(0,-.16,.51),(.151,.148,.151),'Deep molten amber','Core',48,28)
    for vert in o.data.vertices:
        p=vert.co;a=math.atan2(p.z,p.x);p*=1+.07*math.sin(a*5+p.y*28)
    sphere('Heart of imprisoned star',(0,-.317,.51),(.038,.031,.038),'Hot stellar seed','Core',32,20)
    for k in range(5):
        pts=[];radii=[]
        for j in range(65):
            t=j/64;r=.025+.155*t;a=k*math.tau/5+3.4*t
            y=-math.sqrt(max(.0015,.16**2-r*r))
            pts.append((r*math.cos(a),y-.16,.51+r*math.sin(a)));radii.append(.009*math.sin(math.pi*(.08+.92*t))+.0015)
        tube('Volumetric flame spiral',pts,radii,'Molten amber','Core',10)
    PIVOTS['Core']=(0,-.16,.51)

def build_slime():
    # A single smoothly blended distance field, not an intersecting pile of shells.
    # The blend radius removes the sharp joins that voxel-union alone leaves.
    blobs=[((0,0,.087),(.365,.335,.076),.08),
           ((-.045,.055,.180),(.29,.266,.167),.105),
           ((-.128,.115,.228),(.205,.202,.188),.105),
           ((.132,-.014,.144),(.18,.21,.12),.08)]
    # Exactly seven supports, with uneven length/angle; they merge into one skin.
    lobes=[]
    for k in range(7):
        a=-math.pi/2+k*math.tau/7+(.07 if k%2 else -.04)
        radius=[.355,.328,.346,.343,.360,.335,.369][k]
        x=math.cos(a)*radius;y=math.sin(a)*radius
        blobs.append(((x,y,.050+(.006 if k in (2,3) else 0)),(.125,.142,.049),.065));lobes.append((x,y,.05))
    step=.0055;origin=np.array((-.57,-.57,-.021),dtype=np.float32)
    xx=np.arange(-.57,.571,step,dtype=np.float32);yy=np.arange(-.57,.571,step,dtype=np.float32);zz=np.arange(-.021,.52,step,dtype=np.float32)
    x,y,z=np.meshgrid(xx,yy,zz,indexing='ij');field=np.full(x.shape,5,dtype=np.float32)
    for center,radius,blend in blobs:
        px=x-center[0];py=y-center[1];pz=z-center[2];rx,ry,rz=radius
        k0=np.sqrt((px/rx)**2+(py/ry)**2+(pz/rz)**2)
        k1=np.sqrt((px/(rx*rx))**2+(py/(ry*ry))**2+(pz/(rz*rz))**2)
        dist=k0*(k0-1)/np.maximum(k1,1e-7)
        h=np.clip(.5+.5*(dist-field)/blend,0,1)
        field=dist*(1-h)+field*h-blend*h*(1-h)
    field=np.maximum(field,-z)
    vertices,faces,_,_=marching_cubes(field,level=0,spacing=(step,step,step),allow_degenerate=False)
    vertices+=origin
    o=mesh('Continuous seven-lobed slime',vertices.tolist(),faces.tolist(),'Dying stellar gel','Body')
    select_only(o);dec=o.modifiers.new('Game topology','DECIMATE');dec.ratio=.17;bpy.ops.object.modifier_apply(modifier=dec.name)
    # Low, broad helical folds and eddies sculpt the mass without turning its
    # silhouette into a radial cone or adding separate limbs.
    for vert in o.data.vertices:
        p=vert.co;h=max(0,min(1,(p.z-.035)/.16));a=math.atan2(p.y-.03,p.x+.065);r=math.hypot(p.x+.065,p.y-.03)
        wave=.0055*math.sin(a*4+r*32+p.z*19)+.0025*math.sin(a*7-r*20)
        p+=vert.normal*(wave*h)
    recalc(o)
    sphere('Single buried ember',(-.065,-.10,.15),(.025,.025,.023),'Weak buried coal','Ember',28,18)
    PIVOTS['Body']=(0,0,0);PIVOTS['Ember']=(0,0,0)
    o['support_lobes']=7;o['lobe_centres']=json.dumps(lobes)

def consolidate(id):
    objects=list(current.objects)
    for o in objects:
        select_only(o)
        for mod in list(o.modifiers):bpy.ops.object.modifier_apply(modifier=mod.name)
        bpy.ops.object.transform_apply(location=False,rotation=True,scale=True)
        if len(o.data.materials)==0:o.data.materials.append(M['Cooled interior'])
        for i,m in enumerate(o.data.materials):
            if m is None:o.data.materials[i]=M['Cooled interior']
        g=o.vertex_groups.new(name=o['part']);g.add(list(range(len(o.data.vertices))),1,'REPLACE')
    o=join_objects(objects,id);recalc(o)
    # Tangent baking/export use the identical triangulation, including socket
    # booleans and end caps; Blender cannot calculate tangents on n-gons.
    bm=bmesh.new();bm.from_mesh(o.data);bmesh.ops.triangulate(bm,faces=list(bm.faces));bm.to_mesh(o.data);bm.free();o.data.update()
    select_only(o);bpy.ops.object.mode_set(mode='EDIT');bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=1.05,island_margin=.006,area_weight=.3)
    bpy.ops.object.mode_set(mode='OBJECT');o.data.update()
    return o

def bake(o,id):
    materials=list(o.data.materials);images={}
    for mode in ('Albedo','Emission','Normal'):
        img=bpy.data.images.new(id+' v2 '+mode,2048,2048,alpha=False)
        img.colorspace_settings.name='Non-Color' if mode=='Normal' else 'sRGB'
        restore=[]
        for m in materials:
            n=m.node_tree.nodes;l=m.node_tree.links;bs=n.get('Principled BSDF');out=n.get('Material Output')
            target=n.new('ShaderNodeTexImage');target.image=img;n.active=target
            old=out.inputs['Surface'].links[0].from_socket;shader=None
            if mode!='Normal':
                shader=n.new('ShaderNodeEmission');source=bs.inputs['Base Color' if mode=='Albedo' else 'Emission Color']
                if source.is_linked:l.new(source.links[0].from_socket,shader.inputs['Color'])
                else:shader.inputs['Color'].default_value=source.default_value
                shader.inputs['Strength'].default_value=1 if mode=='Albedo' else min(1,bs.inputs['Emission Strength'].default_value)
                l.new(shader.outputs[0],out.inputs['Surface'])
            restore.append((m,old,target,shader))
        select_only(o)
        scene.render.bake.normal_space='TANGENT'
        bpy.ops.object.bake(type='NORMAL' if mode=='Normal' else 'EMIT')
        img.filepath_raw=str(ART/(id+'_'+mode+'.png'));img.file_format='PNG';img.save();images[mode]=img
        for m,old,target,shader in restore:
            m.node_tree.links.new(old,m.node_tree.nodes.get('Material Output').inputs['Surface']);m.node_tree.nodes.remove(target)
            if shader:m.node_tree.nodes.remove(shader)
        print('BAKED v2',id,mode,flush=True)
    mat=bpy.data.materials.new(id+' v2 baked PBR');mat.use_nodes=True;bs=mat.node_tree.nodes.get('Principled BSDF')
    bs.inputs['Roughness'].default_value=.72 if id=='energy-cube' else .24 if id=='star-slime' else .34
    bs.inputs['Emission Strength'].default_value=1.35 if id=='energy-cube' else .35 if id=='star-slime' else 1.15
    for mode,inputname in [('Albedo','Base Color'),('Emission','Emission Color')]:
        tex=node(mat,'ShaderNodeTexImage');tex.image=images[mode];link(mat,tex.outputs['Color'],bs.inputs[inputname])
    tex=node(mat,'ShaderNodeTexImage');tex.image=images['Normal'];normal=node(mat,'ShaderNodeNormalMap');link(mat,tex.outputs['Color'],normal.inputs['Color']);link(mat,normal.outputs[0],bs.inputs['Normal'])
    o.data.materials.clear();o.data.materials.append(mat)
    for p in o.data.polygons:p.material_index=0
    return mat

def export(o,id):
    d=o.data;d.calc_loop_triangles();d.calc_tangents(uvmap=d.uv_layers.active.name)
    names={g.index:g.name for g in o.vertex_groups};parts={}
    def cv(v):return [round(v.x,7),round(v.z,7),round(-v.y,7)]
    for tri in d.loop_triangles:
        groups=d.vertices[tri.vertices[0]].groups;name=names[groups[0].group]
        p=parts.setdefault(name,{'name':name,'positions':[],'normals':[],'tangents':[],'uv':[],'indices':[],'lookup':{}})
        # (x,y,z)->(x,z,-y) is a proper rotation (determinant +1).
        # Preserve the source triangle order, then validate outward agreement.
        for li in (tri.loops[0],tri.loops[1],tri.loops[2]):
            loop=d.loops[li];vert=d.vertices[loop.vertex_index]
            normal_vector=d.corner_normals[li].vector.normalized();tangent_vector=loop.tangent.copy()
            if tangent_vector.length_squared<1e-8:
                reference=Vector((0,0,1)) if abs(normal_vector.z)<.9 else Vector((1,0,0))
                tangent_vector=normal_vector.cross(reference).normalized()
            normal=cv(normal_vector);uv=list(d.uv_layers.active.data[li].uv);tangent=cv(tangent_vector)+[loop.bitangent_sign or 1]
            key=(loop.vertex_index,*(round(v,6) for v in normal+uv+tangent))
            if key not in p['lookup']:
                p['lookup'][key]=len(p['positions']);p['positions'].append(cv(vert.co));p['normals'].append(normal);p['uv'].append(uv);p['tangents'].append(tangent)
            p['indices'].append(p['lookup'][key])
    for part in parts.values():
        del part['lookup']
        origin=Vector(PIVOTS.get(part['name'],(0,0,0)));part['pivot']=cv(origin)
        part['positions']=[[round(v[a]-part['pivot'][a],7) for a in range(3)] for v in part['positions']]
        align_part(part)
    info={'id':id,'version':2,'windingRevision':WINDING_REVISION,'windingConvention':'triangle cross agrees with outward normals; proper axis rotation det=+1','parts':list(parts.values()),'triangles':sum(len(p['indices'])//3 for p in parts.values()),'front':'+Z','units':'normalized BodySize','normalMap':'tangent-space +Y'}
    (ART/(id+'.mesh.json')).write_text(json.dumps(info,separators=(',',':')),encoding='utf8')
    flat={**info,'parts':[{**p,'positions':[v for xyz in p['positions'] for v in xyz],'normals':[v for xyz in p['normals'] for v in xyz],'tangents':[v for xyzw in p['tangents'] for v in xyzw],'uv':[v for xy in p['uv'] for v in xy]} for p in parts.values()]}
    (ART/(id+'.unitymesh.json')).write_text(json.dumps(flat,separators=(',',':')),encoding='utf8')
    select_only(o);bpy.ops.export_scene.fbx(filepath=str(ART/(id+'.fbx')),use_selection=True,object_types={'MESH'},bake_anim=False,add_leaf_bones=False,axis_forward='-Z',axis_up='Y',use_tspace=True)
    return info

stats={}
for id,build in [('flying-star',build_star),('energy-cube',build_cube),('star-slime',build_slime)]:
    PIVOTS.clear();current=bpy.data.collections.new(id+' rework v2');scene.collection.children.link(current)
    build();o=consolidate(id);bake(o,id);info=export(o,id)
    o['model_version']=2;o['reference']='Docs/Concepts/Enemies/Turnarounds';o['triangles']=info['triangles']
    stats[id]={'version':2,'triangles':info['triangles'],'vertices':len(o.data.vertices),'parts':len(info['parts'])}
    print('REWORK AUTHORED',id,stats[id],flush=True)
for image in bpy.data.images:
    if image.filepath and Path(bpy.path.abspath(image.filepath)).exists():image.filepath='//'+os.path.relpath(bpy.path.abspath(image.filepath),SRC).replace('\\','/')
scene.world.color=(.12,.12,.12)
bpy.ops.wm.save_as_mainfile(filepath=str(SRC/'CemeteryEnemies-v2.blend'))
(PRE/'model-stats.json').write_text(json.dumps(stats,indent=2),encoding='utf8')
print('CEMETERY REWORK GEOMETRY COMPLETE',flush=True)
