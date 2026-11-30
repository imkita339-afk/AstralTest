using System.Collections.Generic;
using System.Linq;
using Astral.Core;
using Unity.Netcode;
using UnityEngine;

namespace Astral
{
    public sealed partial class AstralPlayer
    {
        sealed class MarsCast
        {
            public int Token,Item,Sector;
            public float At;
            public Vector3 Point;
            public PlanetSpec Spec;
        }
        readonly List<MarsCast> pendingMars=new List<MarsCast>();
        readonly Dictionary<int,MarsSpearEffect> marsVisuals=new Dictionary<int,MarsSpearEffect>();
        int nextMarsToken;
        public void CancelFloorEffects()
        {
            CancelHammerCombat();
            ResetSwordCombat();
            ResetPlanetEffects();
            if(IsServer) { AdminInvulnerable.Value=false;AdminHammerGravis.Value=0; }
            pendingMars.Clear();
            CancelMarsClientRpc();
        }
        [ClientRpc] void CancelMarsClientRpc()
        {
            foreach(var effect in marsVisuals.Values) if(effect) Destroy(effect.gameObject);
            marsVisuals.Clear();
        }
        void QueueMars()
        {
            if(!Physics.Raycast(transform.position+Vector3.up*.3f,Vector3.down,out var hit,20,~(1<<2),QueryTriggerInteraction.Ignore) || hit.normal.y<.6f) return;
            foreach(var item in Inventory.Where(i=>i.Spec.Id=="mars" && Build.ActivePlanets.Contains(i.InstanceId)))
            {
                var spec=item.Spec.Planet;int token=++nextMarsToken;
                pendingMars.Add(new MarsCast{Token=token,Item=item.InstanceId,Sector=RunDirector.Instance.Sector.Value,At=Time.time+spec.Delay,Point=hit.point,Spec=spec});
                MarsPrepareClientRpc(token,item.InstanceId,hit.point,spec.AreaRadius,spec.Delay,spec.Spears);
            }
        }
        void TickMars()
        {
            for(int i=pendingMars.Count-1;i>=0;i--)
            {
                var cast=pendingMars[i];
                bool valid=Health.Value>0 && RunDirector.Instance.Sector.Value==cast.Sector && Build.ActivePlanets.Contains(cast.Item);
                if(!valid) { MarsResolveClientRpc(cast.Token,false);pendingMars.RemoveAt(i);continue; }
                if(Time.time<cast.At) continue;
                float damage=CombatDamage.Mars(cast.Spec.Damage).Evaluate(Stats);
                foreach(var enemy in AstralEnemy.Snapshot)
                {
                    if(enemy.IsSpawned && enemy.Health.Value>0 && enemy.HasDistributedBody)
                    {
                        if(!TryDistributedPlanetArea(enemy,cast.Point,cast.Spec.AreaRadius,.3f,out var contact)) continue;
                        enemy.TakeDamage(damage,this,DamageSource.ForItem("mars"));
                        PlanetCueClientRpc((byte)PlanetVfxIdentity.Mars,contact,.45f,false);
                        if(enemy) enemy.ApplySlow(cast.Spec.Slow,cast.Spec.SlowDuration);
                        continue; // One logical enemy is struck once, even when several clots overlap.
                    }
                    if(!enemy.IsSpawned || enemy.Health.Value<=0 || Mathf.Abs(enemy.transform.position.y-cast.Point.y)>3) continue;
                    Vector3 delta=enemy.transform.position-cast.Point;delta.y=0;
                    if(delta.sqrMagnitude>cast.Spec.AreaRadius*cast.Spec.AreaRadius || Physics.Linecast(cast.Point+Vector3.up*.3f,enemy.transform.position+Vector3.up*.7f,~(1<<2),QueryTriggerInteraction.Ignore)) continue;
                    enemy.TakeDamage(damage,this,DamageSource.ForItem("mars"));
                    PlanetCueClientRpc((byte)PlanetVfxIdentity.Mars,enemy.CombatCenter,.45f,false);
                    if(enemy) enemy.ApplySlow(cast.Spec.Slow,cast.Spec.SlowDuration);
                }
                MarsResolveClientRpc(cast.Token,true);pendingMars.RemoveAt(i);
            }
        }
        [ClientRpc] void MarsPrepareClientRpc(int token,int item,Vector3 point,float radius,float delay,int spears)
        {
            marsVisuals[token]=MarsSpearEffect.Create(point,radius,delay,spears,IsOwner ? 1 : Catalog.FriendlyEffectOpacity,this,item);
        }
        [ClientRpc] void MarsResolveClientRpc(int token,bool erupt)
        {
            if(marsVisuals.TryGetValue(token,out var effect) && effect) effect.Resolve(erupt);
            marsVisuals.Remove(token);
        }
    }
}
