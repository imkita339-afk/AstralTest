#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.IO;
using System.Linq;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    internal sealed partial class HudVerification
    {
        bool damageReview;
        float Impact(AstralPlayer actor) => actor.IncomingDamage.Impact(Time.unscaledTime);
        float Trail(AstralPlayer actor) => actor.IncomingDamage.TrailHealth(actor.Health.Value,Time.unscaledTime);
        string Marker(string name) => Path.Combine(shared,name+".ready");

        void DamageCheck(bool condition,string description)
        {
            Check(condition,description);
            File.AppendAllText(Path.Combine(output,"verification.txt"),"PASS "+description+Environment.NewLine);
        }
        IEnumerator AwaitDamageStep(Func<bool> ready,string label)
        {
            float end=Time.realtimeSinceStartup+60;
            while(!ready())
            {
                if(Time.realtimeSinceStartup>end) Check(false,"Timed out waiting for "+label);
                yield return null;
            }
        }
        void ReducedForPlaytest(bool reduced)
        {
            // Exercise the setting without saving it over the user's preference.
            typeof(AstralSession).GetProperty(nameof(AstralSession.ReducedEffects)).SetValue(AstralSession.Instance,reduced);
        }
        Material CloudMaterial()
        {
            var art=Get<CosmicUI>(AstralSession.Instance.GetComponent<AstralHUD>(),"art");
            return art==null ? null : Get<Material>(art,"livingMaterial");
        }
        Vector4 CloudHit() => CloudMaterial().GetVector("_HealthHit");
        Vector4 EdgeHit() => Get<Material>(Camera.main.GetComponent<AstralPostProcessing>(),"material").GetVector("_DamageEdge");

        static bool HeroShowsHit(AstralPlayer actor)
        {
            var visual=actor.GetComponentInChildren<NebulaHeroVisual>();
            var block=new MaterialPropertyBlock();
            visual.LivingCore.GetComponent<Renderer>().GetPropertyBlock(block);
            return block.GetColor("_NebulaColor").r>Get<Color>(visual,"currentNebula").r+.025f;
        }
        static float Recoil(AstralPlayer actor)
        {
            var pose=actor.GetComponentInChildren<NebulaHeroVisual>().transform.Find("Nebula silhouette").localPosition;
            return new Vector2(pose.x,pose.z).magnitude;
        }

        // Stage proximity and timing. Prepare and Execute still use the enemy's normal
        // locked attack, terrain/visibility checks, defenses and authoritative damage.
        AstralEnemy SpawnSlime(Vector3 point)
        {
            var session=AstralSession.Instance;
            var enemy=Instantiate(session.EnemyPrefab,SectorWorld.Instance.SurfacePoint(point),Quaternion.identity).GetComponent<AstralEnemy>();
            enemy.RoleIndex=Array.FindIndex(session.Catalog.Enemies,s=>s.Archetype==EnemyArchetype.StarSlime);
            enemy.HomeZoneIndex=0;enemy.NetworkObject.Spawn();enemy.TrainingTarget.Value=true;
            return enemy;
        }
        void Windup(AstralEnemy enemy,AstralPlayer target)
        {
            enemy.SendMessage("Prepare",target);
            if(enemy.Attack.Value.Phase!=EnemyAttackPhase.Windup) Check(false,"The enemy did not lock a strike");
        }
        void Pulse(AstralEnemy enemy,AstralPlayer target)
        {
            Windup(enemy,target);
            enemy.SendMessage("Execute");
        }

        IEnumerator ReviewIncomingDamage()
        {
            ReducedForPlaytest(false);
            yield return AwaitDamageStep(()=>CloudMaterial()!=null,"first rendered gameplay HUD");
            if(coop) yield return ReviewPeerDamage();
            else yield return ReviewSoloDamage();
            File.AppendAllText(Path.Combine(output,"verification.txt"),checks+" checks passed"+Environment.NewLine);
            Application.Quit(0);
        }

        IEnumerator ReviewSoloDamage()
        {
            var run=RunDirector.Instance;
            var world=SectorWorld.Instance;
            int room=Enumerable.Range(1,world.Layout.Rooms.Count-1).First(i=>world.Layout.Rooms[i].Kind==RoomKind.Combat);
            player.TeleportOwnerClientRpc(world.FindOpenPoint(room,world.Position(room)+Vector3.back*4,.6f)+Vector3.up*.1f);
            yield return AwaitDamageStep(()=>run.Phase.Value==RunPhase.Combat && FindObjectsByType<AstralEnemy>(FindObjectsSortMode.None).Any(e=>e.Telegraph.Value),"ordinary encounter windup");
            DamageCheck(player.Health.Value==player.MaxHealth && Impact(player)==0,"The encounter's first telegraph precedes any hurt signal");
            yield return Capture("Windup.png");
            yield return AwaitDamageStep(()=>player.Health.Value<player.MaxHealth && Impact(player)>0,"first hit from the live enemy pack");
            yield return new WaitForEndOfFrame();
            DamageCheck(!AstralHUD.CapturesInput && HeroShowsHit(player) && CloudHit().x>0 && EdgeHit().z>0,
                $"Ordinary expedition hit reaches the rendered hero, HP cloud and screen edge at {player.Health.Value:0.##}/{player.MaxHealth}");
            yield return Capture("Hit.png");

            run.BeginRun(71334,0);player.Recover(1);
            yield return AwaitDamageStep(()=>run.Phase.Value==RunPhase.Sanctuary && player.Motor.Grounded && Impact(player)==0,"fresh starting room");
            int item=Array.FindIndex(AstralSession.Instance.Catalog.Stars,s=>s.Spec.Id=="shell");
            DamageCheck(player.TryAdminGiveStar(item,1,-1,out _),"Totum test star obtained in the ordinary inventory");
            int id=player.Inventory.Last().InstanceId;
            player.MoveItem(id,0,0,true);player.Recover(1);float raised=player.Health.Value;
            player.MoveItem(id,0,0,false);
            DamageCheck(raised>player.Health.Value && Impact(player)==0 && Trail(player)==player.Health.Value,"Removing Totum lowers the cap without creating a damage reaction");
            Vector3 standing=player.transform.position;
            var slime=SpawnSlime(standing+Vector3.right*2);
            Windup(slime,player);
            Vector3 locked=slime.Attack.Value.Point;
            Vector3 escape=world.FindOpenPoint(0,standing+Vector3.left*8,.6f);
            player.TeleportOwnerClientRpc(escape+Vector3.up*.1f);
            float beforeMiss=player.Health.Value;
            slime.SendMessage("Execute");
            DamageCheck(Vector3.ProjectOnPlane(player.transform.position-locked,Vector3.up).magnitude>slime.Spec.AreaRadius+.38f &&
                player.Health.Value==beforeMiss && Impact(player)==0,"Leaving a locked area before execution preserves HP and creates no hit");
            player.TeleportOwnerClientRpc(standing);
            float full=player.Health.Value;
            player.SendMessage("GuardServerRpc");Pulse(slime,player);
            DamageCheck(player.Health.Value==full && Impact(player)==0,"A successful parry preserves HP and leaves the hurt signal idle");
            yield return new WaitForSeconds(.32f);
            Pulse(slime,player);
            float guarded=player.Health.Value, chip=full-guarded;
            DamageCheck(Mathf.Abs(chip-slime.Spec.Damage*(1-player.Weapon.BlockReduction))<.01f && Mathf.Approximately(Trail(player),full),
                $"Partial block presents exactly {chip:0.##} HP lost");
            float chipStrength=Impact(player);
            while(player.Health.Value-2*slime.Spec.Damage>full*.25f)
            {
                yield return new WaitForSeconds(.95f);
                float hp=player.Health.Value;
                Pulse(slime,player);
                Check(player.Health.Value<hp,"Strike setting up critical health actually lands");
            }
            float beforeBurst=player.Health.Value;
            yield return new WaitForSeconds(1);
            ReducedForPlaytest(true);
            Pulse(slime,player);float first=player.Health.Value;
            Pulse(slime,player);float last=player.Health.Value;
            DamageCheck(beforeBurst>first && first>last && Mathf.Approximately(Trail(player),beforeBurst) && Impact(player)>chipStrength,
                $"Two same-frame hits preserve the combined loss {beforeBurst:0.##} -> {first:0.##} -> {last:0.##}");
            yield return new WaitForEndOfFrame();
            DamageCheck(last>0 && last<=full*.25f && HeroShowsHit(player) && Recoil(player)==0 && CloudHit().x>0 && CloudHit().z>0 && EdgeHit()==Vector4.zero,
                "Reduced effects retain the hurt tint and critical HP cloud with no recoil or screen-edge effect");
            yield return Capture("Reduced-critical.png");
            yield return new WaitForSeconds(1);
            DamageCheck(Impact(player)==0 && Trail(player)==last,"A rapid series settles at actual health");
            player.Recover(1);
            DamageCheck(player.Health.Value==full && Impact(player)==0 && Trail(player)==full,"Healing does not retrigger the hit");
            slime.NetworkObject.Despawn();
        }

        IEnumerator ReviewPeerDamage()
        {
            if(!client) File.WriteAllText(Marker("host-listening"),"ok");
            yield return AwaitDamageStep(()=>RunDirector.Players.Length==2,"two player processes");
            var other=RunDirector.Players.First(p=>p!=player);
            if(client)
            {
                File.WriteAllText(Marker("observer"),"ok");
                yield return AwaitDamageStep(()=>other.Health.Value<other.MaxHealth && Impact(other)>0,"host hero hit");
                yield return new WaitForEndOfFrame();
                DamageCheck(HeroShowsHit(other) && Recoil(other)>0 && player.Health.Value==player.MaxHealth && !HeroShowsHit(player) && CloudHit().x==0 && EdgeHit().z==0,
                    "Client sees the host's hurt hero while its own rendered HUD and screen edge stay idle");
                yield return Capture("Ally-hit.png");
                yield return AwaitDamageStep(()=>Trail(other)==other.Health.Value,"client's view of the previous host strike to settle");
                File.WriteAllText(Marker("host-seen"),"ok");
                float pairLoss=2*AstralSession.Instance.Catalog.Enemies.First(s=>s.Archetype==EnemyArchetype.StarSlime).Damage;
                yield return AwaitDamageStep(()=>player.Health.Value<=player.MaxHealth-pairLoss+.01f && Impact(player)>0,"two hits to the client");
                DamageCheck(Mathf.Approximately(Trail(player),player.MaxHealth),"Client receives both hit events even when HP replicates in a single tick");
                yield return new WaitForEndOfFrame();
                var cloud=CloudHit();var edge=EdgeHit();
                DamageCheck(cloud.x>0 && edge.z>0 && Impact(other)==0 && HeroShowsHit(player),
                    $"Client's own hit at {player.Health.Value:0.##}/{player.MaxHealth} HP, cloud={cloud.x:F3}, edge={edge.z:F3}, other={Impact(other):F3}, captured={AstralHUD.CapturesInput}");
                yield return Capture("Own-hit.png");
                File.WriteAllText(Marker("client-seen"),"ok");
                yield break;
            }
            var world=SectorWorld.Instance;Vector3 center=world.Position(0);
            Vector3 hostAt=world.FindOpenPoint(0,center+Vector3.forward*4,.6f),clientAt=world.FindOpenPoint(0,center+Vector3.back*4,.6f);
            player.TeleportOwnerClientRpc(hostAt+Vector3.up*.1f);other.TeleportOwnerClientRpc(clientAt+Vector3.up*.1f);
            yield return AwaitDamageStep(()=>File.Exists(Marker("observer")) && Vector3.Distance(other.transform.position,clientAt)<.55f && player.Motor.Grounded,"separate positions and client listener");
            var attacker=SpawnSlime(player.transform.position+Vector3.right*2);
            Pulse(attacker,player);attacker.NetworkObject.Despawn();
            DamageCheck(Impact(player)>0 && other.Health.Value==other.MaxHealth,"Only the host lost HP to the host-side strike");
            yield return AwaitDamageStep(()=>File.Exists(Marker("host-seen")) && Trail(player)==player.Health.Value,"remote observation of the host");
            attacker=SpawnSlime(other.transform.position+Vector3.right*2);
            Pulse(attacker,other);Pulse(attacker,other);
            yield return new WaitForEndOfFrame();
            DamageCheck(Impact(other)>0 && CloudHit().x==0 && EdgeHit().z==0,"Client-only damage leaves the host's rendered HUD and screen edge idle");
            yield return AwaitDamageStep(()=>File.Exists(Marker("client-seen")),"remote HUD capture");
            attacker.NetworkObject.Despawn();
        }
    }
}
#endif
