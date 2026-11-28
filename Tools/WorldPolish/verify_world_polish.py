"""Static/asset invariants without Unity; not a replacement for gameplay capture."""
from pathlib import Path
import re,json,hashlib
from PIL import Image

ROOT=Path(__file__).resolve().parents[2]
REPORT=ROOT/'Docs/Reports/2026-11-26-polish'
RES=ROOT/'Assets/Astral/Resources/WorldPolish'
ART=ROOT/'Assets/Astral/Art/Environment/Polish-v1'
count=0
def check(ok,msg):
    global count
    count+=1
    if not ok:raise AssertionError(msg)
def gid(p):return re.search(r'^guid: (\w+)',Path(str(p)+'.meta').read_text(),re.M)[1]

map_path=ART/'Textures/CemeteryCrystalEmission.png'
with Image.open(map_path) as im:
    im.verify()
with Image.open(map_path) as im:
    grey=im.convert('L');hist=grey.histogram();total=sum(hist)
    bright=sum(hist[32:])/total
check(.001<bright<.15,'Mask must have sparse nonblack emissive detail')
source=Path('C:/Users/Averno/.codex/generated_images/01a20d96-0830-7351-9285-c760b84cb404/exec-b22a9465-753b-4a32-a105-f986e4de02d6.png')
check(source.read_bytes()==map_path.read_bytes(),'Selected imagegen pixels changed')
for name in ('CemeteryCrystal','CemeteryCrystalLight'):
    text=(RES/(name+'.mat')).read_text()
    check('  m_LightmapFlags: 2' in text,'Authored emission GI flag must not be EmissiveIsBlack')
    check('  - _EMISSION' in text,'Missing persistent emission keyword')
    check(re.search(r'- _EmissionMap:\n        m_Texture: \{fileID: 2800000, guid: '+gid(map_path),text) is not None,'Wrong emission map reference')
    rgb=re.search(r'- _EmissionColor: \{r: ([\d.]+), g: ([\d.]+), b: ([\d.]+)',text)
    check(rgb and max(float(v) for v in rgb.groups())>=1,'HDR emission color lost')
    for g in re.findall(r'guid: (\w{32}), type: 3',text):
        check(any(g in p.read_text() for p in (ROOT/'Assets/Astral').rglob('*.png.meta')),'Unresolved material texture '+g)

old=(REPORT/'Environment-before-polish.asset.txt').read_text()
new=(ROOT/'Assets/Astral/Content/Environment.asset').read_text()
pattern=r'  - Id: ([^\n]+)\n    Model: ([^\n]+)\n    ColliderSize: ([^\n]+)'
before=re.findall(pattern,old);after=re.findall(pattern,new)
check(len(before)==len(after)==13,'Library count/order changed')
for a,b in zip(before,after):
    check((a[0],a[2])==(b[0],b[2]),'Family/physics changed')
    if a[0]!='CrystalCluster':check(a[1]==b[1],'Unrelated model reference changed')
prefab=ART/'Prefabs/CrystalCluster.prefab'
check('guid: '+gid(prefab) in dict((id,model) for id,model,col in after)['CrystalCluster'],'Polished visual is not bound')
check(re.findall(r'  m_Mesh: [^\n]+',prefab.read_text())==re.findall(r'  m_Mesh: [^\n]+',(ROOT/'Assets/Astral/Art/Environment/Props-v2/Prefabs/CrystalCluster.prefab').read_text()),'Crystal geometry or native mesh refs changed')
for path in list(RES.rglob('*.shader'))+list((ROOT/'Assets/Astral/Runtime/Presentation/WorldPolish').glob('*.cs')):
    check(Path(str(path)+'.meta').exists(),'Missing owned metadata '+path.name)
terrain=(ROOT/'Assets/Astral/Runtime/Presentation/Shaders/BiomeTerrain.shader').read_text()
check('#pragma surface surf Standard fullforwardshadows addshadow' in terrain and 'noforwardadd' not in terrain,'Actual terrain must retain real Spot/ForwardAdd receiver')
check('_BiomeStyle' in terrain,'Missing per-biome surface detail')
bound=(ROOT/'Assets/Astral/Runtime/World/SectorWorld.Boundaries.cs').read_text()
check('g.root.activeSelf' not in bound and 'gate.root.SetActive' not in bound,'Gate logical truth still depends on visual lifetime')
check('gate.animation.SetClosed(closed)) navigation.Clear()' in bound,'Navigation invalidation not tied to mechanical change')
reference=(ROOT/'Assets/Astral/Runtime/World/SectorWorld.ReferenceArt.cs').read_text()
check(reference.index('id=ResolveWorldFamily(requested)')<reference.index('.Environment.Find(id)'), 'Guard happens after model/cache selection')
check('DressPolishSite(site)' in reference,'Vegetation not connected to real generation')
polish=(ROOT/'Assets/Astral/Runtime/World/SectorWorld.Polish.cs').read_text()
check('crystalHabitat=null;blockedPolishFamilies.Clear()' in polish,'Stale generation habitat cache not reset')
check('new System.Random(TowerRoute.Seed(floorState.DressingSeed,site,0,37))' in polish,'Cosmetics consume shared layout RNG')
check('landscapeCollider.Raycast' in polish,'Vegetation not planted on actual surface')
check('NearRoute(p,4.1f)' in polish and 'radius<5.5f' in polish,'Telegraph and passage clear zones lost')
policy=json.loads((REPORT/'world-independent-checks.json').read_text())
check(policy['status']=='PASS' and policy['orderedBiomeTransitions']==9 and policy['randomToggleSteps']==10000,'Independent policy/state checks missing')
proof={'status':'PASS','date':'2026-11-26','checks':count,'emission_nonblack_fraction_above_32':bright,
       'original_library_physics_preserved':True,'only_crystal_model_reference_changed':True,'crystal_native_mesh_refs_preserved':True,
       'real_terrain_Standard_ForwardAdd_receiver':True,'independent_policy_state_checks':policy['checks'],
       'unity_started':False,'shader_gpu_and_actual_seed_transitions':'pending integrator'}
(REPORT/'world-asset-checks.json').write_text(json.dumps(proof,indent=2)+'\n')
print('WORLD ASSETS PASS:',count,'checks; emission mask coverage',round(bright*100,3),'percent; native crystal/physics preserved')
