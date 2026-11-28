using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using Astral.Core;
using Unity.Netcode;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Astral.Editor
{
    internal static class TowerAttackPlaytest
    {
        static void Check(bool value,string text)
        { if(!value) throw new Exception(text);Debug.Log("ATTACK PASS: "+text); }
        static IEnumerator Wait(float seconds)
        { double until=Time.realtimeSinceStartupAsDouble+seconds;while(Time.realtimeSinceStartupAsDouble<until) yield return null; }
        public static IEnumerator Exercise()
        {
            var run=RunDirector.Instance;var player=AstralPlayer.Local;var session=AstralSession.Instance;
            run.BeginRun(71334,0);run.enabled=false;run.Phase.Value=RunPhase.Combat;
            yield return null;yield return null;yield return null;
            // FloorPlaytest replenishes health each tick; compare attacks with an explicit damage probe below.
            foreach(var spec in session.Catalog.Enemies.Where(e=>e.Archetype!=EnemyArchetype.Legacy))
            {
                player.TeleportOwnerClientRpc(new Vector3(0,.1f,spec.Archetype==EnemyArchetype.CleanerCrab ? 1.8f : 3));
                var go=Object.Instantiate(session.EnemyPrefab,new Vector3(0,.1f,0),Quaternion.identity);
                var enemy=go.GetComponent<AstralEnemy>();enemy.RoleIndex=Array.IndexOf(session.Catalog.Enemies,spec);go.GetComponent<NetworkObject>().Spawn();
                enemy.SendMessage("Prepare",player);
                yield return Wait(.1f);
                Check(enemy.Attack.Value.Phase==EnemyAttackPhase.Windup,spec.Id+" acquires a target and starts windup");
                double cutoff=enemy.Attack.Value.At-AstralEnemy.AimLockLead;
                while(session.Manager.ServerTime.Time<cutoff) yield return null;
                var locked=enemy.Attack.Value;
                player.TeleportOwnerClientRpc(new Vector3(-4,.1f,4));yield return null;
                Check(enemy.Attack.Value.Point==locked.Point && enemy.Attack.Value.Direction==locked.Direction,spec.Id+" locks its warning before execution");
                double executionDeadline=Time.realtimeSinceStartupAsDouble+8;
                while(enemy.Attack.Value.Phase!=EnemyAttackPhase.Recovery)
                { if(Time.realtimeSinceStartupAsDouble>executionDeadline) throw new Exception(spec.Id+" execution timed out");yield return null; }
                enemy.enabled=false;
                Check(enemy.Attack.Value.Phase!=EnemyAttackPhase.Executing,spec.Id+" execution terminates");
                enemy.CancelAttack();Check(!enemy.Telegraph.Value && enemy.Attack.Value.Phase==EnemyAttackPhase.Hunting,spec.Id+" cancellation removes pending danger");
                enemy.enabled=false;
                var cc=enemy.GetComponent<CharacterController>();cc.enabled=false;enemy.transform.position=new Vector3(0,.1f,0);cc.enabled=true;
                player.TeleportOwnerClientRpc(new Vector3(0,.1f,1.8f));yield return null;
                float damage=0;int hits=0;
                NetworkVariable<float>.OnValueChangedDelegate probe=(oldValue,newValue)=>{ if(newValue<oldValue) { damage+=oldValue-newValue;hits++; } };
                player.Health.OnValueChanged+=probe;
                enemy.SendMessage("Prepare",player);enemy.enabled=true;
                double deadline=Time.realtimeSinceStartupAsDouble+8;
                while(enemy.Attack.Value.Phase!=EnemyAttackPhase.Recovery)
                { if(Time.realtimeSinceStartupAsDouble>deadline) throw new Exception(spec.Id+" damage trial timed out");yield return null; }
                enemy.enabled=false;yield return null;
                player.Health.OnValueChanged-=probe;
                int expectedHits=spec.Archetype==EnemyArchetype.DrillWorm || spec.Archetype==EnemyArchetype.FlyingStar ? 3 : 1;
                Check(hits==expectedHits && Mathf.Abs(damage-expectedHits*enemy.AttackDamage)<.05f,
                    spec.Id+" deals one authoritative hit per strike");
                enemy.TakeDamage(100000);yield return null;
            }
            // Verify radius-aware routing around a real solid island and collision-limited targets.
            var obstacle=GameObject.CreatePrimitive(PrimitiveType.Cube);obstacle.transform.position=new Vector3(0,1.5f,4);obstacle.transform.localScale=new Vector3(3,3,2);Physics.SyncTransforms();
            Vector3 from=new Vector3(0,0,0),target=new Vector3(0,0,8);
            Vector3 reachable=SectorWorld.Instance.ReachablePoint(from,target,1.2f);
            Check(reachable.z<2,"large cube jump and charge destination stops before obstacle");
            Vector3 route=SectorWorld.Instance.Route(from,target,1.2f);
            Check(Mathf.Abs(route.x)>0,"navigation supplies a detour around central solids");
            var laserSpec=session.Catalog.Enemies.First(e=>e.Archetype==EnemyArchetype.FlyingStar);
            var laserObject=Object.Instantiate(session.EnemyPrefab,Vector3.zero,Quaternion.identity);
            var laser=laserObject.GetComponent<AstralEnemy>();laser.RoleIndex=Array.IndexOf(session.Catalog.Enemies,laserSpec);laserObject.GetComponent<NetworkObject>().Spawn();
            laser.enabled=false;player.TeleportOwnerClientRpc(target+Vector3.up*.1f);yield return null;
            float blockedDamage=0;
            NetworkVariable<float>.OnValueChangedDelegate wallProbe=(oldValue,newValue)=>{ if(newValue<oldValue) blockedDamage+=oldValue-newValue; };
            player.Health.OnValueChanged+=wallProbe;
            laser.Attack.Value=new EnemyAttackState{Phase=EnemyAttackPhase.Windup,Origin=laser.CombatCenter,Point=target+Vector3.up*.9f,Direction=Vector3.forward,At=session.Manager.ServerTime.Time-.1};
            laser.enabled=true;yield return Wait(.15f);laser.enabled=false;
            player.Health.OnValueChanged-=wallProbe;
            Check(blockedDamage==0,"solid geometry blocks actual laser damage");
            laser.TakeDamage(100000);
            Object.Destroy(obstacle);yield return null;
            var slimeSpec=session.Catalog.Enemies.First(e=>e.Archetype==EnemyArchetype.StarSlime);
            var slimeObject=Object.Instantiate(session.EnemyPrefab,Vector3.zero,Quaternion.identity);
            var slime=slimeObject.GetComponent<AstralEnemy>();slime.RoleIndex=Array.IndexOf(session.Catalog.Enemies,slimeSpec);slimeObject.GetComponent<NetworkObject>().Spawn();
            slime.enabled=false;player.TeleportOwnerClientRpc(new Vector3(0,3.5f,1.8f));yield return null;
            float aerialDamage=0;
            NetworkVariable<float>.OnValueChangedDelegate airProbe=(oldValue,newValue)=>{ if(newValue<oldValue) aerialDamage+=oldValue-newValue; };
            player.Health.OnValueChanged+=airProbe;
            slime.Attack.Value=new EnemyAttackState{Phase=EnemyAttackPhase.Windup,Origin=Vector3.zero,Point=Vector3.zero,Direction=Vector3.forward,At=session.Manager.ServerTime.Time-.1};
            slime.enabled=true;yield return Wait(.12f);slime.enabled=false;player.Health.OnValueChanged-=airProbe;
            Check(aerialDamage==0,"ground area attacks respect player jump height");
            slime.TakeDamage(100000);
            yield return OpenTacticsPlaytest.Exercise();
            run.enabled=true;run.BeginRun(71334,0);
        }
    }
}
