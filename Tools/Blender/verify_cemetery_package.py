"""Independent binary/channel/GUID validation of the new native Unity package."""
import json,re,struct,math,hashlib
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
ART=ROOT/'Assets/Astral/Art/Enemies/Cemetery'
PRE=ROOT/'Docs/Previews/CemeteryEnemies'
report={}
for id in ('flying-star','energy-cube','star-slime'):
    data=json.loads((ART/(id+'.mesh.json')).read_text())
    native=(ART/(id+'-meshes.asset')).read_text()
    documents=re.findall(r'--- !u!43 &\d+\n.*?(?=--- !u!43|\Z)',native,re.S)
    assert len(documents)==len(data['parts'])
    total=0;bounds=[]
    for doc,part in zip(documents,data['parts']):
        count=int(re.search(r'm_VertexCount: (\d+)',doc)[1])
        size=int(re.search(r'm_DataSize: (\d+)',doc)[1])
        vb=bytes.fromhex(re.search(r'_typelessdata: ([a-f0-9]+)',doc)[1])
        ib=bytes.fromhex(re.search(r'm_IndexBuffer: ([a-f0-9]+)',doc)[1])
        assert count==len(part['positions']) and len(vb)==size==count*32
        indices=struct.unpack('<%dI'%(len(ib)//4),ib)
        assert len(indices)==len(part['indices']) and max(indices)<count
        total+=len(indices)//3
        for i in range(count):
            values=struct.unpack_from('<8f',vb,i*32)
            assert all(math.isfinite(x) for x in values)
            assert .98<sum(x*x for x in values[3:6])<1.02
            assert all(abs(values[a]-part['positions'][i][a])<.000001 for a in range(3))
            bounds.append([values[a]+part['pivot'][a] for a in range(3)])
    prefab=ROOT/'Assets/Astral/Resources/CemeteryEnemies'/(id+'.prefab')
    text=prefab.read_text();assert '!u!136' not in text and '!u!65' not in text and '!u!135' not in text
    assert text.count('MeshFilter:')==len(documents)
    # Every external native prefab reference is resolved by this package's metadata.
    for g in set(re.findall(r'guid: (\w{32})',text)):
        assert any(re.search('guid: '+g,p.read_text()) for p in ART.glob('*.meta'))
    assert total==data['triangles']
    if id=='flying-star':assert len([p for p in data['parts'] if p['name'].startswith('Ray_')])==5
    if id=='energy-cube':assert len([p for p in data['parts'] if p['name'].startswith('Plate_')])==8
    report[id]={'triangles':total,'parts':len(documents),'channel_bytes_verified':True,'prefab_guids_resolve':True,'no_colliders':True,'bounds_min':[min(v[a] for v in bounds) for a in range(3)],'bounds_max':[max(v[a] for v in bounds) for a in range(3)]}
assert report['star-slime']['bounds_max'][1]<.5
(PRE/'package-verification.json').write_text(json.dumps(report,indent=2),encoding='utf8')
print(json.dumps(report,indent=2))
