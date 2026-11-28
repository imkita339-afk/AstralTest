"""One-time, invariant-preserving repair of the v2 native culling defect.

No Blender/Unity process. Swap B/C in existing triangle indices only; preserve
all positions, normals, UVs, tangent bytes, fileIDs, materials, prefabs and physics.
"""
from pathlib import Path
import json, re, struct, hashlib, zipfile, ast, math

ROOT=Path(__file__).resolve().parents[2]
ART=ROOT/'Assets/Astral/Art/Environment/Props-v2'
FIX=ROOT/'Docs/Models/EnvironmentProps-v2/WindingFix-2026-11-25'
FIX.mkdir(parents=True,exist_ok=True)
cube=json.loads((FIX/'unity-cube-convention.json').read_text())
assert cube['expected_cross_dot_outward_normal_sign']==1


def digest(data):return hashlib.sha256(data).hexdigest()
def canonical(value):return digest(json.dumps(value,sort_keys=True,separators=(',',':')).encode())
def flip(indices):return [indices[i+k] for i in range(0,len(indices),3) for k in (0,2,1)]


# Load the packaging tangent calculation as pure functions, with no asset writes.
tree=ast.parse((ROOT/'Tools/Blender/package_environment_props_v2.py').read_text())
nodes=[n for n in tree.body if isinstance(n,ast.FunctionDef) and n.name in ('dot','sub','cross','unit','tangents')]
namespace={'math':math};exec(compile(ast.Module(body=nodes,type_ignores=[]),'tangent-reference','exec'),namespace)
dot,sub,cross,tangents=[namespace[k] for k in ('dot','sub','cross','tangents')]

manifest_path=ART/'manifest.json';manifest=json.loads(manifest_path.read_text())
if manifest.get('native_winding_revision')==2:
    raise SystemExit('Revision 2 already recorded; refusing a second blind index reversal. Run verification instead.')
protected=[p for p in ART.rglob('*') if p.is_file() and p.suffix in ('.meta','.mat','.prefab','.png','.fbx')]
protected += [ROOT/'Assets/Astral/Content/Environment.asset',ROOT/'Docs/Models/EnvironmentProps-v2/EnvironmentProps-v2.blend',
              ROOT/'Assets/Astral/Runtime/World/SectorWorld.ReferenceArt.cs']
protected_hashes={str(p.relative_to(ROOT)):digest(p.read_bytes()) for p in protected}
writes={};records=[];archive_paths=[manifest_path]
for family in manifest['families']:
    id=family['id'];source=ART/'Models'/(id+'.mesh.json');flatpath=ART/'Models'/(id+'.unitymesh.json');nativepath=ART/'Meshes'/(id+'.asset')
    data=json.loads(source.read_text());flat=json.loads(flatpath.read_text());native=nativepath.read_text()
    blocks=list(re.finditer(r'--- !u!43 &(\d+)\n(.*?)(?=--- !u!43|\Z)',native,re.S))
    assert len(blocks)==len(data['parts'])==len(flat['parts'])
    new_blocks=[];max_delta=0;channels_before=canonical([{k:p[k] for k in ('name','material','positions','normals','uv')} for p in data['parts']])
    vertex_before=[digest(bytes.fromhex(re.search(r'    _typelessdata: ([0-9a-fA-F]+)',m[2])[1])) for m in blocks]
    for i,part in enumerate(data['parts']):
        old_indices=part['indices'];p,n=part['positions'],part['normals']
        for j in range(0,len(old_indices),3):
            a,b,c=old_indices[j:j+3];area=cross(sub(p[b],p[a]),sub(p[c],p[a]))
            average=[n[a][k]+n[b][k]+n[c][k] for k in range(3)]
            assert dot(area,average)<0,(id,part['name'],'not uniformly the known pre-fix defect')
        old_tangents=tangents(part);new_indices=flip(old_indices)
        part['indices']=new_indices;flat['parts'][i]['indices']=list(new_indices)
        new_tangents=tangents(part)
        max_delta=max(max_delta,max(abs(a-b) for x,y in zip(old_tangents,new_tangents) for a,b in zip(x,y)))
        block=blocks[i][0];old_hex=re.search(r'  m_IndexBuffer: ([0-9a-fA-F]+)',block)[1]
        native_indices=[a[0] for a in struct.iter_unpack('<I',bytes.fromhex(old_hex))]
        assert native_indices==old_indices,(id,'native/source indices disagree before repair')
        new_hex=b''.join(struct.pack('<I',a) for a in new_indices).hex()
        new_block=re.sub(r'(  m_IndexBuffer: )[0-9a-fA-F]+',lambda m:m[1]+new_hex,block,count=1)
        # No shader/cull-mode/tangent/vertex-byte edits are allowed in this repair.
        assert re.sub(r'  m_IndexBuffer: [^\n]+','  m_IndexBuffer: INDICES',new_block)==re.sub(r'  m_IndexBuffer: [^\n]+','  m_IndexBuffer: INDICES',block)
        new_blocks.append(new_block)
    assert max_delta<1e-8,(id,'tangent basis unexpectedly depends on triangle order')
    header=native[:blocks[0].start()];new_native=header+''.join(new_blocks)
    assert canonical([{k:p[k] for k in ('name','material','positions','normals','uv')} for p in data['parts']])==channels_before
    vertex_after=[digest(bytes.fromhex(m)) for m in re.findall(r'    _typelessdata: ([0-9a-fA-F]+)',new_native)]
    assert vertex_before==vertex_after
    writes[source]=json.dumps(data,separators=(',',':'))
    writes[flatpath]=json.dumps(flat,separators=(',',':'))
    writes[nativepath]=new_native
    archive_paths.extend((source,flatpath,nativepath))
    records.append({'id':id,'triangles_reversed':data['triangles'],'parts':len(data['parts']),
        'positions_normals_uv_before_after_sha256':channels_before,'native_vertex_and_tangent_bytes_unchanged':True,
        'maximum_tangent_recalculation_delta':max_delta,'native_only_index_buffer_changed':True})

archive=FIX/'pre-fix-native-and-json.zip'
assert not archive.exists(),'Preserve the existing pre-fix archive; do not overwrite it'
with zipfile.ZipFile(archive,'w',zipfile.ZIP_DEFLATED) as z:
    for path in archive_paths:z.write(path,path.relative_to(ROOT))
    previous=ROOT/'Docs/Previews/EnvironmentProps-v2/native-package-verification.json'
    if previous.exists():z.write(previous,previous.relative_to(ROOT))
manifest['native_winding_revision']=2
manifest['unity_conversion']='(x,y,z) Blender -> (x,z,-y) Unity, determinant +1; preserve source triangle order; positive cross dot outward normal as in actual Unity Cube 10202'
writes[manifest_path]=json.dumps(manifest,indent=2)+'\n'
for path,content in writes.items():path.write_text(content,encoding='utf-8',newline='')
assert all(digest((ROOT/p).read_bytes())==h for p,h in protected_hashes.items())
proof={'status':'FIXED_OFFLINE_PENDING_INTEGRATOR_GPU','date':'2026-11-25','native_winding_revision':2,
       'cube_reference':'unity-cube-convention.json','cube_expected_cross_dot_outward_normal_sign':1,
       'families':records,'triangle_count':sum(r['triangles_reversed'] for r in records),'changed_asset_files':len(writes),
       'invariants':{'positions_normals_uv':True,'native_vertex_and_tangent_bytes':True,'materials_textures_prefabs_meta_fbx':True,
                     'environment_library_physics_and_visual_refs':True,'placement_code':True,'source_blend_geometry':True},
       'protected_file_sha256':protected_hashes,'archive':archive.name,'unity_process_started':False}
(FIX/'repair-verification.json').write_text(json.dumps(proof,indent=2)+'\n')
print('WINDING REPAIR:',len(records),'families;',proof['triangle_count'],'triangles;',len(writes),'index/metadata assets; all protected files unchanged')
