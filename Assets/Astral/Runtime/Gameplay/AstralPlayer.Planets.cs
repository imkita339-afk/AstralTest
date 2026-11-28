using System.Collections.Generic;
using System.Linq;
using Astral.Core;
using Unity.Netcode;
using UnityEngine;

namespace Astral
{
    public sealed partial class AstralPlayer
    {
        // Only the server writes these. The local motor and late-joining clients read them.
        public readonly NetworkVariable<float> MercuryMoveBonus=new NetworkVariable<float>();
        public readonly NetworkVariable<bool> VenusAuraActive=new NetworkVariable<bool>();
        public readonly NetworkVariable<byte> NeptuneReadiness=new NetworkVariable<byte>();
        public float PlanetMoveMultiplier => 1+MercuryMoveBonus.Value;

        sealed class PlanetCycle
        {
            public string Id;
            public float ReadyAt,ActivatedAt;
            public int Hits;
        }
        sealed class EarthMissile
        {
            public int Token,Item,Epoch;
            public AstralEnemy Target;
            public Vector3 Position,Velocity,PreviousTarget;
            public float Damage,ExpiresAt,Gravity,SimulatedAt,NextSnapshotAt;
            public int TargetBody=-1;
            public uint BodyGeneration;
            public bool Distributed;
            public readonly Vector3[] PreviousBodies=new Vector3[AstralEnemy.SlimeClotCount],CurrentBodies=new Vector3[AstralEnemy.SlimeClotCount];
        }
        sealed class PlutoCloud
        {
            public int Item,Epoch;
            public Vector3 Point;
            public float BornAt,ExpiresAt;
        }
        sealed class PhobosDash
        {
            public int Item,Epoch;
            public float At;
        }
        readonly Dictionary<int,PlanetCycle> planetCycles=new Dictionary<int,PlanetCycle>();
        readonly List<EarthMissile> earthMissiles=new List<EarthMissile>();
        readonly List<PlutoCloud> plutoClouds=new List<PlutoCloud>();
        readonly List<PhobosDash> phobosDashes=new List<PhobosDash>();
        int planetEpoch,planetFloorRevision=-1,nextPlanetToken,cachedPlanetInventoryRevision=-1;
        float lastPlanetDamageAt,nextPlutoTick;
        bool planetsRunning;
        const int PlanetWorldMask=~(1<<2);

        void OnEnable()
        {
            // A small presentation component also observes replicated variables on remote clients.
            // It owns its own cleanup, including a player despawn without another RPC.
            var view=GetComponent<AstralPlanetOwnerVisual>();
            if(!view) view=gameObject.AddComponent<AstralPlanetOwnerVisual>();
            view.Owner=this;
        }

        static bool IsImplementedPlanet(string id) => id=="mercury" || id=="venus" || id=="earth" || id=="moon" || id=="phobos" || id=="neptune" || id=="pluto";
        internal bool IsPlanetSourceActive(int item,int epoch)
        {
            return epoch==planetEpoch && IsSpawned && Health.Value>0 && RunDirector.Instance &&
                !RunDirector.Ended(RunDirector.Instance.Phase.Value) &&
                Build.ActivePlanets.Contains(item);
        }
        internal bool HasPlanetVisualSource(int item)
        {
            return IsSpawned && Health.Value>0 && RunDirector.Instance && !RunDirector.Ended(RunDirector.Instance.Phase.Value) &&
                (item<0 || Build.ActivePlanets.Contains(item));
        }
        void TickPlanets()
        {
            if(!IsServer) return;
            if(!RunDirector.Instance || !SectorWorld.Instance || Health.Value<=0 || RunDirector.Ended(RunDirector.Instance.Phase.Value))
            { if(planetsRunning) ResetPlanetEffects();return; }
            int floor=RunDirector.Instance.Floor.Value.Revision;
            if(planetFloorRevision!=floor) { ResetPlanetEffects();planetFloorRevision=floor; }
            planetsRunning=true;
            SyncPlanetCycles();
            bool mercury=false,venus=false;
            // Damage may kill an enemy and create a Pluto cloud; do not enumerate a mutable collection.
            foreach(var pair in planetCycles.ToArray())
            {
                var cycle=pair.Value;
                if(cycle.Id=="mercury")
                { mercury|=Time.time-Mathf.Max(lastPlanetDamageAt,cycle.ActivatedAt)>=15;continue; }
                if(cycle.Id=="venus") venus=true;
                if(Time.time<cycle.ReadyAt) continue;
                if(cycle.Id=="venus")
                {
                    cycle.ReadyAt=Time.time+1;
                    DamagePlanetArea(transform.position,2.5f,CombatDamage.VenusAndNeptune.Evaluate(Stats));
                    PlanetCueClientRpc((byte)PlanetVfxIdentity.Venus,transform.position+Vector3.up*.12f,.8f,false);
                }
                else if(cycle.Id=="earth")
                {
                    var target=NearestPlanetEnemy(transform.position+Vector3.up);
                    if(!target) { cycle.ReadyAt=Time.time+.2f;continue; }
                    cycle.ReadyAt=Time.time+2.5f;
                    var missile=new EarthMissile{Token=++nextPlanetToken,Item=pair.Key,Epoch=planetEpoch,Target=target,
                        Position=transform.position+Vector3.up,ExpiresAt=Time.time+8,SimulatedAt=Time.time,PreviousTarget=target.CombatCenter,
                        Damage=CombatDamage.Earth.Evaluate(Stats)};
                    InitializeEarthBodies(missile);
                    var launch=EarthBallistics.Plan(PlanetFlightMath.N(missile.Position),PlanetFlightMath.N(missile.PreviousTarget));
                    missile.Velocity=PlanetFlightMath.U(launch.State.Velocity);missile.Gravity=launch.Gravity;
                    earthMissiles.Add(missile);PublishEarthMissile(missile,true);
                }
                else if(cycle.Id=="moon")
                {
                    var target=NearestPlanetEnemy(transform.position+Vector3.up);
                    if(!target) { cycle.ReadyAt=Time.time+.2f;continue; } // Poll for a target without consuming the 12s cooldown.
                    cycle.ReadyAt=Time.time+12;
                    Vector3 point=SectorWorld.Instance.SurfacePoint(target.HasDistributedBody ? PlanetTargetPoint(target,transform.position+Vector3.up) : target.transform.position);
                    foreach(var enemy in PlanetEnemiesInArea(point,4)) enemy.ApplyPlanetSlow(this,pair.Key,planetEpoch,.15f,2);
                    MoonSurfaceClientRpc(++nextPlanetToken,pair.Key,point,4,2,NetworkManager.ServerTime.Time);
                }
            }
            MercuryMoveBonus.Value=mercury ? .10f+Stats[AttributeKind.Reson]*.01f : 0;
            VenusAuraActive.Value=venus;
            TickPhobosDashes();
            TickEarthMissiles();
            TickPlutoClouds();
        }
        void SyncPlanetCycles()
        {
            if(cachedPlanetInventoryRevision==InventoryRevision) return;
            cachedPlanetInventoryRevision=InventoryRevision;
            var active=Inventory.Where(i=>Build.ActivePlanets.Contains(i.InstanceId) && IsImplementedPlanet(i.Spec.Id)).ToArray();
            foreach(int id in planetCycles.Keys.ToArray())
                if(!active.Any(i=>i.InstanceId==id))
                { planetCycles.Remove(id);CancelPlanetSourceClientRpc(id); }
            foreach(var item in active)
            {
                if(planetCycles.ContainsKey(item.InstanceId)) continue;
                float delay=item.Spec.Id=="moon" ? 12 : item.Spec.Id=="earth" ? 2.5f : 1;
                planetCycles[item.InstanceId]=new PlanetCycle{Id=item.Spec.Id,ActivatedAt=Time.time,ReadyAt=Time.time+delay};
            }
            PublishNeptuneReadiness();
        }
        void PublishNeptuneReadiness()
        {
            // Copies charge independently. Show the copy closest to releasing a wave.
            int stage=0;
            foreach(var cycle in planetCycles.Values)
                if(cycle.Id=="neptune") stage=Mathf.Max(stage,cycle.Hits-12);
            NeptuneReadiness.Value=(byte)stage;
        }
        void QueuePlanetDash()
        {
            if(!IsServer || Health.Value<=0 || !RunDirector.Instance || RunDirector.Ended(RunDirector.Instance.Phase.Value)) return;
            SyncPlanetCycles();
            foreach(var pair in planetCycles.Where(p=>p.Value.Id=="phobos").ToArray())
            {
                float duration=Catalog.Movement ? Catalog.Movement.DashDuration : .18f;
                phobosDashes.Add(new PhobosDash{Item=pair.Key,Epoch=planetEpoch,At=Time.time+duration});
                PhobosDepartureClientRpc(transform.position+Vector3.up*.42f);
            }
        }
        void TickPhobosDashes()
        {
            for(int i=phobosDashes.Count-1;i>=0;i--)
            {
                var dash=phobosDashes[i];
                if(!IsPlanetSourceActive(dash.Item,dash.Epoch)) { phobosDashes.RemoveAt(i);continue; }
                if(Time.time<dash.At) continue;
                phobosDashes.RemoveAt(i);
                var target=NearestPlanetEnemy(transform.position+Vector3.up,true);
                if(!target) continue;
                if(!TryPlanetTargetPoint(target,transform.position+Vector3.up,out var contact,out int body)) continue;
                target.ApplyPlanetFear(this,dash.Item,dash.Epoch,2);
                PlanetEffectClientRpc(++nextPlanetToken,dash.Item,(byte)AstralPlanetEffectKind.Fear,contact,Vector3.zero,.5f,2,target.NetworkObjectId,body);
            }
        }
        void NotifyPlanetDamageTaken(float actualDamage)
        {
            if(!IsServer || actualDamage<=0) return;
            lastPlanetDamageAt=Time.time;MercuryMoveBonus.Value=0;
            if(Health.Value<=0) ResetPlanetEffects();
        }
        void RegisterPlanetWeaponHit()
        {
            if(!IsServer || Health.Value<=0 || !RunDirector.Instance || RunDirector.Ended(RunDirector.Instance.Phase.Value)) return;
            SyncPlanetCycles();
            foreach(var pair in planetCycles.Where(p=>p.Value.Id=="neptune").ToArray())
            {
                if(++pair.Value.Hits<15) continue;
                pair.Value.Hits=0;
                Vector3 point=transform.position;
                foreach(var enemy in PlanetEnemiesInArea(point,2))
                {
                    // TakeDamage deliberately does not register a weapon hit.
                    Vector3 contact=PlanetSurfaceContact(enemy,point,2,out Vector3 normal);
                    enemy.TakeDamage(CombatDamage.VenusAndNeptune.Evaluate(Stats),this);
                    FieldHitClientRpc((byte)PlanetVfxIdentity.Neptune,contact,normal);
                    if(enemy && enemy.IsSpawned && enemy.Health.Value>0) enemy.ApplyPlanetKnockback(this,pair.Key,planetEpoch,point,2,.25f);
                }
                PlanetEffectClientRpc(++nextPlanetToken,pair.Key,(byte)AstralPlanetEffectKind.Wave,point,Vector3.zero,2,.4f,0,-1);
            }
            PublishNeptuneReadiness();
        }
        public void NotifyPlanetEnemyDeath(Vector3 point)
        {
            if(!IsServer || Health.Value<=0 || !RunDirector.Instance || !SectorWorld.Instance || RunDirector.Ended(RunDirector.Instance.Phase.Value) || Vector3.Distance(transform.position,point)>5) return;
            var pluto=Inventory.FirstOrDefault(i=>i.Spec.Id=="pluto" && Build.ActivePlanets.Contains(i.InstanceId));
            if(pluto==null) return;
            point=SectorWorld.Instance.SurfacePoint(point);
            if(plutoClouds.Count==0) nextPlutoTick=Time.time+1;
            plutoClouds.Add(new PlutoCloud{Item=pluto.InstanceId,Epoch=planetEpoch,Point=point,BornAt=Time.time,ExpiresAt=Time.time+4});
            PlanetEffectClientRpc(++nextPlanetToken,pluto.InstanceId,(byte)AstralPlanetEffectKind.Cloud,point,Vector3.zero,2,4,0,-1);
        }
        void TickEarthMissiles()
        {
            for(int i=earthMissiles.Count-1;i>=0;i--)
            {
                if(i>=earthMissiles.Count) continue;var missile=earthMissiles[i];
                bool valid=IsPlanetSourceActive(missile.Item,missile.Epoch) && missile.Target && missile.Target.IsSpawned && missile.Target.Health.Value>0 && Time.time<missile.ExpiresAt;
                if(!valid) { FinishEarthMissile(i,missile,missile.Position,false);continue; }
                if(Physics.CheckSphere(missile.Position,EarthBallistics.WorldRadius,PlanetWorldMask,QueryTriggerInteraction.Ignore))
                { FinishEarthMissile(i,missile,missile.Position,true);continue; }
                float frameTime=Time.time-missile.SimulatedAt;
                Vector3 targetNow=PrepareEarthBodies(missile,out Vector3 previous);
                bool teleported=(targetNow-previous).sqrMagnitude>EarthBallistics.TargetTeleportDistance*EarthBallistics.TargetTeleportDistance;
                if(teleported) previous=targetNow;
                Vector3 targetVelocity=frameTime> .0001f ? Vector3.ClampMagnitude((targetNow-previous)/frameTime,30) : Vector3.zero;
                float advanced=0;bool consumed=false;
                while(advanced<frameTime)
                {
                    float dt=Mathf.Min(EarthBallistics.MaxStep,frameTime-advanced);
                    Vector3 targetFrom=Vector3.Lerp(previous,targetNow,advanced/frameTime);
                    Vector3 targetTo=Vector3.Lerp(previous,targetNow,(advanced+dt)/frameTime);
                    var state=EarthBallistics.GuideDescent(PlanetFlightMath.State(missile.Position,missile.Velocity),PlanetFlightMath.N(targetFrom),PlanetFlightMath.N(targetVelocity),missile.Gravity,dt);
                    var next=EarthBallistics.Step(state,missile.Gravity,dt);
                    Vector3 from=missile.Position,to=PlanetFlightMath.U(next.Position),delta=to-from;
                    float distance=delta.magnitude,wallFraction=float.PositiveInfinity;
                    RaycastHit hit=default;
                    bool wall=distance> .000001f && Physics.SphereCast(from,EarthBallistics.WorldRadius,delta/distance,out hit,distance,PlanetWorldMask,QueryTriggerInteraction.Ignore);
                    if(wall) wallFraction=hit.distance/distance;
                    bool contact;float fraction;Vector3 targetPoint;
                    if(missile.Distributed)
                        contact=TryEarthDistributedContact(missile,from,to,advanced/frameTime,(advanced+dt)/frameTime,out fraction,out targetPoint);
                    else
                    {
                        contact=EarthBallistics.TargetContact(PlanetFlightMath.N(from),PlanetFlightMath.N(to),PlanetFlightMath.N(targetFrom),PlanetFlightMath.N(targetTo),EarthBallistics.TargetRadius,out fraction);
                        targetPoint=Vector3.Lerp(targetFrom,targetTo,fraction);
                    }
                    if(contact && fraction<=wallFraction)
                    {
                        Vector3 contactPoint=Vector3.Lerp(from,to,fraction);
                        // A near-center overlap cannot deal damage through a thin wall.
                        if(!Physics.Linecast(contactPoint,targetPoint,PlanetWorldMask,QueryTriggerInteraction.Ignore))
                        { FinishEarthMissile(i,missile,contactPoint,true,missile.Target,(contactPoint-targetPoint).normalized);consumed=true;break; }
                    }
                    if(wall) { FinishEarthMissile(i,missile,hit.point,true,null,hit.normal);consumed=true;break; }
                    missile.Position=to;missile.Velocity=PlanetFlightMath.U(next.Velocity);advanced+=dt;
                }
                if(consumed) continue;
                missile.SimulatedAt=Time.time;missile.PreviousTarget=targetNow;CommitEarthBodies(missile);
                if(IsClient)
                {
                    double now=NetworkManager.ServerTime.Time;
                    AstralPlanetEffect.ApplyEarthState(this,missile.Token,missile.Item,missile.Position,missile.Velocity,missile.Gravity,now,now+Mathf.Max(0,missile.ExpiresAt-Time.time));
                }
                if(Time.time>=missile.NextSnapshotAt) PublishEarthMissile(missile);
            }
        }
        void FinishEarthMissile(int index,EarthMissile missile,Vector3 point,bool impact,AstralEnemy struck=null,Vector3 normal=default)
        {
            // Remove before callbacks: death hooks cannot make this missile hit twice.
            earthMissiles.RemoveAt(index);
            if(struck && struck.IsSpawned && struck.Health.Value>0) struck.TakeDamage(missile.Damage,this);
            ResolvePlanetMissileClientRpc(missile.Token,point,impact,normal.sqrMagnitude>.01f ? normal : -missile.Velocity.normalized);
        }
        void PublishEarthMissile(EarthMissile missile,bool launch=false)
        {
            missile.NextSnapshotAt=Time.time+1f/30;
            double now=NetworkManager.ServerTime.Time;
            EarthMissileStateClientRpc(missile.Token,missile.Item,missile.Position,missile.Velocity,missile.Gravity,now,now+Mathf.Max(0,missile.ExpiresAt-Time.time),launch);
        }
        // Reliable snapshots on the same NetworkObject preserve ordering with resolve/cancel.
        // They also reconstruct an already airborne missile for a newly connected peer.
        [ClientRpc] void EarthMissileStateClientRpc(int token,int item,Vector3 point,Vector3 velocity,float gravity,double at,double expiresAt,bool launch)
        {
            AstralPlanetEffect.ApplyEarthState(this,token,item,point,velocity,gravity,at,expiresAt);
            if(launch && NetworkManager.ServerTime.Time<expiresAt)
            {
                var tint=PlanetVfxStyle.Color(PlanetVfxIdentity.Earth);tint.a=PlanetVfxStyle.Opacity(this);
                PlanetContactVfx.Play(point,velocity.normalized,tint,.47f,true,transform);
            }
        }
        [ClientRpc] void MoonSurfaceClientRpc(int token,int item,Vector3 point,float radius,float duration,double activatedAt)
        {
            AstralPlanetEffect.CreateMoon(this,token,item,point,radius,duration,activatedAt);
        }
        void TickPlutoClouds()
        {
            plutoClouds.RemoveAll(c=>!IsPlanetSourceActive(c.Item,c.Epoch));
            if(plutoClouds.Count==0 || Time.time<nextPlutoTick) return;
            // Every cloud of this owner shares one clock and one hit set, including staggered clouds.
            // Select the most recent scheduled pulse if a server frame runs late.
            float pulseAt=nextPlutoTick+Mathf.Floor(Time.time-nextPlutoTick);
            nextPlutoTick=pulseAt+1f;
            var struckByCloud=new HashSet<ulong>();
            foreach(var cloud in plutoClouds.ToArray())
            {
                if(pulseAt<cloud.BornAt || pulseAt>cloud.ExpiresAt+.001f) continue;
                foreach(var enemy in PlanetEnemiesInArea(cloud.Point,2))
                {
                    if(!struckByCloud.Add(enemy.NetworkObjectId)) continue;
                    Vector3 contact=PlanetSurfaceContact(enemy,cloud.Point,2,out Vector3 normal);
                    enemy.TakeDamage(CombatDamage.Pluto.Evaluate(Stats),this);
                    FieldHitClientRpc((byte)PlanetVfxIdentity.Pluto,contact,normal);
                }
            }
            plutoClouds.RemoveAll(c=>c.ExpiresAt<Time.time);
        }
        AstralEnemy NearestPlanetEnemy(Vector3 point,bool fear=false)
        {
            return FindObjectsByType<AstralEnemy>(FindObjectsSortMode.None)
                .Where(e=>e.IsSpawned && e.Health.Value>0 && (!fear || (!e.Boss.Value && !e.IsBoss && !e.TrainingTarget.Value)) &&
                    TryPlanetTargetPoint(e,point,out _,out _))
                .OrderBy(e=>(PlanetTargetPoint(e,point)-point).sqrMagnitude).FirstOrDefault();
        }
        AstralEnemy[] PlanetEnemiesInArea(Vector3 point,float radius)
        {
            return FindObjectsByType<AstralEnemy>(FindObjectsSortMode.None).Where(e=>
            {
                if(e.IsSpawned && e.Health.Value>0 && e.HasDistributedBody) return TryDistributedPlanetArea(e,point,radius,.7f,out _);
                if(!e.IsSpawned || e.Health.Value<=0 || Mathf.Abs(e.transform.position.y-point.y)>3) return false;
                Vector3 delta=e.transform.position-point;delta.y=0;
                return delta.sqrMagnitude<=radius*radius && !Physics.Linecast(point+Vector3.up*.7f,e.CombatCenter,PlanetWorldMask,QueryTriggerInteraction.Ignore);
            }).ToArray();
        }
        void DamagePlanetArea(Vector3 point,float radius,float damage)
        {
            foreach(var enemy in PlanetEnemiesInArea(point,radius))
            {
                Vector3 contact=PlanetAreaContact(enemy,point,radius);
                enemy.TakeDamage(damage,this);
                PlanetCueClientRpc((byte)PlanetVfxIdentity.Venus,contact,.28f,false);
            }
        }
        public void ResetPlanetEffects()
        {
            if(!IsServer) return;
            planetEpoch++;planetsRunning=false;lastPlanetDamageAt=Time.time;cachedPlanetInventoryRevision=-1;
            planetCycles.Clear();earthMissiles.Clear();plutoClouds.Clear();phobosDashes.Clear();nextPlutoTick=0;
            MercuryMoveBonus.Value=0;VenusAuraActive.Value=false;NeptuneReadiness.Value=0;
            if(IsSpawned) CancelAllPlanetEffectsClientRpc();
        }
        [ClientRpc] void PlanetCueClientRpc(byte identity,Vector3 point,float size,bool gathering)
        {
            var tint=PlanetVfxStyle.Color((PlanetVfxIdentity)identity);tint.a=PlanetVfxStyle.Opacity(this);
            PlanetContactVfx.Play(point,Vector3.up,tint,size,gathering,transform);
        }
        [ClientRpc] void PhobosDepartureClientRpc(Vector3 point)
        {
            PlanetContactVfx.PlayDeparture(this,point);
        }
        [ClientRpc] void FieldHitClientRpc(byte identity,Vector3 point,Vector3 normal)
        {
            PlanetContactVfx.PlayFieldHit(this,(PlanetVfxIdentity)identity,point,normal);
        }
        [ClientRpc] void PlanetEffectClientRpc(int token,int item,byte kind,Vector3 point,Vector3 end,float radius,float duration,ulong target,int body)
        {
            AstralPlanetEffect.Create(this,token,item,(AstralPlanetEffectKind)kind,point,end,radius,duration,target,body);
        }
        [ClientRpc] void ResolvePlanetMissileClientRpc(int token,Vector3 point,bool impact,Vector3 normal)
        {
            foreach(var effect in GetComponentsInChildren<AstralPlanetEffect>(true))
                if(effect.Token==token) { effect.Resolve(point,impact,normal);break; }
        }
        [ClientRpc] void CancelPlanetSourceClientRpc(int item)
        {
            foreach(var effect in GetComponentsInChildren<AstralPlanetEffect>(true)) if(effect.Item==item) Destroy(effect.gameObject);
        }
        [ClientRpc] void CancelAllPlanetEffectsClientRpc()
        {
            foreach(var effect in GetComponentsInChildren<AstralPlanetEffect>(true)) Destroy(effect.gameObject);
            foreach(var effect in GetComponentsInChildren<PlanetContactVfx>(true)) Destroy(effect.gameObject);
        }
    }

}
