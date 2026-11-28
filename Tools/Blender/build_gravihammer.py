"""Build Astral's reference-based Gravihammer, its animated FX, and real Blender renders.

Run with Blender 5.3 --background --factory-startup --python <this file>.
The .blend is the authoritative material/animation source; FBX exports geometry only.
"""
import bpy
import math
import random
import json
import shutil
from pathlib import Path
from mathutils import Vector

ROOT = Path(__file__).resolve().parents[2]
SOURCE = ROOT / 'Docs/Models/Gravihammer'
ART = ROOT / 'Assets/Astral/Art/Weapons/Gravihammer'
PREVIEW = ROOT / 'Docs/Previews/Gravihammer'
REFERENCE = ROOT / 'Docs/Concepts/Weapons/Gravihammer'
for directory in (SOURCE, ART, PREVIEW, REFERENCE):
    directory.mkdir(parents=True, exist_ok=True)
clipboard = Path('C:/Users/Averno/AppData/Local/Temp/codex-clipboard-843e4c0f-16ec-46ef-aea4-10c3249a935f.png')
if clipboard.exists():
    shutil.copy2(clipboard, REFERENCE / 'UserReference.png')

random.seed(2711)
bpy.ops.object.select_all(action='SELECT')
bpy.ops.object.delete(use_global=False)
for collection in list(bpy.data.collections):
    if collection.name != 'Collection':
        bpy.data.collections.remove(collection)
main = bpy.data.collections.get('Collection')
main.name = '01 | GRAVIHAMMER - physical assembly'
fx = bpy.data.collections.new('02 | CORE FX - animated, cosmetic')
stage = bpy.data.collections.new('03 | STUDIO - excluded from export')
bpy.context.scene.collection.children.link(fx)
bpy.context.scene.collection.children.link(stage)

def move_to(obj, collection):
    for current in list(obj.users_collection):
        current.objects.unlink(obj)
    collection.objects.link(obj)
    return obj

def empty(name, collection=main, parent=None):
    obj = bpy.data.objects.new(name, None)
    collection.objects.link(obj)
    obj.parent = parent
    return obj

root = empty('Gravihammer_ROOT - origin at pommel')
root['weapon'] = 'Gravihammer / Гравимолот'
root['grip_upper_z'] = 1.31
root['grip_lower_z'] = .49
root['authored_units'] = 'meters; rescale to character in engine'
root['reference'] = 'UserReference.png, supplied by user 2026-11-23'
fxroot = empty('CoreFX_ROOT', fx, root)
head_z = 2.12

def material(name, color, metal=0, rough=.5, emission=0):
    mat = bpy.data.materials.new(name)
    mat.diffuse_color = (*color, 1)
    mat.use_nodes = True
    shader = mat.node_tree.nodes.get('Principled BSDF')
    shader.inputs['Base Color'].default_value = (*color, 1)
    shader.inputs['Metallic'].default_value = metal
    shader.inputs['Roughness'].default_value = rough
    shader.inputs['Emission Color'].default_value = (*color, 1)
    shader.inputs['Emission Strength'].default_value = emission
    return mat

bronze = material('01 - aged warm bronze', (.32, .17, .063), .78, .34)
trim = material('02 - polished bronze edge', (.66, .37, .14), .82, .27)
shaftmat = material('03 - blackened steel', (.045, .035, .062), .75, .34)
leather = material('04 - aubergine leather', (.038, .016, .042), .05, .68)
stitchmat = material('05 - grip seam', (.096, .045, .087), .05, .65)
amber = material('06 - amber gravitational seams', (1, .29, .022), .18, .3, 5)
violet = material('07 - violet particle', (.33, .065, 1), .1, .35, 4)
white = material('08 - pale stellar mote', (.8, .55, 1), 0, .3, 5)
dark = material('09 - recesses and fracture beds', (.012, .008, .02), .1, .82)
stone = material('10 - fractured stellar basalt', (.095, .063, .14), .13, .7)

def noise_texture(mat, scale, detail=3):
    nodes = mat.node_tree.nodes
    node = nodes.new('ShaderNodeTexNoise')
    node.inputs['Scale'].default_value = scale
    node.inputs['Detail'].default_value = detail
    coords = nodes.new('ShaderNodeTexCoord')
    mat.node_tree.links.new(coords.outputs['Generated'], node.inputs['Vector'])
    return node

def texture_surface(mat, scale, low, high, bump_strength=.15, distance=.04):
    nodes, links = mat.node_tree.nodes, mat.node_tree.links
    shader = nodes.get('Principled BSDF')
    noise = noise_texture(mat, scale)
    ramp = nodes.new('ShaderNodeValToRGB')
    ramp.color_ramp.elements[0].position = .2
    ramp.color_ramp.elements[0].color = (*low, 1)
    ramp.color_ramp.elements[1].position = .8
    ramp.color_ramp.elements[1].color = (*high, 1)
    links.new(noise.outputs['Fac'], ramp.inputs[0])
    links.new(ramp.outputs['Color'], shader.inputs['Base Color'])
    fine = noise_texture(mat, scale * 9, 2)
    bump = nodes.new('ShaderNodeBump')
    bump.inputs['Strength'].default_value = bump_strength
    bump.inputs['Distance'].default_value = distance
    links.new(fine.outputs['Fac'], bump.inputs['Height'])
    links.new(bump.outputs['Normal'], shader.inputs['Normal'])
    return ramp

texture_surface(bronze, 7, (.12, .052, .018), (.48, .28, .12), .14, .006)
texture_surface(shaftmat, 12, (.018, .014, .027), (.082, .069, .095), .18, .009)
texture_surface(leather, 9, (.018, .007, .023), (.064, .028, .066), .27, .009)
texture_surface(stone, 4, (.009, .006, .016), (.055, .033, .079), .20, .017)
# Fine Voronoi fractures belong to the stone surface, not an overlaid flat image.
nodes, links = stone.node_tree.nodes, stone.node_tree.links
vor = nodes.new('ShaderNodeTexVoronoi')
vor.feature = 'DISTANCE_TO_EDGE'
vor.inputs['Scale'].default_value = 5.7
texcoord = next(n for n in nodes if n.bl_idname == 'ShaderNodeTexCoord')
links.new(texcoord.outputs['Generated'], vor.inputs['Vector'])
fracture = nodes.new('ShaderNodeValToRGB')
fracture.color_ramp.elements[0].position = .002
fracture.color_ramp.elements[0].color = (.21, .13, .22, 1)
fracture.color_ramp.elements[1].position = .014
fracture.color_ramp.elements[1].color = (.025, .017, .04, 1)
links.new(vor.outputs['Distance'], fracture.inputs[0])
base = nodes.get('Principled BSDF')
mix = nodes.new('ShaderNodeMixRGB')
mix.blend_type = 'ADD'
mix.inputs[0].default_value = .21
previous = base.inputs['Base Color'].links[0].from_socket
links.new(previous, mix.inputs[1])
links.new(fracture.outputs[0], mix.inputs[2])
links.new(mix.outputs[0], base.inputs['Base Color'])

def finish(obj, name, mat, collection=main, parent=root, bevel=0, smooth=False):
    obj.name = name
    move_to(obj, collection)
    obj.parent = parent
    if mat:
        obj.data.materials.append(mat)
    if bevel:
        mod = obj.modifiers.new('Machined edge radius', 'BEVEL')
        mod.width = bevel
        mod.segments = 3
    if smooth and obj.type == 'MESH':
        for poly in obj.data.polygons:
            poly.use_smooth = True
    return obj

def box(name, loc, size, mat, bevel=.02):
    bpy.ops.mesh.primitive_cube_add(size=1, location=loc)
    obj = bpy.context.object
    obj.scale = size
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    return finish(obj, name, mat, bevel=bevel)

def cylinder(name, loc, radius, depth, mat, rotation=(0, 0, 0), vertices=40, bevel=.008):
    bpy.ops.mesh.primitive_cylinder_add(vertices=vertices, radius=radius, depth=depth, location=loc, rotation=rotation)
    return finish(bpy.context.object, name, mat, bevel=bevel, smooth=True)

def sphere(name, loc, scale, mat, collection=main, parent=root, segments=40, rings=24):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=segments, ring_count=rings, location=loc)
    obj = bpy.context.object
    obj.scale = scale
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    return finish(obj, name, mat, collection, parent, smooth=True)

def line(name, points, radius, mat, collection=main, parent=root, cyclic=False):
    data = bpy.data.curves.new(name, 'CURVE')
    data.dimensions = '3D'
    data.resolution_u = 1
    data.bevel_depth = radius
    data.bevel_resolution = 2
    spline = data.splines.new('POLY')
    spline.points.add(len(points) - 1)
    for point, pos in zip(spline.points, points):
        point.co = (*pos, 1)
    spline.use_cyclic_u = cyclic
    obj = bpy.data.objects.new(name, data)
    collection.objects.link(obj)
    obj.parent = parent
    data.materials.append(mat)
    return obj

def arc(name, radius, width, depth, start, end, mat, y=0, center_z=head_z, segments=72):
    verts = []
    faces = []
    for i in range(segments + 1):
        a = start + (end - start) * i / segments
        for r, yy in ((radius-width/2, y-depth/2), (radius+width/2, y-depth/2),
                      (radius+width/2, y+depth/2), (radius-width/2, y+depth/2)):
            verts.append((r*math.cos(a), yy, center_z+r*math.sin(a)))
    for i in range(segments):
        for side in range(4):
            j = 4*i+side
            k = 4*i+(side+1)%4
            faces.append((j, k, k+4, j+4))
    faces += [(3, 2, 1, 0), tuple(4*segments+j for j in range(4))]
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    obj = bpy.data.objects.new(name, mesh)
    main.objects.link(obj)
    return finish(obj, name, mat, bevel=.006, smooth=True)

# A blackened tang and two distinct wrapped grips, leaving the central shaft exposed.
cylinder('Tang - continuous structural shaft', (0, 0, .91), .059, 1.57, shaftmat)
for low, high, tag in ((.26, .74, 'lower'), (1.08, 1.56, 'upper')):
    cylinder('Leather underwrap '+tag, (0, 0, (low+high)/2), .077, high-low, leather)
    turns = 7
    count = 260
    for direction in (-1, 1):
        points = []
        for i in range(count+1):
            t = i/count
            a = direction*t*turns*math.tau
            points.append((.079*math.cos(a), .079*math.sin(a), low+t*(high-low)))
        line('Cross-lapped leather seam '+tag, points, .004, stitchmat)
    for z in (low, high):
        cylinder('Grip ferrule '+tag, (0, 0, z), .092, .033, bronze)
        cylinder('Ferrule polished lip '+tag, (0, 0, z+.012), .094, .008, trim, bevel=.002)
cylinder('Head socket', (0, 0, 1.59), .119, .17, bronze)
cylinder('Socket shoulder', (0, 0, 1.64), .147, .06, trim)
sphere('Weighted bronze pommel', (0, 0, .145), (.135, .135, .14), bronze)
points = [(.136*math.cos(a), .136*math.sin(a), .145) for a in [i*math.tau/100 for i in range(100)]]
line('Pommel luminous equator', points, .007, amber, cyclic=True)
cylinder('Pommel end cap', (0, 0, .025), .07, .04, trim)

# The U-shaped yoke is structural. The center and the glowing seed stay unobstructed.
arc('Structural yoke - sweeping U', .62, .115, .19, math.radians(207), math.radians(333), bronze)
arc('Structural yoke - bright front edge', .62, .015, .015, math.radians(207), math.radians(333), trim, y=-.103)
box('Central yoke socket plate', (0, -.035, 1.58), (.27, .23, .25), bronze, .035)
cylinder('Socket front rivet', (0, -.164, 1.59), .052, .024, trim, (math.pi/2, 0, 0))
for sign in (-1, 1):
    lug = box('Yoke stone mounting lug', (sign*.54, 0, 1.86), (.21, .26, .24), bronze, .03)
    lug.rotation_euler[1] = sign*-.3
    cylinder('Yoke lug rivet', (sign*.54, -.147, 1.86), .039, .022, trim, (math.pi/2, 0, 0))

def stone_block(sign):
    name = 'Left stellar basalt striker' if sign < 0 else 'Right stellar basalt striker'
    # Beveled, irregular octagonal cross-sections give the stone genuine broad facets.
    outline = [(-.65,-1), (.65,-1), (1,-.65), (1,.65), (.65,1), (-.65,1), (-1,.65), (-1,-.65)]
    verts = []
    for level, factor in ((-.49,.70), (-.37,1), (.32,1), (.48,.72)):
        for x, y in outline:
            verts.append((sign*.718+x*.274*factor+random.uniform(-.015,.015),
                          y*.286*factor+random.uniform(-.012,.012),
                          head_z+level+random.uniform(-.02,.02)))
    faces = [tuple(reversed(range(8))), tuple(range(24,32))]
    for row in range(3):
        for i in range(8):
            a=row*8+i; b=row*8+(i+1)%8; c=b+8; d=a+8
            if (row+i)%3 == 0:
                faces.extend(((a,b,c),(a,c,d)))
            else:
                faces.append((a,b,c,d))
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    obj = bpy.data.objects.new(name, mesh)
    main.objects.link(obj)
    finish(obj, name, stone)
    return obj

for sign in (-1,1):
    striker=stone_block(sign)
    bpy.context.view_layer.update()
    # A few deliberate hot faults; the remaining surface fractures are subdued.
    paths = [((.50, -.298, 2.56), (.58,-.300,2.39), (.51,-.302,2.24), (.65,-.302,2.08)),
             ((.65,-.302,2.08), (.78,-.302,1.94), (.85,-.295,1.73)),
             ((.51,-.302,2.24), (.71,-.301,2.29), (.87,-.29,2.37)),
             ((.51,-.302,2.24), (.47,-.22,2.19), (.46,-.06,2.13))]
    for i, path in enumerate(paths):
        # Sample each fault onto the actual faceted stone, including its chamfers.
        pts=[]
        for start,end in zip(path,path[1:]):
            for sample in range(13):
                t=sample/12
                x=sign*(start[0]+(end[0]-start[0])*t)
                z=start[2]+(end[2]-start[2])*t
                hit,pos,normal,face=striker.ray_cast(Vector((x,-1,z)),Vector((0,1,0)))
                if hit:pts.append((pos.x,pos.y-.002,pos.z))
        if len(pts)>1:
            line('Carved fracture bed', pts, .0048 if i<2 else .0035, dark)
            glow=[(x,y-.0043,z) for x,y,z in pts]
            line('Amber fault inside stone', glow, .0026 if i<2 else .0017, amber)

# Bronze open cage, with front/rear arcs and four removable retention brackets.
for y, tag in ((-.13,'front'),(.13,'rear')):
    arc('Permanent cage support arc '+tag, .449, .065, .073, 0, math.tau, bronze, y=y)
    arc('Cage bright inner rim '+tag, .414, .011, .018, 0, math.tau, trim, y=y-.037)
for i in range(4):
    a=i*math.pi/2
    x=.444*math.cos(a); z=head_z+.444*math.sin(a)
    bracket=box('Removable retention bracket %d'%(i+1), (x,0,z), (.133,.412,.139), bronze, .016)
    bracket.rotation_euler[1]=-a
    cylinder('Bracket front domed rivet %d'%(i+1), (x,-.224,z), .032, .027, trim, (math.pi/2,0,0), vertices=24)
    cylinder('Bracket rear rivet %d'%(i+1), (x,.224,z), .028, .021, trim, (math.pi/2,0,0), vertices=24)
for sign in (-1,1):
    box('Striker retaining key', (sign*.48,.02,head_z), (.18,.20,.12), bronze, .018)

# Animated star seed: the sphere is not connected to any structural bar.
coremat = material('11 - living stellar seed', (.018,.003,.042), .48, .22)
nodes, links = coremat.node_tree.nodes, coremat.node_tree.links
shader=nodes.get('Principled BSDF')
shader.inputs['Specular IOR Level'].default_value=.18
shader.inputs['Roughness'].default_value=.33
noise=noise_texture(coremat, 4.5, 5)
noise.inputs['Roughness'].default_value=.72
ramp=nodes.new('ShaderNodeValToRGB')
ramp.color_ramp.elements[0].position=.25
ramp.color_ramp.elements[0].color=(.002,.0004,.009,1)
ramp.color_ramp.elements[1].position=.78
ramp.color_ramp.elements[1].color=(.27,.025,.63,1)
ramp.color_ramp.elements.new(.55).color=(.037,.003,.092,1)
links.new(noise.outputs['Fac'],ramp.inputs[0])
links.new(ramp.outputs[0],shader.inputs['Base Color'])
links.new(ramp.outputs[0],shader.inputs['Emission Color'])
shader.inputs['Emission Strength'].default_value=.75
seed = sphere('Removable stellar seed - floating', (0,0,head_z), (.294,.294,.294), coremat, fx, fxroot, 56, 32)
seed['structural'] = False
seed['effect'] = 'Slow axial drift and pulse; not a physical projectile'

orbit = empty('Accretion orbit - rotating tilt', fx, fxroot)
orbit.location=(0,0,head_z)
orbit.rotation_euler=(math.radians(22),math.radians(-26),math.radians(-11))
# Annulus with a textured emission gradient, rather than several solid neon tubes.
diskmat=material('12 - flowing amber accretion disk',(1,.24,.014),.2,.38,3)
n,l=diskmat.node_tree.nodes,diskmat.node_tree.links
sh=n.get('Principled BSDF'); tex=n.new('ShaderNodeTexNoise');tex.inputs['Scale'].default_value=18
tex.inputs['Detail'].default_value=3
r=n.new('ShaderNodeValToRGB');r.color_ramp.elements[0].position=.27;r.color_ramp.elements[0].color=(.11,.014,.002,1)
r.color_ramp.elements[1].position=.75;r.color_ramp.elements[1].color=(1,.48,.07,1)
l.new(tex.outputs['Fac'],r.inputs[0]);l.new(r.outputs[0],sh.inputs['Base Color']);l.new(r.outputs[0],sh.inputs['Emission Color'])
verts=[]; faces=[]
for i in range(161):
    a=i*math.tau/160
    for radius in (.302,.351):
        verts.append((radius*math.cos(a),radius*math.sin(a),.0015*math.sin(a*7)))
for i in range(160): faces.append((2*i,2*i+1,2*i+3,2*i+2))
mesh=bpy.data.meshes.new('Thin accretion ribbon');mesh.from_pydata(verts,[],faces);mesh.update()
obj=bpy.data.objects.new('Amber accretion disk',mesh);fx.objects.link(obj);finish(obj,obj.name,diskmat,fx,orbit)
for radius,thickness,mat in ((.302,.0045,amber),(.353,.0022,amber)):
    pts=[(radius*math.cos(i*math.tau/160),radius*math.sin(i*math.tau/160),0) for i in range(160)]
    line('Accretion disk luminous lip',pts,thickness,mat,fx,orbit,True)

# Real tiny emissive geometry remains visible in a .blend and can be exported separately.
motes=empty('Sparse orbiting stellar motes',fx,fxroot)
motes.location=(0,0,head_z)
for i in range(62):
    a=random.uniform(0,math.tau);z=random.uniform(-.26,.26);rad=random.uniform(.29,.39)
    p=(math.cos(a)*rad, math.sin(a)*rad,z)
    size=random.uniform(.0015,.0043)
    sphere('Stellar mote %02d'%i,p,(size,)*3,white if i%5==0 else violet,fx,motes,8,4)
sparks=empty('Outer gravitational drift',fx,fxroot)
sparks.location=(0,0,head_z)
for i in range(19):
    a=random.uniform(0,math.tau);r=random.uniform(.50,.62)
    p=(math.cos(a)*r,random.uniform(-.10,.11),math.sin(a)*r)
    sphere('Outer amber spark %02d'%i,p,(.0027,)*3,amber,fx,sparks,8,4)

scene=bpy.context.scene
scene.frame_start=1;scene.frame_end=120;scene.render.fps=30
for f,scale in ((1,1),(31,1.025),(61,1),(91,.98),(121,1)):
    seed.scale=(scale,)*3;seed.keyframe_insert(data_path='scale',frame=f)
for obj,axis,turn in ((seed,2,math.tau),(motes,2,-math.tau),(sparks,1,math.tau)):
    for f,value in ((1,0),(121,turn)):
        obj.rotation_euler[axis]=value;obj.keyframe_insert(data_path='rotation_euler',frame=f,index=axis)
for f,angle in ((1,-26),(31,-20),(61,-26),(91,-32),(121,-26)):
    orbit.rotation_euler[1]=math.radians(angle);orbit.keyframe_insert(data_path='rotation_euler',index=1,frame=f)
for f,strength in ((1,4.5),(31,6),(61,4.5),(91,3.8),(121,4.5)):
    amber.node_tree.nodes.get('Principled BSDF').inputs['Emission Strength'].default_value=strength
    amber.node_tree.nodes.get('Principled BSDF').inputs['Emission Strength'].keyframe_insert(data_path='default_value',frame=f)
for obj in (seed,motes,sparks):
    if obj.animation_data and obj.animation_data.action:
        for layer in obj.animation_data.action.layers:
            for strip in layer.strips:
                for bag in strip.channelbags:
                    for curve in bag.fcurves:
                        if curve.data_path=='rotation_euler':
                            for key in curve.keyframe_points:key.interpolation='LINEAR'
scene.frame_set(1)

# Grip anchors are engine-facing attachment references, never part of the visible mesh.
for name,z in (('Grip_Main',1.31),('Grip_Offhand',.49),('Core_Origin',head_z),('Impact_Left',head_z),('Impact_Right',head_z)):
    anchor=empty(name,parent=root);anchor.location=(0,0,z)
    anchor.empty_display_type='PLAIN_AXES';anchor.empty_display_size=.08
    if name.startswith('Impact'):anchor.location.x=-.99 if name.endswith('Left') else .99

# Export upright physical assembly and separate cosmetic core geometry, without studio.
bpy.ops.object.select_all(action='DESELECT')
export_objects=[obj for collection in (main,fx) for obj in collection.objects]
for obj in export_objects:obj.select_set(True)
bpy.context.view_layer.objects.active=root
bpy.ops.export_scene.fbx(filepath=str(ART/'Gravihammer.fbx'),use_selection=True,
    object_types={'MESH','EMPTY','OTHER'},apply_unit_scale=True,axis_forward='-Z',axis_up='Y',
    add_leaf_bones=False,bake_anim=False,use_mesh_modifiers=True,mesh_smooth_type='FACE')

# Studio: a restrained neutral-blue background, warm key, cool rim, soft contact shadow.
floormat=material('STUDIO - matte slate',(.025,.029,.047),.1,.6)
bpy.ops.mesh.primitive_plane_add(size=200,location=(0,0,-.015))
finish(bpy.context.object,'Studio floor',floormat,stage,None)
world=bpy.data.worlds.new('Midnight studio');world.use_nodes=True
world.node_tree.nodes['Background'].inputs[0].default_value=(.052,.061,.1,1)
world.node_tree.nodes['Background'].inputs[1].default_value=.4
scene.world=world

def track(obj,target):obj.rotation_euler=(Vector(target)-obj.location).to_track_quat('-Z','Y').to_euler()
def area(name,loc,power,color,size,target):
    data=bpy.data.lights.new(name,'AREA');data.energy=power;data.color=color;data.shape='DISK';data.size=size
    obj=bpy.data.objects.new(name,data);stage.objects.link(obj);obj.location=loc;track(obj,target);return obj
area('Warm large key',(-3,-4,5),620,(1,.79,.61),4,(0,0,1.5))
area('Lavender rim',(2,2,4),850,(.59,.48,1),3,(0,0,1.8))
area('Soft front fill',(3,-4,1.8),240,(.66,.76,1),3,(0,0,1.4))
area('Bronze edge strip',(-2,1,2.7),340,(1,.57,.25),2,(0,0,1.8))
light=bpy.data.lights.new('Subtle core light','POINT');light.energy=3.8;light.color=(.55,.13,1);light.shadow_soft_size=.3
lamp=bpy.data.objects.new('Subtle core light',light);fx.objects.link(lamp);lamp.parent=fxroot;lamp.location=(0,-.12,head_z)

camera_data=bpy.data.cameras.new('Gravihammer presentation camera')
camera=bpy.data.objects.new('Gravihammer presentation camera',camera_data);stage.objects.link(camera)
scene.camera=camera;camera_data.type='ORTHO'
scene.render.engine='CYCLES'
scene.cycles.samples=40
scene.cycles.use_denoising=True
# Use an installed supported GPU where possible; CPU remains a valid fallback.
try:
    prefs=bpy.context.preferences.addons['cycles'].preferences
    prefs.compute_device_type='OPTIX';prefs.get_devices()
    usable=[d for d in prefs.devices if d.type=='OPTIX']
    if usable:
        for device in prefs.devices:device.use=device.type=='OPTIX'
        scene.cycles.device='GPU'
        print('RENDER DEVICE',[(d.name,d.type,d.use) for d in prefs.devices],flush=True)
except Exception as error:print('GPU fallback:',error,flush=True)
scene.render.resolution_percentage=100
scene.render.image_settings.file_format='PNG'
scene.view_settings.view_transform='AgX'
scene.render.film_transparent=False
tree=bpy.data.node_groups.new('Gravihammer studio composite','CompositorNodeTree')
tree.interface.new_socket(name='Image',in_out='OUTPUT',socket_type='NodeSocketColor')
scene.compositing_node_group=tree
rl=tree.nodes.new('CompositorNodeRLayers')
glare=tree.nodes.new('CompositorNodeGlare')
glare.inputs['Type'].default_value='Fog Glow'
glare.inputs['Quality'].default_value='High'
glare.inputs['Strength'].default_value=.36
glare.inputs['Size'].default_value=.28
if 'Threshold' in glare.inputs:glare.inputs['Threshold'].default_value=1.6
out=tree.nodes.new('NodeGroupOutput');tree.links.new(rl.outputs['Image'],glare.inputs['Image']);tree.links.new(glare.outputs['Image'],out.inputs['Image'])

def set_view(name):
    root.rotation_euler=(0,0,0)
    if name=='Hero':
        root.rotation_euler[1]=math.radians(-16)
        camera.location=(3.5,-7,3.2);target=(-.35,0,1.39);camera_data.ortho_scale=3.35
        scene.render.resolution_x=1500;scene.render.resolution_y=1600
    elif name=='Front':
        camera.location=(0,-8,1.42);target=(0,0,1.42);camera_data.ortho_scale=3.1
        scene.render.resolution_x=1000;scene.render.resolution_y=1350
    elif name=='Side':
        camera.location=(8,-.05,1.42);target=(0,0,1.42);camera_data.ortho_scale=3.1
        scene.render.resolution_x=1000;scene.render.resolution_y=1350
    elif name=='Core':
        camera.location=(1,-5,2.9);target=(0,0,2.1);camera_data.ortho_scale=2.28
        scene.render.resolution_x=1600;scene.render.resolution_y=1100
    elif name=='Top':
        camera.location=(0,-.001,8);target=(0,0,2.1);camera_data.ortho_scale=2.3
        scene.render.resolution_x=1200;scene.render.resolution_y=650
    track(camera,target)

set_view('Hero')
scene['readme']='Gravihammer. Physical mesh / animated cosmetic FX / studio are separate collections. 120 frames at 30 FPS. FBX is geometry; procedural shading and full FX live in this .blend.'
note=bpy.data.texts.new('README - Gravihammer')
note.write('AUTHORING SOURCE\nReference-based Astral Gravihammer, 2026-11-23.\n\n01: Physical assembly, named retaining brackets and open support cage.\n02: Floating star seed, accretion ribbon, motes, amber seams.\n03: Studio only; exclude from export.\n\n120-frame loop at 30 FPS; no gameplay damage or pulls are simulated.\nGrip_Main and Grip_Offhand are attachment anchors.\nFBX excludes studio and does not reproduce procedural Blender materials or light animation.\n')
bpy.ops.wm.save_as_mainfile(filepath=str(SOURCE/'Gravihammer.blend'))
stats={'source':'Docs/Models/Gravihammer/Gravihammer.blend','reference':'Docs/Concepts/Weapons/Gravihammer/UserReference.png',
       'fbx':'Assets/Astral/Art/Weapons/Gravihammer/Gravihammer.fbx',
       'loop_frames':120,'fps':30,'physical_objects':len(main.objects),'effect_objects':len(fx.objects),
       'mesh_vertices':sum(len(o.data.vertices) for o in export_objects if o.type=='MESH'),
       'notes':'FBX: geometry and basic materials, no procedural shader or FX animation. Blend is full source. Gameplay integration not performed.'}
(ART/'manifest.json').write_text(json.dumps(stats,indent=2),encoding='utf-8')
for view in ('Hero','Front','Side','Core','Top'):
    set_view(view);scene.render.filepath=str(PREVIEW/(view+'.png'))
    print('RENDER VIEW',view,flush=True)
    bpy.ops.render.render(write_still=True)
set_view('Hero')
scene.frame_set(1)
bpy.ops.wm.save_as_mainfile(filepath=str(SOURCE/'Gravihammer.blend'))
print('GRAVIHAMMER COMPLETE',json.dumps(stats),flush=True)
