#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Astral.Core;
using Unity.Netcode;
using UnityEngine;

namespace Astral
{
    // 2026-11-29 rework: death presentation on every peer, stable enemy aim, several biomes on
    // one endless floor and inventory light. Real spawned enemies, the real floor state and HUD.
    internal sealed partial class ProgressionVerification
    {
        readonly HashSet<string> deathsSeen=new HashSet<string>();
        AstralEnemy Spawn(EnemyArchetype kind,Vector3 point,bool active)
        {
            var go=Instantiate(session.EnemyPrefab,point,Quaternion.identity);var enemy=go.GetComponent<AstralEnemy>();
            enemy.RoleIndex=Array.FindIndex(session.Catalog.Enemies,e=>e.Archetype==kind);enemy.HomeZoneIndex=0;
            go.GetComponent<NetworkObject>().Spawn();enemy.enabled=active;return enemy;
        }
        static string DeathKey(EnemyDeathVfx vfx) => vfx.Kind+"/"+(vfx.Kind==EnemyDeathVfx.Style.Unravel ? (vfx.PieceCount>=5 ? "segments" : "few") :
            vfx.Kind==EnemyDeathVfx.Style.Shatter ? (vfx.PieceCount>=3 ? "debris" : "whole") : vfx.PieceCount.ToString());
        IEnumerator WatchDeaths()
        {
            while(running)
            {
                foreach(var vfx in FindObjectsByType<EnemyDeathVfx>(FindObjectsSortMode.None)) deathsSeen.Add(DeathKey(vfx));
                yield return null;
            }
        }
        string ZoneSignature(SectorWorld world)
        {
            var parts=new List<string>();
            for(int i=0;i<world.Layout.Rooms.Count;i++) parts.Add(((int)world.RoomBiome(i)).ToString());
            foreach(var path in world.LandscapePaths) parts.Add(world.HeightAt(path[path.Length/2]).ToString("F3",System.Globalization.CultureInfo.InvariantCulture));
            return string.Join(",",parts);
        }

        // Run start: the weapon choice is offered, validated by the server and granted at stage I.
        IEnumerator StartingWeapon(bool solo)
        {
            Check(player.CanChooseWeaponAtStart && player.Evolution.Value==0,"a new run offers the weapon choice before any weapon");
            yield return Wait(.6f);
            Check((bool)hud.GetType().GetProperty("WeaponChoiceOpen",Hidden).GetValue(hud) && AstralHUD.CapturesInput,"the weapon choice screen is shown and holds the pointer");
            yield return Capture(mode+"-weapon-choice");
            var form=mode=="client" ? WeaponForm.Sword : WeaponForm.Twin;
            player.ChooseStartingWeapon(form);
            yield return Until(()=>player.Evolution.Value==1,10);
            Check(player.Form.Value==form && player.Evolution.Value==1 && player.Technique.Value==WeaponTechnique.Strike,"the chosen "+form+" is granted at stage I");
            player.ChooseStartingWeapon(WeaponForm.Heavy);yield return Wait(.4f);
            Check(player.Form.Value==form,"a second start choice is rejected by the server");
            yield return Wait(.2f);
            Check(!(bool)hud.GetType().GetProperty("WeaponChoiceOpen",Hidden).GetValue(hud),"the choice screen closes once the weapon is granted");
        }
        IEnumerator Rework()
        {
            var partner=RunDirector.Players.FirstOrDefault(p=>p!=player);
            if(partner) Check(partner.Form.Value==WeaponForm.Sword && partner.Evolution.Value==1,"each co-op player chose separately: the client holds a stage-I sword");
            var world=SectorWorld.Instance;
            RemoveTargets();Fixture(null);player.Recover(1);
            Vector3 home=world.SurfacePoint(world.Position(0),.1f);
            Position(player.gameObject,home);yield return Wait(.3f);
            var camera=Camera.main;
            camera.transform.position=home+new Vector3(0,5.5f,-8.5f);camera.transform.LookAt(home+Vector3.forward*5+Vector3.up*.6f);

            // Deaths: every archetype family leaves a detached, animated remnant; the network
            // object itself is gone in the same frame, so gameplay is unchanged.
            var expected=new[]{(EnemyArchetype.FlyingStar,EnemyDeathVfx.Style.Fall),(EnemyArchetype.EnergyCube,EnemyDeathVfx.Style.Shatter),
                (EnemyArchetype.InfectedWyrm,EnemyDeathVfx.Style.Unravel),(EnemyArchetype.CleanerCrab,EnemyDeathVfx.Style.Shatter),(EnemyArchetype.InfectedBeetle,EnemyDeathVfx.Style.Collapse),(EnemyArchetype.StarSlime,EnemyDeathVfx.Style.Melt)};
            for(int i=0;i<expected.Length;i++)
            {
                var (kind,style)=expected[i];
                var enemy=Spawn(kind,world.SurfacePoint(home+new Vector3((i-2.5f)*2.4f,0,6),.05f),false);
                yield return Wait(.25f);
                if(i==0) { ScreenCapture.CaptureScreenshot(Path.Combine(output,"Spawn-rift.png"));yield return null; }
                var entrance=enemy.GetComponent<EnemySpawnVfx>();
                if(i==0) Check(entrance && entrance.Hidden && enemy.Spawning,"a fresh enemy is hidden inside its entrance rift and passive");
                yield return Wait(EnemySpawnVfx.Duration);
                if(i==0) Check(!enemy.GetComponent<EnemySpawnVfx>() && !enemy.Spawning && enemy.GetComponentsInChildren<Renderer>().All(r=>!r.forceRenderingOff),"after the entrance the enemy is visible and active");
                enemy.TakeDamage(1e7f);
                Check(!enemy || !enemy.IsSpawned,"killed "+kind+" despawns in the same frame on the server");
                var remnant=FindObjectsByType<EnemyDeathVfx>(FindObjectsSortMode.None).FirstOrDefault(v=>v.Kind==style && v.Progress<.5f);
                Check(remnant && remnant.PieceCount>=(style==EnemyDeathVfx.Style.Unravel || style==EnemyDeathVfx.Style.Shatter ? 3 : 1),kind+" death plays the "+style+" animation from its own detached body");
                if(kind==EnemyArchetype.FlyingStar || kind==EnemyArchetype.InfectedWyrm) { yield return Wait(.4f);ScreenCapture.CaptureScreenshot(Path.Combine(output,"Deaths-"+kind+".png"));yield return Wait(.15f); }
            }
            yield return Wait(.45f);yield return Capture("Deaths-mid");
            // A split slime dies where its three clots are, each clot melting on its own.
            run.Phase.Value=RunPhase.Combat;
            var slime=Spawn(EnemyArchetype.StarSlime,world.SurfacePoint(home+Vector3.forward*7,.05f),true);
            yield return Wait(EnemySpawnVfx.Duration);Call(slime,"BeginSlimeSplit");
            yield return Until(()=>slime && slime.SlimeSwarm.Value.Phase==SlimeBodyPhase.Dispersed,4);
            yield return Wait(.25f);
            var clots=new[]{slime.SlimeSwarm.Value.A.Position,slime.SlimeSwarm.Value.B.Position,slime.SlimeSwarm.Value.C.Position};
            slime.TakeDamage(1e7f);
            var melt=FindObjectsByType<EnemyDeathVfx>(FindObjectsSortMode.None).FirstOrDefault(v=>v.Kind==EnemyDeathVfx.Style.Melt && v.PieceCount==3);
            Check(melt,"a split slime's death melts three separate clots, not a reunited body");
            float spread=0;for(int i=0;i<3;i++) spread=Mathf.Max(spread,Vector3.Distance(melt.PieceOrigin(i),melt.PieceOrigin((i+1)%3)));
            Check(spread>.6f && Enumerable.Range(0,3).All(i=>clots.Min(c=>Vector3.Distance(c,melt.PieceOrigin(i)))<.05f),"each dying clot starts at its authoritative clot position");
            yield return Wait(.35f);yield return Capture("Deaths-split-slime");
            Signal("HostDeaths");
            yield return Until(()=>EnemyDeathVfx.ActiveCount==0,6);
            Check(FindObjectsByType<EnemyDeathVfx>(FindObjectsSortMode.None).Length==0,"death remnants clean themselves up after the animation");
            yield return Until(()=>Signaled("ClientDeaths"),30);

            // Aim: a strafing target. The published strike point follows at a bounded speed and
            // stays attached to the player instead of jumping across the site.
            RemoveTargets();player.Recover(1);Position(player.gameObject,home);
            var cube=Spawn(EnemyArchetype.EnergyCube,world.SurfacePoint(home+Vector3.forward*7,.05f),true);
            float maxRate=0,maxJump=0,maxOffset=0,start=Time.time;int windups=0,frames=0,filled=0;double at=-1;
            var trace=new List<(float time,Vector3 point)>();
            void Measure()
            {
                // Windowed speed (>=0.2 s) is immune to frame-time jitter between scripts.
                for(int i=0;i<trace.Count;i++) for(int j=i+1;j<trace.Count;j++)
                {
                    float span=trace[j].time-trace[i].time;if(span<.2f) continue;
                    maxRate=Mathf.Max(maxRate,Vector3.Distance(trace[i].point,trace[j].point)/span);break;
                }
                trace.Clear();
            }
            while(Time.time-start<8 && cube)
            {
                float t=Time.time-start;
                Position(player.gameObject,world.SurfacePoint(home+new Vector3(Mathf.Sin(t*1.7f)*4.5f,0,Mathf.Sin(t*.6f)*1.5f),.05f));
                var s=cube.Attack.Value;
                if(s.Phase==EnemyAttackPhase.Windup)
                {
                    if(at!=s.At) { Measure();windups++; }
                    else if(trace.Count>0) maxJump=Mathf.Max(maxJump,Vector3.Distance(Flat(s.Point),trace[trace.Count-1].point));
                    at=s.At;trace.Add((Time.time,Flat(s.Point)));frames++;
                    var fill=cube.GetComponentsInChildren<MeshRenderer>().FirstOrDefault(r=>r.name=="Danger zone fill");
                    if(fill && fill.enabled && fill.GetComponent<MeshFilter>().sharedMesh.vertexCount>50) filled++;
                    if(frames==12) ScreenCapture.CaptureScreenshot(Path.Combine(output,"Enemy-attack-zone.png"));
                    maxOffset=Mathf.Max(maxOffset,Vector3.Distance(Flat(s.Point),Flat(player.transform.position)));
                }
                else { at=-1;Measure(); }
                player.Recover(1);yield return null;
            }
            Measure();
            File.AppendAllText(Path.Combine(output,"aim.csv"),"windups,frames,maxRate,maxOffset\n"+windups+","+frames+","+maxRate.ToString("F3")+","+maxOffset.ToString("F3")+"\n");
            Check(windups>0 && frames>5,"an enemy prepares real attacks against a strafing target");
            Check(filled>frames/2,"the windup draws a filled danger area draped on the ground ("+filled+"/"+frames+" frames)");
            var shocks=GameObject.Find("Enemy attack shockwaves");
            Check(shocks && shocks.GetComponent<ParticleSystem>(),"a landed enemy attack flashes its real damage radius");
            Check(maxJump<=AstralEnemy.AimSlewSpeed*.1f+.02f && maxRate<=AstralEnemy.AimSlewSpeed*1.15f,"the danger marker never jumps: it follows at most "+AstralEnemy.AimSlewSpeed+" m/s (observed "+maxRate.ToString("F2")+" m/s, largest frame step "+maxJump.ToString("F2")+" m)");
            Check(maxOffset<9.5f,"the strike point stays attached to the strafing player (max "+maxOffset.ToString("F2")+" m)");
            RemoveTargets();run.Phase.Value=RunPhase.Sanctuary;player.Recover(1);

            // Weapon feel: a real accepted attack produces the contact flash and sparks.
            run.Phase.Value=RunPhase.Combat;
            var dummy=Spawn(EnemyArchetype.InfectedBeetle,world.SurfacePoint(player.transform.position+Vector3.forward*1.6f,.05f),false);
            dummy.TrainingTarget.Value=true;dummy.Health.Value=1000;player.transform.rotation=Quaternion.identity;yield return Wait(.2f);
            float dummyHp=dummy.Health.Value;
            Call(player,"AttackServerRpc",Vector3.forward,false);
            yield return Until(()=>dummy.Health.Value<dummyHp,3);
            yield return null;
            var flashes=GameObject.Find("Combat hit flashes");var sparkSystem=GameObject.Find("Combat sparks");
            Check(flashes && sparkSystem && sparkSystem.GetComponent<ParticleSystem>().particleCount>0,"a weapon contact throws a hit flash and sparks along the blow");
            RemoveTargets();run.Phase.Value=RunPhase.Sanctuary;player.Recover(1);

            // Inventory light: the opening bloom and item halos render through the real HUD.
            Fixture("earth","anchor","lumen","pulse","shell");
            player.Inventory.Add(new InventoryItem(30,session.Catalog.Star("lumen").Spec,new Cell(-1,-1)));Publish();
            hud.SetBoardOpen(false);yield return Wait(.3f);hud.SetBoardOpen(true);Set(hud,"developmentOpen",false);
            yield return Wait(.3f);ScreenCapture.CaptureScreenshot(Path.Combine(output,"Inventory-bloom.png"));yield return Wait(.2f);
            Check((bool)hud.GetType().GetField("bloomArmed",Hidden).GetValue(hud),"opening the inventory starts the field bloom");
            var art=hud.GetType().GetField("art",Hidden).GetValue(hud);
            Check(art!=null && art.GetType().GetField("Halo").GetValue(art)!=null && art.GetType().GetField("Spikes").GetValue(art)!=null,"inventory halo and diffraction textures are generated");
            yield return Wait(1.2f);yield return Capture("Inventory-light-steady");
            hud.SetBoardOpen(false);Fixture(null);yield return Wait(.2f);

            yield return MixedFloor();
        }
        static Vector3 Flat(Vector3 v) { v.y=0;return v; }

        IEnumerator MixedFloor()
        {
            var original=run.Floor.Value;var state=original;
            state.Mode=RunMode.Endless;state.Stage=1;state.LocalFloor=1;state.Biome=BiomeId.Mycelium;
            state.Zoned=true;state.ZoneBiome=BiomeId.StarCemetery;state.ZoneAtExit=false;state.Revision=original.Revision+1;
            RemoveTargets();run.Floor.Value=state;
            yield return Until(()=>SectorWorld.Instance.WorldFloorState.Equals(state));yield return Wait(.4f);
            var world=SectorWorld.Instance;var layout=world.Layout;
            var biomes=Enumerable.Range(0,layout.Rooms.Count).Select(world.RoomBiome).ToArray();
            Check(world.MixedBiomes && biomes.Distinct().Count()>=2 && biomes[layout.Start]==BiomeId.StarCemetery && biomes[layout.End]==BiomeId.Mycelium,
                "endless floor 3 starts in the previous biome and leads into its own ("+string.Join(",",biomes)+")");
            Check(FloorBiomes.ZonesConnected(layout,biomes),"each biome zone of the floor is one contiguous region");
            var terrain=world.GetComponentsInChildren<MeshRenderer>(true).Where(r=>r.name.StartsWith("Open biome terrain")).ToArray();
            Check(terrain.Length==world.FloorBiomes.Count() && terrain.All(r=>r.sharedMaterial.shader.isSupported && r.sharedMaterial.GetFloat("_ZoneBlend")>.5f) &&
                terrain.Select(r=>Mathf.RoundToInt(r.sharedMaterial.GetFloat("_BiomeStyle"))).Distinct().Count()==terrain.Length,"each zone renders its own supported biome surface over one shared collider");
            float steepest=0;int crossings=0;
            foreach(var path in world.LandscapePaths)
            {
                if(world.BiomeAt(path[0])==world.BiomeAt(path[path.Length-1])) continue;
                crossings++;
                for(int k=1;k<path.Length;k++)
                for(int n=0;n<8;n++)
                {
                    Vector3 a=Vector3.Lerp(path[k-1],path[k],n/8f),b=Vector3.Lerp(path[k-1],path[k],(n+1)/8f);
                    float span=new Vector2(b.x-a.x,b.z-a.z).magnitude;if(span<.01f) continue;
                    steepest=Mathf.Max(steepest,Mathf.Abs(world.HeightAt(b)-world.HeightAt(a))/span);
                }
            }
            Check(crossings>0 && steepest<.9f,"relief blends smoothly across every zone border (steepest grade "+steepest.ToString("F2")+")");
            Check(GameObject.FindObjectsByType<Transform>(FindObjectsSortMode.None).Count(t=>t.name.StartsWith("Biome threshold /"))==crossings,"every zone border passage carries a threshold marker");
            // Encounters use the fauna of the site's own zone.
            int zonesFought=0;
            foreach(var zone in new[]{BiomeId.StarCemetery,BiomeId.Mycelium})
            {
                int room=Enumerable.Range(1,layout.Rooms.Count-1).FirstOrDefault(i=>biomes[i]==zone && layout.Rooms[i].Kind==RoomKind.Combat);
                if(room<=0) continue;zonesFought++;
                run.ActiveRoom.Value=room;Call(run,"StartCombat",player,RunDirector.Players);yield return Wait(.2f);
                var spawned=FindObjectsByType<AstralEnemy>(FindObjectsSortMode.None).Where(e=>e.IsSpawned).ToArray();
                Check(spawned.Length>0 && spawned.All(e=>TowerRoute.Enemies(zone).Contains(e.Spec.Archetype)),"a "+zone+" site of the mixed floor spawns only "+zone+" enemies");
                RemoveTargets();run.ActiveEncounters.Value=0;run.Remaining.Value=0;world.SyncCombatSeals();yield return Wait(.1f);
            }
            Check(zonesFought>0,"at least one zone of the mixed floor was fought in");
            File.WriteAllText(Path.Combine(output,"mixed-signature.txt"),ZoneSignature(world));
            var threshold=GameObject.FindObjectsByType<Transform>(FindObjectsSortMode.None).First(t=>t.name.StartsWith("Biome threshold /"));
            Vector3 focus=threshold.childCount>0 ? threshold.GetChild(0).position : world.Position(layout.Start);
            Position(player.gameObject,world.SurfacePoint(focus,.1f));
            Camera.main.transform.position=focus+new Vector3(0,7,-11);Camera.main.transform.LookAt(focus);
            yield return Wait(.6f);yield return Capture("Mixed-threshold");
            Vector3 middle=Vector3.zero;for(int i=0;i<layout.Rooms.Count;i++) middle+=world.Position(i);middle/=layout.Rooms.Count;
            Camera.main.transform.position=middle+new Vector3(0,120,-70);Camera.main.transform.LookAt(middle);
            yield return Capture("Mixed-overview");
            Signal("HostMixed");yield return Until(()=>Signaled("ClientMixed"),40);
            state=original;state.Revision=run.Floor.Value.Revision+1;run.Floor.Value=state;
            yield return Until(()=>SectorWorld.Instance.WorldFloorState.Equals(state));yield return Wait(.3f);
            Check(SectorWorld.Instance.MixedBiomes==original.Zoned,"the original floor keeps its own zoning");
            Position(player.gameObject,SectorWorld.Instance.SurfacePoint(SectorWorld.Instance.Position(0),.1f));
        }

        IEnumerator ClientRework()
        {
            StartCoroutine(WatchDeaths());
            yield return Until(()=>Signaled("HostDeaths"),120);
            yield return Wait(.5f);
            foreach(var key in new[]{"Fall/1","Shatter/debris","Unravel/segments","Collapse/1","Melt/3"})
                Check(deathsSeen.Contains(key),"client sees the replicated death animation "+key);
            Signal("ClientDeaths");
            yield return Until(()=>Signaled("HostMixed"),120);
            var world=SectorWorld.Instance;
            yield return Until(()=>world.MixedBiomes,10);
            Check(ZoneSignature(world)==File.ReadAllText(Path.Combine(output,"mixed-signature.txt")),"client builds the same biome zones and blended relief as the host");
            var terrain=world.GetComponentsInChildren<MeshRenderer>(true).Where(r=>r.name.StartsWith("Open biome terrain")).ToArray();
            Check(terrain.Length==world.FloorBiomes.Count(),"client renders one terrain surface per biome zone");
            Signal("ClientMixed");
        }
    }
}
#endif
