"""Compare previous banded-normal preview .blend1 against the smooth-normal .blend.
Checks only owned independent snapshots; no Unity or game asset mutation.
"""
from pathlib import Path
import hashlib
import json
import struct
import bpy

ROOT=Path(__file__).resolve().parents[2]
BASE=ROOT/'Docs/Models/CemeteryEnemies/Polish-2026-11-26/Exact-runtime-isosurface-preview'
def load(path):
    with bpy.data.libraries.load(str(path),link=False) as (source,target):
        names=tuple(name for name in source.meshes if name.startswith('slime-'))
        target.meshes=list(names)
    return dict(zip(names,target.meshes))
def signature(mesh):
    vertices=b''.join(struct.pack('<3f',*v.co) for v in mesh.vertices)
    triangles=b''.join(struct.pack('<'+str(len(face.vertices))+'I',*face.vertices) for face in mesh.polygons)
    return hashlib.sha256(vertices).hexdigest(),hashlib.sha256(triangles).hexdigest()
old=load(Path(str(BASE)+'.blend1'));new=load(Path(str(BASE)+'.blend'))
names=set(old)&set(new);assert names,'Missing comparable runtime snapshots'
results=[]
for name in sorted(names):
    a,b=old[name],new[name]
    sa,sb=signature(a),signature(b)
    assert sa==sb,f'Geometry changed: {name}'
    distances=[(x.vector-y.vector).length for x,y in zip(a.corner_normals,b.corner_normals)]
    results.append({'snapshot':name,'vertices':len(a.vertices),'triangles':len(a.polygons),
                    'positions_sha256':sa[0],'indices_sha256':sa[1],
                    'changed_corner_normals':sum(d>1e-5 for d in distances),'max_normal_delta':max(distances)})
assert any(result['changed_corner_normals']>0 for result in results),'No normal change found'
path=ROOT/'Docs/Reports/2026-11-26-polish/EnemyChecks/normal-smoothing-only.json'
path.write_text(json.dumps({'result':'PASS','revision':'polish-enemies-r2-smooth-field-normals',
     'comparison':'previous banded geometric normals .blend1 vs current analytic/corrected normals .blend',
     'snapshots':results,'geometry_and_winding_unchanged':True,'unity_launched':False},indent=2),encoding='utf8')
print(f'NORMAL SMOOTHING PASS: {len(results)} snapshots, positions/indices bit-identical, only normals changed.',flush=True)
