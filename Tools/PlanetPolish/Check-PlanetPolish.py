"""Polish source/resource contracts. No Unity import, editor or player is started."""
from pathlib import Path
from zipfile import ZipFile
import hashlib
import json
import re

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / "Docs/Reports/2026-11-26-polish/PlanetsChecks"
checks = []


def check(condition, label):
    assert condition, label
    checks.append(label)


def source(path):
    return (ROOT / path).read_text(encoding="utf-8-sig")


def block(text, marker):
    at = text.index(marker)
    start = text.index("{", at)
    depth = 0
    for i in range(start, len(text)):
        depth += text[i] == "{"
        depth -= text[i] == "}"
        if depth == 0:
            return text[start:i + 1]
    raise AssertionError("unclosed " + marker)


def method(text, name):
    match = re.search(r"\b" + re.escape(name) + r"\([^)]*\)\s*(?:=>[^;]*;|\{)", text)
    assert match, name
    return block(text, match.group(0))


def tokens(text):
    return re.findall(r'"[^"\n]*"|[A-Za-z_][A-Za-z_0-9]*|\d+(?:\.\d*)?f?|[^\s]', re.sub(r"//[^\n]*", "", text))


game_path = "Assets/Astral/Runtime/Gameplay/AstralPlayer.Planets.cs"
view_path = "Assets/Astral/Runtime/Presentation/PlanetVfxV2/PlanetMatterView.cs"
effect_path = "Assets/Astral/Runtime/Presentation/PlanetVfx/AstralPlanetEffect.cs"
with ZipFile(OUT / "before-polish.zip") as saved:
    before_game = saved.read(game_path).decode("utf-8-sig").replace("\r\n", "\n")
    before_view = saved.read(view_path).decode("utf-8-sig").replace("\r\n", "\n")
game, view, effect = source(game_path), source(view_path), source(effect_path)
targets = source("Assets/Astral/Runtime/Gameplay/AstralPlayer.PlanetTargets.cs")

def current_damage_calls(baseline):
    # Translate the saved snapshot's three damage calls to the current formula API.
    baseline = re.sub(r",DamageKind\.\w+,this\)", ",this)", baseline)
    baseline = baseline.replace("Stats[AttributeKind.Lux]*1.5f", "CombatDamage.VenusAndNeptune.Evaluate(Stats)")
    return baseline.replace("(Stats[AttributeKind.Gravis]+Stats[AttributeKind.Lux])/2f", "CombatDamage.Pluto.Evaluate(Stats)")

def ordinary_route(text):
    # Only the explicitly authorized distributed-target branch and cached VFX
    # contact are removed for comparison with the previous ordinary-enemy route.
    text = re.sub(r"Vector3 contact=PlanetAreaContact\([^;]+;", "", text)
    text = re.sub(r"(PlanetCueClientRpc\(\(byte\)PlanetVfxIdentity\.\w+,)contact,", r"\1enemy.CombatCenter,", text)
    text = text.replace("PlanetTargetPoint(target,transform.position+Vector3.up)", "target.CombatCenter")
    text = text.replace("TryPlanetTargetPoint(e,point,out _,out _)", "!Physics.Linecast(point,e.CombatCenter,PlanetWorldMask,QueryTriggerInteraction.Ignore)")
    text = text.replace("PlanetTargetPoint(e,point)", "e.CombatCenter")
    text = text.replace("if(e.IsSpawned && e.Health.Value>0 && e.HasDistributedBody) return TryDistributedPlanetArea(e,point,radius,.7f,out _);", "")
    return text

for name in ["SyncPlanetCycles", "QueuePlanetDash", "TickPhobosDashes", "NotifyPlanetDamageTaken",
             "RegisterPlanetWeaponHit", "NotifyPlanetEnemyDeath", "TickPlutoClouds", "NearestPlanetEnemy",
             "PlanetEnemiesInArea", "DamagePlanetArea", "ResetPlanetEffects", "IsPlanetSourceActive",
             "HasPlanetVisualSource"]:
    check(tokens(ordinary_route(method(game, name))) == tokens(current_damage_calls(method(before_game, name))), name + " ordinary target and effect sequence")

# The new task expressly authorizes replacing Earth movement. Compare the rest of
# TickPlanets, including all Moon control/cooldown values, after only its RPC rename.
before_tick, after_tick = method(before_game, "TickPlanets"), method(game, "TickPlanets")
for old, new in [(before_tick, "before"), (after_tick, "after")]:
    normalized = old.replace(block(old, 'else if(cycle.Id=="earth")'), "{ EARTH_FLIGHT }")
    normalized = normalized.replace("MoonSurfaceClientRpc(++nextPlanetToken,pair.Key,point,4,2,NetworkManager.ServerTime.Time);",
                                    "PlanetEffectClientRpc(++nextPlanetToken,pair.Key,(byte)AstralPlanetEffectKind.Moon,point,Vector3.zero,4,2,0);")
    normalized = normalized.replace("target.HasDistributedBody ? PlanetTargetPoint(target,transform.position+Vector3.up) : target.transform.position", "target.transform.position")
    if new == "before":
        before_normalized = normalized
    else:
        after_normalized = normalized
check(tokens(current_damage_calls(before_normalized)) == tokens(after_normalized), "TickPlanets timing and control outside Earth flight and Moon presentation")
earth = block(after_tick, 'else if(cycle.Id=="earth")')
for expression in ["NearestPlanetEnemy(transform.position+Vector3.up)", "cycle.ReadyAt=Time.time+.2f;",
                   "cycle.ReadyAt=Time.time+2.5f;", "ExpiresAt=Time.time+8",
                   "Damage=CombatDamage.Earth.Evaluate(Stats)"]:
    check(expression in earth, "Earth preserved: " + expression)
check("EarthBallistics.Plan" in earth and "PublishEarthMissile(missile)" in earth, "launch publishes actual planned position/velocity/gravity")
tick = method(game, "TickEarthMissiles")
check(all(x in tick for x in ["EarthBallistics.GuideDescent", "EarthBallistics.Step", "EarthBallistics.TargetContact", "Physics.SphereCast", "Physics.CheckSphere"]), "server uses shared ballistics and swept world/relative target collision")
check("Mathf.Min(EarthBallistics.MaxStep,frameTime-advanced)" in tick and "advanced+=dt" in tick, "server consumes all elapsed time in bounded substeps")
check("previous=targetNow" in tick and "TargetTeleportDistance" in tick, "target teleports are not swept as false crossings")
check("if(!enemy.HasDistributedBody) return !Physics.Linecast(from,point,PlanetWorldMask,QueryTriggerInteraction.Ignore)" in targets and "point=enemy.CombatCenter" in targets, "ordinary nearest-target point and LOS remain the original CombatCenter")
check("Vector3.Lerp(missile.PreviousBodies[i],missile.CurrentBodies[i],begin)" in targets and "Vector3.Lerp(missile.PreviousBodies[i],missile.CurrentBodies[i],end)" in targets, "distributed relative CCD pairs each clot only with its own history")
check("body==missile.TargetBody" in targets and "missile.BodyGeneration==generation" in targets, "aim identity/generation changes cannot synthesize motion between different clots")
mars = source("Assets/Astral/Runtime/Gameplay/AstralPlayer.Mars.cs")
before_mars = (OUT / "DistributedR4/mars-before.txt").read_text(encoding="utf-8-sig")
mars_tick = method(mars, "TickMars")
branch = "if(enemy.IsSpawned && enemy.Health.Value>0 && enemy.HasDistributedBody)"
mars_ordinary = mars_tick.replace(branch + "\n                    " + block(mars_tick, branch), "")
calculation = "float damage=CombatDamage.Mars(cast.Spec.Damage).Evaluate(Stats);"
check(mars_ordinary.count(calculation) == 1 and mars_tick.count("enemy.TakeDamage(damage,this);") == 2, "one Mars formula feeds both target shapes")
expected_mars = current_damage_calls(method(before_mars, "TickMars")).replace("cast.Spec.Damage*(1+Stats[AttributeKind.Gravis]*StarProgression.DamagePerPoint)", "damage")
check(tokens(mars_ordinary.replace(calculation, "")) == tokens(expected_mars), "Mars ordinary targeting/slow/timing branch")
check(method(mars, "QueueMars") == method(before_mars, "QueueMars"), "Mars original dash-origin floor cast/trigger/price is unchanged")
finish = method(game, "FinishEarthMissile")
check(finish.index("earthMissiles.RemoveAt(index)") < finish.index("struck.TakeDamage"), "server consumes missile before damage callbacks")
check(game.count("struck.TakeDamage(missile.Damage,this)") == 1, "one authoritative cached-damage route")
check("EarthMissileStateClientRpc" in game and "Time.time+1f/30" in game and "NetworkManager.ServerTime.Time" in game, "timestamped 30Hz full motion delivery and reliable resolve order")
check("EarthBallistics.Step" in effect and "EarthBallistics.MaxPrediction" in effect, "client predicts the same ballistics with a bounded horizon")
check("missileVelocity=PlanetFlightMath.U(sample.Velocity)" in effect and "direction=missileVelocity" in effect, "rendered Earth inclination comes from real velocity")
check("MoveTowards" not in effect and "GuideDescent" not in effect and ".TakeDamage(" not in effect, "client has no independent homing or damage")

for name in ["Cloud", "Wave", "Missile", "Fear"]:
    check(method(view, name) == method(before_view, name), name + " existing matter presentation preserved")
check("void Moon(" not in view and "MoonSurfaceLight.Create" in effect, "old Moon crystals/ribbons have no active presentation path")

moon = source("Assets/Astral/Runtime/Presentation/PlanetPolish/MoonSurfaceLight.cs")
check(all(x in moon for x in ["AddComponent<Light>()", "LightType.Spot", "LightRenderMode.ForcePixel", "LightShadows.None", "Spot.cookie=Cookie()", "Spot.color=Color.white"]), "Moon is a native white per-pixel spot with soft cookie")
check("ActivationPoint+Vector3.up*Height" in moon and "transform.SetPositionAndRotation(ActivationPoint,Quaternion.identity)" in moon, "Moon light point is immutable in world space")
check(all(x in moon for x in ["ParticleSystemSimulationSpace.World", "new GradientColorKey(Color.white", "reduced ? .08f : .18f", "reduced ? 4 : 14", "ConformNewMotes"]), "white surface-born particles rise slowly; reduced effects lower density/speed")
check("new GameObject" in moon and not any(x in moon for x in ["CreatePrimitive", "VfxMatter", "SetGlobal", "LineRenderer"]), "Moon lighting is not a flat quad, ring or global shader substitute")
check("new RenderTexture(128,128" in moon and "Graphics.Blit(null,cookie,cookieMaterial,0)" in moon and "cookie.Release()" in moon, "shared analytic GPU cookie has lifecycle cleanup")
check(not re.search(r"new\s+Texture2D\s*\(|\.SetPixels?\s*\(|\.SetPixelData\s*\(", moon) and "CosmicVisuals.Particles" not in moon, "new Moon route has no CPU raster generation or procedural sprite dependency")
for resource in ["MoonSoftCookie", "MoonMote"]:
    shader_path = ROOT / ("Assets/Astral/Resources/PlanetPolish/" + resource + ".shader")
    shader = shader_path.read_text(encoding="utf-8-sig")
    check(shader_path.with_suffix(".shader.meta").exists() and "PlanetPolish/" + resource in moon, resource + " shader resource is packaged and bound by the active route")
    check("sampler" not in re.sub(r"//[^\n]*", "", shader) and "tex2D" not in shader, resource + " uses analytic UV falloff without a sampled raster")
terrain = source("Assets/Astral/Runtime/Presentation/Shaders/BiomeTerrain.shader")
check("#pragma surface surf Standard fullforwardshadows" in terrain and "noforwardadd" not in terrain, "WORLD terrain declares the native Standard light receiver (GPU verification separate)")

owned = [game_path, effect_path, view_path, "Assets/Astral/Core/EarthBallistics.cs", "Assets/Astral/Runtime/Gameplay/AstralPlayer.Mars.cs", "Assets/Astral/Runtime/Gameplay/AstralPlayer.PlanetTargets.cs"]
owned += [str(p.relative_to(ROOT)).replace("\\", "/") for p in (ROOT / "Assets/Astral/Runtime/Presentation/PlanetPolish").glob("*.cs")]
for path in owned:
    meta = ROOT / (path + ".meta")
    check(meta.exists() and re.search(r"^guid: [0-9a-f]{32}$", meta.read_text(), re.M), path + " has a stable Unity meta")
review = source("Assets/Astral/Runtime/Presentation/PlanetPolish/PlanetPolishVerification.cs")
check(review.startswith("#if UNITY_EDITOR || DEVELOPMENT_BUILD") and '"-astral-planets-polish-review"' in review, "real-authority capture scenario is opt-in and development only")
check('Call(player,"TickPlanets")' in review and "ApplyEarthState(" not in review and "AstralPlanetEffect.Create(" not in review, "capture never substitutes a fake Earth projectile or hit")

result = {"passed": True, "checks": checks,
          "scope": "source/resource and protected mechanics contract; not a Unity/GPU/NGO result",
          "sha256": {path: hashlib.sha256((ROOT / path).read_bytes()).hexdigest() for path in owned}}
OUT.mkdir(parents=True, exist_ok=True)
(OUT / "source-contract.json").write_text(json.dumps(result, ensure_ascii=False, indent=2), encoding="utf-8")
print(f"PASS: {len(checks)} polish source/resource contracts")
