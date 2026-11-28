"""Reference-derived cemetery creatures. Blender 5.x; no Unity invocation.

Builds edited, closed meshes, bakes diffuse/emission atlases, exports FBX and
engine-independent mesh data. The companion packager writes native Unity assets.
Front is Blender -Y / Unity +Z. One authored unit equals EnemyAsset.BodySize.
"""
import bpy, math, random, json, sys, os
from pathlib import Path
from mathutils import Vector

ROOT = Path(__file__).resolve().parents[2]
ART = ROOT/'Assets/Astral/Art/Enemies/Cemetery'
SRC = ROOT/'Docs/Models/CemeteryEnemies'
PRE = ROOT/'Docs/Previews/CemeteryEnemies'
for p in (ART, SRC, PRE): p.mkdir(parents=True, exist_ok=True)
random.seed(241103)
bpy.ops.object.select_all(action='SELECT'); bpy.ops.object.delete(use_global=False)
scene = bpy.context.scene
scene.render.engine = 'CYCLES'; scene.cycles.samples = 12
scene.cycles.bake_type = 'EMIT'
scene.render.bake.margin = 10
try:
    prefs = bpy.context.preferences.addons['cycles'].preferences
    prefs.compute_device_type = 'OPTIX'; prefs.get_devices()
    for d in prefs.devices: d.use = d.type == 'OPTIX'
    if any(d.use for d in prefs.devices): scene.cycles.device = 'GPU'
except Exception: pass

def material(name, color, rough=.4, emission=0, nebula=False, stone=False):
    m = bpy.data.materials.new(name); m.use_nodes = True; m.diffuse_color = (*color,1)
    n = m.node_tree.nodes; l = m.node_tree.links; bs = n.get('Principled BSDF')
    bs.inputs['Base Color'].default_value = (*color,1)
    bs.inputs['Roughness'].default_value = rough
    bs.inputs['Emission Color'].default_value = (*color,1)
    bs.inputs['Emission Strength'].default_value = emission
    if nebula or stone:
        coord = n.new('ShaderNodeTexCoord')
        noise = n.new('ShaderNodeTexNoise'); noise.inputs['Scale'].default_value = 8 if nebula else 16
        noise.inputs['Detail'].default_value = 4; noise.inputs['Roughness'].default_value = .7
        l.new(coord.outputs['Object'], noise.inputs['Vector'])
        ramp = n.new('ShaderNodeValToRGB')
        ramp.color_ramp.elements[0].position = .23
        ramp.color_ramp.elements[0].color = (.018,.005,.043,1) if nebula else (.045,.032,.067,1)
        ramp.color_ramp.elements[1].position = .79
        ramp.color_ramp.elements[1].color = (.22,.045,.40,1) if nebula else (.19,.14,.24,1)
        mid = ramp.color_ramp.elements.new(.53); mid.color = (.055,.009,.13,1) if nebula else (.085,.060,.12,1)
        l.new(noise.outputs['Fac'], ramp.inputs[0]); l.new(ramp.outputs[0], bs.inputs['Base Color'])
        bump = n.new('ShaderNodeBump'); bump.inputs['Strength'].default_value = .17 if nebula else .32
        bump.inputs['Distance'].default_value = .007
        l.new(noise.outputs['Fac'], bump.inputs['Height']); l.new(bump.outputs[0], bs.inputs['Normal'])
        if nebula:
            # Sparse stellar inclusions are baked into albedo; the body remains opaque.
            vor = n.new('ShaderNodeTexVoronoi'); vor.inputs['Scale'].default_value = 95
            l.new(coord.outputs['Object'], vor.inputs['Vector'])
            dots = n.new('ShaderNodeMath'); dots.operation = 'LESS_THAN'; dots.inputs[1].default_value = .085
            l.new(vor.outputs['Distance'], dots.inputs[0])
            mix = n.new('ShaderNodeMixRGB'); mix.blend_type = 'MIX'; mix.inputs[2].default_value = (.65,.41,.85,1)
            l.new(dots.outputs[0],mix.inputs[0]); l.new(ramp.outputs[0],mix.inputs[1]); l.new(mix.outputs[0],bs.inputs['Base Color'])
    return m

M = {
    'cosmos': material('Cosmic mass',(.12,.025,.26),.29,nebula=True),
    'stone': material('Carved stellar basalt',(.19,.14,.24),.77,stone=True),
    'dark': material('Cooled inner basalt',(.037,.023,.057),.8),
    'violet': material('Ray ridge',(.28,.065,.49),.36,.08),
    'crack': material('Hot amber fissure',(.95,.22,.025),.4,1.25),
    'core': material('Living stellar core',(1,.55,.13),.3,2.4),
    'ember': material('Almost extinguished ember',(.48,.095,.025),.5,.24),
    'rim': material('Aperture dark rim',(.09,.025,.13),.44),
}
current = None
def register(o, name, mat):
    o.name = name; o.data.materials.append(M[mat]); o['part'] = name
    for c in list(o.users_collection): c.objects.unlink(o)
    current.objects.link(o)
    return o
def mesh(name, verts, faces, mat):
    d=bpy.data.meshes.new(name); d.from_pydata(verts,[],faces); d.update()
    o=bpy.data.objects.new(name,d); current.objects.link(o); o.data.materials.append(M[mat]); o['part']=name
    for f in d.polygons: f.use_smooth=True
    return o
def sphere(name, p, scale, mat, seg=32, rings=20):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=seg,ring_count=rings,location=p)
    o=bpy.context.object; o.scale=scale
    bpy.ops.object.transform_apply(location=False,rotation=False,scale=True)
    for f in o.data.polygons: f.use_smooth=True
    return register(o,name,mat)
def tube(name, points, radius, mat):
    d=bpy.data.curves.new(name,'CURVE'); d.dimensions='3D'; d.resolution_u=2
    d.bevel_depth=radius; d.bevel_resolution=2
    s=d.splines.new('POLY'); s.points.add(len(points)-1)
    for p,co in zip(s.points,points): p.co=(*co,1)
    o=bpy.data.objects.new(name,d); current.objects.link(o); d.materials.append(M[mat]); o['part']=name
    return o
def torus(name,p,major,minor,mat):
    bpy.ops.mesh.primitive_torus_add(major_segments=48,minor_segments=8,major_radius=major,minor_radius=minor,location=p,rotation=(math.pi/2,0,0))
    o=bpy.context.object
    for f in o.data.polygons: f.use_smooth=True
    return register(o,name,mat)

def star():
    sphere('Heart',(0,0,.52),(.205,.105,.205),'cosmos')
    # Five tapered swept volumes; curved centreline and scalloped cross-section.
    for k in range(5):
        a=math.pi/2+k*math.tau/5; verts=[]; faces=[]; nt=27; nr=16
        def center(t):
            angle=a+.84*t*t; r=.115+.405*t
            return Vector((math.cos(angle)*r,.012*math.sin(t*math.pi),.52+math.sin(angle)*r))
        for j in range(nt):
            t=j/(nt-1); c=center(t)
            tan=(center(min(1,t+.002))-center(max(0,t-.002))).normalized()
            side=Vector((-tan.z,0,tan.x)).normalized()
            width=.104*(math.sin(math.pi*(.12+.88*t))**.83)*(.98-.38*t)+.0015
            depth=width*.61
            for q in range(nr):
                theta=q*math.tau/nr
                fold=1+.12*math.sin(theta*3+t*17)
                v=c+side*math.cos(theta)*width*fold+Vector((0,math.sin(theta)*depth*fold,0))
                verts.append(tuple(v))
        for j in range(nt-1):
            for q in range(nr):
                n=j*nr+q; nn=j*nr+(q+1)%nr
                faces.append((n,nn,nn+nr,n+nr))
        faces.extend([tuple(range(nr-1,-1,-1)),tuple((nt-1)*nr+q for q in range(nr))])
        ray=mesh('Ray_%d'%k,verts,faces,'cosmos')
        # Hairline branching fissures follow the front of the ray, not flat decals.
        for branch in range(2):
            pts=[]
            for j in range(22):
                t=.07+j*.034; c=center(t)
                tan=(center(min(1,t+.002))-center(max(0,t-.002))).normalized()
                side=Vector((-tan.z,0,tan.x)).normalized()
                width=.104*(math.sin(math.pi*(.12+.88*t))**.83)*(.98-.38*t)
                c+=side*(math.sin(t*27+branch*2)*.17+(.26 if branch else -.16))*width
                c.y-=width*.61*.93
                pts.append(tuple(c))
            o=tube('Ray_%d_fissure_%d'%(k,branch),pts,.0018 if branch else .0028,'crack')
            o['part']='Ray_%d'%k
    torus('Aperture',(0,-.119,.52),.100,.021,'rim')
    torus('Aperture_inner',(0,-.14,.52),.076,.005,'crack')['part']='Aperture'
    torus('Aperture_lens_rim',(0,-.148,.52),.052,.003,'core')['part']='Aperture'
    sphere('Lens',(0,-.149,.52),(.048,.018,.048),'core',32,16)['part']='Aperture'
    # Rear spiral has no second laser aperture.
    pts=[]
    for j in range(80):
        t=j/79; a=t*math.pi*4; r=.008+.155*t
        pts.append((r*math.cos(a),.106*math.sqrt(max(0,1-(r/.21)**2)),.52+r*math.sin(a)))
    tube('Rear cooled spiral',pts,.003,'violet')['part']='Heart'

def corner_mesh(k, sx, sy, sz):
    # Three thick stone face slabs welded into ONE connected L-shaped corner.
    # Boolean cuts leave a real hollow interior and front aperture.
    lo=.038; hi=.485; inner=.345
    verts=[]; faces=[]
    # Union occupied cells on a 2x2x2 lattice, excluding inner octant.
    grid=[lo,inner,hi]
    occupied={(x,y,z) for x in range(2) for y in range(2) for z in range(2) if x+y+z>0}
    vid={}
    def v(p):
        key=tuple(p)
        if key not in vid:
            vid[key]=len(verts); verts.append((p[0]*sx,p[1]*sy,.5+p[2]*sz))
        return vid[key]
    directions=[(-1,0,0),(1,0,0),(0,-1,0),(0,1,0),(0,0,-1),(0,0,1)]
    for x,y,z in occupied:
        for dx,dy,dz in directions:
            if (x+dx,y+dy,z+dz) in occupied: continue
            axis=0 if dx else 1 if dy else 2; sign=(dx or dy or dz)
            cell=[x,y,z]; fixed=grid[cell[axis]+(sign>0)]
            others=[a for a in range(3) if a!=axis]; poly=[]
            for u,w in ((0,0),(1,0),(1,1),(0,1)):
                p=[0,0,0];p[axis]=fixed;p[others[0]]=grid[cell[others[0]]+u];p[others[1]]=grid[cell[others[1]]+w];poly.append(v(p))
            faces.append(tuple(poly))
    o=mesh('Plate_%d'%k,verts,faces,'stone')
    bpy.context.view_layer.objects.active=o;o.select_set(True)
    bpy.ops.object.mode_set(mode='EDIT');bpy.ops.mesh.select_all(action='SELECT');bpy.ops.mesh.normals_make_consistent(inside=False);bpy.ops.object.mode_set(mode='OBJECT')
    bevel=o.modifiers.new('Chipped rounded slab edges','BEVEL');bevel.width=.017;bevel.segments=3
    bevel.affect='EDGES'
    # An intentional asymmetrical cut chips the exterior; the shell has thickness.
    for f in o.data.polygons:f.use_smooth=False
    o.select_set(False)
    return o

def cube():
    for k,(sx,sy,sz) in enumerate(( (x,y,z) for x in (-1,1) for y in (-1,1) for z in (-1,1) )):
        o=corner_mesh(k,sx,sy,sz)
        # Cut front-facing window on each front corner; interior is already hollow.
        if sy==-1:
            bpy.ops.mesh.primitive_cube_add(size=1,location=(0,-.45,.5)); cutter=bpy.context.object;cutter.scale=(.54,.42,.34)
            bpy.ops.object.transform_apply(location=False,rotation=False,scale=True)
            mod=o.modifiers.new('Open stellar viewing window','BOOLEAN');mod.operation='DIFFERENCE';mod.object=cutter
            bpy.context.view_layer.objects.active=o
            # Apply modifiers in order, retaining actual cut surfaces and bevels.
            for m in list(o.modifiers):bpy.ops.object.modifier_apply(modifier=m.name)
            bpy.data.objects.remove(cutter,do_unlink=True)
        # Remove irregular stone bites from exposed edges. These are mesh cuts,
        # not surface lines, and keep the eight masses from reading as stock boxes.
        bpy.context.view_layer.objects.active=o
        for m in list(o.modifiers):bpy.ops.object.modifier_apply(modifier=m.name)
        for chip in range(3):
            p=(sx*(.47 if chip!=1 else .28),sy*(.46 if chip!=2 else .29),.5+sz*(.47 if chip else .28))
            bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=1,radius=.047+chip*.008,location=p)
            cutter=bpy.context.object;cutter.rotation_euler=(.3*k,.4*chip,.6*k);cutter.scale=(1.2,.8,1.4)
            cut=o.modifiers.new('Hand-cut basalt chip','BOOLEAN');cut.operation='DIFFERENCE';cut.object=cutter
            bpy.context.view_layer.objects.active=o;bpy.ops.object.modifier_apply(modifier=cut.name);bpy.data.objects.remove(cutter,do_unlink=True)
        # Small incised amber seams, consistent on all angles of the single model.
        for j in range(2):
            pts=[]
            for q in range(9):
                t=q/8
                pts.append((sx*(.09+t*.31),sy*(.486),.5+sz*(.09+j*.15+.028*math.sin(t*11+j))))
            tube('Plate_%d_crack_%d'%(k,j),pts,.0014,'crack')['part']='Plate_%d'%k
    sphere('Core',(0,0,.5),(.225,.225,.225),'crack',40,24)
    # Spiral on the ONE central core; not a second object on each face.
    for branch in range(3):
        pts=[]
        for j in range(65):
            t=j/64;r=.008+.202*t;a=t*math.pi*3.5+branch*math.tau/3
            pts.append((r*math.cos(a),-math.sqrt(max(.001,.226**2-r*r)),.5+r*math.sin(a)))
        tube('Core_spiral_%d'%branch,pts,.004,'core')['part']='Core'

def slime():
    # A warm subsurface stain reveals the weak internal ember without an eye,
    # face, lens, or protruding orange bead on the body's surface.
    m=M['cosmos'];n=m.node_tree.nodes;l=m.node_tree.links;bs=n.get('Principled BSDF')
    coord=n.new('ShaderNodeTexCoord');distance=n.new('ShaderNodeVectorMath');distance.operation='DISTANCE'
    l.new(coord.outputs['Object'],distance.inputs[0]);distance.inputs[1].default_value=(-.055,-.326,.165)
    falloff=n.new('ShaderNodeMapRange');falloff.clamp=True
    falloff.inputs['From Min'].default_value=.015;falloff.inputs['From Max'].default_value=.085
    falloff.inputs['To Min'].default_value=.55;falloff.inputs['To Max'].default_value=0
    l.new(distance.outputs['Value'],falloff.inputs['Value'])
    base=bs.inputs['Base Color'].links[0].from_socket
    mix=n.new('ShaderNodeMixRGB');mix.inputs[2].default_value=(.32,.047,.008,1)
    l.new(falloff.outputs[0],mix.inputs[0]);l.new(base,mix.inputs[1]);l.new(mix.outputs[0],bs.inputs['Base Color'])
    bs.inputs['Emission Strength'].default_value=.18
    glow=n.new('ShaderNodeMixRGB');glow.inputs[1].default_value=(0,0,0,1);glow.inputs[2].default_value=(.32,.047,.008,1)
    l.new(falloff.outputs[0],glow.inputs[0]);l.new(glow.outputs[0],bs.inputs['Emission Color'])
    # Continuous closed polar surface. Seven base lobes and a left-rear hump.
    verts=[(0,0,.011)]; faces=[]; ns=112; nr=36
    for j in range(nr):
        t=j/(nr-1); r=math.sin(t*math.pi/2)
        for q in range(ns):
            a=q*math.tau/ns
            # Lobes grow only at the skirt; the upper mass is one broad dome.
            base=(.405+(.075*math.cos(a*7+.35)+.018*math.sin(a*3))*r**5)*r
            x=base*math.cos(a);y=base*math.sin(a)
            hump=math.exp(-((x+.13)**2+(y-.11)**2)/.042)
            h=(.245+.155*hump)*(max(0,1-r*r)**.58)
            h+=.006*math.sin(a*5+r*20)*math.sin(math.pi*r)
            z=.012+h
            verts.append((x,y,z))
    # The centre ring has duplicate coincident points; merge them before export.
    for j in range(nr-1):
        for q in range(ns):
            n=1+j*ns+q;nn=1+j*ns+(q+1)%ns;faces.append((n,n+ns,nn+ns,nn))
    for q in range(ns):faces.append((0,1+(nr-1)*ns+(q+1)%ns,1+(nr-1)*ns+q))
    o=mesh('Body',verts,faces,'cosmos');bpy.context.view_layer.objects.active=o;o.select_set(True)
    bpy.ops.object.mode_set(mode='EDIT');bpy.ops.mesh.select_all(action='SELECT');bpy.ops.mesh.remove_doubles(threshold=.00001);bpy.ops.mesh.normals_make_consistent(inside=False);bpy.ops.object.mode_set(mode='OBJECT');o.select_set(False)
    # Opaque ember embedded at the front, no eyes or facial features.
    sphere('Ember',(-.055,-.20,.165),(.022,.018,.020),'ember',24,12)

def apply_geometry(collection):
    for o in list(collection.objects):
        bpy.ops.object.select_all(action='DESELECT');o.select_set(True);bpy.context.view_layer.objects.active=o
        if o.type=='CURVE':bpy.ops.object.convert(target='MESH')
        for m in list(o.modifiers):bpy.ops.object.modifier_apply(modifier=m.name)
        bpy.ops.object.transform_apply(location=False,rotation=True,scale=True)
        group=o.vertex_groups.new(name=o.get('part',o.name));group.add(list(range(len(o.data.vertices))),1,'REPLACE')
    bpy.ops.object.select_all(action='DESELECT')
    for o in collection.objects:o.select_set(True)
    bpy.context.view_layer.objects.active=list(collection.objects)[0];bpy.ops.object.join()
    o=bpy.context.object;o.name=collection.name
    bpy.ops.object.transform_apply(location=True,rotation=True,scale=True)
    bpy.ops.object.mode_set(mode='EDIT');bpy.ops.mesh.select_all(action='SELECT');bpy.ops.uv.smart_project(angle_limit=1.15,island_margin=.008);bpy.ops.object.mode_set(mode='OBJECT')
    return o

def bake(o,id):
    for i,m in enumerate(o.data.materials):
        if m is None:o.data.materials[i]=M['dark']
    mats=list(o.data.materials); saved=[]
    for m in mats:
        bs=m.node_tree.nodes.get('Principled BSDF'); saved.append((m,bs.inputs['Emission Color'].default_value[:],bs.inputs['Emission Strength'].default_value))
    imgs=[]
    for mode in ('Albedo','Emission'):
        image=bpy.data.images.new(id+'_'+mode,2048,2048,alpha=False)
        image.colorspace_settings.name='sRGB'
        restore=[]
        for m,em,strength in saved:
            n=m.node_tree.nodes;l=m.node_tree.links;bs=n.get('Principled BSDF');out=n.get('Material Output')
            old=out.inputs['Surface'].links[0].from_socket
            shader=n.new('ShaderNodeEmission');shader.inputs['Strength'].default_value=1
            if mode=='Albedo':
                base=bs.inputs['Base Color']
                if base.is_linked:l.new(base.links[0].from_socket,shader.inputs['Color'])
                else:shader.inputs['Color'].default_value=base.default_value
            else:
                emission=bs.inputs['Emission Color']
                if emission.is_linked:
                    l.new(emission.links[0].from_socket,shader.inputs['Color']);shader.inputs['Strength'].default_value=min(strength,1)
                else:shader.inputs['Color'].default_value=tuple(v*min(strength,1) for v in em[:3])+(1,)
            l.new(shader.outputs[0],out.inputs['Surface'])
            target=n.new('ShaderNodeTexImage');target.image=image;n.active=target
            restore.append((m,old,shader,target))
        bpy.context.view_layer.objects.active=o;o.select_set(True)
        bpy.ops.object.bake(type='EMIT')
        image.filepath_raw=str(ART/(id+'_'+mode+'.png'));image.file_format='PNG';image.save();imgs.append(image)
        for m,old,shader,target in restore:
            m.node_tree.links.new(old,m.node_tree.nodes.get('Material Output').inputs['Surface']);m.node_tree.nodes.remove(shader);m.node_tree.nodes.remove(target)
    baked=bpy.data.materials.new(id+'_Baked');baked.use_nodes=True
    bs=baked.node_tree.nodes.get('Principled BSDF');bs.inputs['Roughness'].default_value=.67 if id=='energy-cube' else .35
    for img,inputname in zip(imgs,('Base Color','Emission Color')):
        node=baked.node_tree.nodes.new('ShaderNodeTexImage');node.image=img;baked.node_tree.links.new(node.outputs['Color'],bs.inputs[inputname])
    bs.inputs['Emission Strength'].default_value=.7 if id!='star-slime' else .24
    o.data.materials.clear();o.data.materials.append(baked)
    for p in o.data.polygons:p.material_index=0
    return baked

def export_data(o,id):
    d=o.data;d.calc_loop_triangles();groups={g.index:g.name for g in o.vertex_groups};parts={}
    def conv(v):return [round(v.x,7),round(v.z,7),round(-v.y,7)]
    for tri in d.loop_triangles:
        vg=d.vertices[tri.vertices[0]].groups
        key=groups[vg[0].group] if vg else 'Body'
        p=parts.setdefault(key,{'name':key,'positions':[],'normals':[],'uv':[],'indices':[]})
        for li in (tri.loops[0],tri.loops[2],tri.loops[1]):
            loop=d.loops[li];v=d.vertices[loop.vertex_index]
            p['indices'].append(len(p['positions']));p['positions'].append(conv(v.co));p['normals'].append(conv(d.corner_normals[li].vector));p['uv'].append(list(d.uv_layers.active.data[li].uv))
    # Rebase pieces at meaningful hinge/centre locations for rigid animation.
    for p in parts.values():
        if p['name'].startswith('Ray_'):
            k=int(p['name'].split('_')[1]);a=math.pi/2+k*math.tau/5;pivot=[.13*math.cos(a),.52+.13*math.sin(a),0]
        elif p['name'].startswith('Plate_'):
            pivot=[sum(v[a] for v in p['positions'])/len(p['positions']) for a in range(3)]
        else:pivot=[0,0,0]
        p['pivot']=pivot
        p['positions']=[[round(v[a]-pivot[a],7) for a in range(3)] for v in p['positions']]
    out={'id':id,'version':1,'parts':list(parts.values()),'triangles':sum(len(p['indices'])//3 for p in parts.values()),'front':'+Z','units':'normalized BodySize'}
    (ART/(id+'.mesh.json')).write_text(json.dumps(out,separators=(',',':')),encoding='utf8')
    bpy.ops.object.select_all(action='DESELECT');o.select_set(True)
    bpy.ops.export_scene.fbx(filepath=str(ART/(id+'.fbx')),use_selection=True,object_types={'MESH'},bake_anim=False,add_leaf_bones=False,axis_forward='-Z',axis_up='Y',apply_unit_scale=True)
    return out

creatures={}
for id,fn in [('flying-star',star),('energy-cube',cube),('star-slime',slime)]:
    current=bpy.data.collections.new(id);scene.collection.children.link(current)
    fn();o=apply_geometry(current);bake(o,id);info=export_data(o,id)
    creatures[id]=o
    o['triangle_count']=info['triangles'];o['reference']='Docs/Concepts/Enemies/Turnarounds'
    print('CEMETERY AUTHORED',id,info['triangles'],flush=True)

# Save the authoritative textured source, including hidden reference-based meshes.
scene.world.color=(.12,.12,.12)
for image in bpy.data.images:
    if image.source=='FILE' and image.filepath:
        image.filepath='//'+os.path.relpath(bpy.path.abspath(image.filepath),SRC).replace('\\','/')
bpy.ops.wm.save_as_mainfile(filepath=str(SRC/'CemeteryEnemies.blend'))
(PRE/'model-stats.json').write_text(json.dumps({k:{'triangles':o['triangle_count'],'vertices':len(o.data.vertices),'parts':len(o.vertex_groups)} for k,o in creatures.items()},indent=2),encoding='utf8')
print('CEMETERY BUILD COMPLETE',flush=True)
