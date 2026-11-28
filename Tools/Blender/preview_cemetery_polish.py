"""Independent render of EXACT C# isosurface snapshots; not evidence of Unity shader/GPU.
Run after Tools/Verify-EnemyPolish.ps1. No re-modeling, no edits to v2 or shared Unity assets.
"""
from pathlib import Path
import math
import csv
import bpy
from mathutils import Vector

ROOT=Path(__file__).resolve().parents[2]
SOURCE=ROOT/'Docs/Reports/2026-11-26-polish/EnemyChecks/surfaces'
OUTPUT=ROOT/'Docs/Previews/CemeteryEnemies/Polish-2026-11-26'
OUTPUT.mkdir(parents=True,exist_ok=True)
scene=bpy.context.scene
bpy.ops.object.select_all(action='SELECT');bpy.ops.object.delete(use_global=False)
scene.render.engine='CYCLES';scene.cycles.device='CPU';scene.cycles.samples=32
scene.cycles.use_denoising=True
scene.render.resolution_x=1000;scene.render.resolution_y=700;scene.render.resolution_percentage=100
scene.world.color=(.16,.16,.16)
scene.view_settings.view_transform='AgX'

def material(name,color,metal=0,rough=.3,trans=0,emission=0):
    mat=bpy.data.materials.new(name);mat.use_nodes=True
    bsdf=mat.node_tree.nodes.get('Principled BSDF')
    bsdf.inputs['Base Color'].default_value=(*color,1)
    bsdf.inputs['Metallic'].default_value=metal;bsdf.inputs['Roughness'].default_value=rough
    bsdf.inputs['Transmission Weight'].default_value=trans
    bsdf.inputs['IOR'].default_value=1.36
    bsdf.inputs['Emission Color'].default_value=(*color,1);bsdf.inputs['Emission Strength'].default_value=emission
    return mat
liquid=material('Preview purple liquid; Unity uses shipped SlimeLiquid shader',(.145,.035,.32),rough=.17,trans=.68)
core_mat=material('Submerged warm violet core',(.38,.075,.12),rough=.36,emission=.22)
floor_mat=material('Neutral floor',(.21,.22,.24),rough=.8)

def obj(path):
    vertices=[];normals=[];triangles=[]
    for line in path.read_text(encoding='utf-8-sig').splitlines():
        if line.startswith('v '):
            x,y,z=map(float,line.split()[1:]);vertices.append((x,-z,y))
        elif line.startswith('vn '):
            x,y,z=map(float,line.split()[1:]);normals.append((x,-z,y))
        elif line.startswith('f '): triangles.append(tuple(int(p.split('/')[0])-1 for p in line.split()[1:]))
    mesh=bpy.data.meshes.new(path.stem);mesh.from_pydata(vertices,[],triangles);mesh.update()
    for face in mesh.polygons: face.use_smooth=True
    if hasattr(mesh,'normals_split_custom_set_from_vertices'): mesh.normals_split_custom_set_from_vertices(normals)
    body=bpy.data.objects.new(path.stem,mesh);scene.collection.objects.link(body);body.data.materials.append(liquid)
    body['source']='Exact production CohesiveSlimeField/CohesiveSlimeSurface, C# snapshot'
    body['coordinate_conversion']='Unity(x,y,z) -> Blender(x,-z,y), determinant +1, indices retained'
    return body

body=obj(SOURCE/'slime-000.obj')
states={int(row['frame']):row for row in csv.DictReader((SOURCE.parent/'numerics.csv').open(encoding='utf-8-sig')) if row['quality']=='0'}
def core_position(frame):
    row=states[frame];return (float(row['coreX']),-float(row['coreZ']),float(row['coreY']))
bpy.ops.mesh.primitive_uv_sphere_add(segments=32,ring_count=20,location=core_position(0))
core=bpy.context.object;core.name='Internal stellar core';core.scale=(.105,.105,.13);core.data.materials.append(core_mat)
for f in core.data.polygons:f.use_smooth=True
bpy.ops.mesh.primitive_plane_add(size=200,location=(0,0,0));bpy.context.object.data.materials.append(floor_mat)

def area(name,position,power,size):
    light=bpy.data.lights.new(name,'AREA');light.energy=power;light.shape='DISK';light.size=size
    node=bpy.data.objects.new(name,light);scene.collection.objects.link(node);node.location=position
    node.rotation_euler=(Vector((0,0,.3))-node.location).to_track_quat('-Z','Y').to_euler()
area('Neutral softbox',(2,-3,4),550,4)
area('Neutral fill',(-3,-1,2),160,3)
area('Neutral rim',(1,3,3),260,2)
data=bpy.data.cameras.new('Inspection camera');camera=bpy.data.objects.new('Inspection camera',data);scene.collection.objects.link(camera);scene.camera=camera
data.lens=52

def view(name,position):
    camera.location=position;camera.rotation_euler=(Vector((0,0,.29))-camera.location).to_track_quat('-Z','Y').to_euler()
    scene.render.filepath=str(OUTPUT/f'{name}.png');bpy.ops.render.render(write_still=True)
    print('POLISH PREVIEW '+name,flush=True)

view('slime-actual-field-front',(0,-2.5,.62))
view('slime-actual-field-side',(2.5,0,.62))
view('slime-actual-field-three-quarter',(1.9,-2.4,1.45))
view('slime-actual-field-game-camera',(2.25,-2.8,3.6))
for frame in [24,56,88]:
    old=body;body=obj(SOURCE/f'slime-{frame:03d}.obj');bpy.data.objects.remove(old,do_unlink=True)
    core.location=core_position(frame)
    view(f'slime-actual-field-t{frame:03d}',(1.9,-2.4,1.45))
target=ROOT/'Docs/Models/CemeteryEnemies/Polish-2026-11-26';target.mkdir(parents=True,exist_ok=True)
bpy.ops.wm.save_as_mainfile(filepath=str(target/'Exact-runtime-isosurface-preview.blend'))
print('POLISH PREVIEW DONE',flush=True)
