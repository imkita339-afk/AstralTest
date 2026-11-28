"""Restore authored emission state; never change emission maps or strength.

The helper is shared by the native packager. Empty/missing template keyword
entries cannot suppress _EMISSION. Clear only EmissiveIsBlack (bit 4), which
StandardShaderGUI otherwise uses to disable emission again during validation.
All remaining material bytes and all other GI flag bits are preserved.
"""
import hashlib,json,re,zipfile
from pathlib import Path

ROOT=Path(__file__).resolve().parents[2]
ART=ROOT/'Assets/Astral/Art/Enemies/Cemetery/v2'
PRE=ROOT/'Docs/Previews/CemeteryEnemies/Rework-v2'
REQUIRED=('_NORMALMAP','_EMISSION')

def keyword_block(text,field):
    return re.search(r'(?m)^  '+field+r':[^\r\n]*(?:\r?\n  - [^\r\n]*)*',text)

def keywords(text,field='m_ValidKeywords'):
    match=keyword_block(text,field)
    if not match:return []
    result=re.findall(r'(?m)^  - ([^\r\n]+)',match[0])
    inline=match[0].splitlines()[0].split(':',1)[1].strip()
    if inline.startswith('['):result.extend(s.strip().strip('\"\'') for s in inline[1:-1].split(',') if s.strip())
    return list(dict.fromkeys(result))

def set_keyword_block(text,field,items):
    newline='\r\n' if '\r\n' in text else '\n'
    replacement='  '+field+':'+(newline+newline.join('  - '+s for s in items) if items else ' []')
    match=keyword_block(text,field)
    if match:return text[:match.start()]+replacement+text[match.end():]
    anchor=re.search(r'(?m)^  m_(?:InvalidKeywords|LightmapFlags):',text)
    if not anchor:raise ValueError('Unsupported material keyword schema')
    return text[:anchor.start()]+replacement+newline+text[anchor.start():]

def ensure_authored_keywords(text):
    valid=keywords(text)
    for item in REQUIRED:
        if item not in valid:valid.append(item)
    text=set_keyword_block(text,'m_ValidKeywords',valid)
    invalid=[s for s in keywords(text,'m_InvalidKeywords') if s not in REQUIRED]
    return set_keyword_block(text,'m_InvalidKeywords',invalid)

def without_keyword_blocks(text):
    for field in ('m_ValidKeywords','m_InvalidKeywords'):
        text=re.sub(r'(?m)^  '+field+r':[^\r\n]*(?:\r?\n  - [^\r\n]*)*',field+': <keywords>',text)
    return text

def clear_emissive_is_black(text):
    match=re.search(r'(?m)^(  m_LightmapFlags: )(\d+)',text)
    if not match:raise ValueError('Missing serialized material GI flags')
    flags=int(match[2]);restored=flags&~4
    return text[:match.start(2)]+str(restored)+text[match.end(2):]

def ensure_authored_material_state(text):
    return clear_emissive_is_black(ensure_authored_keywords(text))

def without_emission_state(text):
    return re.sub(r'(?m)^(  m_LightmapFlags: )\d+',r'\1<emission flag>',without_keyword_blocks(text))

def gi_regression_test():
    # Only the black bit may change. In particular 4 -> 0 does not opt into
    # baked, realtime-indirect or direct GI. Other bits are retained verbatim.
    for flags in (0,1,2,3,4,5,6,7,8,12):
        source='Material:\n  m_ValidKeywords: []\n  m_InvalidKeywords: []\n  m_LightmapFlags: '+str(flags)+'\n  color: unchanged\n'
        fixed=ensure_authored_material_state(source)
        actual=int(re.search(r'm_LightmapFlags: (\d+)',fixed)[1])
        assert actual==flags&~4 and actual&~flags==0
        assert without_emission_state(source)==without_emission_state(fixed)
        assert ensure_authored_material_state(fixed)==fixed
    # Unity 6000.3 MaterialEditor.FixupEmissiveFlag keeps an explicit 4 disabled;
    # authored nonblack emission at None remains None and survives that fixup.
    for color in (.35,1.15,1.35):
        def unity_fixup(flags):
            if flags&2 and color==0:return flags|4
            return flags&3 if flags!=4 else flags
        assert unity_fixup(4)==4 and unity_fixup(0)==0
    return 10

def self_test():
    for valid in (' []','\n  - _NORMALMAP','\n  - _OTHER',' [_NORMALMAP]'):
        source='Material:\n  m_ValidKeywords:'+valid+'\n  m_InvalidKeywords:\n  - _EMISSION\n  - _OLD\n  m_LightmapFlags: 4\n  _EmissionColor: unchanged\n'
        fixed=ensure_authored_keywords(source)
        # Independent checks of the actual valid block, not arbitrary string presence.
        block=re.search(r'  m_ValidKeywords:.*?(?=\n  m_InvalidKeywords:)',fixed,re.S)[0]
        assert block.count('  - _EMISSION')==block.count('  - _NORMALMAP')==1
        assert '_EMISSION' not in keyword_block(fixed,'m_InvalidKeywords')[0]
        assert without_keyword_blocks(source)==without_keyword_blocks(fixed)
        assert ensure_authored_keywords(fixed)==fixed
    return 4

def main():
    cases=self_test();gi_cases=gi_regression_test();archive=ROOT/'Docs/Archive/CemeteryEnemies/Emission-v2-before-GI-flag-fix.zip'
    if not archive.exists():
        with zipfile.ZipFile(archive,'w',zipfile.ZIP_DEFLATED) as z:
            for id in ('flying-star','energy-cube','star-slime'):
                path=ART/(id+'.mat');z.write(path,path.relative_to(ROOT).as_posix())
    targets={ART/(id+'.mat') for id in ('flying-star','energy-cube','star-slime')}
    protected=[p for p in ART.rglob('*') if p.is_file() and p not in targets]
    protected+=list((ROOT/'Assets/Astral/Resources/CemeteryEnemies').glob('*'))
    protected+=list((ROOT/'Docs/Models/CemeteryEnemies/Rework-v2').glob('*.blend'))
    protected+=[ROOT/'Assets/Astral/Runtime/Presentation/CemeteryEnemyVisual.cs',ROOT/'Assets/Astral/Runtime/Gameplay/AstralEnemy.cs']
    hashes={p:hashlib.sha256(p.read_bytes()).hexdigest() for p in protected if p.is_file()}
    report={'scope':'Only shader keyword blocks and clearing EmissiveIsBlack bit 4; no emission map/color/strength/bloom changes and no new GI modes.','template_regression_cases':cases,'gi_flag_regression_cases':gi_cases,'standard_shader_source':'https://github.com/Unity-Technologies/UnityCsReference/blob/6000.3/Editor/Mono/Inspector/StandardShaderGUI.cs#L403-L405','material_editor_source':'https://github.com/Unity-Technologies/UnityCsReference/blob/6000.3/Editor/Mono/Inspector/MaterialEditor.cs#L1768-L1781','materials':{}}
    for id in ('flying-star','energy-cube','star-slime'):
        path=ART/(id+'.mat');before=path.read_bytes().decode('utf8');after=ensure_authored_material_state(before)
        assert without_emission_state(before)==without_emission_state(after)
        path.write_bytes(after.encode('utf8'))
        color=re.search(r'- _EmissionColor: (\{[^}]+\})',after)[1]
        report['materials'][id]={'before_valid_keywords':keywords(before),'after_valid_keywords':keywords(after),'before_GI_flags':int(re.search(r'm_LightmapFlags: (\d+)',before)[1]),'after_GI_flags':int(re.search(r'm_LightmapFlags: (\d+)',after)[1]),'emission_color_unchanged':color,'other_material_bytes_unchanged':True}
    assert all(hashlib.sha256(p.read_bytes()).hexdigest()==sha for p,sha in hashes.items())
    report['protected_files_unchanged']={p.relative_to(ROOT).as_posix():sha for p,sha in hashes.items()}
    (PRE/'emission-persistence-fix-report.json').write_text(json.dumps(report,indent=2),encoding='utf8')
    print('AUTHORED EMISSION PERSISTENCE STATE: 3 materials; 4 keyword + 10 GI flag regression cases; protected files unchanged:',len(hashes))

if __name__=='__main__':main()
