"""Author the modular Astral environment in Blender; export explicit FBX assets for Unity."""
import bpy, math, random, json
from pathlib import Path
from mathutils import Vector

ROOT=Path(__file__).resolve().parents[2]
OUT=ROOT/'Assets/Astral/Art/Environment/Models'
SOURCE=ROOT/'Docs/Models/AstralEnvironment.blend'
OUT.mkdir(parents=True,exist_ok=True);SOURCE.parent.mkdir(parents=True,exist_ok=True)
bpy.ops.object.select_all(action='SELECT');bpy.ops.object.delete(use_global=False)
random.seed(71334)
M={}
def mat(name,color,metal=0,glow=0):
    m=bpy.data.materials.new('env_'+name);m.diffuse_color=(*color,1);m.use_nodes=True
    bs=m.node_tree.nodes.get('Principled BSDF');bs.inputs['Base Color'].default_value=(*color,1)
    bs.inputs['Metallic'].default_value=metal;bs.inputs['Roughness'].default_value=.72
    bs.inputs['Emission Color'].default_value=(*color,1);bs.inputs['Emission Strength'].default_value=glow
    M[name]=m;return m
mat('Stone',(.24,.23,.29));mat('DarkStone',(.12,.13,.18));mat('Bronze',(.32,.22,.13),.65)
mat('Metal',(.29,.32,.34),.7);mat('Rust',(.4,.23,.12),.45);mat('Ivory',(.56,.49,.38))
mat('Moss',(.22,.32,.15));mat('Cap',(.3,.17,.4));mat('Glass',(.18,.4,.35),.1)
mat('Amber',(.95,.46,.12),.1,3);mat('Violet',(.47,.22,.8),.05,2);mat('Waste',(.36,.86,.31),0,2)

def finish(o,name,material,bevel=0):
    o.name=name;o.data.materials.append(M[material])
    if bevel:
        mod=o.modifiers.new('Worn edges','BEVEL');mod.width=bevel;mod.segments=2
    return o
def box(name,p,scale,material,rotation=(0,0,0),bevel=.04):
    bpy.ops.mesh.primitive_cube_add(size=1,location=p,rotation=rotation);o=bpy.context.object;o.scale=scale
    bpy.ops.object.transform_apply(location=False,rotation=False,scale=True)
    return finish(o,name,material,bevel)
def sphere(name,p,scale,material,segments=20,rings=12):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=segments,ring_count=rings,location=p);o=bpy.context.object;o.scale=scale
    bpy.ops.object.transform_apply(location=False,rotation=False,scale=True)
    for face in o.data.polygons: face.use_smooth=True
    return finish(o,name,material)
def cyl(name,p,r,depth,material,rotation=(0,0,0),vertices=24):
    bpy.ops.mesh.primitive_cylinder_add(vertices=vertices,radius=r,depth=depth,location=p,rotation=rotation)
    return finish(bpy.context.object,name,material,.025)
def torus(name,p,major,minor,material,rotation=(0,0,0),segments=36):
    bpy.ops.mesh.primitive_torus_add(major_segments=segments,minor_segments=8,location=p,rotation=rotation,major_radius=major,minor_radius=minor)
    return finish(bpy.context.object,name,material)
def cable(name,points,r,material):
    curve=bpy.data.curves.new(name,'CURVE');curve.dimensions='3D';curve.resolution_u=6;curve.bevel_depth=r;curve.bevel_resolution=1
    spline=curve.splines.new('BEZIER');spline.bezier_points.add(len(points)-1)
    for p,v in zip(spline.bezier_points,points):p.co=v;p.handle_left_type=p.handle_right_type='AUTO'
    o=bpy.data.objects.new(name,curve);bpy.context.collection.objects.link(o);curve.materials.append(M[material]);return o
def mesh(name,verts,faces,material):
    data=bpy.data.meshes.new(name);data.from_pydata(verts,[],faces);data.update();o=bpy.data.objects.new(name,data)
    bpy.context.collection.objects.link(o);return finish(o,name,material)
def rock(p=(0,0,0),scale=(2,1.6,1.6),moss=False):
    bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=2,radius=1,location=p);o=bpy.context.object
    for v in o.data.vertices:v.co*=random.uniform(.78,1.14)
    o.scale=scale;bpy.ops.object.transform_apply(location=False,rotation=False,scale=True)
    finish(o,'Fractured rock','Stone');o.data.materials.append(M['DarkStone']);o.data.materials.append(M['Moss'])
    for f in o.data.polygons:
        f.material_index=2 if moss and f.normal.z>.25 and random.random()<.8 else int(random.random()<.2)
    return o

def coffin():
    box('Buried sarcophagus',(0,0,.35),(1.65,3.4,.7),'DarkStone',bevel=.15)
    box('Carved broken lid',(.1,.1,.83),(1.8,3.55,.34),'Stone',(.08,-.07,.06),.1)
    for side in [-1,1]:box('Lid inlay',(side*.66,0,1.03),(.055,2.7,.03),'Bronze',bevel=.01)
    cyl('Eightfold council seal',(0,-.25,1.04),.4,.035,'Bronze',vertices=8)
    for i in range(8):
        a=i*math.pi/4;cable('Seal engraving',[(.12*math.cos(a),-.25+.12*math.sin(a),1.065),(.32*math.cos(a),-.25+.32*math.sin(a),1.065)],.012,'Amber')
    cable('Crack through lid',[(-.8,.8,1.03),(-.3,.5,1.05),(-.16,.1,1.06),(.25,-.15,1.05),(.55,-1.6,1.03)],.025,'Amber')
    for side in [-1,1]:
        for y in [-1,.7]:box('Iron clasp',(side*.86,y,.65),(.13,.35,.45),'Bronze')
def crystal():
    for i in range(7):
        a=i*2.4;r=.65*math.sqrt(i);height=random.uniform(.8,2.8)
        bpy.ops.mesh.primitive_cone_add(vertices=6,radius1=random.uniform(.16,.35),radius2=0,depth=height,location=(math.cos(a)*r,math.sin(a)*r,height*.45))
        finish(bpy.context.object,'Crystal shard','Violet')
    rock((0,0,.1),(1.5,1.2,.35))
def husk():
    sphere('Dark stellar shell',(0,0,.65),(1.3,1.25,.8),'DarkStone')
    torus('Fading core',(0,-.8,.8),.52,.14,'Amber',(math.pi/2,0,0))
    for i in range(5):
        a=i*math.pi*2/5
        pts=[(0,0,.6),(math.cos(a)*1.5,math.sin(a)*1.5,.9),(math.cos(a+.3)*2.4,math.sin(a+.3)*2.4,.4),(math.cos(a+.6)*3.2,math.sin(a+.6)*3.2,.12)]
        cable('Remnant arm',pts,.33,'DarkStone');cable('Stellar fracture',[(p[0],p[1],p[2]+.31) for p in pts[:3]],.028,'Violet')
def mushroom(p=(0,0,0),height=7,radius=3.8,gills=28):
    x,y,z=p
    cable('Twisted ivory stem',[(x,y,z),(x+.18,y-.15,z+height*.32),(x-.25,y+.08,z+height*.65),(x,y,z+height*.9)],height*.075,'Ivory')
    seg=40;rings=9;verts=[];faces=[]
    for k in range(rings+1):
        t=k/rings;r=radius*max(.015,t)
        for i in range(seg):
            a=i*math.pi*2/seg;rr=r*(1+.055*math.sin(a*5))
            verts.append((x+math.cos(a)*rr,y+math.sin(a)*rr,z+height*.88+radius*.29*math.cos(t*math.pi*.5)-.12*math.cos(a*6)*t*t))
    for k in range(rings):
        for i in range(seg):a=k*seg+i;b=k*seg+(i+1)%seg;faces.append((a,a+seg,b+seg,b))
    o=mesh('Broad purple cap',verts,faces,'Cap')
    for f in o.data.polygons:f.use_smooth=True
    under=[];underfaces=[]
    for k in range(rings+1):
        t=k/rings;r=radius*max(.015,t)
        for i in range(seg):
            a=i*math.pi*2/seg;rr=r*(1+.055*math.sin(a*5))
            under.append((x+math.cos(a)*rr,y+math.sin(a)*rr,z+height*.88+.2*(1-t)))
    for k in range(rings):
        for i in range(seg):
            a=k*seg+i;b=k*seg+(i+1)%seg;underfaces.append((a,b,b+seg,a+seg))
    underside=mesh('Cream underside',under,underfaces,'Ivory')
    for f in underside.data.polygons:f.use_smooth=True
    for i in range(gills):
        a=i*math.pi*2/gills
        pts=[]
        for j in range(5):
            t=.12+j*.21;r=radius*t;pts.append((x+math.cos(a)*r,y+math.sin(a)*r,z+height*.88+.2*(1-t)))
        cable('Radiating warm gill',pts,radius*.012,'Amber' if i%4==0 else 'Ivory')
    for i in range(15):
        a=i*2.399;r=radius*.8*math.sqrt((i+1)/16);t=r/radius
        sphere('Cap fleck',(x+math.cos(a)*r,y+math.sin(a)*r,z+height*.88+radius*.29*math.cos(t*math.pi*.5)),(.1*radius,.07*radius,.025*radius),'Ivory',12,6)
    for i in range(7):
        a=i*math.pi*2/7;cable('Root web',[(x,y,z+.4),(x+math.cos(a)*radius*.4,y+math.sin(a)*radius*.4,z+.12),(x+math.cos(a)*radius*.7,y+math.sin(a)*radius*.7,z+.04)],radius*.025,'Ivory')
def giant_mushroom():
    mushroom();rock((.6,-.3,.3),(1.6,1.3,.65),True)
def mushroom_cluster():
    for x,y,h,r in [(-.8,0,2.3,1.3),(.7,.35,1.5,1),(.3,-.8,.75,.65)]:mushroom((x,y,0),h,r,14)
    rock((0,0,.15),(1.6,1.4,.4),True)
def moss_rock():
    rock((0,0,1.2),(2.5,2.1,2),True);rock((1.5,.5,.4),(1.5,1.2,.8),True)
    for i in range(12):
        a=i*2.399;cable('Mycelium vein',[(math.cos(a)*1.9,math.sin(a)*1.7,.2),(math.cos(a)*2.1,math.sin(a)*1.7,1),(math.cos(a)*1.6,math.sin(a)*1.4,2)],.045,'Ivory')
def pipe():
    torus('Heavy broken duct',(0,0,1.8),1.65,.3,'Rust',(math.pi/2,0,0))
    torus('Duct inner rib',(0,.45,1.8),1.5,.15,'Metal',(math.pi/2,0,0))
    for i in range(12):
        a=i*math.pi/6;cyl('Flange bolt',(math.cos(a)*1.9,-.1,1.8+math.sin(a)*1.9),.085,.2,'Metal',(math.pi/2,0,0),12)
    for x in [-1.4,1.4]:box('Duct foot',(x,0,.2),(.6,1,.4),'Rust')
    for i in range(4):box('Broken plate',(random.uniform(-2,2),random.uniform(.5,1.7),.2),(1.4,1.2,.15),'Metal',(.1,.2,random.uniform(-1,1)))
def waste_tank():
    cyl('Tank foot',(0,0,.18),.88,.36,'Metal');cyl('Luminous contents',(0,0,1.15),.59,1.75,'Waste')
    cyl('Weathered glass casing',(0,0,1.2),.73,1.85,'Glass')
    for z in [.35,2.1]:torus('Tank retaining ring',(0,0,z),.76,.12,'Rust')
    for i in range(4):
        a=i*math.pi/2;box('Tank brace',(math.cos(a)*.74,math.sin(a)*.74,1.2),(.13,.13,1.8),'Metal')
    sphere('Tank dome',(0,0,2.1),(.74,.74,.38),'Metal');cyl('Tank valve',(0,0,2.52),.18,.25,'Bronze')
def scrap():
    for i in range(9):
        x=random.uniform(-2.5,2.5);y=random.uniform(-2,2);z=.4+max(0,1-abs(x)/3)*random.uniform(0,1.5)
        box('Crushed machine plate',(x,y,z),(random.uniform(.7,1.7),random.uniform(.7,1.4),random.uniform(.5,1.1)),'Rust' if i%2 else 'Metal',(random.uniform(-.3,.3),random.uniform(-.3,.3),random.uniform(-2,2)),.1)
        box('Raised casing panel',(x,y-.6,z+.2),(.45,.09,.3),'DarkStone')
    for i in range(3):torus('Discarded coil',(i-1,0,2),.45,.1,'Bronze',(math.pi/2,.3,0))
    cable('Discarded cable',[(-2,-1,.2),(-1,-2,.2),(1,-1,.2),(2,-1.7,.2)],.11,'DarkStone')
def lamp():
    box('Lamp plinth',(0,0,.12),(.65,.65,.24),'DarkStone');cyl('Lamp spine',(0,0,1),.13,1.8,'Metal')
    cyl('Warm beacon',(0,0,1.7),.19,.6,'Amber');cyl('Beacon cap',(0,0,2.05),.27,.13,'Metal')
def pillar():
    cyl('Pillar foundation',(0,0,.35),1.9,.7,'DarkStone',vertices=12);cyl('Fluted tower shaft',(0,0,4.5),1.3,8,'Stone',vertices=12)
    for z in [1,4.5,8.2]:
        cyl('Pillar band',(0,0,z),1.48,.35,'Bronze',vertices=12)
    for i in range(8):
        a=i*math.pi/4;r=1.31
        box('Shaft rib',(math.cos(a)*r,math.sin(a)*r,4.5),(.22,.22,7.2),'DarkStone')
        for z in [2.2,5.6,7.3]:box('Warm service window',(math.cos(a)*1.35,math.sin(a)*1.35,z),(.16,.16,.5),'Amber')
    cyl('Pillar capital',(0,0,8.7),1.75,.6,'Stone',vertices=12)
def arch():
    # A masonry arch with an actual open center, scaled as a distant tower arcade.
    for i in range(16):
        a=i*math.pi/16;b=(i+1)*math.pi/16
        verts=[]
        for y in [-.65,.65]:
            for radius,angle in [(5,a),(6,a),(6,b),(5,b)]:verts.append((math.cos(angle)*radius,y,2+math.sin(angle)*radius))
        mesh('Arch voussoir',verts,[(0,1,2,3),(4,7,6,5),(0,4,5,1),(3,2,6,7),(0,3,7,4),(1,5,6,2)],'Stone' if i%3 else 'DarkStone')
    for side in [-1,1]:box('Arch pier',(side*5.5,0,1),(1.2,1.5,2),'Stone')
    box('Arcade cornice',(0,0,8.2),(13,1.8,.45),'DarkStone')
    for i in range(13):box('Balustrade',(i-6,0,8.9),(.14,.15,1.2),'Bronze')
    box('Balustrade rail',(0,0,9.5),(13,.18,.16),'Bronze')

assets=[('RockCluster',lambda: [rock(),rock((1.7,.4,.45),(1.4,1,.8))]),('Sarcophagus',coffin),('CrystalCluster',crystal),('StellarRemnant',husk),('GiantMushroom',giant_mushroom),('MushroomCluster',mushroom_cluster),('MyceliumRock',moss_rock),('BrokenDuct',pipe),('WasteTank',waste_tank),('ScrapHeap',scrap),('Beacon',lamp),('TowerPillar',pillar),('TowerArcade',arch)]
manifest=[];authored=[]
for name,build in assets:
    before=set(bpy.data.objects);build();objects=[o for o in bpy.data.objects if o not in before]
    bpy.ops.object.select_all(action='DESELECT')
    for o in objects:o.select_set(True)
    bpy.context.view_layer.objects.active=objects[0];bpy.ops.object.convert(target='MESH');bpy.ops.object.join();o=bpy.context.object
    bpy.ops.object.transform_apply(location=True,rotation=True,scale=True);o.name=name
    bpy.context.scene.cursor.location=(0,0,0);bpy.ops.object.origin_set(type='ORIGIN_CURSOR')
    bpy.ops.object.mode_set(mode='EDIT');bpy.ops.mesh.select_all(action='SELECT');bpy.ops.uv.smart_project(island_margin=.02);bpy.ops.object.mode_set(mode='OBJECT')
    bpy.ops.export_scene.fbx(filepath=str(OUT/(name+'.fbx')),use_selection=True,object_types={'MESH'},apply_unit_scale=True,axis_forward='-Z',axis_up='Y',add_leaf_bones=False,bake_anim=False,mesh_smooth_type='FACE')
    manifest.append({'name':name,'vertices':len(o.data.vertices),'polygons':len(o.data.polygons),'dimensions':list(o.dimensions)})
    authored.append(o);print('AUTHORED',name,len(o.data.polygons),flush=True)
for index,o in enumerate(authored):o.location=((index%4)*16,(index//4)*17,0)
bpy.ops.wm.save_as_mainfile(filepath=str(SOURCE))
(OUT/'manifest.json').write_text(json.dumps(manifest,indent=2))
print('ASTRAL ENVIRONMENT EXPORTED',len(authored),flush=True)
