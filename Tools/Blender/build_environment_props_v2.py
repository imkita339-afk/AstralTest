"""Reference-led replacement of Astral's thirteen placed environment families.

Blender background authoring only. Preserves the legacy library and physics.
Run: blender --background --factory-startup --python <this file>
Then run package_environment_props_v2.py with ordinary Python (no Unity).
For WasteTank alone, bake_waste_tank_trim.py writes the trim maps. Pass
-- --waste-tank to this Blender command and --waste-tank to the packager.
Use -- --concept-models and --concept-models on the packager for the separate concept revision.
"""
import bpy, bmesh, math, random, json, sys, hashlib
from pathlib import Path
from mathutils import Vector, Matrix
import numpy as np

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(Path(__file__).resolve().parent))
import waste_tank

concept_revision = '--concept-models' in sys.argv
ART = ROOT/'Assets/Astral/Art/Environment'/('ConceptModels' if concept_revision else 'Props-v2')
SRC = ROOT/'Docs/Models'/('EnvironmentConcept' if concept_revision else 'EnvironmentProps-v2')
for p in (ART/'Models', ART/'Textures', SRC): p.mkdir(parents=True, exist_ok=True)
selected = {'StellarRemnant','GiantMushroom','MushroomCluster','MyceliumRock','BrokenDuct'} if concept_revision else set()
if '--waste-tank' in sys.argv:
    if concept_revision:raise ValueError('Choose one model set.')
    selected={'WasteTank'}
if selected == {'WasteTank'}:
    bpy.ops.wm.open_mainfile(filepath=str(SRC/'EnvironmentProps-v2.blend'))
    for family in selected:
        old = bpy.data.collections[family]
        for ob in list(old.objects):
            bpy.data.objects.remove(ob, do_unlink=True)
        bpy.data.collections.remove(old)
else:
    bpy.ops.object.select_all(action='SELECT'); bpy.ops.object.delete(use_global=False)
    if concept_revision:
        palette=ROOT/'Docs/Models/EnvironmentProps-v2/EnvironmentProps-v2.blend'
        with bpy.data.libraries.load(str(palette),link=False) as (source,dest):
            dest.materials=[m for m in source.materials if m.startswith('env_v2_') and not m.startswith('env_v2_Tank')]
SCENE = bpy.context.scene
SCENE.unit_settings.system = 'METRIC'
SCENE.unit_settings.scale_length = 1
M, SPEC = {}, {}
CURRENT = None
RNG = random.Random(241124)
TAU = math.tau


def texture_material(key, color, rough=.72, metal=0, glow=0, grain=.14, alpha=1):
    """Shared seamless technical maps, used by both Blender and native Unity mats."""
    n = 512
    y, x = np.mgrid[0:n, 0:n].astype(np.float32)/n
    noise = np.zeros((n,n), np.float32)
    seed=int(hashlib.sha256(('Astral.EnvironmentProps.v2.'+key).encode()).hexdigest()[:8],16)
    rng = random.Random(seed);random_field=np.random.default_rng(seed)
    fy,fx=np.meshgrid(np.fft.fftfreq(n),np.fft.fftfreq(n),indexing='ij')
    for sigma,amp in ((25,.34),(9,.25),(3,.15),(.7,.06)):
        field=random_field.standard_normal((n,n))
        band=np.fft.ifft2(np.fft.fft2(field)*np.exp(-2*math.pi**2*sigma*sigma*(fx*fx+fy*fy))).real
        band/=max(float(band.std()),.0001)
        noise+=band*amp*.36
    height = noise.copy()
    if key in ('Basalt','Stone','DarkStone'):
        veins = np.exp(-np.abs(noise-.14)*120)
        noise -= veins*.13
        height -= veins*.18
    if key in ('Steel','Rust','Bronze','Paint'):
        scratches = np.power(np.maximum(0,np.sin(TAU*y*113+noise*.2)),55)
        noise += scratches*.08
        height += scratches*.055
    a = np.ones((n,n,4),np.float32)
    for k,c in enumerate(color): a[:,:,k] = np.clip(c*(1+noise*grain),0,1)
    if key == 'DuctPlate':
        # Patches of old ochre enamel have an oxide lip and exposed grey steel.
        # These are linear albedo values; the image writer encodes them to sRGB.
        grain_field=random_field.random((n,n),dtype=np.float32)
        patina=noise+.045*(grain_field-.5)
        steel=np.array([.15,.115,.14]);oxide=np.array([.24,.077,.031])
        paint=np.array([.56,.27,.067])
        to_oxide=np.clip((patina+.14)*14,0,1)[:,:,None]
        to_paint=np.clip((patina-.065)*20,0,1)[:,:,None]
        chips=(steel*(1-to_oxide)+oxide*to_oxide)*(1-to_paint)+paint*to_paint
        a[:,:,:3]=chips*(.78+.28*grain_field[:,:,None])
        height+=np.squeeze(to_paint)*.24+grain_field*.15
    if key == 'RemnantShell':
        # Distances to the two nearest grain centers form a periodic fracture bed.
        cells=4
        px=x*cells+noise*.33
        py=y*cells+np.roll(noise,n//3,axis=0)*.35
        ix=np.floor(px).astype(int);iy=np.floor(py).astype(int)
        offsets=random_field.uniform(.16,.84,(cells,cells,2))
        nearest=np.full_like(x,8);second=np.full_like(x,8)
        for vy in (-1,0,1):
            for vx in (-1,0,1):
                center=offsets[(iy+vy)%cells,(ix+vx)%cells]
                distance=np.hypot(ix+vx+center[:,:,0]-px,iy+vy+center[:,:,1]-py)
                second=np.minimum(second,np.maximum(nearest,distance))
                nearest=np.minimum(nearest,distance)
        gap=second-nearest
        fracture=np.clip(1-gap/.065,0,1)
        ember=np.clip(1-gap/.024,0,1)*np.clip((noise-.08)*5,0,1)
        plane=np.clip(.48+noise*.85-nearest*.25,0,1)[:,:,None]
        stone=np.array([.15,.085,.195])+plane*np.array([.22,.145,.255])
        a[:,:,:3]=stone*(1-.65*fracture[:,:,None])+ember[:,:,None]*np.array([.51,.20,.046])
        height-=fracture*1.35
    def save_image(suffix, data, srgb):
        name = 'env_v2_'+key+'_'+suffix
        im = bpy.data.images.new(name,n,n,alpha=True)
        im.colorspace_settings.name = 'sRGB' if srgb else 'Non-Color'
        im.pixels.foreach_set(np.asarray(data,np.float32).ravel())
        im.filepath_raw = str(ART/'Textures'/(name+'.png')); im.file_format='PNG'; im.save()
        return im
    albedo=save_image('BaseColor',a,True)
    dx=(np.roll(height,-1,1)-np.roll(height,1,1))*.32
    dy=(np.roll(height,-1,0)-np.roll(height,1,0))*.32
    normal=np.ones((n,n,4),np.float32)
    nz=np.sqrt(1+dx*dx+dy*dy)
    normal[:,:,0]=(-dx/nz)*.5+.5; normal[:,:,1]=(-dy/nz)*.5+.5; normal[:,:,2]=1/nz*.5+.5
    nm=save_image('Normal',normal,False)
    mat=bpy.data.materials.new('env_v2_'+key); mat.use_nodes=True; mat.diffuse_color=(*color,alpha)
    bs=mat.node_tree.nodes.get('Principled BSDF'); nodes=mat.node_tree.nodes; links=mat.node_tree.links
    tx=nodes.new('ShaderNodeTexImage');tx.image=albedo;links.new(tx.outputs['Color'],bs.inputs['Base Color'])
    nt=nodes.new('ShaderNodeTexImage');nt.image=nm
    nn=nodes.new('ShaderNodeNormalMap');nn.inputs['Strength'].default_value=.45
    links.new(nt.outputs['Color'],nn.inputs['Color']); links.new(nn.outputs['Normal'],bs.inputs['Normal'])
    bs.inputs['Roughness'].default_value=rough;bs.inputs['Metallic'].default_value=metal
    bs.inputs['Emission Color'].default_value=(*color,1);bs.inputs['Emission Strength'].default_value=glow
    bs.inputs['Alpha'].default_value=alpha
    if alpha<1:
        mat.surface_render_method='DITHERED'
    M[key]=mat
    SPEC[key]={'name':mat.name,'color':list(color),'roughness':rough,'metallic':metal,'emission':glow,'alpha':alpha,
               'albedo':'env_v2_'+key+'_BaseColor.png','normal':'env_v2_'+key+'_Normal.png'}
    return mat


for key,c,rough,metal,glow,grain,alpha in [
    ('Basalt',(.24,.19,.31),.83,0,0,.32,1),
    ('Stone',(.37,.30,.43),.8,0,0,.24,1),
    ('DarkStone',(.095,.073,.13),.87,0,0,.20,1),
    ('Bronze',(.43,.26,.105),.43,.72,0,.3,1),
    ('Steel',(.28,.31,.34),.47,.78,0,.28,1),
    ('Rust',(.40,.165,.065),.89,.23,0,.65,1),
    ('Paint',(.57,.34,.09),.66,.42,0,.38,1),
    ('Rubber',(.035,.038,.046),.91,0,0,.28,1),
    ('Ivory',(.63,.47,.32),.68,0,0,.2,1),
    ('Gills',(.83,.60,.32),.65,0,.10,.15,1),
    ('Cap',(.43,.20,.56),.53,0,0,.35,1),
    ('CapEdge',(.60,.36,.71),.58,0,0,.26,1),
    ('Moss',(.10,.20,.065),.97,0,0,.8,1),
    ('Crystal',(.43,.22,.69),.28,.12,.04,.1,1),
    ('CrystalLight',(.68,.44,.84),.3,.08,.02,.08,1),
    ('Amber',(1,.36,.055),.42,.15,.65,.06,1),
    ('Waste',(.31,.63,.14),.44,0,.18,.3,1),
    ('Glass',(.24,.36,.29),.21,.16,0,.07,.16),
]:
    if selected:
        mat=bpy.data.materials.get('env_v2_' + key)
        if mat:M[key]=mat
    else:
        texture_material(key,c,rough,metal,glow,grain,alpha)

if not selected or 'BrokenDuct' in selected:
    if selected and 'env_v2_DuctPlate' in bpy.data.materials:
        M['DuctPlate']=bpy.data.materials['env_v2_DuctPlate']
    else:
        texture_material('DuctPlate',(.36,.18,.075),.66,.34)
if not selected or 'StellarRemnant' in selected:
    texture_material('RemnantShell',(.25,.16,.33),.78,.05)
if concept_revision:
    texture_material('Lichen',(.34,.39,.125),.92,grain=.54)
if not selected or 'WasteTank' in selected:
    waste_tank.materials(ART, M, SPEC)


def mesh(name, verts, faces, mat, smooth=False):
    data=bpy.data.meshes.new(name);data.from_pydata(verts,[],faces);data.update()
    ob=bpy.data.objects.new(name,data);CURRENT.objects.link(ob);data.materials.append(M[mat])
    for p in data.polygons:p.use_smooth=smooth
    return ob


def register(ob,name,mat):
    ob.name=name;ob.data.materials.append(M[mat])
    for c in list(ob.users_collection):c.objects.unlink(ob)
    CURRENT.objects.link(ob)
    return ob


def box(name,p,size,mat,bevel=.035,rotation=(0,0,0)):
    bpy.ops.mesh.primitive_cube_add(size=1,location=p,rotation=rotation)
    ob=bpy.context.object;ob.scale=size;bpy.ops.object.transform_apply(location=False,rotation=False,scale=True)
    register(ob,name,mat)
    if bevel:
        mod=ob.modifiers.new('Fabricated or chipped edge','BEVEL');mod.width=bevel;mod.segments=1
        bpy.ops.object.modifier_apply(modifier=mod.name)
    return ob


def ellipsoid(name,p,size,mat,seg=16,rings=8):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=seg,ring_count=rings,location=p)
    ob=bpy.context.object;ob.scale=size;bpy.ops.object.transform_apply(location=False,rotation=False,scale=True)
    register(ob,name,mat)
    for f in ob.data.polygons:f.use_smooth=True
    return ob


def lathe(name,profile,p,mat,seg=32,rotation=(0,0,0),smooth=False):
    # Closed cross section: first/last profile edge supplies wall/inner surface.
    verts=[];faces=[];nr=len(profile)
    for r,z in profile:
        for i in range(seg):
            a=TAU*i/seg;verts.append((r*math.cos(a),r*math.sin(a),z))
    for j in range(nr):
        k=(j+1)%nr
        for i in range(seg):faces.append((j*seg+i,j*seg+(i+1)%seg,k*seg+(i+1)%seg,k*seg+i))
    ob=mesh(name,verts,faces,mat,smooth);ob.location=p;ob.rotation_euler=rotation
    return ob


def cylinder(name,p,r,depth,mat,seg=12,rotation=(0,0,0)):
    bpy.ops.mesh.primitive_cylinder_add(vertices=seg,radius=r,depth=depth,location=p,rotation=rotation)
    return register(bpy.context.object,name,mat)


def torus(name,p,r,thick,mat,rotation=(0,0,0),seg=32):
    return lathe(name,[(r+math.cos(a*TAU/6)*thick,math.sin(a*TAU/6)*thick) for a in range(6)],p,mat,seg,rotation,True)


def sweep(name,points,radii,mat,sides=8,steps=3,flatten=1,surface_hosts=None,outer_origin=None):
    """Tapered Catmull-Rom closed sweep; roots/veins/cables have actual volume."""
    pp=[Vector(p) for p in points]; rr=[radii]*len(pp) if isinstance(radii,(int,float)) else radii
    centres=[];rs=[]
    for k in range(len(pp)-1):
        p0,p1,p2,p3=pp[max(0,k-1)],pp[k],pp[k+1],pp[min(len(pp)-1,k+2)]
        for j in range(steps):
            t=j/steps
            centres.append((2*p1+(p2-p0)*t+(2*p0-5*p1+4*p2-p3)*t*t+(-p0+3*p1-3*p2+p3)*t*t*t)*.5)
            rs.append(rr[k]*(1-t)+rr[k+1]*t)
    centres.append(pp[-1]);rs.append(rr[-1]);verts=[];faces=[]
    if surface_hosts and outer_origin is not None:
        # Follow the outside of the complete outcrop. Nearest-point projection
        # can jump behind an adjacent shelf and cut a continuous root in half.
        rays=[]; distances=[]
        for c in centres:
            ray=(c-outer_origin).normalized()
            origin=outer_origin+ray*12
            hits=[]
            for host in surface_hosts:
                found,hit,_,_=host.ray_cast(origin,-ray,distance=24)
                if found:
                    hits.append((hit-outer_origin).dot(ray))
            rays.append(ray)
            distances.append(max(hits) if hits else (c-outer_origin).length)
        for j,ray in enumerate(rays):
            # Ease across the step at an exposed ledge, retaining outside contact.
            lo=max(0,j-3); hi=min(len(rays),j+4)
            radius=max(distances[k]-.10*abs(j-k) for k in range(lo,hi))
            centres[j]=outer_origin+ray*(radius+rs[j]*.17)
    elif surface_hosts:
        for j,c in enumerate(centres):
            hits=[]
            for host in surface_hosts:
                ok,co,normal,index=host.closest_point_on_mesh(c)
                if ok:hits.append(((co-c).length_squared,co,normal))
            if hits:
                _,co,normal=min(hits,key=lambda item:item[0]);centres[j]=co-normal*rs[j]*.30
    previous_u=None
    for j,c in enumerate(centres):
        tan=(centres[min(j+1,len(centres)-1)]-centres[max(0,j-1)]).normalized()
        ref=Vector((0,0,1)) if abs(tan.z)<.92 else Vector((0,1,0))
        u=tan.cross(ref).normalized()
        if outer_origin is not None and previous_u is not None:
            transported=previous_u-tan*previous_u.dot(tan)
            if transported.length_squared>1e-8:
                u=transported.normalized()
        previous_u=u
        v=tan.cross(u).normalized()
        for k in range(sides):
            a=TAU*k/sides;verts.append(tuple(c+u*math.cos(a)*rs[j]+v*math.sin(a)*rs[j]*flatten))
    for j in range(len(centres)-1):
        for k in range(sides):
            a=j*sides+k;b=j*sides+(k+1)%sides;faces.append((a,b,b+sides,a+sides))
    faces.extend([tuple(range(sides-1,-1,-1)),tuple((len(centres)-1)*sides+k for k in range(sides))])
    return mesh(name,verts,faces,mat,True)


def extrude(name,outline,z0,z1,mat,bevel=0):
    n=len(outline);v=[(x,y,z) for z in (z0,z1) for x,y in outline]
    f=[tuple(range(n-1,-1,-1)),tuple(n+i for i in range(n))]+[(i,(i+1)%n,(i+1)%n+n,i+n) for i in range(n)]
    ob=mesh(name,v,f,mat)
    if bevel:
        bpy.context.view_layer.objects.active=ob;ob.select_set(True)
        mod=ob.modifiers.new('Stone edge relief','BEVEL');mod.width=bevel;mod.segments=1
        bpy.ops.object.modifier_apply(modifier=mod.name);ob.select_set(False)
    return ob


def clipped_rect(w,d,c):
    return [(-w/2+c,-d/2),(w/2-c,-d/2),(w/2,-d/2+c),(w/2,d/2-c),(w/2-c,d/2),(-w/2+c,d/2),(-w/2,d/2-c),(-w/2,-d/2+c)]


def cut_polygon(poly,positive):
    result=[]
    def val(p):return p[1]-.23*p[0]-.34
    for a,b in zip(poly,poly[1:]+poly[:1]):
        av,bv=val(a),val(b);aa=(av>=0)==positive;bb=(bv>=0)==positive
        if aa:result.append(a)
        if aa!=bb:
            t=av/(av-bv);result.append((a[0]+(b[0]-a[0])*t,a[1]+(b[1]-a[1])*t))
    return result


def voronoi_cells(outline,seeds):
    """Convex fracture cells, clipped without external libraries or booleans."""
    result=[]
    for i,(x,y) in enumerate(seeds):
        poly=list(outline)
        for j,(a,b) in enumerate(seeds):
            if i==j:continue
            nx,ny=a-x,b-y;limit=(a*a+b*b-x*x-y*y)*.5
            clipped=[]
            for p,q in zip(poly,poly[1:]+poly[:1]):
                pv=p[0]*nx+p[1]*ny-limit;qv=q[0]*nx+q[1]*ny-limit
                if pv<=0:clipped.append(p)
                if (pv<=0)!=(qv<=0):
                    t=pv/(pv-qv);clipped.append((p[0]+(q[0]-p[0])*t,p[1]+(q[1]-p[1])*t))
            poly=clipped
            if not poly:break
        result.append(poly)
    return result


def rock(name,p,size,seed,moss=False):
    rng=random.Random(seed);n=9;angles=[TAU*i/n+rng.uniform(-.09,.09) for i in range(n)]
    radii=[rng.uniform(.79,1.13) for _ in angles]
    verts=[];faces=[]
    for layer,(factor,z) in enumerate(((.84,0),(1,.24),(.91,.7),(.65,1))):
        for i,a in enumerate(angles):
            verts.append((p[0]+math.cos(a)*radii[i]*size[0]*factor*.5+layer*.045*size[0],
                          p[1]+math.sin(a)*radii[i]*size[1]*factor*.5,
                          p[2]+size[2]*(z+(rng.uniform(-.04,.04) if layer else 0))))
    for j in range(3):
        for i in range(n):faces.append((j*n+i,j*n+(i+1)%n,(j+1)*n+(i+1)%n,(j+1)*n+i))
    faces.extend([tuple(range(n-1,-1,-1)),tuple(3*n+i for i in range(n))])
    ob=mesh(name,verts,faces,'Basalt');ob.data.materials.append(M['Stone']);ob.data.materials.append(M['DarkStone'])
    for f in ob.data.polygons:f.material_index=rng.choices([0,1,2],[.6,.25,.15])[0]
    if moss:
        # Surface-conforming patches copied from selected upward rock faces.
        for face in ob.data.polygons:
            if face.normal.z>.3 and rng.random()<.92:
                pv=[Vector(ob.data.vertices[k].co) for k in face.vertices];cent=sum(pv,Vector())/len(pv)
                border=[]
                for a,b in zip(pv,pv[1:]+pv[:1]):
                    border.extend((a,a.lerp(b,.33),a.lerp(b,.67)))
                patch=[tuple(cent+(v-cent)*rng.uniform(.72,.99)+face.normal*.018) for v in border]
                patchob=mesh(name+' / attached moss',patch,[tuple(range(len(patch)))],'Moss')
                sol=patchob.modifiers.new('Moss contact layer','SOLIDIFY');sol.thickness=.035
                if rng.random()<.55:
                    clump=ellipsoid(name+' / attached moss cushion',tuple(cent+face.normal*.025),(.12,.10,.065),'Moss',12,6)
                    clump.rotation_euler=Vector((0,0,1)).rotation_difference(face.normal).to_euler()
    return ob


def sarcophagus():
    outer=clipped_rect(1.78,3.38,.24);inner=clipped_rect(1.47,3.05,.17)
    verts=[];faces=[]
    # bottom, outer upper rim, inner rim, inner floor: a genuine thick container
    for poly,z in ((outer,.06),(outer,.82),(inner,.82),(inner,.24)):
        verts.extend((x,y,z) for x,y in poly)
    for j in range(3):
        for i in range(8):faces.append((j*8+i,j*8+(i+1)%8,(j+1)*8+(i+1)%8,(j+1)*8+i))
    faces.extend([tuple(range(7,-1,-1)),tuple(24+i for i in range(8))])
    mesh('Thick mineral vessel with hollow interior',verts,faces,'DarkStone')
    extrude('Lower bevelled stone foot',clipped_rect(1.84,3.43,.25),.02,.20,'Basalt',.04)
    lid=clipped_rect(1.94,3.51,.27)
    extrude('Recessed solid backing under lid fractures',lid,.84,.91,'DarkStone',.025)
    seeds=[(-.55,-1.30),(.48,-1.15),(-.50,-.42),(.43,-.25),(-.61,.39),(.09,.67),(.63,.51),(-.45,1.33),(.46,1.41)]
    cells=voronoi_cells(lid,seeds)
    for i,poly in enumerate(cells):
        center=Vector((sum(p[0] for p in poly)/len(poly),sum(p[1] for p in poly)/len(poly)))
        inset=[]
        for p in poly:
            diff=Vector(p)-center;inset.append(tuple(center+diff*(max(0,diff.length-.012)/diff.length)))
        extrude('Chipped lid stone fragment '+str(i),inset,.90,1.10+(.006 if i%3==0 else 0),'Stone' if i%4 else 'Basalt',.012)
        # Warm slivers sit below the stone surface inside physical gaps, never above.
        for p,q in zip(poly,poly[1:]+poly[:1]):
            mid=((p[0]+q[0])*.5,(p[1]+q[1])*.5)
            distances=sorted((mid[0]-a)**2+(mid[1]-b)**2 for a,b in seeds)
            if abs(distances[0]-distances[1])<.00001:
                sweep('Recessed amber mineral seam',[(p[0],p[1],1.074),(q[0],q[1],1.074)],.006,'Amber',5,1,.45)
    # Raised architectural rim surrounds recessed carved centre; no rune billboards.
    rim=clipped_rect(1.65,3.2,.25)
    sweep('Inset bronze perimeter',[(x,y,1.108) for x,y in rim+[rim[0]]],.018,'Bronze',6,1,.36)
    cylinder('Eightfold medallion',(0,-.26,1.115),.20,.025,'Bronze',8)
    for i in range(8):
        a=TAU*i/8
        sweep('Eight-spoke relief '+str(i),[(math.cos(a)*.18,-.26+math.sin(a)*.18,1.127),
              (math.cos(a)*.53,-.26+math.sin(a)*.63,1.127)],.022,'Bronze',4,1,.3)
    for side in (-1,1):
        for y in (-1.04,.91):
            box('Thick clamp vertical cheek',(side*.96,y,.67),(.16,.30,.58),'Bronze',.03)
            box('Thick clamp cap over lid',(side*.85,y,1.09),(.34,.30,.11),'Bronze',.02)
            for z in (.52,.82):cylinder('Clamp through pin',(side*1.05,y,z),.047,.055,'Steel',8,(0,math.pi/2,0))
    for side in (-1,1):
        for i in range(3):
            y=-1.05+i*1.02
            outline=[(-.44,-.26),(.37,-.26),(.47,-.15),(.45,.18),(.32,.27),(-.40,.25),(-.47,.11)]
            cellseeds=[(-.18,-.04),(.24,.06)] if i%2==0 else [(-.13,.13),(.18,-.12)]
            for j,poly in enumerate(voronoi_cells(outline,cellseeds)):
                center=Vector((sum(p[0] for p in poly)/len(poly),sum(p[1] for p in poly)/len(poly)))
                poly=[tuple(center+(Vector(p)-center)*.98) for p in poly]
                ob=extrude('Chipped side facing '+str(i)+' / '+str(j),poly,0,.075,'Basalt',.012)
                ob.rotation_euler=(math.pi/2,0,side*math.pi/2);ob.location=(side*.89,y,.49)
        # Both end walls receive volumetric mineral facings, removing the black blank plane.
        for j,poly in enumerate(voronoi_cells(clipped_rect(1.30,.55,.055),[(-.40,.05),(.05,-.11),(.41,.16)])):
            center=Vector((sum(p[0] for p in poly)/len(poly),sum(p[1] for p in poly)/len(poly)))
            poly=[tuple(center+(Vector(p)-center)*.975) for p in poly]
            ob=extrude('Fractured end-wall stone '+str(j),poly,0,.085,'Basalt',.012)
            ob.rotation_euler=(side*math.pi/2,0,0);ob.location=(0,-side*1.69,.49)


def stellar_remnant():
    # The rim and all five swept horns share vertices. Twist by radius so the
    # points curl back without pinching or intersecting the neighbouring ray.
    count=100
    def surface(a,t):
        offset=math.atan2(math.sin(5*a),math.cos(5*a))/math.pi
        lobe=(1-abs(offset))**1.65
        rim=.56+.032*math.sin(3*a+.4)
        radius=rim+(1.30+1.91*lobe-rim)*t
        bend=a+1.06*((radius-rim)/2.68)**1.60+.17
        crown=(.88+.08*math.sin(3*a))*(1-t)
        ridge=(.19+.57*lobe)*math.sin(math.pi*t)
        h=.12+crown+ridge+.46*lobe*t**6
        return Vector((radius*math.cos(bend),radius*math.sin(bend),h))

    verts=[]; faces=[]; slots=[]
    def ring(points):
        start=len(verts);verts.extend(points)
        return list(range(start,start+count))
    def join(first,second,material):
        for i in range(count):
            j=(i+1)%count
            faces.append((first[i],first[j],second[j],second[i]))
            slots.append(material(i))
    angles=[TAU*i/count for i in range(count)]
    inner=ring([Vector((.27*math.cos(a+.17),.27*math.sin(a+.17),.14)) for a in angles])
    lip=ring([surface(a,0) for a in angles])
    join(inner,lip,lambda i:2)
    prev=lip
    for t in (.065,.18,.32,.49,.68,.82,.93,1):
        outer=ring([surface(a,t) for a in angles])
        join(prev,outer,lambda i:0)
        prev=outer
    underside=ring([(v.x*.977,v.y*.977,max(.025,v.z-(.064+.18*(1-math.cos(5*a))*.5)))
                    for a,v in ((a,surface(a,1)) for a in angles)])
    join(prev,underside,lambda i:0)
    sole=ring([(.61*math.cos(a+.17),.61*math.sin(a+.17),0) for a in angles])
    join(underside,sole,lambda i:2)
    faces.extend((tuple(reversed(sole)),tuple(inner)));slots.extend((2,2))
    shell=mesh('Collapsed five-ray mineral shell',verts,faces,'RemnantShell')
    shell.data.materials.append(M['Stone']);shell.data.materials.append(M['DarkStone'])
    for poly,slot in zip(shell.data.polygons,slots):poly.material_index=slot


def crystals():
    rock('Crystal host stone',(0,0,0),(2.8,2.7,.48),401)
    shards=[(0,0,2.2,.43),(-.74,-.35,1.2,.26),(.72,.35,1.42,.30),(-.32,.9,.95,.22),(.84,-.61,.80,.23),(-.97,.52,.62,.19)]
    for k,(x,y,h,r) in enumerate(shards):
        v=[];f=[];lean=Vector((.14*(k%3-1),.12*((k+1)%3-1),0))
        for z,factor in ((.18,.72),(h*.60,1),(h*.79,.81)):
            for i in range(6):
                a=TAU*i/6+.2*k;v.append((x+r*factor*math.cos(a)+lean.x*z,y+r*factor*math.sin(a)+lean.y*z,z))
        v.append((x+lean.x*h+r*.12,y+lean.y*h-r*.12,h))
        for j in range(2):
            for i in range(6):f.append((j*6+i,j*6+(i+1)%6,(j+1)*6+(i+1)%6,(j+1)*6+i))
        for i in range(6):f.append((12+i,12+(i+1)%6,18))
        f.append(tuple(range(5,-1,-1)))
        o=mesh('Embedded prismatic crystal '+str(k),v,f,'Crystal');o.data.materials.append(M['CrystalLight'])
        for face in o.data.polygons:face.material_index=int(face.index%6 in (0,4))
    for i in range(5):
        a=i*2.4;rock('Small crystal root stone',(math.cos(a)*.9,math.sin(a)*.9,.05),(.5,.6,.32),500+i)


def rock_cluster():
    rock('Broad fractured main slab',(-.8,.1,0),(3.2,3.15,2.95),10)
    rock('Lower paired slab',(1.4,-.1,0),(2.5,2.45,1.65),11)
    for i in range(5):
        rock('Grounded spall '+str(i),(-1.9+i*.88,-1.35,.02),(.5,.6,.22),15+i)


def mushroom(p=(0,0,0),height=7.5,radius=3.8,seed=1,detail=1):
    rng=random.Random(seed);x,y,z=p;seg=64 if detail else 40;nr=10 if detail else 7;capz=z+height*.80
    phase=rng.uniform(-1,1)
    def cap_radius(t,a):
        return radius*t*(1+.065*math.cos(7*a+phase)+.032*math.sin(3*a-.8)+.02*math.cos(13*a))
    def lip(a):
        return .057*math.cos(7*a+phase)+.053*math.sin(3*a-.8)
    def ctop(t,a):
        ribs=.045*math.cos(7*a+phase+t*.85)*math.sin(math.pi*t)
        return capz+radius*(.43*(1-t*t)**.78+ribs+lip(a)*t*t)
    def cbottom(t,a):
        return capz+radius*(-.57*(1-t)**1.65+lip(a)*t*t)
    verts=[];faces=[]
    for lower in (False,True):
        for j in range(nr+1):
            t=.012+(1-.012)*j/nr
            for i in range(seg):
                a=TAU*i/seg;r=cap_radius(t,a)
                h=cbottom(t,a) if lower else ctop(t,a)
                if lower:h-=radius*.055
                verts.append((x+math.cos(a)*r,y+math.sin(a)*r,h))
    layer=(nr+1)*seg
    for low in (0,1):
        for j in range(nr):
            for i in range(seg):
                a=low*layer+j*seg+i;b=low*layer+j*seg+(i+1)%seg
                f=(a,b,b+seg,a+seg)
                faces.append(tuple(reversed(f)) if low else f)
    for i in range(seg):
        a=nr*seg+i;b=nr*seg+(i+1)%seg;faces.append((a,a+layer,b+layer,b))
        faces.append((i,(i+1)%seg,(i+1)%seg+layer,i+layer))
    o=mesh('Closed scalloped cap',verts,faces,'Cap',True);o.data.materials.append(M['Ivory']);o.data.materials.append(M['CapEdge'])
    for f in o.data.polygons:
        f.material_index=1 if f.index>=nr*seg and f.index<2*nr*seg else (2 if f.index>=2*nr*seg or (f.index//seg==nr-1) else 0)
    # A bent trunk bears the crown. Each buttress passes through the trunk and
    # flares into an actual plate on the underside, leaving open windows below.
    sweep('Twisted fused stem',[(x,y,z),(x+.13*radius,y-.08*radius,z+height*.24),
          (x-.055*radius,y+.04*radius,z+height*.43),(x,y,cbottom(.09,0))],
          [radius*.14,radius*.105,radius*.14,radius*.20],'Ivory',12 if detail else 9,4)
    for k in range(9 if detail else 6):
        a=TAU*k/(9 if detail else 6)+.16
        def root_point(t,angle,h):
            return (x+radius*t*math.cos(angle),y+radius*t*math.sin(angle),h)
        points=[root_point(.91,a-.35,z+.015),root_point(.58,a-.23,z+height*.055),
                root_point(.34,a+.09,z+height*.17),root_point(.12,a+.50,z+height*.41),
                root_point(.23,a+.36,cbottom(.23,a+.36)-radius*.16),
                root_point(.53,a+.12,cbottom(.53,a+.12)-radius*.08),
                root_point(.79,a,cbottom(.79,a)-radius*.06)]
        sweep('Ivory buttress into gill',points,[radius*v for v in (.013,.06,.073,.079,.078,.045,.009)],'Ivory',8,4)
        if detail:
            sweep('Fork over root gap',[points[1],root_point(.40,a+.29,z+height*.12),
                  root_point(.27,a+.57,z+height*.23),points[3]],
                  [radius*v for v in (.036,.044,.036,.052)],'Ivory',7,3)
    # Separate thick radial gills, tapered and connected into the underside.
    ng=32 if detail else 16
    for k in range(ng):
        radial=TAU*k/ng;v=[];f=[];steps=10 if detail else 7
        for j in range(steps):
            t=.09+.89*j/(steps-1);a=radial+.16*(1-t)**2;r=cap_radius(t,a);h=cbottom(t,a)-radius*.055
            d=radius*(.14*math.sin(math.pi*t)+.014);w=radius*.016*(.6+t)
            side=Vector((-math.sin(a),math.cos(a),0));c=Vector((x+math.cos(a)*r,y+math.sin(a)*r,h+.012))
            for q in (c-side*w,c+side*w,c+side*w*.40-Vector((0,0,d)),c-side*w*.40-Vector((0,0,d))):v.append(tuple(q))
        for j in range(steps-1):
            for q in range(4):f.append((j*4+q,j*4+(q+1)%4,(j+1)*4+(q+1)%4,(j+1)*4+q))
        f.extend([(3,2,1,0),tuple((steps-1)*4+q for q in range(4))])
        plate=mesh('Sculpted radial plate gill '+str(k),v,f,'Ivory',True)
        plate.data.materials.append(M['Gills'])
        for face in plate.data.polygons:
            # Warm folds flank the pale structural ribs. The trailing edges catch fine light.
            face.material_index=int(face.index%4==2 or (k%2==0 and face.index%4==1))
    for k in range(16 if detail else 6):
        a=k*2.399;t=rng.uniform(.22,.84);r=cap_radius(t,a)
        ellipsoid('Attached cap nodule',(x+math.cos(a)*r,y+math.sin(a)*r,ctop(t,a)-radius*.012),
                  (radius*.07,radius*.055,radius*.021),'CapEdge',12,6)


def giant_mushroom():
    mushroom(seed=170)
    rock('Root foundation',(.1,.15,0),(2.5,2.4,.6),33,True)


def mushroom_cluster():
    rock('Colony contact stone',(0,0,0),(3.5,2.7,.42),89,True)
    for i,(p,h,r) in enumerate([((-.5,.32,.15),2.6,1.20),((.91,-.13,.13),1.6,.83),((-.7,-.8,.12),.82,.53)]):
        mushroom(p,h,r,900+i,0)


def rooted_concept_rock():
    # MY04 has a sloping, fractured mass with roots visible around the shoulders.
    shelves = [
        ((.10, .23, 0), (3.22, 2.95, 3.72)),
        ((-.88, .16, 0), (2.25, 2.72, 2.79)),
        ((1.34, .25, 0), (1.89, 2.25, 2.44)),
        ((-1.87, -.08, 0), (1.63, 2.20, 1.42)),
        ((.31, -1.04, 0), (1.94, 1.39, 1.64)),
        ((1.72, -.71, 0), (1.56, 1.19, .74)),
        ((-1.28, .96, 0), (1.67, 1.10, 1.13)),
    ]
    hosts = []
    for i, (base, size) in enumerate(shelves):
        host = rock('Fractured mycelium shelf ' + str(i), base, size, 960+i, True)
        host.data.materials.append(M['RemnantShell'])
        for face in host.data.polygons:
            if face.material_index == 0:
                face.material_index = 3
        hosts.append(host)
    for piece in CURRENT.objects:
        if piece.data.materials and piece.data.materials[0] == M['Moss']:
            piece.data.materials[0] = M['Lichen']

    def on_slope(angle, spread, height):
        return (.08 + 2.38*spread*math.cos(angle), .10 + 1.66*spread*math.sin(angle), height)

    core = Vector((.08,.18,1.24))
    roots = []
    count = 5
    for i in range(count):
        a = TAU*i/count + .12
        roots.append([
            on_slope(a-.21, 1.13, .08),
            on_slope(a, .98, .43),
            on_slope(a+.28, .83, 1.24+.17*math.sin(a)),
            on_slope(a+.51, .65, 2.32+.18*math.cos(a)),
            on_slope(a+.83, .45, 3.18),
            on_slope(a+1.12, .31, 3.52),
        ])
    for i, points in enumerate(roots):
        a = TAU*i/count + .12
        neighbour = roots[(i-1) % count]
        sweep('Climbing ivory buttress', points, [.018,.146,.180,.151,.078,.013],
              'Ivory', 10, 5, surface_hosts=hosts, outer_origin=core)
        sweep('Saddle between climbing roots',
              [points[2],on_slope(a+.06,.80,1.56),on_slope(a-.25,.72,1.88),neighbour[3]],
              [.134,.080,.082,.101], 'Ivory', 9, 5, surface_hosts=hosts, outer_origin=core)
        sweep('Low fork around a basalt shelf',
              [points[2],on_slope(a+.51,.91,.81),on_slope(a+.71,1.00,.32),on_slope(a+.88,1.14,.07)],
              [.124,.098,.055,.012], 'Ivory', 9, 5, surface_hosts=hosts, outer_origin=core)
        sweep('Tip following the upper ledge',
              [points[3],on_slope(a+.27,.64,2.75),on_slope(a+.06,.49,3.08)],
              [.124,.069,.010], 'Ivory', 8, 4, surface_hosts=hosts, outer_origin=core)


def mycelium_rock():
    if concept_revision:
        return rooted_concept_rock()
    hosts=[rock('Primary host rock',(-.5,.2,0),(4.1,3.5,3.8),60,True),
           rock('Low host rock',(1.7,-.4,0),(2.6,2.6,1.35),61,True)]
    # Surface-fitted front growth; no detached climbing curves.
    branches=[([(-1.9,-1.14,.14),(-1.1,-1.45,.55),(-.65,-1.52,1.3),(-.43,-1.41,2.3),(-.15,-1.0,3.5)],[.055,.15,.19,.12,.022]),
              ([(-.65,-1.52,1.3),(.2,-1.48,1.8),(.7,-1.22,2.4),(.78,-.6,3.16)],[.15,.11,.06,.018]),
              ([(-.43,-1.41,2.3),(-1.08,-1.37,2.7),(-1.55,-.9,3.3)],[.12,.075,.018]),
              ([(-.65,-1.52,1.3),(.13,-1.51,.62),(1.35,-1.38,.2),(2.37,-.7,.12)],[.16,.12,.065,.018])]
    for i,(points,r) in enumerate(branches):sweep('Surface-fitted mycelium branch '+str(i),points,r,'Ivory',8,6,surface_hosts=hosts)
    for i in range(6):
        x=-1.6+i*.48
        sweep('Fine attached bifurcating mycelium',[(x,-1.25,.4+i*.31),(x+.35,-1.45,.8+i*.25),(x+.45,-1.0,1.2+i*.22)],
              [.045,.026,.009],'Ivory',6,5,surface_hosts=hosts)
    mushroom((1.5,-.1,1.2),.95,.7,678,0)


def duct():
    rot=(math.pi/2,0,0)
    # Axial depth with inner cylinder and visibly thick irregular torn rear edge.
    seg=48;verts=[];faces=[]
    for layer in range(4):
        for i in range(seg):
            a=TAU*i/seg;rear=2.06+.32*math.sin(a*3)+.13*math.cos(a*11)
            r=1.79 if layer in (0,1) else 1.66
            if layer in (1,2):r+=.12*math.sin(5*a+.5)+.065*math.cos(9*a)
            y=-.62 if layer in (0,3) else rear
            verts.append((math.cos(a)*r,y,1.98+math.sin(a)*r))
    for j in range(4):
        for i in range(seg):faces.append((j*seg+i,j*seg+(i+1)%seg,((j+1)%4)*seg+(i+1)%seg,((j+1)%4)*seg+i))
    o=mesh('Thick torn steel sleeve',verts,faces,'Steel');o.data.materials.append(M['Rust'])
    for f in o.data.polygons:f.material_index=int(f.index//seg==1)
    # Separate rolled plates follow the bore. The recess under each joint stays
    # visible in grazing light, and the missing rear plating exposes the torn wall.
    def plate_point(a,y,r):
        return (math.cos(a)*r,y,1.98+math.sin(a)*r)
    for row,(front,back) in enumerate(((-.56,.49),(.53,1.53))):
        for panel in range(10):
            if row==1 and panel in (1,8):continue
            a0=TAU*(panel+.46*row)/10+.012;a1=a0+TAU/10-.025
            v=[];f=[]
            for r in (1.785,1.829):
                for i in range(5):
                    a=a0+(a1-a0)*i/4
                    chip=.13 if i==0 and (panel+row)%3==0 else 0
                    v.extend((plate_point(a,front+chip,r),plate_point(a,back,r)))
            for i in range(4):
                j=2*i
                f.extend([(j,j+2,j+3,j+1),(j+10,j+11,j+13,j+12),
                          (j,j+10,j+12,j+2),(j+1,j+3,j+13,j+11)])
            f.extend(((0,1,11,10),(8,18,19,9)))
            mesh('Lapped curved service plate',v,f,'DuctPlate')
    lathe('Bolted mouth flange',[(1.64,-.14),(1.99,-.14),(2.02,-.03),(2.02,.10),(1.65,.10)],(0,-.68,1.98),'DuctPlate',48,rot)
    lathe('Inner mouth lip',[(1.63,-.04),(1.70,-.04),(1.70,.04),(1.63,.04)],(0,-.84,1.98),'Steel',48,rot)
    for i in range(16):
        a=TAU*i/16
        px=math.cos(a)*1.86;pz=1.98+math.sin(a)*1.86
        cylinder('Flange oxide washer',(px,-.798,pz),.113,.045,'Rust',12,rot)
        cylinder('Flange hex bolt',(px,-.837,pz),.082,.080,'Steel',6,rot)
    for y in (-.30,.58,1.48):
        lathe('Recessed bore stiffener',[(1.61,-.04),(1.66,-.04),(1.66,.05),(1.61,.05)],(0,y,1.98),'Rust',48,rot)
    for y in (.3,1.45):
        lathe('Welded stiffening hoop',[(1.77,-.06),(1.84,-.06),(1.84,.06),(1.77,.06)],(0,y,1.98),'Rust',48,rot)
    for x in (-1.45,1.45):
        box('Anchored saddle base',(x,.45,.12),(.72,1.85,.24),'Steel',.055)
        # Triangular saddle upright with broad foot, not floating torus supports.
        side=1 if x>0 else -1
        verts=[(side*1.10,-.1,.23),(side*1.80,-.1,.23),(side*1.72,-.1,1.45),(side*1.45,-.1,.92)]
        verts += [(a,b+.8,c) for a,b,c in verts]
        mesh('Saddle gusset',verts,[(0,3,2,1),(4,5,6,7),(0,1,5,4),(1,2,6,5),(2,3,7,6),(3,0,4,7)],'Paint')
        for y in (-.25,1.12):cylinder('Foot anchor',(x,y,.26),.072,.08,'Steel',6)
    for i in range(8):
        a=TAU*i/8;rad=1.805
        sweep('Longitudinal welded seam',[(math.cos(a)*rad,-.5,1.98+math.sin(a)*rad),(math.cos(a)*rad,2.17,1.98+math.sin(a)*rad)],.018,'Rust',5,1)


def tank():
    waste_tank.build(mesh, sweep, ellipsoid)


def transform_new(before,translation,rotation):
    matrix=Matrix.Translation(Vector(translation))@rotation
    for o in set(CURRENT.objects)-before:o.matrix_world=matrix@o.matrix_world


def casing(p,size,angle=0,tilt=0):
    before=set(CURRENT.objects);w,d,h=size
    # Designed fabricated shell: corner ribs, recessed plates, damaged strips.
    box('Scrapped machine housing',(0,0,h*.5),(w,d,h),'Rust',.08)
    box('Recessed dark front panel',(0,-d*.5-.015,h*.53),(w*.77,.055,h*.72),'Steel',.035)
    for sx in (-1,1):
        box('Raised vertical corner rib',(sx*w*.43,-d*.5-.06,h*.5),(w*.08,.09,h*.94),'Paint',.016)
    for zz in (.12,.87):
        box('Front cross rib',(0,-d*.5-.07,h*zz),(w*.96,.12,h*.07),'Steel',.018)
        for sx in (-1,1):
            cylinder('Casing fastening bolt',(sx*w*.43,-d*.5-.14,h*zz),.038,.035,'Steel',6,(math.pi/2,0,0))
    box('Top hatch plate',(0,0,h+.015),(w*.68,d*.71,.06),'Steel',.03)
    for zz in (.40,.49,.58):box('Vent recessed louvre',(0,-d*.5-.052,h*zz),(w*.42,.025,h*.028),'Rubber',.005)
    transform_new(before,p,Matrix.Rotation(angle,4,'Z')@Matrix.Rotation(tilt,4,'Y'))


def scrap():
    for p,s,a,t in [((-1.25,.4,0),(1.6,1.5,1.15),.16,.10),((.60,.80,0),(1.6,1.4,1.15),-.32,-.08),
                    ((-.80,.55,1.04),(1.5,1.25,1.0),.31,-.18),((1.50,.35,.06),(1.3,1.0,1.10),-.6,.28),
                    ((-1.75,-.65,.02),(1.4,.8,.82),-.55,-.22)]:casing(p,s,a,t)
    # Curved discarded robot carapace and two mounting ears, inert salvage.
    seg=18;v=[];f=[]
    for y,r in ((-1.70,.97),(-.9,.97),(-.9,.87),(-1.70,.87)):
        for i in range(seg+1):
            a=.04+math.pi*.94*i/seg;v.append((.7+math.cos(a)*r,y,.10+math.sin(a)*r*.65))
    n=seg+1
    for j in range(4):
        for i in range(seg):f.append((j*n+i,j*n+i+1,((j+1)%4)*n+i+1,((j+1)%4)*n+i))
    f.extend([(0,n,2*n,3*n),(seg,3*n+seg,2*n+seg,n+seg)])
    mesh('Discarded thick curved robot housing',v,f,'Steel')
    for x in (-.23,1.62):
        box('Salvage mounting foot',(x,-1.46,.12),(.35,.6,.24),'Paint',.03)
        cylinder('Severed hinge socket',(x,-1.45,.35),.13,.2,'Bronze',12,(math.pi/2,0,0))
    for i in range(3):
        sweep('Heavy settled cable '+str(i),[(-2.4+i*.3,-1.3,.15),(-1.4+i*.35,-1.9,.12),
              (-.3+i*.35,-1.65,.15),(.9+i*.25,-1.96,.12),(2.3,-.82+i*.4,.15)],.085,'Rubber',8,4)
    for i in range(4):
        box('Bent grounded salvage plate',(1.9-i*1.1,-.6+i*.38,.15+i*.23),(1.0,.65,.075),
            'Paint' if i%2 else 'Steel',.018,(.15,-.27,.3*i))


def beacon():
    extrude('Mineral anchor plinth',clipped_rect(.62,.62,.07),0,.20,'Basalt',.025)
    extrude('Tapered plinth body',clipped_rect(.48,.48,.07),.20,.56,'DarkStone',.035)
    box('Lower collar',(0,0,.57),(.43,.43,.10),'Bronze',.025)
    cylinder('Faceted service spine',(0,0,1.02),.11,.88,'Steel',8)
    for a in (0,math.pi/2,math.pi,math.pi*1.5):
        box('Spine bronze flute',(.105*math.cos(a),.105*math.sin(a),1.02),(.018,.018,.78),'Bronze',.004)
    box('Lamp lower frame',(0,0,1.48),(.35,.35,.10),'Bronze',.025)
    box('Amber enclosed sleeve',(0,0,1.71),(.24,.24,.42),'Amber',.018)
    for sx in (-1,1):
        for sy in (-1,1):
            box('Lantern corner mullion',(sx*.142,sy*.142,1.72),(.043,.043,.48),'Steel',.008)
            cylinder('Foundation anchor',(sx*.23,sy*.23,.22),.027,.055,'Bronze',6)
    box('Lamp protective cap',(0,0,1.99),(.39,.39,.12),'Steel',.035)
    box('Cap crown',(0,0,2.075),(.27,.27,.05),'Basalt',.02)


def pillar():
    lathe('Stepped twelve-sided tower footing',[(.05,0),(1.85,0),(1.9,.18),(1.9,.44),(1.68,.64),(1.5,.71),(1.48,.93),(.05,.93)],(0,0,0),'DarkStone',12)
    lathe('Monumental fluted mineral shaft',[(.02,.75),(1.30,.75),(1.32,1.15),(1.19,7.75),(1.34,8.35),(.02,8.35)],(0,0,0),'Basalt',12)
    for z in (1.0,4.45,8.20):
        lathe('Architectural bronze band',[(1.25,-.10),(1.47,-.10),(1.49,-.035),(1.49,.13),(1.32,.19),(1.25,.16)],(0,0,z),'Bronze',12)
    for i in range(12):
        a=TAU*i/12;rr=1.28
        box('Recessed vertical shaft rib',(math.cos(a)*rr,math.sin(a)*rr,4.6),(.18,.18,6.9),'DarkStone',.025,(0,0,a))
        for z in (2.1,5.5,7.3):
            box('Service window recess',(math.cos(a)*1.32,math.sin(a)*1.32,z),(.19,.19,.42),'DarkStone',.015,(0,0,a))
            box('Narrow inset tower light',(math.cos(a)*1.35,math.sin(a)*1.35,z),(.075,.075,.28),'Amber',.01,(0,0,a))
    lathe('Layered tower capital',[(.02,8.3),(1.36,8.3),(1.72,8.58),(1.77,8.69),(1.77,8.89),(1.56,9.0),(.02,9.0)],(0,0,0),'Stone',12)


def arcade():
    for i in range(20):
        a=math.pi*i/20+.004;b=math.pi*(i+1)/20-.004
        v=[]
        for y in (-.68,.68):
            for r,t in ((4.95,a),(5.98,a),(5.98,b),(4.95,b)):v.append((math.cos(t)*r,y,2+math.sin(t)*r))
        mesh('Carved voussoir '+str(i),v,[(0,3,2,1),(4,5,6,7),(0,1,5,4),(1,2,6,5),(2,3,7,6),(3,0,4,7)],'Stone' if i%4 else 'Basalt')
    for side in (-1,1):
        box('Arch pier foot',(side*5.48,0,.23),(1.55,1.62,.46),'DarkStone',.06)
        box('Arch pier',(side*5.48,0,1.22),(1.13,1.35,1.64),'Basalt',.04)
        box('Pier springing impost',(side*5.48,0,2.06),(1.44,1.55,.24),'Bronze',.035)
    for y in (-.72,.72):
        sweep('Intrados bronze trim',[(math.cos(math.pi*i/40)*5.10,y,2+math.sin(math.pi*i/40)*5.10) for i in range(41)],.045,'Bronze',6,1)
    box('Deep arcade cornice',(0,0,8.18),(12.7,1.8,.40),'DarkStone',.055)
    box('Cornice upper lip',(0,0,8.45),(13,1.72,.17),'Stone',.025)
    for i in range(17):
        x=(i-8)*.76
        box('Gallery baluster',(x,-.54,9.0),(.13,.14,1.05),'Bronze',.02)
    box('Gallery continuous handrail',(0,-.54,9.57),(12.8,.20,.15),'Bronze',.025)


BUILDERS=[('RockCluster',rock_cluster),('Sarcophagus',sarcophagus),('CrystalCluster',crystals),('StellarRemnant',stellar_remnant),
          ('GiantMushroom',giant_mushroom),('MushroomCluster',mushroom_cluster),('MyceliumRock',mycelium_rock),
          ('BrokenDuct',duct),('WasteTank',tank),('ScrapHeap',scrap),('Beacon',beacon),('TowerPillar',pillar),('TowerArcade',arcade)]
legacy={p['name']:p for p in json.loads((ROOT/'Assets/Astral/Art/Environment/Models/manifest.json').read_text())}
manifest={'version':2,'units':'meters','native_winding_revision':2,'unity_conversion':'(x,y,z) Blender -> (x,z,-y) Unity, determinant +1; preserve source triangle order; positive cross dot outward normal as in actual Unity Cube 10202',
          'materials':SPEC,'families':[]}


def finalise(id,col):
    # Apply all authoring modifiers, normals and transforms before UV/export.
    for ob in list(col.objects):
        bpy.ops.object.select_all(action='DESELECT');ob.select_set(True);bpy.context.view_layer.objects.active=ob
        bpy.ops.object.convert(target='MESH');bpy.ops.object.transform_apply(location=True,rotation=True,scale=True)
        for vertex in ob.data.vertices:
            if vertex.co.z<0:vertex.co.z=0
        bm=bmesh.new();bm.from_mesh(ob.data)
        bmesh.ops.remove_doubles(bm,verts=list(bm.verts),dist=.000001)
        bmesh.ops.dissolve_degenerate(bm,edges=list(bm.edges),dist=.000001)
        bmesh.ops.recalc_face_normals(bm,faces=bm.faces);bm.to_mesh(ob.data);bm.free();ob.data.update()
    allv=[v.co.copy() for ob in col.objects for v in ob.data.vertices]
    low=Vector(tuple(min(v[k] for v in allv) for k in range(3)));high=Vector(tuple(max(v[k] for v in allv) for k in range(3)))
    target=Vector(legacy[id]['dimensions']);scale=Vector(tuple(target[k]/(high[k]-low[k]) for k in range(3)))
    # Keep the original render envelope and ground pivot, NOT ColliderSize.
    centre=Vector(((low.x+high.x)*.5,(low.y+high.y)*.5,low.z))
    for ob in col.objects:
        for v in ob.data.vertices:
            co=v.co-centre;v.co=Vector((co.x*scale.x,co.y*scale.y,co.z*scale.z))
        ob.data.update()
        if id == 'WasteTank':
            continue  # Preserve the lathed trim strips, fluid contact distances and bubble IDs.
        # Local dominant-axis UVs: one repeat per 1.2 m, shared seamless maps.
        uv=ob.data.uv_layers.new(name='SurfaceMeters') if not ob.data.uv_layers else ob.data.uv_layers.active
        for poly in ob.data.polygons:
            n=poly.normal;axis=max(range(3),key=lambda a:abs(n[a]))
            ax=(1,2) if axis==0 else ((0,2) if axis==1 else (0,1))
            for li in poly.loop_indices:
                p=ob.data.vertices[ob.data.loops[li].vertex_index].co
                uv.data[li].uv=(p[ax[0]]/1.2,p[ax[1]]/1.2)
    parts=[]
    # Export grouped by material: native meshes batch naturally with existing world code.
    grouped={}
    for ob in col.objects:
        data=ob.data;data.calc_loop_triangles();uv=data.uv_layers.active.data
        for tri in data.loop_triangles:
            a,b,c=[data.vertices[k].co for k in tri.vertices]
            if (b-a).cross(c-a).length_squared<1e-16:continue
            mat=data.materials[tri.material_index].name;part=grouped.setdefault(mat,{'name':id+' / '+mat,'material':mat,'positions':[],'normals':[],'uv':[],'indices':[],'_keys':{}})
            for li in tri.loops:
                loop=data.loops[li];p=data.vertices[loop.vertex_index].co;n=data.corner_normals[li].vector;t=uv[li].uv
                # At a very tight root/gill fold, averaged normals can cross a face.
                # Keep those corners flat instead of exporting an inverted tangent frame.
                if n.dot(tri.normal)<.05:n=tri.normal
                pos=(p.x,p.z,-p.y);nor=(n.x,n.z,-n.y);tex=(t.x,t.y)
                key=tuple(round(float(v),6) for v in pos+nor+tex)
                if key not in part['_keys']:
                    part['_keys'][key]=len(part['positions']);part['positions'].append(list(pos));part['normals'].append(list(nor));part['uv'].append(list(tex))
                part['indices'].append(part['_keys'][key])
    for mat,part in sorted(grouped.items()):
        del part['_keys'];parts.append(part)
    payload={'id':id,'parts':parts,'dimensions_blender':list(target),'dimensions_unity':[target.x,target.z,target.y],
             'triangles':sum(len(p['indices'])//3 for p in parts),'source_objects':len(col.objects)}
    (ART/'Models'/(id+'.mesh.json')).write_text(json.dumps(payload,separators=(',',':')),encoding='utf-8')
    flat={**payload,'parts':[{**p,'positions':[v for a in p['positions'] for v in a],'normals':[v for a in p['normals'] for v in a],
                            'uv':[v for a in p['uv'] for v in a]} for p in parts]}
    (ART/'Models'/(id+'.unitymesh.json')).write_text(json.dumps(flat,separators=(',',':')),encoding='utf-8')
    bpy.ops.object.select_all(action='DESELECT')
    for ob in col.objects:ob.select_set(True)
    bpy.context.view_layer.objects.active=list(col.objects)[0]
    bpy.ops.export_scene.fbx(filepath=str(ART/'Models'/(id+'.fbx')),use_selection=True,object_types={'MESH'},
        apply_unit_scale=True,axis_forward='-Z',axis_up='Y',add_leaf_bones=False,bake_anim=False,mesh_smooth_type='FACE',path_mode='RELATIVE')
    record={'id':id,'triangles':payload['triangles'],'vertices':sum(len(p['positions']) for p in parts),'material_groups':len(parts),
            'source_objects':len(col.objects),'dimensions_blender':list(target),'dimensions_unity':payload['dimensions_unity'],
            'pivot_unity':[0,0,0],'preserved_render_envelope':True,'colliders_authored':False}
    manifest['families'].append(record)
    print('ENVIRONMENT V2',json.dumps(record),flush=True)


for id,build in BUILDERS:
    if selected and id not in selected: continue
    RNG.seed(id);CURRENT=bpy.data.collections.new(id);SCENE.collection.children.link(CURRENT)
    build();finalise(id,CURRENT)
    CURRENT['id']=id;CURRENT['source_reference']='Docs/Concepts/Environment/*-reference.png'
    CURRENT.hide_render=True;CURRENT.hide_viewport=True
if selected == {'WasteTank'}:
    updated = {row['id']:row for row in manifest['families']}
    manifest = json.loads((ART/'manifest.json').read_text())
    manifest['materials'].update(SPEC)
    manifest['families'] = [updated.get(row['id'], row) for row in manifest['families']]
(ART/'manifest.json').write_text(json.dumps(manifest,indent=2)+'\n',encoding='utf-8')
# Pack textures so source remains self-contained when moved; external maps also shipped.
for image in bpy.data.images:
    if image.type=='IMAGE' and image.filepath and not image.packed_file:image.pack()
SCENE['environment_props_version']=2
SCENE['notes']='Collections overlap at origin for direct meter export; enable one collection at a time.'
if selected: bpy.context.preferences.filepaths.save_version = 0
bpy.ops.wm.save_as_mainfile(filepath=str(SRC/('EnvironmentConcept.blend' if concept_revision else 'EnvironmentProps-v2.blend')))
print('ASTRAL ENVIRONMENT PROPS V2 COMPLETE', sorted(selected) if selected else len(BUILDERS),flush=True)
