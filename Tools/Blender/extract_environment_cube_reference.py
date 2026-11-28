"""Read actual Unity Cube triangles without starting Unity (inspection only).

Optional reproduction dependency: UnityPy, installed in the task's Logs folder.
Normal package verification consumes the recorded tiny JSON fixture, not UnityPy.
"""
from pathlib import Path
import sys, json, struct, hashlib

ROOT=Path(__file__).resolve().parents[2]
sys.path.insert(0,str(ROOT/'Logs/EnvironmentPropsV2/InspectionDeps'))
import UnityPy
OUT=ROOT/'Docs/Models/EnvironmentProps-v2/WindingFix-2026-11-25'
OUT.mkdir(parents=True,exist_ok=True)
files=[Path('E:/Unity/Hub/Editor/6000.3.29f1/Editor/Data/Resources/unity default resources'),
       ROOT/'Builds/VisualRework-2026-11-24/Astral_Data/Resources/unity default resources']
references=[]
for source in files:
    if not source.exists():continue
    env=UnityPy.load(str(source))
    for obj in env.objects:
        if obj.type.name!='Mesh':continue
        tree=obj.read_typetree()
        if tree.get('m_Name')!='Cube':continue
        vd=tree['m_VertexData'];raw=vd['m_DataSize'];count=vd['m_VertexCount'];channels=vd['m_Channels'];stride=len(raw)//count
        assert count==24 and all(channels[k]['stream']==0 and channels[k]['format']==0 and channels[k]['dimension']==3 for k in (0,1))
        positions=[list(struct.unpack_from('<3f',raw,i*stride+channels[0]['offset'])) for i in range(count)]
        normals=[list(struct.unpack_from('<3f',raw,i*stride+channels[1]['offset'])) for i in range(count)]
        fmt='<I' if tree['m_IndexFormat'] else '<H'
        indices=[v[0] for v in struct.iter_unpack(fmt,bytes(tree['m_IndexBuffer']))]
        dots=[]
        for i in range(0,len(indices),3):
            a,b,c=indices[i:i+3];u=[positions[b][k]-positions[a][k] for k in range(3)];v=[positions[c][k]-positions[a][k] for k in range(3)]
            cr=[u[1]*v[2]-u[2]*v[1],u[2]*v[0]-u[0]*v[2],u[0]*v[1]-u[1]*v[0]]
            dots.append(sum(cr[k]*normals[a][k] for k in range(3)))
        assert len(dots)==12 and all(d>0 for d in dots)
        references.append({'source_file':str(source),'source_sha256':hashlib.sha256(source.read_bytes()).hexdigest(),
            'serialized_unity_version':obj.assets_file.unity_version,'mesh_name':'Cube','local_file_id':obj.path_id,
            'vertex_count':count,'vertex_stride':stride,'positions':positions,'normals':normals,'indices':indices,
            'cross_dot_vertex_normal':dots,'sign':1})
        print('ACTUAL UNITY CUBE:',source,'fileID',obj.path_id,'12 triangle dots:',dots)
        break
    else:raise RuntimeError('Cube missing from '+str(source))
assert references
proof={'status':'PASS','unity_process_started':False,'method':'read unmodified installed/built Unity serialized resource with UnityPy',
       'expected_cross_dot_outward_normal_sign':1,'references':references}
(OUT/'unity-cube-convention.json').write_text(json.dumps(proof,indent=2)+'\n')
