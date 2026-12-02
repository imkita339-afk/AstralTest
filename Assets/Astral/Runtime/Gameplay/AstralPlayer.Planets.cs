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
        public readonly NetworkVariable<float> VenusAuraRadius=new NetworkVariable<float>(VenusRadius);
        public readonly NetworkVariable<byte> NeptuneReadiness=new NetworkVariable<byte>();
        public float PlanetMoveMultiplier => 1+MercuryMoveBonus.Value+ExtraPlanetMove;

        sealed class PlanetCycle
        {
            public string Id;
            public float ReadyAt,ActivatedAt,Interval;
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
            public BattleArea Area;
        }
        sealed class PhobosDash
        {
            public int Item,Epoch;
            public float At;
        }
        sealed class NeptuneWave
        {
            public int Token,Item,Epoch;
            public Vector3 Origin,Direction;
            public float Reach,Front,BornAt,Speed;
            public readonly HashSet<ulong> Struck=new HashSet<ulong>();
        }
        readonly Dictionary<int,PlanetCycle> planetCycles=new Dictionary<int,PlanetCycle>();
        readonly List<EarthMissile> earthMissiles=new List<EarthMissile>();
        readonly List<PlutoCloud> plutoClouds=new List<PlutoCloud>();
        readonly List<PhobosDash> phobosDashes=new List<PhobosDash>();
        readonly List<NeptuneWave> neptuneWaves=new List<NeptuneWave>();
        readonly HashSet<ulong> struckByCloud=new HashSet<ulong>();
        int planetEpoch,planetFloorRevision=-1,nextPlanetToken,cachedPlanetInventoryRevision=-1;
        float lastPlanetDamageAt,nextPlutoTick,nextPlutoSpawn,mercuryCombatAt=-1;
        bool planetsRunning;
        // Last horizontal aim the owner sent with any weapon command (server only).
        Vector3 planetAim;
        const int PlanetWorldMask=~(1<<2);
        // Neptune: a ground wave runs from the hero toward the aim. The client draws the same path.
        internal const float NeptuneWaveSpeed=15,NeptuneWaveLength=9,NeptuneWaveHalfWidth=1.2f,NeptuneWaveFade=.35f;
        const float NeptuneWaveStep=.4f,NeptuneWaveLift=.45f,NeptuneWaveKnockback=2;
        const int NeptuneWaveHits=10;
        // Pluto: an enemy death within PlutoTriggerRadius leaves a cold cloud of PlutoCloudRadius.
        internal const float PlutoCloudRadius=3.2f,PlutoTriggerRadius=6;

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
        // Venus: the gravity aura around the hero.
        public const float VenusRadius=3.2f;
        void TickPlanets()
        {
            if(!IsServer) return;
            if(!RunDirector.Instance || !SectorWorld.Instance || Health.Value<=0 || RunDirector.Ended(RunDirector.Instance.Phase.Value))
            { if(planetsRunning) ResetPlanetEffects();return; }
            int floor=RunDirector.Instance.Floor.Value.Revision;
            if(planetFloorRevision!=floor) { ResetPlanetEffects();planetFloorRevision=floor; }
            planetsRunning=true;
            SyncPlanetCycles();
            SyncBattlePlanets();
            bool mercury=false,venus=false;
            bool fighting=BattleInProgress;
            if(fighting && mercuryCombatAt<0) mercuryCombatAt=Time.time;
            if(!fighting) mercuryCombatAt=-1;
            float venusRadius=VenusRadius;
            foreach(var pair in planetCycles)
            {
                var cycle=pair.Value;
                if(cycle.Id=="mercury")
                { mercury|=fighting && Time.time-Mathf.Max(mercuryCombatAt,Mathf.Max(lastPlanetDamageAt,cycle.ActivatedAt))>=5;continue; }
                if(cycle.Id=="venus")
                {
                    venus=true;venusRadius=Mathf.Max(venusRadius,PlanetAreaRadius(pair.Key,VenusRadius));
                }
                if(!fighting || Time.time<cycle.ReadyAt) continue;
                var state=ActivePlanet(pair.Key);
                if(state==null) continue;
                if(cycle.Id=="venus")
                {
                    cycle.Interval=1;cycle.ReadyAt=Time.time+cycle.Interval;
                    var area=VenusArea(pair.Key,PlanetAreaRadius(pair.Key,VenusRadius));
                    if(area!=null && BattleAreaHit(state,area.Point,area.Radius,area:area)>0)
                        PlanetCueClientRpc((byte)PlanetVfxIdentity.Venus,transform.position+Vector3.up*.12f,.8f,false);
                }
                else if(cycle.Id=="earth")
                {
                    var target=NearestPlanetEnemy(transform.position+Vector3.up);
                    if(!target) { cycle.ReadyAt=Time.time+.2f;continue; }
                    cycle.Interval=Mathf.Max(1.7f,2.7f-.04f*Stats.Reson);
                    cycle.ReadyAt=Time.time+cycle.Interval;
                    var missile=new EarthMissile{Token=++nextPlanetToken,Item=pair.Key,Epoch=planetEpoch,Target=target,
                        Position=transform.position+Vector3.up,ExpiresAt=Time.time+8,SimulatedAt=Time.time,PreviousTarget=target.CombatCenter,
                        Damage=state.Damage.Evaluate(Stats)};
                    InitializeEarthBodies(missile);
                    var launch=EarthBallistics.Plan(PlanetFlightMath.N(missile.Position),PlanetFlightMath.N(missile.PreviousTarget));
                    float speed=PlanetProjectileSpeed(pair.Key);
                    missile.Velocity=PlanetFlightMath.U(launch.State.Velocity)*speed;missile.Gravity=launch.Gravity*speed*speed;
                    earthMissiles.Add(missile);PublishEarthMissile(missile,true);
                }
                else if(cycle.Id=="moon")
                {
                    var target=NearestPlanetEnemy(transform.position+Vector3.up);
                    if(!target) { cycle.ReadyAt=Time.time+.2f;continue; }
                    cycle.Interval=10;cycle.ReadyAt=Time.time+cycle.Interval;
                    Vector3 point=SectorWorld.Instance.SurfacePoint(target.HasDistributedBody ? PlanetTargetPoint(target,transform.position+Vector3.up) : target.transform.position);
                    float radius=PlanetAreaRadius(pair.Key,3.5f);
                    var area=AddBattleArea(state,point,radius,2,PlanetAreaType.Moon);
                    BattleAreaHit(state,point,radius,slow:.18f,slowTime:2,area:area);
                    MoonSurfaceClientRpc(++nextPlanetToken,pair.Key,point,radius,2,NetworkManager.ServerTime.Time);
                }
            }
            MercuryMoveBonus.Value=mercury ? Mathf.Min(.15f,.06f+Stats.Reson*.006f) : 0;
            VenusAuraActive.Value=venus;
            VenusAuraRadius.Value=venusRadius;
            TickPhobosDashes();
            TickEarthMissiles();
            TickPlutoClouds();
            TickNeptuneWaves();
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
                float delay=item.Spec.Id switch
                {
                    "moon" => 10,
                    "earth" => Mathf.Max(1.7f,2.7f-.04f*Stats.Reson),
                    _ => 0
                };
                planetCycles[item.InstanceId]=new PlanetCycle{Id=item.Spec.Id,ActivatedAt=Time.time,ReadyAt=Time.time+delay,Interval=delay};
            }
            PublishNeptuneReadiness();
        }
        void PublishNeptuneReadiness()
        {
            // Copies charge independently. Show the copy closest to releasing a wave.
            int stage=0;
            foreach(var cycle in planetCycles.Values)
                if(cycle.Id=="neptune") stage=Mathf.Max(stage,cycle.Hits-(NeptuneWaveHits-3));
            NeptuneReadiness.Value=(byte)stage;
        }
        void QueuePlanetDash()
        {
            if(!IsServer || Health.Value<=0 || !RunDirector.Instance || RunDirector.Ended(RunDirector.Instance.Phase.Value)) return;
            SyncPlanetCycles();
            if(!BattleInProgress) return;
            foreach(var pair in planetCycles)
            {
                if(pair.Value.Id!="phobos" || pair.Value.ReadyAt>Time.time) continue;
                pair.Value.Interval=Mathf.Max(3,5-.08f*Stats.Reson);
                pair.Value.ReadyAt=Time.time+pair.Value.Interval;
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
                var target=FindBattleTarget(transform.position+Vector3.up,5);
                if(!target) continue;
                if(!TryPlanetTargetPoint(target,transform.position+Vector3.up,out var contact,out int body)) continue;
                var state=ActivePlanet(dash.Item);
                if(state==null) continue;
                if(PlanetStrike(state,target)>0)
                    PlanetCueClientRpc((byte)PlanetVfxIdentity.Phobos,contact,.65f,false);
                if(!PlanetAlive(target) || target.Boss.Value || target.IsBoss) continue;
                target.ApplyPlanetFear(this,dash.Item,dash.Epoch,1.5f);
                PlanetEffectClientRpc(++nextPlanetToken,dash.Item,(byte)AstralPlanetEffectKind.Fear,contact,Vector3.zero,.5f,1.5f,target.NetworkObjectId,body);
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
            foreach(var pair in planetCycles)
            {
                if(pair.Value.Id!="neptune") continue;
                if(++pair.Value.Hits<NeptuneWaveHits) continue;
                pair.Value.Hits=0;
                ReleaseNeptuneWave(pair.Key);
            }
            PublishNeptuneReadiness();
        }
        // Called by every weapon command that carries the owner's camera aim.
        void NotePlanetAim(Vector3 aim)
        {
            aim.y=0;
            if(float.IsFinite(aim.x) && float.IsFinite(aim.z) && aim.sqrMagnitude>.0001f) planetAim=aim.normalized;
        }
        Vector3 NeptuneAim()
        {
            if(planetAim.sqrMagnitude>.5f) return planetAim;
            Vector3 forward=transform.forward;forward.y=0;
            return forward.sqrMagnitude>.0001f ? forward.normalized : Vector3.forward;
        }
        static Vector3 NeptuneGround(Vector3 point) => SectorWorld.Instance ? SectorWorld.Instance.SurfacePoint(point) : point;
        void ReleaseNeptuneWave(int item)
        {
            Vector3 direction=NeptuneAim(),origin=NeptuneGround(transform.position);
            var wave=new NeptuneWave{Token=++nextPlanetToken,Item=item,Epoch=planetEpoch,Origin=origin,Direction=direction,
                Reach=NeptuneWaveReach(origin,direction),BornAt=Time.time,Speed=NeptuneWaveSpeed*PlanetProjectileSpeed(item)};
            neptuneWaves.Add(wave);
            PlanetEffectClientRpc(wave.Token,item,(byte)AstralPlanetEffectKind.Wave,origin,origin+direction*wave.Reach,NeptuneWaveHalfWidth,
                wave.Reach/wave.Speed+NeptuneWaveFade,0,-1);
            SweepNeptuneWave(wave,0,0);
        }
        // The wave follows the ground and stops at walls, closed exits and cliffs.
        static float NeptuneWaveReach(Vector3 origin,Vector3 direction)
        {
            Vector3 previous=origin;float reached=0;
            int steps=Mathf.CeilToInt(NeptuneWaveLength/NeptuneWaveStep);
            for(int i=1;i<=steps;i++)
            {
                float distance=Mathf.Min(i*NeptuneWaveStep,NeptuneWaveLength);
                Vector3 next=NeptuneGround(origin+direction*distance);
                if(Mathf.Abs(next.y-previous.y)>NeptuneWaveStep*1.5f ||
                    Physics.Linecast(previous+Vector3.up*NeptuneWaveLift,next+Vector3.up*NeptuneWaveLift,PlanetWorldMask,QueryTriggerInteraction.Ignore))
                    break;
                previous=next;reached=distance;
            }
            return reached;
        }
        void TickNeptuneWaves()
        {
            for(int i=neptuneWaves.Count-1;i>=0;i--)
            {
                // Damage callbacks may reset planet state; re-check the list on every pass.
                if(i>=neptuneWaves.Count) continue;
                var wave=neptuneWaves[i];
                if(!IsPlanetSourceActive(wave.Item,wave.Epoch)) { neptuneWaves.Remove(wave);continue; }
                float from=wave.Front;
                wave.Front=Mathf.Min(wave.Reach,(Time.time-wave.BornAt)*wave.Speed);
                SweepNeptuneWave(wave,from,wave.Front);
                if(wave.Front>=wave.Reach) neptuneWaves.Remove(wave);
            }
        }
        void SweepNeptuneWave(NeptuneWave wave,float from,float to)
        {
            var state=ActivePlanet(wave.Item);
            if(state==null) return;
            foreach(var enemy in AstralEnemy.Snapshot)
            {
                if(!enemy || !enemy.IsSpawned || enemy.Health.Value<=0 || wave.Struck.Contains(enemy.NetworkObjectId)) continue;
                if(!TryNeptuneWaveContact(wave,enemy,from,to,out Vector3 crest,out Vector3 body)) continue;
                // Each wave strikes an enemy once. TakeDamage deliberately does not register a weapon hit.
                wave.Struck.Add(enemy.NetworkObjectId);
                Vector3 contact=PlanetSurfaceContact(enemy,crest,NeptuneWaveHalfWidth,out Vector3 normal);
                PlanetStrike(state,enemy);
                FieldHitClientRpc((byte)PlanetVfxIdentity.Neptune,contact,normal);
                // Push along the wave, not away from the hero.
                if(enemy && enemy.IsSpawned && enemy.Health.Value>0)
                    enemy.ApplyPlanetKnockback(this,wave.Item,wave.Epoch,body-wave.Direction,NeptuneWaveKnockback,.25f);
            }
        }
        static bool TryNeptuneWaveContact(NeptuneWave wave,AstralEnemy enemy,float from,float to,out Vector3 crest,out Vector3 body)
        {
            crest=body=default;
            if(!enemy.HasDistributedBody)
            {
                body=enemy.transform.position;
                return NeptuneWaveCovers(wave,body,enemy.CombatCenter,enemy.Spec.BodySize*.5f,from,to,out crest,out _);
            }
            float radius=enemy.SlimeClotRadius,best=float.PositiveInfinity;bool hit=false;
            for(int i=0;i<AstralEnemy.SlimeClotCount;i++)
            {
                Vector3 center=enemy.DamageCenter(i);
                if(!NeptuneWaveCovers(wave,center-Vector3.up*radius,center,radius,from,to,out var point,out float along) || along>=best) continue;
                best=along;crest=point;body=center;hit=true;
            }
            return hit;
        }
        // True when the crest moving from `from` to `to` along the lane reaches this body.
        static bool NeptuneWaveCovers(NeptuneWave wave,Vector3 foot,Vector3 center,float extent,float from,float to,out Vector3 crest,out float along)
        {
            crest=default;
            Vector3 delta=foot-wave.Origin;delta.y=0;
            along=Vector3.Dot(delta,wave.Direction);
            float lateral=Mathf.Abs(Vector3.Dot(delta,Vector3.Cross(Vector3.up,wave.Direction)));
            if(along-extent>to || along+extent<from || lateral>NeptuneWaveHalfWidth+extent) return false;
            crest=NeptuneGround(wave.Origin+wave.Direction*Mathf.Clamp(along,0,wave.Reach));
            if(Mathf.Abs(foot.y-crest.y)>3) return false;
            return !Physics.Linecast(crest+Vector3.up*.7f,center,PlanetWorldMask,QueryTriggerInteraction.Ignore);
        }
        public void NotifyPlanetEnemyDeath(Vector3 point)
        {
            if(!IsServer || Health.Value<=0 || !RunDirector.Instance || !SectorWorld.Instance || RunDirector.Ended(RunDirector.Instance.Phase.Value) || Vector3.Distance(transform.position,point)>PlutoTriggerRadius) return;
            if(Time.time<nextPlutoSpawn) return;
            SyncBattlePlanets();
            var pluto=activeBattlePlanets.Find(state=>state.Kind==PlanetKind.Pluto);
            if(pluto==null) return;
            nextPlutoSpawn=Time.time+1;
            point=SectorWorld.Instance.SurfacePoint(point);
            if(plutoClouds.Count==0) nextPlutoTick=Time.time+1;
            int item=pluto.Item.InstanceId;
            float radius=PlanetAreaRadius(item,PlutoCloudRadius);
            var area=AddBattleArea(pluto,point,radius,3,PlanetAreaType.Pluto);
            plutoClouds.Add(new PlutoCloud{Item=item,Epoch=planetEpoch,Point=point,BornAt=Time.time,ExpiresAt=Time.time+3,Area=area});
            PlanetEffectClientRpc(++nextPlanetToken,item,(byte)AstralPlanetEffectKind.Cloud,point,Vector3.zero,radius,3,0,-1);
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
                if(Time.time>=missile.NextSnapshotAt) PublishEarthMissile(missile);
            }
        }
        void FinishEarthMissile(int index,EarthMissile missile,Vector3 point,bool impact,AstralEnemy struck=null,Vector3 normal=default)
        {
            // Remove before callbacks: death hooks cannot make this missile hit twice.
            earthMissiles.RemoveAt(index);
            var state=ActivePlanet(missile.Item);
            if(PlanetStrike(state,struck,projectile:true,damageSnapshot:missile.Damage)>0 && AidReady(state,8))
                HealFromPlanet(state,this,.2f,2);
            ResolvePlanetMissileClientRpc(missile.Token,point,impact,normal.sqrMagnitude>.01f ? normal : -missile.Velocity.normalized);
        }
        void PublishEarthMissile(EarthMissile missile,bool launch=false)
        {
            missile.NextSnapshotAt=Time.time+1f/15;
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
            struckByCloud.Clear();
            int existing=plutoClouds.Count;
            for(int i=0;i<existing;i++)
            {
                var cloud=plutoClouds[i];
                if(pulseAt<cloud.BornAt || pulseAt>cloud.ExpiresAt+.001f) continue;
                foreach(var enemy in AstralEnemy.Snapshot)
                {
                    if(!CoversEnemy(cloud.Point,cloud.Area.Radius,enemy,out _)) continue;
                    if(!struckByCloud.Add(enemy.NetworkObjectId)) continue;
                    Vector3 contact=PlanetSurfaceContact(enemy,cloud.Point,cloud.Area.Radius,out Vector3 normal);
                    if(PlanetStrike(cloud.Area.Source,enemy,area:cloud.Area)>0)
                        FieldHitClientRpc((byte)PlanetVfxIdentity.Pluto,contact,normal);
                }
            }
            plutoClouds.RemoveAll(c=>c.ExpiresAt<Time.time);
        }
        AstralEnemy NearestPlanetEnemy(Vector3 point,bool fear=false)
        {
            return AstralEnemy.Snapshot
                .Where(e=>e.IsSpawned && e.Health.Value>0 && (!fear || (!e.Boss.Value && !e.IsBoss && !e.TrainingTarget.Value)) &&
                    TryPlanetTargetPoint(e,point,out _,out _))
                .OrderBy(e=>(PlanetTargetPoint(e,point)-point).sqrMagnitude).FirstOrDefault();
        }
        AstralEnemy[] PlanetEnemiesInArea(Vector3 point,float radius)
        {
            return AstralEnemy.Snapshot.Where(e=>
            {
                if(e.IsSpawned && e.Health.Value>0 && e.HasDistributedBody) return TryDistributedPlanetArea(e,point,radius,.7f,out _);
                if(!e.IsSpawned || e.Health.Value<=0 || Mathf.Abs(e.transform.position.y-point.y)>3) return false;
                Vector3 delta=e.transform.position-point;delta.y=0;
                return delta.sqrMagnitude<=radius*radius && !Physics.Linecast(point+Vector3.up*.7f,e.CombatCenter,PlanetWorldMask,QueryTriggerInteraction.Ignore);
            }).ToArray();
        }
        public void ResetPlanetEffects()
        {
            if(!IsServer) return;
            planetEpoch++;planetsRunning=false;lastPlanetDamageAt=Time.time;cachedPlanetInventoryRevision=-1;
            planetCycles.Clear();earthMissiles.Clear();plutoClouds.Clear();phobosDashes.Clear();neptuneWaves.Clear();
            nextPlutoTick=0;nextPlutoSpawn=0;mercuryCombatAt=-1;
            ResetBattlePlanets();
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
        [ClientRpc] void ResolvePlanetMissileClientRpc(int token,Vector3 point,bool impact,Vector3 normal) =>
            AstralPlanetEffect.ResolveEarth(this,token,point,impact,normal);
        [ClientRpc] void CancelPlanetSourceClientRpc(int item)
        {
            foreach(var effect in GetComponentsInChildren<AstralPlanetEffect>(true)) if(effect.Item==item) Destroy(effect.gameObject);
        }
        [ClientRpc] void CancelAllPlanetEffectsClientRpc()
        {
            PlanetBattleVfx.ClearOwner(this);
            foreach(var effect in GetComponentsInChildren<AstralPlanetEffect>(true)) Destroy(effect.gameObject);
            foreach(var effect in GetComponentsInChildren<PlanetContactVfx>(true)) Destroy(effect.gameObject);
        }
    }

}
