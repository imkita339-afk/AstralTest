"""Write native Unity meshes, materials and visual prefabs without opening Unity.

Mesh v12 / vertex data v3 follow this project's already imported native assets.
All GUIDs are deterministic and scoped to this new cemetery asset package.
"""
import json, re, struct, hashlib
from pathlib import Path
from fix_cemetery_emission_v2 import ensure_authored_material_state

ROOT=Path(__file__).resolve().parents[2]
ART=ROOT/'Assets/Astral/Art/Enemies/Cemetery/v2'
RES=ROOT/'Assets/Astral/Resources/CemeteryEnemies'
RES.mkdir(parents=True,exist_ok=True)

def guid(p):return hashlib.md5(('Astral.CemeteryEnemies.v2/'+p.relative_to(ROOT).as_posix()).encode()).hexdigest()
def meta(p,kind='NativeFormatImporter',body='  externalObjects: {}\n  mainObjectFileID: 4300000\n'):
    mp=Path(str(p)+'.meta')
    if mp.exists():return re.search(r'guid: (\w+)',mp.read_text()).group(1)
    g=guid(p);mp.write_text('fileFormatVersion: 2\nguid: '+g+'\n'+kind+':\n'+body+'  userData: \n  assetBundleName: \n  assetBundleVariant: \n',encoding='utf8');return g
def write(p,content,kind='NativeFormatImporter',body='  externalObjects: {}\n  mainObjectFileID: 4300000\n'):
    p.write_text(content,encoding='utf8');return meta(p,kind,body)
def vec(a):return '{x: %.8g, y: %.8g, z: %.8g}'%tuple(a)

native=(ROOT/'Assets/Astral/Art/Weapons/Gravihammer/RuntimeMeshes.asset').read_text(encoding='utf8')
header='%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:\n'
mesh_template=re.split(r'(?=--- !u!43 &)',native)[1]
enemy=(ROOT/'Assets/Astral/Prefabs/Enemy.prefab').read_text(encoding='utf8')
renderer_template=re.search(r'--- !u!23 &.*?(?=--- !u!)',enemy,re.S).group(0)
mat_template=(ROOT/'Assets/Astral/Content/Materials/Environment/env_Stone.mat').read_text(encoding='utf8')

def mesh_yaml(p,id):
    positions=p['positions'];normals=p['normals'];uv=p['uv'];n=len(positions)
    lo=[min(v[a] for v in positions) for a in range(3)];hi=[max(v[a] for v in positions) for a in range(3)]
    center=[(a+b)*.5 for a,b in zip(lo,hi)];extent=[(b-a)*.5 for a,b in zip(lo,hi)]
    data=b''.join(struct.pack('<12f',*(v+normal+tangent+tex)) for v,normal,tangent,tex in zip(positions,normals,p['tangents'],uv))
    indices=b''.join(struct.pack('<I',i) for i in p['indices'])
    t=re.sub(r'--- !u!43 &[^\n]+','--- !u!43 &'+str(id),mesh_template,1)
    t=re.sub(r'  m_Name: [^\n]+','  m_Name: '+p['name'],t,1)
    t=re.sub(r'    indexCount: \d+','    indexCount: '+str(len(p['indices'])),t,1)
    t=re.sub(r'    vertexCount: \d+','    vertexCount: '+str(n),t,1)
    t=re.sub(r'm_Center: \{[^}]+\}','m_Center: '+vec(center),t)
    t=re.sub(r'm_Extent: \{[^}]+\}','m_Extent: '+vec(extent),t)
    t=re.sub(r'  m_IndexBuffer: [^\n]*','  m_IndexBuffer: '+indices.hex(),t,1)
    channels=[]
    for i in range(14):
        offset,dim={0:(0,3),1:(12,3),2:(24,4),4:(40,2)}.get(i,(0,0))
        channels.append('    - stream: 0\n      offset: %d\n      format: 0\n      dimension: %d\n'%(offset,dim))
    vd='  m_VertexData:\n    serializedVersion: 3\n    m_VertexCount: %d\n    m_Channels:\n'%n+''.join(channels)+'    m_DataSize: %d\n    _typelessdata: %s\n'%(len(data),data.hex())
    t=re.sub(r'  m_VertexData:.*?(?=  m_CompressedMesh:)',lambda _:vd,t,flags=re.S)
    return t

def go_yaml(name,g,t,children,parent=0,pivot=(0,0,0),mesh_id=0,mesh_guid='',mat_guid=''):
    comps='  - component: {fileID: %d}\n'%t
    if mesh_id:comps+='  - component: {fileID: %d}\n  - component: {fileID: %d}\n'%(g+2,g+3)
    s='''--- !u!1 &%d
GameObject:
  m_ObjectHideFlags: 0
  m_CorrespondingSourceObject: {fileID: 0}
  m_PrefabInstance: {fileID: 0}
  m_PrefabAsset: {fileID: 0}
  serializedVersion: 6
  m_Component:
%s  m_Layer: 2
  m_Name: %s
  m_TagString: Untagged
  m_Icon: {fileID: 0}
  m_NavMeshLayer: 0
  m_StaticEditorFlags: 0
  m_IsActive: 1
--- !u!4 &%d
Transform:
  m_ObjectHideFlags: 0
  m_CorrespondingSourceObject: {fileID: 0}
  m_PrefabInstance: {fileID: 0}
  m_PrefabAsset: {fileID: 0}
  m_GameObject: {fileID: %d}
  serializedVersion: 2
  m_LocalRotation: {x: 0, y: 0, z: 0, w: 1}
  m_LocalPosition: %s
  m_LocalScale: {x: 1, y: 1, z: 1}
  m_ConstrainProportionsScale: 0
'''%(g,comps,name,t,g,vec(pivot))
    s+=('  m_Children:\n'+''.join('  - {fileID: %d}\n'%c for c in children)) if children else '  m_Children: []\n'
    s+='  m_Father: {fileID: %d}\n  m_LocalEulerAnglesHint: {x: 0, y: 0, z: 0}\n'%parent
    if mesh_id:
        s+='''--- !u!33 &%d
MeshFilter:
  m_ObjectHideFlags: 0
  m_CorrespondingSourceObject: {fileID: 0}
  m_PrefabInstance: {fileID: 0}
  m_PrefabAsset: {fileID: 0}
  m_GameObject: {fileID: %d}
  m_Mesh: {fileID: %d, guid: %s, type: 2}
'''%(g+2,g,mesh_id,mesh_guid)
        r=re.sub(r'--- !u!23 &[^\n]+','--- !u!23 &'+str(g+3),renderer_template,1)
        r=re.sub(r'm_GameObject: \{fileID: \d+\}','m_GameObject: {fileID: %d}'%g,r)
        r=re.sub(r'guid: \w{32}', 'guid: '+mat_guid,r)
        s+=r
    return s

stats={}
for id in ('flying-star','energy-cube','star-slime'):
    info=json.loads((ART/(id+'.mesh.json')).read_text());parts=info['parts']
    assert info.get('windingRevision')==1, 'Refuse pre-audit winding data; run the revision-1 exporter/fix first'
    for suffix in ('Albedo','Emission','Normal'):
        p=ART/(id+'_'+suffix+'.png')
        meta(p,'TextureImporter','  serializedVersion: 13\n  externalObjects: {}\n  mipmaps:\n    enableMipMap: 1\n    sRGBTexture: 1\n  maxTextureSize: 2048\n  textureFormat: 1\n  textureType: 0\n  alphaIsTransparency: 0\n  textureSettings:\n    serializedVersion: 2\n    filterMode: 1\n    aniso: 2\n    mipBias: 0\n    wrapU: 1\n    wrapV: 1\n    wrapW: 1\n')
    normal_meta=ART/(id+'_Normal.png.meta')
    normal_meta.write_text(normal_meta.read_text().replace('sRGBTexture: 1','sRGBTexture: 0').replace('textureType: 0','textureType: 1'),encoding='utf8')
    # Never depend on a keyword already being present in the environment template.
    mat=ensure_authored_material_state(mat_template.replace('env_Stone',id+'_Baked'))
    for slot,ref in (('_BumpMap','{fileID: 2800000, guid: '+guid(ART/(id+'_Normal.png'))+', type: 3}'),('_MainTex','{fileID: 2800000, guid: '+guid(ART/(id+'_Albedo.png'))+', type: 3}'),('_EmissionMap','{fileID: 2800000, guid: '+guid(ART/(id+'_Emission.png'))+', type: 3}')):
        mat=re.sub(r'(- '+slot+r':\n        m_Texture:) \{[^}]+\}',lambda m:m[1]+' '+ref,mat)
    mat=re.sub(r'- _Color: \{[^}]+\}','- _Color: {r: 1, g: 1, b: 1, a: 1}',mat)
    em=.35 if id=='star-slime' else 1.35 if id=='energy-cube' else 1.15
    mat=re.sub(r'- _EmissionColor: \{[^}]+\}','- _EmissionColor: {r: %s, g: %s, b: %s, a: 1}'%(em,em,em),mat)
    mat=mat.replace('- _BumpScale: 0.24','- _BumpScale: 1')
    mat=re.sub(r'- _Glossiness: [^\n]+','- _Glossiness: '+('.28' if id=='energy-cube' else '.76' if id=='star-slime' else '.66'),mat)
    mg=write(ART/(id+'.mat'),mat,body='  externalObjects: {}\n  mainObjectFileID: 2100000\n')
    mpath=ART/(id+'-meshes.asset');mesh_guid=write(mpath,header+''.join(mesh_yaml(p,4300000+i) for i,p in enumerate(parts)))
    prefab=header+go_yaml(id,100000,400000,[100101+i*10 for i in range(len(parts))])
    for i,p in enumerate(parts):prefab+=go_yaml(p['name'],100100+i*10,100101+i*10,[],400000,p['pivot'],4300000+i,mesh_guid,mg)
    prefab_path=ART/'Archive'/(id+'.prefab') if id=='flying-star' else RES/(id+'.prefab')
    prefab_path.parent.mkdir(parents=True,exist_ok=True)
    write(prefab_path,prefab,'PrefabImporter','  externalObjects: {}\n')
    stats[id]={'parts':len(parts),'triangles':info['triangles'],'renderers':len(parts),'native_mesh_bytes':mpath.stat().st_size}
    # Flat channels permit Unity's built-in JsonUtility importer to rebuild these assets.
    flat={**info,'parts':[{**p,'positions':[v for xyz in p['positions'] for v in xyz],'normals':[v for xyz in p['normals'] for v in xyz],'tangents':[v for xyzw in p['tangents'] for v in xyzw],'uv':[v for xy in p['uv'] for v in xy]} for p in parts]}
    (ART/(id+'.unitymesh.json')).write_text(json.dumps(flat,separators=(',',':')),encoding='utf8')
    print(id,stats[id])
(ROOT/'Docs/Previews/CemeteryEnemies/Rework-v2/unity-package-stats.json').write_text(json.dumps(stats,indent=2),encoding='utf8')

# Metadata for this package only. Existing meta files (and their GUIDs) are retained.
for directory in (ART,):
    meta(directory,'DefaultImporter','  externalObjects: {}\n')
for p in ART.iterdir():
    if p.is_file() and p.suffix not in ('.meta','.mat','.asset','.png'):
        meta(p,'DefaultImporter','  externalObjects: {}\n') if p.suffix!='.fbx' else None
for rel in ('Assets/Astral/Runtime/Presentation/CemeteryEnemyVisual.cs','Assets/Astral/Editor/CemeteryEnemyArtImporter.cs'):
    meta(ROOT/rel,'MonoImporter','  externalObjects: {}\n  serializedVersion: 2\n  defaultReferences: []\n  executionOrder: 0\n  icon: {instanceID: 0}\n')
