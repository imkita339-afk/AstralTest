"""Read-only package contract + stable hash manifest. Never imports Unity assets."""
from pathlib import Path
import hashlib
import json
import re

ROOT=Path(__file__).resolve().parents[2]
OUT=ROOT/'Docs/Reports/2026-11-26-polish/EnemyChecks/Continuation-2026-11-27'
OWNED=[
 'Assets/Astral/Runtime/Gameplay/AstralEnemy.cs',
 'Assets/Astral/Runtime/Gameplay/AstralEnemy.Tactics.cs',
 'Assets/Astral/Runtime/Gameplay/AstralEnemy.Cemetery.cs',
 'Assets/Astral/Runtime/Gameplay/AstralEnemy.SlimeSwarm.cs',
 'Assets/Astral/Runtime/Gameplay/SlimeSwarmState.cs',
 'Assets/Astral/Runtime/Gameplay/CemeteryProjectileState.cs',
 'Assets/Astral/Runtime/Gameplay/CemeteryProjectileMath.cs',
 'Assets/Astral/Runtime/Presentation/CemeteryEnemyVisual.cs',
 'Assets/Astral/Runtime/Presentation/CemeteryPolishGeometry.cs',
 'Assets/Astral/Runtime/Presentation/CohesiveSlimeField.cs',
 'Assets/Astral/Runtime/Presentation/CohesiveSlimeVisual.cs',
 'Assets/Astral/Runtime/Presentation/CemeteryCubeVisual.cs',
 'Assets/Astral/Runtime/Presentation/DyingStarVisual.cs',
 'Assets/Astral/Runtime/Presentation/CemeteryImpactVfx.cs',
 'Assets/Astral/Runtime/Presentation/CemeteryPolishReview.cs',
 'Assets/Astral/Runtime/Presentation/CemeteryPolishExercise.cs',
 'Assets/Astral/Runtime/Presentation/CemeteryPolishPresence.cs',
 'Assets/Astral/Runtime/Presentation/CemeterySlimeSwarmVisual.cs',
 'Assets/Astral/Editor/CemeteryEnemyArtImporter.cs',
 'Assets/Astral/Editor/CemeteryEnemyPolishImporter.cs',
 'Assets/Astral/Art/Enemies/Cemetery/v2/Archive/flying-star.prefab',
 'Assets/Astral/Art/Enemies/Cemetery/v2/Archive/flying-star.prefab.meta',
 'Assets/Astral/Art/Enemies/Cemetery/v2/Archive.meta',
 'Assets/Astral/Content/Enemies/flying-star.asset',
]
checks=[]
def check(value,label):
    assert value,label
    checks.append(label)
def text(rel): return (ROOT/rel).read_text(encoding='utf-8-sig')
def field(content,name):
    raw=re.search(r'^  '+re.escape(name)+r': (.*)$',content,re.M).group(1)
    # Unity SaveAssets serializes localized strings as quoted Unicode escapes.
    return json.loads(raw) if raw.startswith('"') else raw
def digest(path): return hashlib.sha256(path.read_bytes()).hexdigest()

stats={
 'flying-star':{'BodySize':2.4,'HoverHeight':.25,'Health':50,'Damage':21,'Speed':3.6,'Reach':14,'Windup':1.2,'Recovery':1.8,'TravelTime':.65,'LineWidth':.65},
 'energy-cube':{'BodySize':1.5,'HoverHeight':0,'Health':65,'Damage':23,'Speed':3.3,'Reach':9,'Windup':1.25,'Recovery':1.8,'TravelTime':.65,'JumpHeight':3,'RecoilDistance':2},
 'star-slime':{'BodySize':1.8,'HoverHeight':0,'Health':75,'Damage':22,'Speed':2.8,'Reach':3.8,'Windup':1.15,'Recovery':1.6,'AreaRadius':3.8}}
guids={}
for name,expected in stats.items():
    content=text('Assets/Astral/Content/Enemies/'+name+'.asset')
    for prop,value in expected.items(): check(abs(float(field(content,prop))-value)<1e-6,name+' unchanged '+prop)
    check(field(content,'Id')==name,name+' stable ID')
    if name=='flying-star':check(field(content,'DisplayName')=='Угасающая звезда','star display name')
    guids[name]=re.search(r'guid: (\w+)',text('Assets/Astral/Content/Enemies/'+name+'.asset.meta')).group(1)
    native=json.loads(text('Assets/Astral/Art/Enemies/Cemetery/v2/'+name+'.unitymesh.json'))
    check(native['version']==2 and native['windingRevision']==1,name+' native v2/outward winding revision retained')
    source=text('Assets/Astral/Art/Enemies/Cemetery/v2/'+name+'.mat')
    check(int(field(source,'m_LightmapFlags'))&4==0 and '\n  - _EMISSION\n' in source,name+' legacy emission state retained')
biomes=list((ROOT/'Assets/Astral/Content').rglob('star-cemetery.asset'))
check(len(biomes)==1,'one cemetery biome content asset')
biome=biomes[0].read_text(encoding='utf-8-sig')
for name,guid in guids.items(): check(guid in biome,'cemetery still references '+name)
resource=ROOT/'Assets/Astral/Resources/CemeteryPolish'
for path in resource.rglob('*'):
    if not path.is_file():continue
    OWNED.append(path.relative_to(ROOT).as_posix())
    if path.suffix=='.mat':
        content=path.read_text()
        check(int(field(content,'m_LightmapFlags'))&4==0,path.name+' authored GI flag')
        if path.name=='CubeSegment.mat':
            check('\n  - _EMISSION\n' in content and '\n  - _NORMALMAP\n' in content,'cube authored keywords')
            coefficient=re.search(r'_EmissionColor: \{r: ([\d.]+), g: ([\d.]+), b: ([\d.]+)',content)
            check(coefficient is not None and all(abs(float(c)-1.35)<1e-6 for c in coefficient.groups()),'cube coefficient 1.35 retained')
for rel in OWNED[:]:
    path=ROOT/rel
    check(path.is_file(),'exists '+rel)
    if path.suffix in ('.cs','.shader','.mat'):
        check(Path(str(path)+'.meta').exists(),'stable meta '+rel)
        OWNED.append(rel+'.meta')
check('DamageSegment(state.Origin' not in text('Assets/Astral/Runtime/Gameplay/AstralEnemy.cs'),'star hitscan path removed')
check('BeginCemeteryLaser(state)' in text('Assets/Astral/Runtime/Gameplay/AstralEnemy.cs'),'star dispatches travelling projectile')
numeric=json.loads((OUT/'numerics.json').read_text(encoding='utf-8-sig'))
check(numeric['result']=='PASS' and numeric['surface_cases']>=84 and numeric['numeric_allocated_bytes_20_rebuilds']==0,'84 changed-surface/fusion cases / zero managed numeric allocations')
check(not (ROOT/'Assets/Astral/Resources/CemeteryEnemies/flying-star.prefab').exists(),'no legacy star prefab in Resources')
star=text('Assets/Astral/Runtime/Presentation/DyingStarVisual.cs').split('public sealed class CemeteryLaserVisual')[0]
check('Instantiate(' not in star and 'ParticleSystem' in star and 'MeshFilter' not in star,'star body/core particle-only source')
for path in ['Assets/Astral/Runtime/Presentation/DyingStarVisual.cs','Assets/Astral/Resources/CemeteryPolish/Shaders/StellarParticles.shader','Assets/Astral/Runtime/Presentation/CemeterySlimeSwarmVisual.cs']:
    code=text(path)
    check('Texture2D' not in code and 'SetPixel' not in code and 'EncodeToPNG' not in code,'no code-generated raster '+path)
manifest={rel:digest(ROOT/rel) for rel in sorted(set(OWNED))}
(OUT/'game-package-sha256.json').write_text(json.dumps(manifest,indent=2),encoding='utf8')
(OUT/'package-verification.json').write_text(json.dumps({'result':'PASS','revision':'polish-enemies-r4-swarm-particles','checks':checks,'files':len(manifest),'unity_launched':False,
  'runtime_gpu_physics_network_status':'Pending integration; source/package/numeric evidence only'},indent=2,ensure_ascii=False),encoding='utf8')
print(f'PASS {len(checks)} package contract checks, {len(manifest)} hashed owned files; Unity not launched.')
