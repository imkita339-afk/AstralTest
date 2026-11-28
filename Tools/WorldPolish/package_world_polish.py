"""Persist authored crystal emission and owned WorldPolish metadata; no Unity."""
from pathlib import Path
import hashlib,re,json,shutil,struct

ROOT=Path(__file__).resolve().parents[2]
ART=ROOT/'Assets/Astral/Art/Environment/Polish-v1'
RES=ROOT/'Assets/Astral/Resources/WorldPolish'
REPORT=ROOT/'Docs/Reports/2026-11-26-polish'

def guid(p):
    meta=Path(str(p)+'.meta')
    if meta.exists():return re.search(r'^guid: (\w+)',meta.read_text(),re.M)[1]
    return hashlib.md5(('Astral.WorldPolish.2026-11-26/'+p.relative_to(ROOT).as_posix()).encode()).hexdigest()

def meta(p,kind='DefaultImporter',body='  externalObjects: {}\n'):
    target=Path(str(p)+'.meta')
    if target.exists():return guid(p)
    target.write_text('fileFormatVersion: 2\nguid: '+guid(p)+'\n'+('folderAsset: yes\n' if p.is_dir() else '')+kind+':\n'+body+'  userData: \n  assetBundleName: \n  assetBundleVariant: \n',encoding='utf-8')
    return guid(p)

texture=ART/'Textures/CemeteryCrystalEmission.png'
assert texture.exists(),'Use the already generated imagegen output; do not regenerate silently'
meta(texture,'TextureImporter','  serializedVersion: 13\n  internalIDToNameTable: []\n  externalObjects: {}\n  mipmaps:\n    enableMipMap: 1\n    sRGBTexture: 1\n  maxTextureSize: 1024\n  textureType: 0\n  textureShape: 1\n  alphaIsTransparency: 0\n  textureSettings:\n    serializedVersion: 2\n    filterMode: 1\n    aniso: 4\n    mipBias: 0\n    wrapU: 0\n    wrapV: 0\n    wrapW: 0\n')
replacements={}
for original,name,color in [('env_v2_Crystal','CemeteryCrystal',(.68,.32,1.45)),('env_v2_CrystalLight','CemeteryCrystalLight',(.90,.48,1.65))]:
    old=ROOT/'Assets/Astral/Art/Environment/Props-v2/Materials'/(original+'.mat')
    text=old.read_text();text=text.replace('  m_Name: '+original,'  m_Name: '+original+'_Polished')
    text=re.sub(r'  m_ValidKeywords:.*?(?=  m_InvalidKeywords:)', '  m_ValidKeywords:\n  - _NORMALMAP\n  - _EMISSION\n',text,flags=re.S)
    text=re.sub(r'  m_LightmapFlags: \d+','  m_LightmapFlags: 2',text)
    text=re.sub(r'(- _EmissionMap:\n        m_Texture:) \{[^}]+\}',lambda m:m[1]+' {fileID: 2800000, guid: '+guid(texture)+', type: 3}',text)
    text=re.sub(r'- _EmissionColor: \{[^}]+\}','- _EmissionColor: {r: %s, g: %s, b: %s, a: 1}'%color,text)
    path=RES/(name+'.mat');path.write_text(text,encoding='utf-8');meta(path,'NativeFormatImporter','  externalObjects: {}\n  mainObjectFileID: 2100000\n')
    replacements[guid(old)]=guid(path)

old_prefab=ROOT/'Assets/Astral/Art/Environment/Props-v2/Prefabs/CrystalCluster.prefab'
new_prefab=ART/'Prefabs/CrystalCluster.prefab';text=old_prefab.read_text()
for old,new in replacements.items():text=text.replace('guid: '+old,'guid: '+new)
new_prefab.write_text(text,encoding='utf-8');meta(new_prefab,'PrefabImporter','  externalObjects: {}\n')
library=ROOT/'Assets/Astral/Content/Environment.asset';text=library.read_text()
backup=REPORT/'Environment-before-polish.asset.txt'
if not backup.exists():backup.write_text(text,encoding='utf-8')
before=re.findall(r'  - Id: ([^\n]+)\n    Model: [^\n]+\n    ColliderSize: ([^\n]+)',text)
text,count=re.subn(r'(  - Id: CrystalCluster\n    Model:) \{[^}]+\}',lambda m:m[1]+' {fileID: 100000, guid: '+guid(new_prefab)+', type: 3}',text)
assert count==1
assert before==re.findall(r'  - Id: ([^\n]+)\n    Model: [^\n]+\n    ColliderSize: ([^\n]+)',text)
library.write_text(text,encoding='utf-8')

directories=[ART,ART/'Textures',ART/'Prefabs',RES,ROOT/'Assets/Astral/Runtime/Presentation/WorldPolish']
for d in directories:meta(d)
for root in (ART,RES,ROOT/'Assets/Astral/Runtime/Presentation/WorldPolish'):
    for p in root.rglob('*'):
        if not p.is_file() or p.suffix=='.meta':continue
        if p.suffix=='.cs':meta(p,'MonoImporter','  serializedVersion: 2\n  externalObjects: {}\n  defaultReferences: []\n  executionOrder: 0\n  icon: {instanceID: 0}\n')
        elif p.suffix=='.shader':meta(p,'ShaderImporter','  externalObjects: {}\n  defaultTextures: []\n  nonModifiableTextures: []\n')
for name in ('WorldDecorationPolicy.cs','SealTransitionState.cs','SectorWorld.Polish.cs'):
    p=ROOT/'Assets/Astral/Runtime/World'/name;meta(p,'MonoImporter','  serializedVersion: 2\n  externalObjects: {}\n  defaultReferences: []\n  executionOrder: 0\n  icon: {instanceID: 0}\n')
for name in ('WorldPolishAssets.cs','WorldPolishVerification.cs'):
    p=ROOT/'Assets/Astral/Editor'/name
    if p.exists():meta(p,'MonoImporter','  serializedVersion: 2\n  externalObjects: {}\n  defaultReferences: []\n  executionOrder: 0\n  icon: {instanceID: 0}\n')
data=texture.read_bytes();width,height=struct.unpack('>II',data[16:24])
proof={'status':'PACKAGED','date':'2026-11-26','tool':'built-in image_gen.imagegen','source_image':'C:/Users/Averno/.codex/generated_images/01a20d96-0830-7351-9285-c760b84cb404/exec-b22a9465-753b-4a32-a105-f986e4de02d6.png',
       'emission_map':str(texture.relative_to(ROOT)),'png_size':[width,height],'sha256':hashlib.sha256(data).hexdigest(),
       'prompt':'Docs/Requests/Polish-2026-11-26/CemeteryCrystalEmission.prompt.txt','authored_gi_flags':2,'emission_keyword':True,
       'crystal_prefab':str(new_prefab.relative_to(ROOT)),'prefab_guid':guid(new_prefab),'collider_sizes_unchanged':True,'unity_started':False}
(REPORT/'world-assets.json').write_text(json.dumps(proof,indent=2)+'\n')
print('WORLD POLISH PACKAGED: persistent emission map + 2 GI-enabled materials + crystal visual; physics unchanged')
