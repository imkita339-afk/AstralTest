"""Record the frozen WORLD source package without importing or starting Unity."""
from pathlib import Path
from datetime import datetime, timezone, timedelta
import hashlib
import json

ROOT = Path(__file__).resolve().parents[2]
REPORT = ROOT / 'Docs/Reports/2026-11-26-polish'


def fingerprint(path):
    return {'path': path.relative_to(ROOT).as_posix(), 'bytes': path.stat().st_size,
            'sha256': hashlib.sha256(path.read_bytes()).hexdigest()}


files = set()
for name in ('Assets/Astral/Runtime/Presentation/WorldPolish',
             'Assets/Astral/Resources/WorldPolish',
             'Assets/Astral/Art/Environment/Polish-v1'):
    folder = ROOT / name
    files.update(p for p in folder.rglob('*') if p.is_file())
    files.add(Path(str(folder) + '.meta'))
for name in ('Assets/Astral/Runtime/World/SectorWorld.Boundaries.cs',
             'Assets/Astral/Runtime/World/SectorWorld.ReferenceArt.cs',
             'Assets/Astral/Runtime/World/SectorWorld.Polish.cs',
             'Assets/Astral/Runtime/World/WorldDecorationPolicy.cs',
             'Assets/Astral/Runtime/World/SealTransitionState.cs',
             'Assets/Astral/Runtime/Presentation/BiomeAtmosphere.cs',
             'Assets/Astral/Runtime/Presentation/Shaders/BiomeTerrain.shader',
             'Assets/Astral/Editor/WorldPolishAssets.cs',
             'Assets/Astral/Editor/WorldPolishVerification.cs'):
    files.add(ROOT / name)
    files.add(ROOT / (name + '.meta'))

checks = {}
for name in ('world-independent-checks.json', 'world-asset-checks.json'):
    result = json.loads((REPORT / name).read_text())
    assert result['status'] == 'PASS', name
    checks[name] = {'checks': result['checks'], **fingerprint(REPORT / name)}
compile_logs = []
for name in ('Astral.Core', 'Astral.Runtime', 'WorldPolish.EditorChecks'):
    log = ROOT / 'Logs/WorldPolish-2026-11-26/Compile' / (name + '.log')
    assert log.read_text().startswith('Compiler exit: 0'), str(log)
    compile_logs.append(fingerprint(log))

manifest = {
    'status': 'READY_FOR_INTEGRATION',
    'client_date': '2026-11-26',
    'snapshot_asia_krasnoyarsk': datetime.now(timezone(timedelta(hours=7))).isoformat(),
    'kind': 'pre-Unity source and authored asset snapshot; not GPU/art acceptance',
    'unity_started_by_world': False,
    'files': [fingerprint(p) for p in sorted(files)],
    'shared_library_binding_snapshot': fingerprint(ROOT / 'Assets/Astral/Content/Environment.asset'),
    'checks': checks,
    'independent_csharp_compile_logs': compile_logs,
    'pending_integrator': [
        'Unity Save/reimport/Resources persistence and shader import',
        'actual generated seed/transition matrix and GPU review',
        'Moon illumination on actual terrain of all three biomes',
        'animated seal actual combat/party-gather capture',
    ],
    'expected_integration_writes': 'Unity serialization may change authored YAML; Install must run after old props BindVisuals/Validate.',
}
target = REPORT / 'world-package-manifest.json'
target.write_text(json.dumps(manifest, indent=2) + '\n', encoding='utf-8')
print('WORLD frozen source snapshot:', len(files), 'owned files, shared library binding, 3 compile logs')
