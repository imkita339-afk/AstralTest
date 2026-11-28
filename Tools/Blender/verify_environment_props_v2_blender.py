"""Independent source reopen + all thirteen FBX round trips (no Unity)."""
from pathlib import Path
import bpy, json
from mathutils import Vector
from collections import Counter

ROOT=Path(__file__).resolve().parents[2]
ART=ROOT/'Assets/Astral/Art/Environment/Props-v2'
SRC=ROOT/'Docs/Models/EnvironmentProps-v2'
OUT=ROOT/'Docs/Previews/EnvironmentProps-v2'
bpy.ops.wm.open_mainfile(filepath=str(SRC/'EnvironmentProps-v2.blend'))
manifest=json.loads((ART/'manifest.json').read_text());results=[]
for family in manifest['families']:
    id=family['id'];col=bpy.data.collections.get(id)
    assert col and len(col.objects)>1,'Missing authored source collection '+id
    assert all(o.type=='MESH' for o in col.objects),'Nonmesh authoring object '+id
    assert not any(o.type in ('LIGHT','CAMERA','ARMATURE') for o in col.objects),'Unexpected source rig/camera '+id
    assert all(o.data.uv_layers and len(o.data.polygons)>0 for o in col.objects),'Missing UV or geometry '+id
    source_objects=len(col.objects)
    def oriented(points):
        points=tuple(tuple(round(float(v),5) for v in p) for p in points)
        return min(points,points[1:]+points[:1],points[2:]+points[:2])
    source_triangles=Counter()
    for ob in col.objects:
        ob.data.calc_loop_triangles()
        for tri in ob.data.loop_triangles:
            a,b,c=[ob.data.vertices[k].co for k in tri.vertices]
            if (b-a).cross(c-a).length_squared<1e-16:continue
            material=ob.data.materials[tri.material_index].name
            source_triangles[(material,oriented((a,b,c)))]+=1
    native=json.loads((ART/'Models'/(id+'.mesh.json')).read_text());native_triangles=Counter()
    for part in native['parts']:
        for i in range(0,len(part['indices']),3):
            points=[part['positions'][part['indices'][i+k]] for k in range(3)]
            points=[(p[0],-p[2],p[1]) for p in points]
            native_triangles[(part['material'],oriented(points))]+=1
    assert source_triangles==native_triangles,'Oriented native triangles disagree with saved Blender source: '+id
    before=set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=str(ART/'Models'/(id+'.fbx')))
    imported=set(bpy.data.objects)-before
    meshes=[o for o in imported if o.type=='MESH']
    assert len(meshes)==source_objects,'FBX omitted authored parts '+id
    vertices=[o.matrix_world@v.co for o in meshes for v in o.data.vertices]
    low=[min(v[k] for v in vertices) for k in range(3)];high=[max(v[k] for v in vertices) for k in range(3)]
    size=[b-a for a,b in zip(low,high)]
    assert max(abs(a-b) for a,b in zip(size,family['dimensions_blender']))<.002,'FBX meter/axis mismatch '+id+' '+str(size)
    assert abs(low[2])<.002,'FBX ground pivot mismatch '+id
    assert not any(o.type in ('CAMERA','LIGHT','ARMATURE') for o in imported),'FBX contains nonvisual object '+id
    results.append({'id':id,'source_objects':source_objects,'fbx_mesh_objects':len(meshes),'fbx_dimensions_blender':size,'ground_min_z':low[2],
                    'native_oriented_triangles_match_source':True,'triangle_position_comparison_tolerance_meters':.00001,'status':'PASS'})
    for ob in imported:bpy.data.objects.remove(ob,do_unlink=True)
report={'status':'PASS','source_blend_reopened':True,'fbx_round_trips':results,'unity_started':False}
(OUT/'blender-roundtrip-verification.json').write_text(json.dumps(report,indent=2)+'\n')
print('ENVIRONMENT V2 BLENDER PASS: source reopened, 13 FBX round trips, meter scale/axes/pivots/UVs verified',flush=True)
