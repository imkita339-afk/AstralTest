"""Targeted index-only repair, calibrated against the integrator's Unity Cube.

Never rebuilds geometry, normals, tangents, UVs, PBR maps, FBX, Blender or prefabs.
The proper rotation (x,y,z)->(x,z,-y) has determinant +1. Its triangle order must
not receive an extra handedness swap. Vertex-normal agreement is tested directly.
"""
import hashlib,json,re,struct,zipfile
from pathlib import Path

ROOT=Path(__file__).resolve().parents[2]
ART=ROOT/'Assets/Astral/Art/Enemies/Cemetery/v2'
PRE=ROOT/'Docs/Previews/CemeteryEnemies/Rework-v2'
WINDING_REVISION=1

def f32(x):return struct.unpack('<f',struct.pack('<f',x))[0]
def sub(a,b):return [x-y for x,y in zip(a,b)]
def cross(a,b):return [a[1]*b[2]-a[2]*b[1],a[2]*b[0]-a[0]*b[2],a[0]*b[1]-a[1]*b[0]]
def dot(a,b):return sum(x*y for x,y in zip(a,b))

def align_part(part):
    """Idempotent index-only fix, evaluated with the native float32 channels.

    At a few chiseled corners the smooth normals diverge. Use the mean outward
    corner normal for the face direction; a cyclic rotation makes the first
    corner agree too, without changing the oriented triangle or UV mapping.
    """
    positions=[[f32(v) for v in p] for p in part['positions']]
    normals=[[f32(v) for v in n] for n in part['normals']]
    indices=part['indices'];stats={'flipped_triangles':0,'cyclic_first_corner_rotations':0}
    for j in range(0,len(indices),3):
        a,b,c=indices[j:j+3]
        face=cross(sub(positions[b],positions[a]),sub(positions[c],positions[a]))
        mean=[normals[a][i]+normals[b][i]+normals[c][i] for i in range(3)]
        agreement=dot(face,mean)
        if agreement==0:raise ValueError('Undefined outward orientation: '+part['name']+' triangle '+str(j//3))
        if agreement<0:
            b,c=c,b;face=[-v for v in face];stats['flipped_triangles']+=1
        tri=[a,b,c]
        if dot(face,normals[a])<=0:
            best=max(range(3),key=lambda i:dot(face,normals[tri[i]]))
            tri=tri[best:]+tri[:best];stats['cyclic_first_corner_rotations']+=1
        assert dot(face,normals[tri[0]])>0
        indices[j:j+3]=tri
    return stats

def main():
    cube=ROOT/'Docs/Reports/2026-11-24/VisualReworkChecks/NativeCube/Cube-evidence.json'
    reference=json.loads(cube.read_text());assert len(reference['crossDotNormal'])==12 and min(reference['crossDotNormal'])>.99
    archive=ROOT/'Docs/Archive/CemeteryEnemies/Winding-v2-before-revision1.zip'
    if not archive.exists():
        with zipfile.ZipFile(archive,'w',zipfile.ZIP_DEFLATED,compresslevel=4) as z:
            for id in ('flying-star','energy-cube','star-slime'):
                for suffix in ('.mesh.json','.unitymesh.json','-meshes.asset'):
                    p=ART/(id+suffix);z.write(p,p.relative_to(ROOT).as_posix())
    protected=[p for p in ART.rglob('*') if p.is_file() and p.suffix not in ('.asset','.json')]
    protected+=list((ROOT/'Assets/Astral/Resources/CemeteryEnemies').glob('*'))
    protected+=list((ROOT/'Docs/Models/CemeteryEnemies/Rework-v2').glob('*.blend'))
    protected+=[ROOT/'Assets/Astral/Runtime/Presentation/CemeteryEnemyVisual.cs',ROOT/'Assets/Astral/Runtime/Gameplay/AstralEnemy.cs']
    before={p:hashlib.sha256(p.read_bytes()).hexdigest() for p in protected if p.is_file()}
    report={'revision':WINDING_REVISION,'calibration':str(cube.relative_to(ROOT)),'unity_version':reference['unity'],'cube_triangle_cross_dot_normal':reference['crossDotNormal'],'models':{}}
    for id in ('flying-star','energy-cube','star-slime'):
        nested_path=ART/(id+'.mesh.json');flat_path=ART/(id+'.unitymesh.json');native_path=ART/(id+'-meshes.asset')
        data=json.loads(nested_path.read_text());flat=json.loads(flat_path.read_text());old_native=native_path.read_bytes().decode('utf8')
        original={p['name']:p['indices'][:] for p in data['parts']}
        channels=hashlib.sha256(json.dumps([{k:v for k,v in p.items() if k!='indices'} for p in data['parts']],sort_keys=True).encode()).hexdigest()
        stats={p['name']:align_part(p) for p in data['parts']}
        assert channels==hashlib.sha256(json.dumps([{k:v for k,v in p.items() if k!='indices'} for p in data['parts']],sort_keys=True).encode()).hexdigest()
        lookup={p['name']:p for p in data['parts']}
        for p in flat['parts']:
            assert p['indices']==original[p['name']];p['indices']=lookup[p['name']]['indices'][:]
        for info in (data,flat):
            info['windingRevision']=WINDING_REVISION;info['windingConvention']='triangle cross agrees with outward normals; proper axis rotation det=+1'
        blocks=re.split(r'(?=--- !u!43 &)',old_native);seen=set()
        for i,block in enumerate(blocks):
            if not block.startswith('--- !u!43 &'):continue
            name=re.search(r'  m_Name: ([^\r\n]+)',block)[1]
            assert name in lookup and 'm_IndexFormat: 1' in block
            old_hex=re.search(r'  m_IndexBuffer: ([0-9a-fA-F]+)',block)[1]
            old_indices=list(struct.unpack('<%dI'%(len(old_hex)//8),bytes.fromhex(old_hex)))
            assert old_indices==original[name], 'Native/source index mismatch: '+id+'/'+name
            new_hex=b''.join(struct.pack('<I',ix) for ix in lookup[name]['indices']).hex()
            blocks[i]=re.sub(r'(  m_IndexBuffer: )[0-9a-fA-F]+',lambda m:m[1]+new_hex,block,count=1);seen.add(name)
        assert seen==set(lookup)
        new_native=''.join(blocks)
        without_indices=lambda s:re.sub(r'(  m_IndexBuffer: )[0-9a-fA-F]+',r'\1',s)
        assert without_indices(old_native)==without_indices(new_native), 'Only index buffers may change'
        nested_path.write_bytes(json.dumps(data,separators=(',',':')).encode('utf8'))
        flat_path.write_bytes(json.dumps(flat,separators=(',',':')).encode('utf8'))
        native_path.write_bytes(new_native.encode('utf8'))
        report['models'][id]={'parts':stats,'triangles':data['triangles'],'vertex_channels_unchanged_sha256':channels,'native_only_index_buffer_changed':True}
    assert all(hashlib.sha256(p.read_bytes()).hexdigest()==sha for p,sha in before.items())
    report['protected_files_unchanged']={p.relative_to(ROOT).as_posix():sha for p,sha in before.items()}
    report['tangents']='Unchanged: axis conversion is a proper rotation; permuting triangle corners also permutes their UVs and does not change the tangent/bitangent basis.'
    (PRE/'winding-fix-report.json').write_text(json.dumps(report,indent=2),encoding='utf8')
    print('INDEX-ONLY WINDING REVISION 1 APPLIED; protected files unchanged:',len(before))
    for id,info in report['models'].items():print(id,sum(s['flipped_triangles'] for s in info['parts'].values()),'flips;',sum(s['cyclic_first_corner_rotations'] for s in info['parts'].values()),'cyclic rotations')

if __name__=='__main__':main()
