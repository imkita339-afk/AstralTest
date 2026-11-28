"""Validate authored VFX geometry, resource paths and scope, without Unity."""
from pathlib import Path
import math
import json
import re
import hashlib

ROOT=Path(__file__).resolve().parents[2]
OUT=ROOT/'Docs/Reports/2026-11-24/VfxRework/Checks'
OUT.mkdir(exist_ok=True)
library=ROOT/'Assets/Astral/Resources/PlanetVfxV2/Shapes.json'
data=json.loads(library.read_text())
summary=[]
ids=set()
for shape in data['shapes']:
    assert shape['id'] not in ids;ids.add(shape['id'])
    triangles=0
    for part in shape['parts']:
        v=[tuple(p[k] for k in ('x','y','z')) for p in part['vertices']]
        assert len(v)==len(part['uv'])
        assert all(math.isfinite(n) for p in v for n in p)
        indices=part['triangles'];assert len(indices)%3==0
        assert all(0<=n<len(v) for n in indices)
        for i in range(0,len(indices),3):
            a,b,c=[v[indices[i+j]] for j in range(3)]
            u=[b[j]-a[j] for j in range(3)];w=[c[j]-a[j] for j in range(3)]
            cross=(u[1]*w[2]-u[2]*w[1],u[2]*w[0]-u[0]*w[2],u[0]*w[1]-u[1]*w[0])
            assert sum(n*n for n in cross)>1e-16,(shape['id'],part['name'],'degenerate triangle')
            if shape['id']=='mars-lance' and part['name'] in ('bevel','ember'):
                radial=cross[0]*(a[0]+b[0]+c[0])+cross[2]*(a[2]+b[2]+c[2])
                assert radial>=-1e-12,(part['name'],'inward culled face')
        triangles+=len(indices)//3
    summary.append(dict(id=shape['id'],parts=len(shape['parts']),triangles=triangles))
assert ids=={'mars-lance','frost-shard','mineral-chip','fear-talon','comet-core'}
assert summary[0]['parts']==4
resources=['PlanetVfxV2/Shapes.json','PlanetVfxV2/FacetedMatter.shader','PlanetVfxV2/FacetedMatterDepth.shader','PlanetVfxV2/FlowMatter.shader','PlanetVfxV2/ImpactMatter.shader','PlanetSurfaceVfx.shader']
guids=[]
for rel in resources:
    p=ROOT/'Assets/Astral/Resources'/rel
    assert p.exists(),rel
    meta=Path(str(p)+'.meta');assert meta.exists(),meta
    match=re.search(r'^guid: ([0-9a-f]{32})$',meta.read_text(),re.M);assert match,meta
    guids.append(match[1])
assert len(set(guids))==len(guids)
for p in (ROOT/'Assets/Astral/Runtime/Presentation/PlanetVfxV2').glob('*.cs'):
    text=p.read_text(encoding='utf-8-sig')
    assert not re.search(r'\.TakeDamage\(|\.ApplyPlanet\w+\(|\.ReceiveDamage\(',text),p
    assert Path(str(p)+'.meta').exists(),p
shader=(ROOT/'Assets/Astral/Resources/PlanetSurfaceVfx.shader').read_text()
assert 'return fixed4(rgb,original.a)' in shader
cube_path=ROOT/'Docs/Reports/2026-11-24/VisualReworkChecks/NativeCube/Cube-evidence.json'
cube=json.loads(cube_path.read_text(encoding='utf-8-sig'))
assert len(cube['crossDotNormal'])==12 and all(x>.999 for x in cube['crossDotNormal'])
depth=(ROOT/'Assets/Astral/Resources/PlanetVfxV2/FacetedMatterDepth.shader').read_text()
assert 'ZWrite On ZTest LEqual Cull Back Blend Off' in depth
assert 'LinearToGammaSpace' in depth and 'clip(saturate(_Tint.a)-threshold)' in depth
def bayer2(x,y):return ((0,2),(3,1))[y%2][x%2]
thresholds=[(4*bayer2(x,y)+bayer2(x//2,y//2)+.5)/16 for y in range(4) for x in range(4)]
assert len(set(thresholds))==16 and min(thresholds)>0 and max(thresholds)<1
coverage={str(alpha):sum(alpha>=t for t in thresholds)/16 for alpha in (0,.3,1)}
assert coverage['0']==0 and coverage['1']==1 and abs(coverage['0.3']-.3)<=1/32
result=dict(passed=True,scope='native resource and source contracts; not a shader GPU pass',shapes=summary,resources=resources,sha256=hashlib.sha256(library.read_bytes()).hexdigest(),nativeCubeReference=cube['unity'],nativeCubeCrossDotNormal=cube['crossDotNormal'],marsCoverage=coverage)
(OUT/'resources.json').write_text(json.dumps(result,indent=2),encoding='utf-8')
print('PASS: five authored meshes, valid finite triangles/UV, all resource+metadata paths, no gameplay writes.')
