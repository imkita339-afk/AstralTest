"""Package ONLY owned enemy-polish resources. No Unity, no model v2 rewrite, no build."""
from pathlib import Path
import json
import re
import uuid

ROOT=Path(__file__).resolve().parents[2]
RES=ROOT/'Assets/Astral/Resources/CemeteryPolish'
NAMESPACE=uuid.UUID('9d8fd8b1-772a-4781-876a-95cc1f80a5c4')

def meta(path,kind=None):
    target=Path(str(path)+'.meta')
    if target.exists():
        return re.search(r'guid: ([0-9a-f]+)',target.read_text()).group(1)
    guid=uuid.uuid5(NAMESPACE,path.relative_to(ROOT).as_posix()).hex
    if path.is_dir():
        tail='folderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n'
    elif path.suffix=='.cs':
        tail='MonoImporter:\n  externalObjects: {}\n  serializedVersion: 2\n  defaultReferences: []\n  executionOrder: 0\n  icon: {instanceID: 0}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n'
    elif path.suffix=='.shader':
        tail='ShaderImporter:\n  externalObjects: {}\n  defaultTextures: []\n  nonModifiableTextures: []\n  preprocessorOverride: 0\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n'
    else:
        tail='NativeFormatImporter:\n  externalObjects: {}\n  mainObjectFileID: 2100000\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n'
    target.write_text(f'fileFormatVersion: 2\nguid: {guid}\n'+tail,encoding='utf8')
    return guid

def material(name,shader,color,rim=None):
    shader_id=meta(RES/'Shaders'/f'{shader}.shader')
    text=f'''%YAML 1.1
%TAG !u! tag:unity3d.com,2011:
--- !u!21 &2100000
Material:
  serializedVersion: 8
  m_ObjectHideFlags: 0
  m_CorrespondingSourceObject: {{fileID: 0}}
  m_PrefabInstance: {{fileID: 0}}
  m_PrefabAsset: {{fileID: 0}}
  m_Name: {name}
  m_Shader: {{fileID: 4800000, guid: {shader_id}, type: 3}}
  m_Parent: {{fileID: 0}}
  m_ModifiedSerializedProperties: 0
  m_ValidKeywords: []
  m_InvalidKeywords: []
  m_LightmapFlags: 0
  m_EnableInstancingVariants: 1
  m_DoubleSidedGI: 0
  m_CustomRenderQueue: -1
  stringTagMap: {{}}
  disabledShaderPasses: []
  m_LockedProperties: 
  m_SavedProperties:
    serializedVersion: 3
    m_TexEnvs: []
    m_Ints: []
    m_Floats:
    - _Phase: 0
    - _Energy: 0
    m_Colors:
    - _Color: {{r: {color[0]}, g: {color[1]}, b: {color[2]}, a: {color[3]}}}
'''
    if rim:
        text+=f'    - _RimColor: {{r: {rim[0]}, g: {rim[1]}, b: {rim[2]}, a: 1}}\n'
    text+='  m_BuildTextureStacks: []\n  m_AllowLocking: 1\n'
    path=RES/f'{name}.mat';path.write_text(text,encoding='utf8');meta(path)

def main():
    RES.mkdir(exist_ok=True,parents=True);meta(RES);meta(RES/'Shaders')
    material('SlimeLiquid','SlimeLiquid',(.095,.026,.215,1),(.36,.16,.62))
    material('SlimeCore','SubmergedCore',(.3,.105,.045,1))
    material('StarPlasma','StellarEnergy',(.43,.22,.9,.65))
    material('LaserEnergy','StellarEnergy',(.95,.7,1.3,.85))
    material('StarParticles','StellarParticles',(.75,.6,1,.8))
    cube=(ROOT/'Assets/Astral/Art/Enemies/Cemetery/v2/energy-cube.mat').read_text()
    cube=re.sub(r'  m_Name: .*','  m_Name: CubeSegment',cube,count=1)
    (RES/'CubeSegment.mat').write_text(cube,encoding='utf8');meta(RES/'CubeSegment.mat')
    names=['CohesiveSlimeField','CohesiveSlimeVisual','CemeteryPolishGeometry','CemeteryEnemyVisual','CemeteryCubeVisual','DyingStarVisual','CemeteryImpactVfx','CemeteryPolishReview','CemeteryPolishExercise','CemeteryPolishPresence','CemeterySlimeSwarmVisual']
    for name in names:
        path=ROOT/f'Assets/Astral/Runtime/Presentation/{name}.cs'
        if path.exists(): meta(path)
    for rel in ['Assets/Astral/Runtime/Gameplay/AstralEnemy.Cemetery.cs','Assets/Astral/Runtime/Gameplay/AstralEnemy.SlimeSwarm.cs','Assets/Astral/Runtime/Gameplay/SlimeSwarmState.cs','Assets/Astral/Runtime/Gameplay/CemeteryProjectileState.cs','Assets/Astral/Runtime/Gameplay/CemeteryProjectileMath.cs','Assets/Astral/Editor/CemeteryEnemyPolishImporter.cs']:
        path=ROOT/rel
        if path.exists(): meta(path)
    asset=ROOT/'Assets/Astral/Content/Enemies/flying-star.asset'
    text=asset.read_text(encoding='utf-8-sig')
    text=re.sub(r'  DisplayName: .*','  DisplayName: Угасающая звезда',text,count=1)
    asset.write_text(text,encoding='utf8')
    report={'package':'cemetery-polish-2026-11-26','revision':'polish-enemies-r5-slime-readability','resources':[p.relative_to(ROOT).as_posix() for p in RES.rglob('*') if p.is_file() and p.suffix!='.meta'],
            'preserved':'v2 meshes/FBX/native prefabs and material authored maps/coefficients',
            'unity_launched':False}
    output=ROOT/'Docs/Reports/2026-11-26-polish/EnemyChecks/Continuation-2026-11-27';output.mkdir(parents=True,exist_ok=True)
    (output/'package.json').write_text(json.dumps(report,indent=2),encoding='utf8')
    print(f'Packaged {len(report["resources"])} owned resources. No Unity import.')

if __name__=='__main__': main()
