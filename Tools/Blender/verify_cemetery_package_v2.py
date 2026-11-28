"""Verify the new geometry, binary mesh channels, normals, maps and prefab routing.

Read-only except the JSON report. Does not start Unity or invoke its import hooks.
"""
import json,re,struct,math,hashlib
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
ART=ROOT/'Assets/Astral/Art/Enemies/Cemetery/v2'
PRE=ROOT/'Docs/Previews/CemeteryEnemies/Rework-v2'

def dot(a,b):return sum(x*y for x,y in zip(a,b))
def cross(a,b):return (a[1]*b[2]-a[2]*b[1],a[2]*b[0]-a[0]*b[2],a[0]*b[1]-a[1]*b[0])
def sub(a,b):return [x-y for x,y in zip(a,b)]
def signed_volume(p):
    pos=p['positions'];ix=p['indices']
    return sum(dot(pos[ix[j]],cross(pos[ix[j+1]],pos[ix[j+2]]))/6 for j in range(0,len(ix),3))
control=ROOT/'Docs/Reports/2026-11-24/VisualReworkChecks/NativeCube/Cube-evidence.json'
reference=json.loads(control.read_text())
assert reference['unity']=='6000.3.29f1' and len(reference['crossDotNormal'])==12
for j in range(0,len(reference['triangles']),3):
    a,b,c=reference['triangles'][j:j+3]
    vector=lambda v:[v['x'],v['y'],v['z']]
    cr=cross(sub(vector(reference['vertices'][b]),vector(reference['vertices'][a])),sub(vector(reference['vertices'][c]),vector(reference['vertices'][a])))
    assert dot(cr,vector(reference['normals'][a]))/math.sqrt(dot(cr,cr))>.99
assert min(reference['crossDotNormal'])>.99
report={'calibration':{'source':str(control.relative_to(ROOT)),'sha256':hashlib.sha256(control.read_bytes()).hexdigest(),'builtin_unity_cube_cross_dot_normal':reference['crossDotNormal'],'criterion':'Triangle cross agrees with the outward normal, as measured on the real Unity Cube; signed-volume sign is not the criterion.'}}
for id in ('flying-star','energy-cube','star-slime'):
    data=json.loads((ART/(id+'.mesh.json')).read_text());flat=json.loads((ART/(id+'.unitymesh.json')).read_text())
    assert data['version']==flat['version']==2
    assert data.get('windingRevision')==flat.get('windingRevision')==1
    native=(ART/(id+'-meshes.asset')).read_text()
    docs=re.findall(r'--- !u!43 &\d+\n.*?(?=--- !u!43|\Z)',native,re.S)
    assert len(docs)==len(data['parts'])
    total=0;bounds=[];volumes={};vertex_count=0;positive=0;first_positive=0;min_cos=1
    for doc,part in zip(docs,data['parts']):
        count=int(re.search(r'm_VertexCount: (\d+)',doc)[1]);vertex_count+=count
        size=int(re.search(r'm_DataSize: (\d+)',doc)[1]);vb=bytes.fromhex(re.search(r'_typelessdata: ([a-f0-9]+)',doc)[1]);ib=bytes.fromhex(re.search(r'm_IndexBuffer: ([a-f0-9]+)',doc)[1])
        assert count==len(part['positions']) and size==len(vb)==48*count
        indices=struct.unpack('<%dI'%(len(ib)//4),ib);assert list(indices)==part['indices'] and max(indices)<count
        total+=len(indices)//3
        native_positions=[];native_normals=[]
        for i in range(count):
            values=struct.unpack_from('<12f',vb,i*48)
            assert all(math.isfinite(x) for x in values)
            assert .98<dot(values[3:6],values[3:6])<1.02
            assert .98<dot(values[6:9],values[6:9])<1.02
            assert abs(dot(values[3:6],values[6:9]))<.02 and abs(abs(values[9])-1)<.001
            assert all(abs(values[a]-part['positions'][i][a])<.000001 for a in range(3))
            native_positions.append(values[:3]);native_normals.append(values[3:6])
            bounds.append([values[a]+part['pivot'][a] for a in range(3)])
        for j in range(0,len(indices),3):
            a,b,c=indices[j:j+3]
            cr=cross(sub(native_positions[b],native_positions[a]),sub(native_positions[c],native_positions[a]))
            mean=[native_normals[a][i]+native_normals[b][i]+native_normals[c][i] for i in range(3)]
            agreement=dot(cr,mean);first=dot(cr,native_normals[a])
            assert agreement>0 and first>0, 'Triangle cross contradicts outward normals: '+id+'/'+part['name']+'/'+str(j//3)
            min_cos=min(min_cos,agreement/math.sqrt(dot(cr,cr)*dot(mean,mean)))
            positive+=1;first_positive+=1
        volumes[part['name']]=signed_volume(part)
    assert total==data['triangles'] and total<65000
    prefab=ROOT/'Assets/Astral/Resources/CemeteryEnemies'/(id+'.prefab');text=prefab.read_text()
    assert text.count('MeshFilter:')==len(docs) and not re.search(r'--- !u!(65|135|136|114) &',text)
    own_guids={re.search(r'guid: (\w{32})',p.read_text())[1] for p in ART.glob('*.meta')}
    assert set(re.findall(r'guid: (\w{32})',text))<=own_guids
    mat=(ART/(id+'.mat')).read_text()
    valid_keywords=re.search(r'  m_ValidKeywords:[^\r\n]*(?:\r?\n  - [^\r\n]*)*',mat)[0]
    assert '  - _NORMALMAP' in valid_keywords and '  - _EMISSION' in valid_keywords and '_EmissionMap:' in mat
    emission_color=re.search(r'- _EmissionColor: \{r: ([^,]+), g: ([^,]+), b: ([^,]+), a: ([^}]+)\}',mat)
    authored=.35 if id=='star-slime' else 1.35 if id=='energy-cube' else 1.15
    assert emission_color and all(abs(float(emission_color[i])-authored)<1e-5 for i in (1,2,3)) and abs(float(emission_color[4])-1)<1e-5
    gi_flags=int(re.search(r'm_LightmapFlags: (\d+)',mat)[1]);assert gi_flags&4==0
    assert all((ART/(id+'_'+suffix+'.png')).exists() for suffix in ('Albedo','Emission','Normal'))
    meta=(ART/(id+'_Normal.png.meta')).read_text();assert 'sRGBTexture: 0' in meta and 'textureType: 1' in meta
    for g in re.findall(r'guid: (\w{32})',mat):
        assert g in own_guids or g=='0000000000000000f000000000000000'
    if id=='flying-star':
        assert len([k for k in volumes if k.startswith('Ray_')])==5
    if id=='energy-cube':assert len([k for k in volumes if k.startswith('Plate_')])==8
    report[id]={'version':2,'windingRevision':1,'triangles':total,'exported_vertices':vertex_count,'parts':len(docs),'vertex_stride':48,'native_binary_verified':True,'triangle_cross_agreement':{'mean_outward_normal_positive':positive,'first_corner_normal_positive':first_positive,'negative':0,'minimum_mean_normal_cosine':min_cos},'signed_volume_diagnostic_only':volumes,'tangent_basis_verified':True,'maps':['Albedo','Emission','Normal'],'emission_keyword_enabled':True,'GI_flags':gi_flags,'emissive_is_black':False,'authored_emission_coefficient':authored,'resources_route_v2':True,'no_colliders_or_scripts_in_visual_prefab':True,'bounds_min':[min(v[a] for v in bounds) for a in range(3)],'bounds_max':[max(v[a] for v in bounds) for a in range(3)]}
assert report['star-slime']['bounds_max'][1]<.48
importer=(ROOT/'Assets/Astral/Editor/CemeteryEnemyArtImporter.cs').read_text()
assert 'ModelVersion=2' in importer and 'Cemetery/v2/' in importer and 'data.version!=ModelVersion' in importer
assert 'WindingRevision=1' in importer and 'AssertOutwardTriangles' in importer
assert 'EnsureAuthoredMaterialKeywords' in importer and 'AssertAuthoredEmission' in importer
assert 'VerifyEmissionPersistence();' in importer and 'ForceSynchronousImport' in importer and '~MaterialGlobalIlluminationFlags.EmissiveIsBlack' in importer
(PRE/'package-verification.json').write_text(json.dumps(report,indent=2),encoding='utf8')
print(json.dumps(report,indent=2))
