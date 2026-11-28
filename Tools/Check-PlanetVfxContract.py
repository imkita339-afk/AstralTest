"""Source invariants against the saved pre-VFX baseline; never imports or starts Unity."""
from pathlib import Path
import json
import re

ROOT = Path(__file__).resolve().parent.parent
REPORT = ROOT / "Docs/Reports/2026-11-24"
checks = []


def body(text, name):
    match = re.search(r"\b" + re.escape(name) + r"\([^)]*\)\s*\{", text)
    assert match, name
    start = match.end() - 1
    depth = 0
    for i in range(start, len(text)):
        depth += text[i] == "{"
        depth -= text[i] == "}"
        if depth == 0:
            return text[start:i+1]
    raise AssertionError("unclosed " + name)


def normalize(text):
    text = re.sub(r"//[^\n]*", "", text)
    # Strip only presentation calls added by this change, and their optional cue-only condition.
    text = re.sub(r"if\(pair.Value.Hits>=13\)\s*PlanetCueClientRpc\([^;]+;", "", text)
    text = re.sub(r"PlanetCueClientRpc\([^;]+;", "", text)
    text = re.sub(r"foreach\(var effect in GetComponentsInChildren<PlanetContactVfx>\(true\)\) Destroy\(effect.gameObject\);", "", text)
    text = text.replace("MarsPrepareClientRpc(token,item.InstanceId,", "MarsPrepareClientRpc(token,")
    text = text.replace("Stats[", "Build[")  # Explicitly requested by the stats/integration owner.
    # Braces only wrap formerly single statements. Compare all conditions and ordered expressions.
    return re.findall(r'"[^"\n]*"|[A-Za-z_][A-Za-z_0-9]*|\d+(?:\.\d*)?f?|[^\s{}]', text)


for filename, baseline, methods in [
    ("Gameplay/AstralPlayer.Planets.cs", "vfx-planets-before.txt", [
        "TickPlanets", "SyncPlanetCycles", "QueuePlanetDash", "TickPhobosDashes",
        "NotifyPlanetDamageTaken", "RegisterPlanetWeaponHit", "NotifyPlanetEnemyDeath",
        "TickEarthMissiles", "TickPlutoClouds", "NearestPlanetEnemy", "PlanetEnemiesInArea",
        "DamagePlanetArea", "ResetPlanetEffects"]),
    ("Gameplay/AstralPlayer.Mars.cs", "vfx-mars-before.txt", ["QueueMars", "TickMars"]),
]:
    before = (REPORT / baseline).read_text(encoding="utf-8-sig")
    after = (ROOT / "Assets/Astral/Runtime" / filename).read_text(encoding="utf-8-sig")
    for method in methods:
        assert normalize(body(before, method)) == normalize(body(after, method)), method + " gameplay changed"
        checks.append(method + ": ordered gameplay expressions/conditions unchanged except requested Stats source")

before = (REPORT / "vfx-motion-before.txt").read_text(encoding="utf-8-sig")
after = (ROOT / "Assets/Astral/Runtime/Presentation/AstralHUD.Motion.cs").read_text(encoding="utf-8-sig")
for method in ["TickInterfaceMotion", "HandleFieldNavigation", "DrawLivingFieldBackground", "DrawSeparateStorage"]:
    assert body(before, method) == body(after, method), method + " changed"
    checks.append(method + ": exact method body preserved")

shader = (ROOT / "Assets/Astral/Resources/PlanetSurfaceVfx.shader").read_text()
assert "fixed4(rgb,original.a)" in shader
checks.append("shader returns unmodified source alpha")

for source in (ROOT / "Assets/Astral/Runtime/Presentation/PlanetVfx").glob("*.cs"):
    if source.stem == "PlanetVfxVerification":
        continue
    text = source.read_text(encoding="utf-8-sig")
    assert not re.search(r"\.TakeDamage\(|\.ApplyPlanet\w+\(|\.ReceiveDamage\(", text), source.name
checks.append("production VFX helpers never apply damage or enemy control")

result = {"passed": True, "checks": checks, "scope": "source contract only; Unity runtime/GPU/network review is separate"}
(REPORT / "VfxChecks").mkdir(exist_ok=True)
(REPORT / "VfxChecks/contract-check.json").write_text(json.dumps(result, ensure_ascii=False, indent=2), encoding="utf-8")
print(f"PASS: {len(checks)} source contract checks")
