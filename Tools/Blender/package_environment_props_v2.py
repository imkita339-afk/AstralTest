"""Package native, readable Unity Mesh/Material/Prefab assets without Unity.

Stable GUIDs, geometry/material channels from Blender, optional visual-only bind.
Does not write ColliderSize, placement code, shared setup or legacy art.
"""
from pathlib import Path
import json, hashlib, struct, re, math, sys

ROOT=Path(__file__).resolve().parents[2]
concept_revision='--concept-models' in sys.argv
previous_art=ROOT/'Assets/Astral/Art/Environment/Props-v2'
ART=previous_art.parent/'ConceptModels' if concept_revision else previous_art
SOURCE=ROOT/'Docs/Models'/('EnvironmentConcept' if concept_revision else 'EnvironmentProps-v2')
HEADER='%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:\n'
MANIFEST=json.loads((ART/'manifest.json').read_text())
selected={'WasteTank'} if '--waste-tank' in sys.argv else set()
for folder in ('Meshes','Materials','Prefabs'): (ART/folder).mkdir(parents=True,exist_ok=True)


def guid(path):
    mp=Path(str(path)+'.meta')
    if mp.exists():
        return re.search(r'^guid: (\w+)',mp.read_text(),re.M)[1]
    return hashlib.md5(('Astral.EnvironmentProps.v2/'+path.relative_to(ROOT).as_posix()).encode()).hexdigest()


def meta(path,kind='NativeFormatImporter',body='  externalObjects: {}\n  mainObjectFileID: 4300000\n'):
    p=Path(str(path)+'.meta')
    if p.exists():return guid(path)
    g=guid(path)
    p.write_text('fileFormatVersion: 2\nguid: '+g+'\n'+('folderAsset: yes\n' if path.is_dir() else '')+
                 kind+':\n'+body+'  userData: \n  assetBundleName: \n  assetBundleVariant: \n',encoding='utf-8')
    return g


def write(path,content,kind='NativeFormatImporter',body='  externalObjects: {}\n  mainObjectFileID: 4300000\n'):
    path.write_text(content,encoding='utf-8',newline='');return meta(path,kind,body)


def v3(a):return '{x: %.9g, y: %.9g, z: %.9g}'%tuple(a)
def dot(a,b):return sum(x*y for x,y in zip(a,b))
def sub(a,b):return [x-y for x,y in zip(a,b)]
def cross(a,b):return [a[1]*b[2]-a[2]*b[1],a[2]*b[0]-a[0]*b[2],a[0]*b[1]-a[1]*b[0]]
def unit(a):
    length=math.sqrt(dot(a,a));return [v/length for v in a] if length>1e-12 else [1,0,0]


def tangents(part):
    p,n,uv,idx=part['positions'],part['normals'],part['uv'],part['indices']
    ts=[[0.,0.,0.] for _ in p];bs=[[0.,0.,0.] for _ in p]
    for off in range(0,len(idx),3):
        a,b,c=idx[off:off+3];e1=sub(p[b],p[a]);e2=sub(p[c],p[a]);s1,t1=sub(uv[b],uv[a]);s2,t2=sub(uv[c],uv[a])
        det=s1*t2-s2*t1
        if abs(det)<1e-12:continue
        tangent=[(t2*x-t1*y)/det for x,y in zip(e1,e2)]
        bitangent=[(s1*y-s2*x)/det for x,y in zip(e1,e2)]
        for k in (a,b,c):
            ts[k]=[x+y for x,y in zip(ts[k],tangent)];bs[k]=[x+y for x,y in zip(bs[k],bitangent)]
    result=[]
    for normal,tan,bt in zip(n,ts,bs):
        nt=dot(normal,tan);t=unit([a-b*nt for a,b in zip(tan,normal)])
        if abs(dot(t,normal))>.01:t=unit(cross(normal,[0,1,0] if abs(normal[1])<.9 else [0,0,1]))
        result.append(t+[-1 if dot(cross(normal,t),bt)<0 else 1])
    return result


template=(ROOT/'Assets/Astral/Art/Weapons/Gravihammer/RuntimeMeshes.asset').read_text(encoding='utf-8')
MESH_TEMPLATE=re.split(r'(?=--- !u!43 &)',template)[1]
enemy=(ROOT/'Assets/Astral/Prefabs/Enemy.prefab').read_text(encoding='utf-8')
RENDERER_TEMPLATE=re.search(r'--- !u!23 &.*?(?=--- !u!)',enemy,re.S)[0]
MATERIAL_TEMPLATE=(ROOT/'Assets/Astral/Content/Materials/Environment/env_Stone.mat').read_text(encoding='utf-8')


def mesh_yaml(part,file_id):
    p,n,uv=part['positions'],part['normals'],part['uv'];ta=tangents(part)
    low=[min(v[k] for v in p) for k in range(3)];high=[max(v[k] for v in p) for k in range(3)]
    cent=[(a+b)*.5 for a,b in zip(low,high)];ext=[(b-a)*.5 for a,b in zip(low,high)]
    vertex=b''.join(struct.pack('<12f',*(pos+normal+tangent+tex)) for pos,normal,tangent,tex in zip(p,n,ta,uv))
    indices=b''.join(struct.pack('<I',i) for i in part['indices'])
    t=re.sub(r'--- !u!43 &[^\n]+','--- !u!43 &'+str(file_id),MESH_TEMPLATE,1)
    t=re.sub(r'  m_Name: [^\n]+','  m_Name: '+part['name'],t,1)
    t=re.sub(r'    indexCount: \d+','    indexCount: '+str(len(part['indices'])),t,1)
    t=re.sub(r'    vertexCount: \d+','    vertexCount: '+str(len(p)),t,1)
    t=re.sub(r'm_Center: \{[^}]+\}','m_Center: '+v3(cent),t)
    t=re.sub(r'm_Extent: \{[^}]+\}','m_Extent: '+v3(ext),t)
    t=re.sub(r'  m_IndexBuffer: [^\n]*','  m_IndexBuffer: '+indices.hex(),t,1)
    channels=[]
    for i in range(14):
        offset,dim={0:(0,3),1:(12,3),2:(24,4),4:(40,2)}.get(i,(0,0))
        channels.append('    - stream: 0\n      offset: %d\n      format: 0\n      dimension: %d\n'%(offset,dim))
    vd='  m_VertexData:\n    serializedVersion: 3\n    m_VertexCount: %d\n    m_Channels:\n'%len(p)+''.join(channels)
    vd+='    m_DataSize: %d\n    _typelessdata: %s\n'%(len(vertex),vertex.hex())
    return re.sub(r'  m_VertexData:.*?(?=  m_CompressedMesh:)',lambda _:vd,t,flags=re.S)


def gameobject(name,g,t,children,parent=0,mesh_id=0,mesh_guid='',material_guid=''):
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
%s  m_Layer: 0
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
  m_LocalPosition: {x: 0, y: 0, z: 0}
  m_LocalScale: {x: 1, y: 1, z: 1}
  m_ConstrainProportionsScale: 0
'''%(g,comps,name,t,g)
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
        r=re.sub(r'--- !u!23 &[^\n]+','--- !u!23 &'+str(g+3),RENDERER_TEMPLATE,1)
        r=re.sub(r'm_GameObject: \{fileID: \d+\}','m_GameObject: {fileID: %d}'%g,r)
        r=re.sub(r'  m_Materials:.*?(?=  m_StaticBatchInfo:)',
                 '  m_Materials:\n  - {fileID: 2100000, guid: '+material_guid+', type: 2}\n',r,flags=re.S)
        s+=r
    return s


for key,spec in MANIFEST['materials'].items():
    if selected and not (('WasteTank' in selected and key.startswith('Tank')) or
                         ('BrokenDuct' in selected and key == 'DuctPlate')):continue
    for suffix in ('albedo','normal','metallic_map') if 'metallic_map' in spec else ('albedo','normal'):
        path=ART/'Textures'/spec[suffix];normal=suffix=='normal'
        linear=normal or suffix=='metallic_map' or spec.get('linear_albedo',False)
        meta(path,'TextureImporter',
             '  serializedVersion: 13\n  internalIDToNameTable: []\n  externalObjects: {}\n  mipmaps:\n    mipMapMode: 0\n    enableMipMap: 1\n    sRGBTexture: '+('0' if linear else '1')+
             '\n  bumpmap:\n    convertToNormalMap: 0\n    externalNormalMap: '+('1' if normal else '0')+
             '\n    heightScale: 0.25\n    normalMapFilter: 0\n    flipGreenChannel: 0\n  isReadable: 0\n  maxTextureSize: '+str(1024 if key=='TankMetal' else 512)+'\n  textureFormat: 1\n  textureCompression: 1\n  textureType: '+('1' if normal else '0')+
             '\n  textureShape: 1\n  alphaIsTransparency: 0\n  textureSettings:\n    serializedVersion: 2\n    filterMode: 1\n    aniso: 4\n    mipBias: 0\n    wrapU: 0\n    wrapV: 0\n    wrapW: 0\n')
        if path.name.startswith('env_v2_Tank'):
            # Unity can create a colour importer before a freshly baked PNG is packaged.
            mp=Path(str(path)+'.meta')
            original=mp.read_text()
            imported=original
            for field,value in [('sRGBTexture',int(not linear)),('textureType',int(normal)),
                                ('maxTextureSize',1024 if key=='TankMetal' else 512)]:
                imported=re.sub(r'(^[ \t]*'+field+r': )\d+',lambda m:m[1]+str(value),imported,flags=re.M)
            if imported!=original:mp.write_text(imported,encoding='utf-8')
    mat=MATERIAL_TEMPLATE
    mat=re.sub(r'  m_Name: [^\n]+','  m_Name: '+spec['name'],mat,1)
    keywords='  m_ValidKeywords:\n  - _NORMALMAP\n'
    if 'metallic_map' in spec:
        keywords+='  - _METALLICGLOSSMAP\n'
        ref='{fileID: 2800000, guid: '+guid(ART/'Textures'/spec['metallic_map'])+', type: 3}'
        mat=re.sub(r'(- _MetallicGlossMap:\n        m_Texture:) \{[^}]+\}',lambda m:m[1]+' '+ref,mat)
    if spec['emission']>0:keywords+='  - _EMISSION\n'
    if spec['alpha']<1:keywords+='  - _ALPHAPREMULTIPLY_ON\n'
    mat=re.sub(r'  m_ValidKeywords:.*?(?=  m_InvalidKeywords:)',keywords,mat,flags=re.S)
    for slot in ('_MainTex','_BumpMap'):
        tex=spec['albedo'] if slot=='_MainTex' else spec['normal']
        ref='{fileID: 2800000, guid: '+guid(ART/'Textures'/tex)+', type: 3}'
        mat=re.sub(r'(- '+slot+r':\n        m_Texture:) \{[^}]+\}',lambda m:m[1]+' '+ref,mat)
    color=[1,1,1,spec['alpha']]
    mat=re.sub(r'- _Color: \{[^}]+\}','- _Color: {r: %s, g: %s, b: %s, a: %s}'%tuple(color),mat)
    emit=[v*spec['emission'] for v in spec['color']]
    mat=re.sub(r'- _EmissionColor: \{[^}]+\}','- _EmissionColor: {r: %s, g: %s, b: %s, a: 1}'%tuple(emit),mat)
    for name,value in (('_Metallic',spec['metallic']),('_Glossiness',1-spec['roughness']),('_BumpScale',.45)):
        mat=re.sub(r'- '+name+r': [^\n]+','- '+name+': '+str(value),mat)
    if spec['alpha']<1:
        mat=mat.replace('  m_CustomRenderQueue: -1','  m_CustomRenderQueue: 3000')
        mat=mat.replace('  stringTagMap: {}','  stringTagMap:\n    RenderType: Transparent')
        for name,val in (('_Mode',3),('_SrcBlend',1),('_DstBlend',10),('_ZWrite',0)):
            mat=re.sub(r'- '+name+r': [^\n]+','- '+name+': '+str(val),mat)
    if 'shader' in spec:
        shader=ART/'Shaders'/(spec['shader']+'.shader')
        if not shader.exists():raise FileNotFoundError(shader)
        sg=meta(shader,'ShaderImporter','  externalObjects: {}\n  defaultTextures: []\n  nonModifiableTextures: []\n  preprocessorOverride: 0\n')
        mat=re.sub(r'  m_Shader: \{[^}]+\}','  m_Shader: {fileID: 4800000, guid: '+sg+', type: 3}',mat)
        mat=mat.replace('  m_CustomRenderQueue: 3000','  m_CustomRenderQueue: -1')
        mat=re.sub(r'  m_ValidKeywords:.*?(?=  m_InvalidKeywords:)','  m_ValidKeywords: []\n',mat,flags=re.S)
    write(ART/'Materials'/(spec['name']+'.mat'),mat,body='  externalObjects: {}\n  mainObjectFileID: 2100000\n')


stats=[]
for entry in MANIFEST['families']:
    if selected and entry['id'] not in selected:continue
    id=entry['id'];data=json.loads((ART/'Models'/(id+'.mesh.json')).read_text());parts=data['parts']
    path=ART/'Meshes'/(id+'.asset');mg=write(path,HEADER+''.join(mesh_yaml(p,4300000+i) for i,p in enumerate(parts)))
    # Primary vertical silhouette first also preserves the legacy GiantMushroom
    # first-renderer meter-scale probe; all render groups still exist unchanged.
    child_order=sorted(range(len(parts)),key=lambda i:max(v[1] for v in parts[i]['positions'])-min(v[1] for v in parts[i]['positions']),reverse=True)
    prefab=HEADER+gameobject(id,100000,400000,[100101+i*10 for i in child_order])
    for i,p in enumerate(parts):
        mat_path=ART/'Materials'/(p['material']+'.mat')
        if concept_revision and not mat_path.exists():mat_path=previous_art/'Materials'/mat_path.name
        prefab+=gameobject(p['name'],100100+i*10,100101+i*10,[],400000,4300000+i,mg,guid(mat_path))
    pg=write(ART/'Prefabs'/(id+'.prefab'),prefab,'PrefabImporter','  externalObjects: {}\n')
    stats.append({'id':id,'prefab_guid':pg,'mesh_guid':mg,'triangles':data['triangles'],'mesh_asset_bytes':path.stat().st_size})
    print('PACKAGED',id,data['triangles'],'triangles',len(parts),'shared material groups')

for directory in [ART]+[p for p in ART.iterdir() if p.is_dir()]:meta(directory,'DefaultImporter','  externalObjects: {}\n')
for path in ART.rglob('*'):
    if not path.is_file() or path.suffix=='.meta':continue
    if path.suffix in ('.json','.txt','.md'):meta(path,'TextScriptImporter','  externalObjects: {}\n')
    if path.suffix=='.fbx':
        meta(path,'ModelImporter','  serializedVersion: 24300\n  internalIDToNameTable: []\n  externalObjects: {}\n  materials:\n    materialImportMode: 0\n  animations:\n    importAnimation: 0\n  meshes:\n    globalScale: 1\n    meshCompression: 0\n    addColliders: 0\n    importVisibility: 0\n    importCameras: 0\n    importLights: 0\n    isReadable: 1\n    useFileScale: 1\n')
importer=ROOT/'Assets/Astral/Editor/EnvironmentPropsV2Importer.cs'
if importer.exists():meta(importer,'MonoImporter','  externalObjects: {}\n  serializedVersion: 2\n  defaultReferences: []\n  executionOrder: 0\n  icon: {instanceID: 0}\n')

# Only explicit --bind updates visual refs. Verify the invariant before writing.
if '--bind' in sys.argv:
    library=ROOT/'Assets/Astral/Content/Environment.asset';text=library.read_text(encoding='utf-8')
    before=re.findall(r'  - Id: ([^\n]+)\n    Model: [^\n]+\n    ColliderSize: ([^\n]+)',text)
    for stat in stats:
        pattern=r'(  - Id: '+re.escape(stat['id'])+r'\n    Model:) \{[^}]+\}'
        text,count=re.subn(pattern,lambda m:m[1]+' {fileID: 100000, guid: '+stat['prefab_guid']+', type: 3}',text)
        if count!=1:raise RuntimeError('Expected exactly one existing library entry: '+stat['id'])
    after=re.findall(r'  - Id: ([^\n]+)\n    Model: [^\n]+\n    ColliderSize: ([^\n]+)',text)
    if before!=after:raise RuntimeError('Physics/ID invariant failed')
    library.write_text(text,encoding='utf-8',newline='')
    print('BOUND',len(stats),'VISUAL REFERENCES; all ColliderSize values unchanged')
stats_path=SOURCE/'package-stats.json'
if selected:
    updated={row['id']:row for row in stats}
    stats=[updated.get(row['id'],row) for row in json.loads(stats_path.read_text())]
stats_path.write_text(json.dumps(stats,indent=2)+'\n')
