using System.Collections.Generic;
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
            // The second strike lands where the dash ends: its point is taken once the dash is over.
            public float PlaceAt=-1;
            public Vector3 Point;
            public PlanetSpec Spec;
            public HashSet<ulong> Struck;
        }
        readonly List<MarsCast> pendingMars=new List<MarsCast>();
        readonly Dictionary<int,MarsSpearEffect> marsVisuals=new Dictionary<int,MarsSpearEffect>();
        int nextMarsToken;
        public void CancelFloorEffects()
        {
            CancelHammerCombat();
            ResetSwordCombat();
            ResetImprint();
            ResetPlanetEffects();
            if(IsServer) { AdminInvulnerable.Value=false;AdminHammerGravis.Value=0;ClearChaseMarks(); }
            pendingMars.Clear();
            CancelMarsClientRpc();
        }
        [ClientRpc] void CancelMarsClientRpc()
        {
            foreach(var effect in marsVisuals.Values) if(effect) Destroy(effect.gameObject);
            marsVisuals.Clear();
        }
        // Mars: spears rise where the dash starts and where it ends.
        void QueueMars()
        {
            if(!BattleInProgress) return;
            SyncBattlePlanets();
            bool start=Physics.Raycast(transform.position+Vector3.up*.3f,Vector3.down,out var hit,20,~(1<<2),QueryTriggerInteraction.Ignore) && hit.normal.y>=.6f;
            float dash=(Catalog.Movement ? Catalog.Movement.DashDuration : .18f)+.12f;
            foreach(var planet in activeBattlePlanets)
            {
                if(planet.Kind!=PlanetKind.Mars) continue;
                var item=planet.Item;
                var spec=item.Spec.Planet;
                float delay=Mathf.Max(.6f,1.15f-.03f*Stats.Reson);
                var struck=new HashSet<ulong>();
                if(start)
                {
                    int token=++nextMarsToken;
                    pendingMars.Add(new MarsCast{Token=token,Item=item.InstanceId,Sector=RunDirector.Instance.Sector.Value,
                        At=Time.time+delay,Point=hit.point,Spec=spec,Struck=struck});
                    MarsPrepareClientRpc(token,item.InstanceId,hit.point,spec.AreaRadius,delay,spec.Spears);
                }
                pendingMars.Add(new MarsCast{Token=++nextMarsToken,Item=item.InstanceId,Sector=RunDirector.Instance.Sector.Value,
                    PlaceAt=Time.time+dash,At=Time.time+dash+delay,Point=transform.position,Spec=spec,Struck=struck});
            }
        }
        // The end of the dash: mark the ground there, or drop the strike when the hero is in the air or off the ground.
        bool PlaceMarsEnd(MarsCast cast)
        {
            cast.PlaceAt=-1;
            if(!Physics.Raycast(transform.position+Vector3.up*.3f,Vector3.down,out var hit,20,~(1<<2),QueryTriggerInteraction.Ignore) || hit.normal.y<.6f) return false;
            // Too close to the start: one strike there already covers it.
            foreach(var other in pendingMars)
                if(other!=cast && other.Struck==cast.Struck && other.PlaceAt<0 && Vector3.Distance(other.Point,hit.point)<cast.Spec.AreaRadius*.55f) return false;
            cast.Point=hit.point;
            MarsPrepareClientRpc(cast.Token,cast.Item,hit.point,cast.Spec.AreaRadius,Mathf.Max(.05f,cast.At-Time.time),cast.Spec.Spears);
            return true;
        }
        void TickMars()
        {
            for(int i=pendingMars.Count-1;i>=0;i--)
            {
                var cast=pendingMars[i];
                var state=ActivePlanet(cast.Item);
                bool valid=state!=null && Health.Value>0 && RunDirector.Instance.Sector.Value==cast.Sector;
                if(!valid) { MarsResolveClientRpc(cast.Token,false);pendingMars.RemoveAt(i);continue; }
                if(cast.PlaceAt>=0)
                {
                    if(Time.time<cast.PlaceAt) continue;
                    if(!PlaceMarsEnd(cast)) { pendingMars.RemoveAt(i);continue; }
                }
                if(Time.time<cast.At) continue;
                foreach(var enemy in AstralEnemy.Snapshot)
                {
                    if(!CoversEnemy(cast.Point,cast.Spec.AreaRadius,enemy,out var contact) || !cast.Struck.Add(enemy.NetworkObjectId)) continue;
                    if(PlanetStrike(state,enemy)>0) PlanetCueClientRpc((byte)PlanetVfxIdentity.Mars,contact,.45f,false);
                    if(PlanetAlive(enemy)) enemy.ApplyPlanetSlow(this,cast.Item,planetEpoch,PlanetSlow(cast.Item,cast.Spec.Slow),cast.Spec.SlowDuration);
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
