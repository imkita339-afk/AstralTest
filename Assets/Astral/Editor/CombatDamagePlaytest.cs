using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using Astral.Core;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Astral.Editor
{
    // FloorPlaytest.RunDamage starts a local host in the normal Expedition scene.
    internal static class CombatDamagePlaytest
    {
        const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
        static readonly MethodInfo attack=typeof(AstralPlayer).GetMethod("AttackServerRpc",Hidden);
        static readonly MethodInfo hint=typeof(AstralHUD).GetMethod("AttributeBonus",Hidden);

        static IEnumerator Until(Func<bool> ready,string label,float seconds=15)
        {
            double deadline=Time.realtimeSinceStartupAsDouble+seconds;
            while(!ready())
            {
                if(Time.realtimeSinceStartupAsDouble>deadline) throw new Exception("Combat damage timeout: "+label);
                yield return null;
            }
        }

        static void Same(float observed,float expected,string label)
        {
            if(Mathf.Abs(observed-expected)>.015f) throw new Exception($"{label}: observed {observed}, expected {expected}");
            Debug.Log($"DAMAGE PASS {label} = {observed:0.###}");
        }

        static InventoryItem Grant(AstralPlayer player,string id)
        {
            var catalog=AstralSession.Instance.Catalog;
            int index=Array.IndexOf(catalog.Stars,catalog.Star(id));
            if(!player.TryAdminGiveStar(index,1,-1,out string reason)) throw new Exception(reason);
            return player.Inventory.Last(i=>i.Spec.Id==id);
        }

        static void StandBehind(AstralPlayer player,AstralEnemy target)
        {
            var point=SectorWorld.Instance.SurfacePoint(target.transform.position-target.transform.forward*1.8f,.04f);
            player.TeleportOwnerClientRpc(point);
            player.Motor.ResetMotion();
            Physics.SyncTransforms();
        }

        static void CheckHint(AstralPlayer player,AttributeKind kind,float expected,string move="Удар")
        {
            var tooltip=(string)hint.Invoke(AstralSession.Instance.GetComponent<AstralHUD>(),new object[]{kind,player.Stats[kind],true});
            if(!tooltip.Contains(move+" "+expected.ToString("0.###")+" HP")) throw new Exception("Weapon tooltip disagrees with hit: "+tooltip);
            Debug.Log("DAMAGE PASS HUD "+tooltip);
        }

        static IEnumerator Ordinary(AstralPlayer player,AstralEnemy target,float expected)
        {
            StandBehind(player,target);
            float before=target.Health.Value;
            var aim=(target.transform.position-player.transform.position).normalized;
            attack.Invoke(player,new object[]{aim,false});
            yield return Until(()=>target.Health.Value<before,$"{player.Form.Value} connects, player {player.transform.position}, target {target.transform.position}, phase {RunDirector.Instance.Phase.Value}");
            float after=target.Health.Value;
            Same(before-after,expected,$"{player.Weapon.DisplayName}, G {player.Stats.Gravis}, L {player.Stats.Lux}, HP {before:0.###} -> {after:0.###}");
            var kind=player.ActiveTechnique==WeaponTechnique.Decay ? AttributeKind.Lux : AttributeKind.Gravis;
            CheckHint(player,kind,expected);
        }

        static IEnumerator Hammer(AstralPlayer player,AstralEnemy target,InventoryItem star)
        {
            if(!player.TryAdminEquipHammer(HammerBranch.Universal,out string reason)) throw new Exception(reason);
            target.Health.Value=200;
            for(int trial=0;trial<2;trial++)
            {
                player.MoveItem(star.InstanceId,0,0,trial==1);
                yield return Until(()=>player.Stats.Gravis==5+trial,"hammer Gravis");
                StandBehind(player,target);
                float before=target.Health.Value;
                player.HandleHammerButtons(true,false,false,false,(target.transform.position-player.transform.position).normalized);
                yield return Until(()=>target.Health.Value<before,"hammer contact");
                float expected=25+trial*.5f;
                Same(before-target.Health.Value,expected,$"hammer at Gravis {player.Stats.Gravis}, HP {before:0.###} -> {target.Health.Value:0.###}");
                CheckHint(player,AttributeKind.Gravis,expected);
                yield return Until(()=>player.Hammer.Value.Action==HammerAction.Idle,"hammer recovery");
            }
            var pulse=Grant(player,"pulse");
            for(int trial=0;trial<2;trial++)
            {
                if(trial==1) player.MoveItem(pulse.InstanceId,.7f,-.4f,true);
                yield return Until(()=>player.Stats.Reson==5+trial,"charged hammer Reson");
                StandBehind(player,target);
                Vector3 aim=(target.transform.position-player.transform.position).normalized;
                player.HandleHammerButtons(false,true,true,false,aim);
                yield return Until(()=>
                {
                    player.HandleHammerButtons(false,true,false,false,aim);
                    return player.HammerReady;
                },"hammer fully charged");
                float before=target.Health.Value;
                player.HandleHammerButtons(false,false,false,true,aim);
                yield return Until(()=>target.Health.Value<before,"charged ground strike connects");
                float expected=30+(player.Stats.Gravis+player.Stats.Reson)/1.5f;
                Same(before-target.Health.Value,expected,$"charged hammer at Reson {player.Stats.Reson}, HP {before:0.###} -> {target.Health.Value:0.###}");
                CheckHint(player,AttributeKind.Reson,expected,"Удар о землю");
                yield return Until(()=>player.Hammer.Value.Action==HammerAction.Idle,"charged strike recovery");
            }
            player.MoveItem(pulse.InstanceId,0,0,false);
        }

        static IEnumerator EnemyStrikes(AstralPlayer player,AstralEnemy target)
        {
            var assets=AstralSession.Instance.Catalog.Enemies;
            int slot=target.Role.Value;
            var original=assets[slot];
            var spec=Object.Instantiate(original);
            assets[slot]=spec;
            try
            {
                for(int trial=0;trial<2;trial++)
                {
                    if(trial==1)
                    {
                        spec.DamageScaling=new CombatStats(.12f,0,0,0);
                        spec.AttackStats.Gravis+=4;
                    }
                    StandBehind(player,target);
                    float before=player.Health.Value;
                    yield return Until(()=>player.Health.Value<before,"enemy attack reaches hero",25);
                    Same(before-player.Health.Value,spec.Damage*(trial==0 ? 1 : 1.3f),
                        $"{spec.Id}, attacker Gravis {spec.AttackStats.Gravis}, hero HP {before:0.###} -> {player.Health.Value:0.###}");
                    var healthText=typeof(AstralHUD).GetMethod("HealthText",BindingFlags.NonPublic|BindingFlags.Static);
                    var displayed=(string)healthText.Invoke(null,new object[]{player.Health.Value,player.MaxHealth});
                    if(displayed!=player.Health.Value.ToString("0.###")+" / "+player.MaxHealth.ToString("0.###"))
                        throw new Exception("Hero HP readout disagrees: "+displayed);
                    Debug.Log("DAMAGE PASS hero HUD "+displayed);
                }
            }
            finally { assets[slot]=original;Object.Destroy(spec); }
        }

        static InventoryItem WirePlanet(AstralPlayer player,string planet,params string[] stars)
        {
            foreach(var item in player.Inventory.Where(i=>i.OnField).ToArray()) player.MoveItem(item.InstanceId,0,0,false);
            var source=Grant(player,planet);
            player.MoveItem(source.InstanceId,0,0,true);
            var directions=new[]{Vector2.right,Vector2.left,Vector2.up,Vector2.down};
            for(int i=0;i<stars.Length;i++)
            {
                var star=Grant(player,stars[i]);
                Vector2 point=directions[i]*(source.Radius+star.Radius);
                player.MoveItem(star.InstanceId,point.x,point.y,true);
            }
            return source;
        }

        static void PlanetHint(AstralPlayer player,InventoryItem planet,float expected)
        {
            var hud=AstralSession.Instance.GetComponent<AstralHUD>();
            var label=(string)typeof(AstralHUD).GetMethod("ItemDescription",Hidden).Invoke(hud,new object[]{planet});
            if(!label.Contains(expected.ToString("0.###")+" HP.")) throw new Exception("Planet tooltip disagrees with hit: "+label);
            Debug.Log("DAMAGE PASS "+planet.Spec.Name+" HUD "+label);
        }

        static IEnumerator Planets(AstralPlayer player,AstralEnemy target)
        {
            target.Health.Value=200;
            var point=SectorWorld.Instance.SurfacePoint(target.transform.position-target.transform.forward*1.1f,.04f);
            player.TeleportOwnerClientRpc(point);
            player.Motor.ResetMotion();
            Physics.SyncTransforms();

            var mars=WirePlanet(player,"mars","anchor","anchor","pulse");
            yield return Until(()=>player.Build.ActivePlanets.Contains(mars.InstanceId),"Mars has three linked stars");
            float before=target.Health.Value;
            float expected=20+2.4f*player.Stats.Gravis;
            typeof(AstralPlayer).GetMethod("DashServerRpc",Hidden).Invoke(player,new object[]{Vector3.forward,Vector3.forward});
            yield return Until(()=>target.Health.Value<before,"Mars dash spears connect");
            Same(before-target.Health.Value,expected,$"Mars at Gravis {player.Stats.Gravis}, HP {before:0.###} -> {target.Health.Value:0.###}");
            PlanetHint(player,mars,expected);

            var earth=WirePlanet(player,"earth","anchor","lumen","pulse","shell");
            yield return Until(()=>player.Build.ActivePlanets.Contains(earth.InstanceId),"Earth has four linked stars");
            float initialTotum=player.Stats.Totum;
            for(int trial=0;trial<2;trial++)
            {
                if(trial==1)
                {
                    player.MoveItem(Grant(player,"shell").InstanceId,.72f,.72f,true);
                    yield return Until(()=>Mathf.Approximately(player.Stats.Totum,initialTotum+1),"independent Totum star");
                }
                var stats=player.Stats;
                expected=(stats.Gravis+stats.Reson+stats.Totum+stats.Lux)/2.3f;
                before=target.Health.Value;
                yield return Until(()=>target.Health.Value<before,"Earth missile connects");
                Same(before-target.Health.Value,expected,$"Earth missile at Totum {stats.Totum}, HP {before:0.###} -> {target.Health.Value:0.###}");
                PlanetHint(player,earth,expected);
            }
        }

        public static IEnumerator Exercise()
        {
            var run=RunDirector.Instance;
            var player=AstralPlayer.Local;
            var world=SectorWorld.Instance;
            run.BeginRun(71334,0);
            yield return Until(()=>run.Phase.Value==RunPhase.Sanctuary,"start room");
            int room=Enumerable.Range(1,world.Layout.Rooms.Count-1).First(i=>i!=world.Layout.End && i!=world.Layout.Treasure && world.Layout.CanEnter(i,run.ClearedRooms.Value));
            player.TeleportOwnerClientRpc(world.SurfacePoint(world.Position(room),.05f));
            yield return Until(()=>run.Phase.Value==RunPhase.Combat,"enter ordinary encounter");
            var enemies=Object.FindObjectsByType<AstralEnemy>(FindObjectsSortMode.None).Where(e=>e.IsSpawned).ToArray();
            var target=enemies.Where(e=>e.Spec.Archetype!=EnemyArchetype.StarSlime).OrderByDescending(e=>e.Health.Value).First();
            foreach(var other in enemies) if(other!=target) other.TrainingTarget.Value=true;
            yield return EnemyStrikes(player,target);
            target.TrainingTarget.Value=true;
            target.CancelAttack();
            // A cube can be frozen mid-jump. Start the ground-weapon trials with its feet on the floor.
            var body=target.GetComponent<CharacterController>();
            body.enabled=false;
            target.transform.position=world.SurfacePoint(target.transform.position,.03f);
            body.enabled=true;
            Physics.SyncTransforms();
            yield return Ordinary(player,target,player.Weapon.Damage*1.6f);

            var star=Grant(player,"anchor");
            player.MoveItem(star.InstanceId,0,0,true);
            yield return Until(()=>player.Stats.Gravis==6,"Gravis star contributes");
            float ready=Time.time+player.Weapon.Interval;
            yield return Until(()=>Time.time>=ready,"next attack");
            yield return Ordinary(player,target,player.Weapon.Damage*1.72f);

            yield return Hammer(player,target,star);
            var lux=Grant(player,"lumen");
            player.Form.Value=WeaponForm.Twin;
            player.Evolution.Value=2;
            player.Technique.Value=WeaponTechnique.Decay;
            target.Health.Value=200;
            ready=Time.time+1;
            yield return Until(()=>Time.time>=ready,"decay technique ready");
            yield return Ordinary(player,target,player.Weapon.Damage*1.6f*.65f);
            float afterContact=target.Health.Value;
            player.MoveItem(lux.InstanceId,.65f,0,true);
            yield return Until(()=>player.Stats.Lux==6,"Lux star contributes");
            float expired=Time.time+CombatDamage.DecayDuration+.15f;
            yield return Until(()=>Time.time>=expired,"eight decay ticks");
            Same(afterContact-target.Health.Value,24,"eight 3 HP ticks keep the caster's original Lux 5");
            yield return Ordinary(player,target,player.Weapon.Damage*1.72f*.65f);
            afterContact=target.Health.Value;
            yield return Until(()=>target.Health.Value<afterContact,"next stack's first tick");
            Same(afterContact-target.Health.Value,3.225f,"new stack at Lux 6");
            expired=Time.time+CombatDamage.DecayDuration;
            yield return Until(()=>Time.time>=expired,"finish decay before planet trials");
            yield return Planets(player,target);
            float beforeFall=player.Health.Value;
            var position=player.transform.position;
            player.TeleportOwnerClientRpc(new Vector3(position.x,-25,position.z));
            yield return Until(()=>player.Health.Value<beforeFall && player.transform.position.y>-22,"void returns hero to safety");
            Same(beforeFall-player.Health.Value,player.MaxHealth*25f/120f,$"void at Totum {player.Stats.Totum}, hero HP {beforeFall:0.###} -> {player.Health.Value:0.###}");
        }
    }
}
