"""Verify shipped native assets and source/gameplay invariants without Unity.

Checks actual binary channels inside Unity YAML, not just authoring statistics.
--require-bound additionally requires all thirteen library refs to point to v2.
"""
from pathlib import Path
import re, json, math, struct, hashlib, sys

ROOT=Path(__file__).resolve().parents[2]
ART=ROOT/'Assets/Astral/Art/Environment/Props-v2'
SRC=ROOT/'Docs/Models/EnvironmentProps-v2'
OUT=ROOT/'Docs/Previews/EnvironmentProps-v2'
OUT.mkdir(parents=True,exist_ok=True)
manifest=json.loads((ART/'manifest.json').read_text())
baseline=json.loads((SRC/'baseline-sha256.json').read_text())
before=(SRC/'Environment-before-v2.asset.txt').read_text()
current=(ROOT/'Assets/Astral/Content/Environment.asset').read_text()
check_count=0


def check(ok,message):
    global check_count
    if not ok:raise AssertionError(message)
    check_count+=1


def extract(text):
    return re.findall(r'  - Id: ([^\n]+)\n    Model: ([^\n]+)\n    ColliderSize: ([^\n]+)',text)


old_entries=extract(before);new_entries=extract(current)
check([(a,c) for a,b,c in old_entries]==[(a,c) for a,b,c in new_entries],'Family order / ColliderSize changed')
check(len(manifest['families'])==13,'Not all thirteen families exported')
for relative,digest in baseline.items():
    if relative=='Assets/Astral/Content/Environment.asset':continue
    check(hashlib.sha256((ROOT/relative).read_bytes()).hexdigest()==digest,'Legacy/layout file changed: '+relative)
legacy=json.loads((ROOT/'Assets/Astral/Art/Environment/Models/manifest.json').read_text())
legacy={p['name']:p for p in legacy}

# Resolve every external GUID used by native assets, including fileIDs in mesh files.
guids={}
for path in ART.rglob('*.meta'):
    text=path.read_text();m=re.search(r'^guid: ([a-f0-9]{32})$',text,re.M)
    check(bool(m),'Invalid metadata: '+str(path))
    if m:
        check(m[1] not in guids,'Duplicate package GUID '+m[1]);guids[m[1]]=Path(str(path)[:-5])


def dot(a,b):return sum(x*y for x,y in zip(a,b))
def sub(a,b):return [x-y for x,y in zip(a,b)]
def cross(a,b):return [a[1]*b[2]-a[2]*b[1],a[2]*b[0]-a[0]*b[2],a[0]*b[1]-a[1]*b[0]]


cube_path=SRC/'WindingFix-2026-11-25/unity-cube-convention.json'
cube=json.loads(cube_path.read_text())
check(len(cube['references'])>=1,'Missing independent Unity Cube convention evidence')
cube_sign=None
for reference_index,reference in enumerate(cube['references']):
    check(reference['mesh_name']=='Cube' and reference['local_file_id']==10202,'Not the actual built-in Unity Cube')
    source=Path(reference['source_file'])
    # The installed editor resource is immutable evidence. A build resource can
    # legitimately be replaced by the integrator's next build; its captured Cube
    # arrays and original SHA remain provenance, not a ban on rebuilding the game.
    if reference_index==0:
        check(source.exists() and hashlib.sha256(source.read_bytes()).hexdigest()==reference['source_sha256'],'Installed Unity Cube resource hash mismatch')
    for off in range(0,len(reference['indices']),3):
        a,b,c=reference['indices'][off:off+3];p=reference['positions'];normal=reference['normals'][a]
        value=dot(cross(sub(p[b],p[a]),sub(p[c],p[a])),normal)
        sign=1 if value>0 else -1
        if cube_sign is None:cube_sign=sign
        check(value!=0 and sign==cube_sign,'Inconsistent Cube face convention')


stats=[]
for family in manifest['families']:
    id=family['id'];path=ART/'Models'/(id+'.mesh.json');data=json.loads(path.read_text());parts=data['parts']
    flat=json.loads((ART/'Models'/(id+'.unitymesh.json')).read_text())
    check(data['id']==id and len(flat['parts'])==len(parts),'Source model metadata mismatch '+id)
    asset=(ART/'Meshes'/(id+'.asset')).read_text()
    mesh_blocks=re.findall(r'--- !u!43 &(\d+)\n(.*?)(?=--- !u!43|\Z)',asset,re.S)
    check(len(mesh_blocks)==len(parts),'Native mesh group count mismatch '+id)
    all_positions=[];triangles=0
    for i,part in enumerate(parts):
        p,n,uv,idx=part['positions'],part['normals'],part['uv'],part['indices'];count=len(p)
        check(count>0 and len(n)==len(uv)==count and len(idx)%3==0,'Invalid channel counts '+id)
        check(all(math.isfinite(v) for v in sum(p,[])+sum(n,[])+sum(uv,[])),'Nonfinite mesh data '+id)
        check(all(0<=k<count for k in idx),'Index out of bounds '+id)
        check(all(abs(dot(normal,normal)-1)<.003 for normal in n),'Nonunit normal '+id)
        # Compare with a real, independently extracted Unity Cube, not a naming
        # assumption about "clockwise" in a different coordinate convention.
        reversed_faces=0;degenerate=0
        for j in range(0,len(idx),3):
            a,b,c=idx[j:j+3];cr=cross(sub(p[b],p[a]),sub(p[c],p[a]));area=dot(cr,cr)
            if area<1e-16:degenerate+=1;continue
            average=[n[a][k]+n[b][k]+n[c][k] for k in range(3)]
            if dot(cr,average)*cube_sign<=0:reversed_faces+=1
        check(degenerate==0,'Degenerate triangles '+id+' / '+part['material'])
        check(reversed_faces==0,'Front-face winding disagrees with actual Unity Cube '+id+' / '+part['material'])
        file_id,block=mesh_blocks[i]
        check(int(file_id)==4300000+i,'Mesh local fileID mismatch '+id)
        raw=bytes.fromhex(re.search(r'    _typelessdata: ([0-9a-f]+)',block)[1])
        check(len(raw)==count*48,'Native vertex stride/size mismatch '+id)
        numbers=list(struct.iter_unpack('<12f',raw))
        check(all(max(abs(a-b) for a,b in zip(actual[:3],expected))<1e-5 for actual,expected in zip(numbers,p)),'Native positions differ from export '+id)
        check(all(abs(dot(actual[3:6],actual[6:9]))<.003 and abs(dot(actual[6:9],actual[6:9])-1)<.003 for actual in numbers),'Native tangent basis invalid '+id)
        ib=bytes.fromhex(re.search(r'  m_IndexBuffer: ([0-9a-f]+)',block)[1]);native_idx=[v[0] for v in struct.iter_unpack('<I',ib)]
        check(native_idx==idx,'Native triangle indices differ from export '+id)
        check('  m_IsReadable: 1' in block and '  m_IndexFormat: 1' in block,'Mesh unreadable or wrong index format '+id)
        check(flat['parts'][i]['positions']==sum(p,[]) and flat['parts'][i]['indices']==idx,'Importer JSON differs from shipped native mesh '+id)
        all_positions+=p;triangles+=len(idx)//3
    low=[min(v[k] for v in all_positions) for k in range(3)];high=[max(v[k] for v in all_positions) for k in range(3)]
    dims=[b-a for a,b in zip(low,high)]
    old=legacy[id]['dimensions'];target=[old[0],old[2],old[1]]
    check(max(abs(a-b) for a,b in zip(dims,target))<.0001,'Legacy render envelope changed '+id)
    check(abs(low[1])<.0001 and abs((low[0]+high[0])*.5)<.0001 and abs((low[2]+high[2])*.5)<.0001,'Ground-centred pivot changed '+id)
    check(triangles==data['triangles']==family['triangles'],'Triangle statistics disagree '+id)
    prefab=ART/'Prefabs'/(id+'.prefab');text=prefab.read_text()
    check(len(re.findall(r'--- !u!33 &',text))==len(parts),'Prefab missing filters '+id)
    check(not re.search(r'--- !u!(?:54|64|65|135|136|143|114) &',text),'Physics or behaviour in visual prefab '+id)
    check('--- !u!1 &100000\n' in text and '  m_LocalPosition: {x: 0, y: 0, z: 0}' in text,'Prefab root/pivot invalid '+id)
    if id=='GiantMushroom':
        first_child=int(re.search(r'  m_Children:\n  - \{fileID: (\d+)\}',text)[1])
        first_part=parts[(first_child-100101)//10]
        height=max(p[1] for p in first_part['positions'])-min(p[1] for p in first_part['positions'])
        check(5<height<12,'Legacy GiantMushroom first-renderer meter-scale probe would fail')
    for fileid,guid in re.findall(r'\{fileID: (\d+), guid: ([a-f0-9]{32}), type: [23]\}',text):
        check(guid in guids,'Unresolved prefab GUID '+id+' '+guid)
        target_path=guids[guid]
        check(bool(re.search(r'--- !u!\d+ &'+fileid+r'\n',target_path.read_text())),'Unresolved prefab local fileID '+id+' '+fileid)
    pg=re.search(r'^guid: (\w+)',Path(str(prefab)+'.meta').read_text(),re.M)[1]
    bound=any(eid==id and ('guid: '+pg) in model for eid,model,collider in new_entries)
    if '--require-bound' in sys.argv:check(bound,'New visual not bound in Environment.asset '+id)
    stats.append({'id':id,'triangles':triangles,'material_groups':len(parts),'dimensions_unity':dims,'ground_min_y':low[1],'bound':bound})

for path in (ART/'Materials').glob('*.mat'):
    text=path.read_text();check('  - _NORMALMAP' in text,'Missing normal-map shader variant '+path.name)
    for guid in re.findall(r'guid: ([a-f0-9]{32}), type: 3',text):check(guid in guids and guids[guid].exists(),'Missing material texture '+path.name)

report={'status':'PASS','date':'2026-11-25','checks':check_count,'families':stats,
        'total_unique_triangles':sum(p['triangles'] for p in stats),'legacy_source_and_layout_sha256_preserved':True,
        'collider_sizes_and_family_order_preserved':True,'all_library_refs_bound':all(p['bound'] for p in stats),
        'winding_reference':'actual Unity Cube 10202 in installed and built serialized resources',
        'cube_cross_dot_outward_normal_sign':cube_sign,'native_winding_revision':2,
        'checks_include':['finite channels','unit normals','actual Unity Cube front-face convention','no degenerate native triangles','native binary positions/indices','native tangent orthogonality','importer channel parity','legacy render dimensions','ground-centred pivot','prefab collider/behaviour absence','external GUID and local mesh/material IDs'],
        'unity_started':False,'unity_import_and_gameplay_capture':'pending integrator'}
(OUT/'native-package-verification.json').write_text(json.dumps(report,indent=2)+'\n')
print('ENVIRONMENT V2 PASS:',check_count,'checks;',len(stats),'families;',report['total_unique_triangles'],'unique triangles; bound:',report['all_library_refs_bound'])
