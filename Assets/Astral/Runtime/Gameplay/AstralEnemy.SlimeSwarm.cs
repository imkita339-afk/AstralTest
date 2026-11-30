using Unity.Netcode;
using UnityEngine;

namespace Astral
{
    public sealed partial class AstralEnemy
    {
        public const int SlimeClotCount=3;
        public const float SlimeSplitSeconds=8,SlimeGatherSeconds=3,SlimeFusionSeconds=.7f,SlimeSplitCooldown=5,SlimeRoamRadius=5.2f;
        public readonly NetworkVariable<SlimeSwarmState> SlimeSwarm=new NetworkVariable<SlimeSwarmState>();
        readonly GameObject[] clotBodies=new GameObject[3];
        float nextSlimeSplitAt,crawlPhase;
        double nextClotAttackAt;
        int attackTurn;
        RunFloorState slimeFloor;
        public bool HasDistributedBody => Spec.Archetype==Core.EnemyArchetype.StarSlime && SlimeSwarm.Value.Phase!=SlimeBodyPhase.Cohesive;
        public float SlimeClotRadius => Spec.BodySize*(Boss.Value ? 1.5f : 1)*.205f;
        public float SlimeClotAttackRadius => Spec.AreaRadius*.38f;
        Vector3 SlimeCrawlVelocity(Vector3 desired,float dt)
        {
            bool braking=Vector3.Dot(groundVelocity,desired)<groundVelocity.sqrMagnitude*.5f;
            groundVelocity=Vector3.MoveTowards(groundVelocity,desired,dt*(braking ? 28 : 16));
            crawlPhase+=dt*Mathf.Min(groundVelocity.magnitude,7)*2.2f;
            if(crawlPhase>=2*Mathf.PI) crawlPhase-=2*Mathf.PI;
            float pull=.5f-.5f*Mathf.Cos(crawlPhase);
            return groundVelocity*(.68f+.8f*pull*pull);
        }
        public Vector3 DamageCenter(int i) => HasDistributedBody ? SlimeSwarm.Value.Clot(i).Position+Vector3.up*SlimeClotRadius : CombatCenter;
        public Vector3 ClosestDamageCenter(Vector3 from)
        {
            if(!HasDistributedBody) return CombatCenter;
            Vector3 result=DamageCenter(0);float best=(result-from).sqrMagnitude;
            for(int i=1;i<3;i++) {Vector3 c=DamageCenter(i);float d=(c-from).sqrMagnitude;if(d<best) {best=d;result=c;}}
            return result;
        }
        void SlimeHealthChanged(float old,float current)
        {
            if(!IsServer || !IsSpawned || TrainingTarget.Value || Spec.Archetype!=Core.EnemyArchetype.StarSlime || current<=0 || current>=old || HasDistributedBody || Time.time<nextSlimeSplitAt) return;
            BeginSlimeSplit();
        }
        void BeginSlimeSplit()
        {
            CancelAttack();slimeFloor=RunDirector.Instance.Floor.Value;attackTurn=0;nextClotAttackAt=Now+.55;
            Vector3 anchor=SectorWorld.Instance.SurfacePoint(transform.position);
            var swarm=new SlimeSwarmState{Phase=SlimeBodyPhase.Scattering,Anchor=anchor,MergePoint=anchor,At=Now,EndsAt=Now+SlimeSplitSeconds,SampleAt=Now,Sequence=SlimeSwarm.Value.Sequence+1};
            for(int i=0;i<3;i++)
            {
                float angle=(i*120+(int)(NetworkObjectId%7)*17)*Mathf.Deg2Rad;
                Vector3 desired=anchor+new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle))*2.1f;
                Vector3 end=SectorWorld.Instance.ReachablePoint(anchor,desired,SlimeClotRadius+.08f);
                swarm.Set(i,new SlimeClotState{Position=anchor,Origin=anchor,Point=end,Phase=SlimeClotPhase.Hopping,At=Now,Duration=.5f,Sequence=1});
            }
            SlimeSwarm.Value=swarm;SyncSlimeBodies();
        }
        void SyncSlimeBodies()
        {
            bool active=HasDistributedBody;
            if(controller) controller.enabled=!active;
            if(active)
            {
                for(int i=0;i<3;i++)
                {
                    if(!clotBodies[i])
                    {
                        var go=new GameObject("Authoritative slime clot hit region "+i){layer=2};go.transform.SetParent(transform,false);
                        var capsule=go.AddComponent<CapsuleCollider>();capsule.radius=SlimeClotRadius;capsule.height=SlimeClotRadius*2.05f;capsule.center=Vector3.up*(SlimeClotRadius*1.025f);
                        clotBodies[i]=go;
                    }
                    clotBodies[i].SetActive(true);clotBodies[i].transform.position=SlimeSwarm.Value.Clot(i).Position;
                }
            }
            else foreach(var go in clotBodies) if(go) go.SetActive(false);
        }
        void OnSlimeSwarm(SlimeSwarmState old,SlimeSwarmState current) {SyncSlimeBodies();}
        Vector3 BoundedClotPoint(Vector3 from,Vector3 wanted,Vector3 anchor)
        {
            Vector3 d=wanted-anchor;d.y=0;wanted=anchor+Vector3.ClampMagnitude(d,SlimeRoamRadius);
            return SectorWorld.Instance.ReachablePoint(SectorWorld.Instance.SurfacePoint(from),wanted,SlimeClotRadius+.08f);
        }
        Vector3 SweepClot(Vector3 from,Vector3 next)
        {
            Vector3 up=Vector3.up*SlimeClotRadius,d=next-from;
            if(d.sqrMagnitude>.000001f && Physics.CapsuleCast(from+up,from+up*1.05f,SlimeClotRadius*.98f,d.normalized,out var hit,d.magnitude+.02f,WorldMask,QueryTriggerInteraction.Ignore))
                return from+d.normalized*Mathf.Max(0,hit.distance-.025f);
            return next;
        }
        void TickSlimeSwarm(bool controlled)
        {
            var s=SlimeSwarm.Value;
            if(!slimeFloor.Equals(RunDirector.Instance.Floor.Value)) {ResetSlimeSwarm();return;}
            if(s.Phase==SlimeBodyPhase.Fusing)
            {
                if(controlled) {s.Phase=SlimeBodyPhase.Gathering;s.At=Now;SlimeSwarm.Value=s;return;}
                if(Now-s.At>=SlimeFusionSeconds)
                {
                    transform.position=s.MergePoint;nextSlimeSplitAt=Time.time+SlimeSplitCooldown;ResetSlimeSwarm();Recover();
                }
                return;
            }
            bool gathering=s.Phase==SlimeBodyPhase.Gathering;
            if(!gathering && Now>=s.EndsAt)
            {
                s.Phase=SlimeBodyPhase.Gathering;s.At=Now;s.MergePoint=s.Anchor;
                RunDirector.Instance.Attacks.Release(NetworkObjectId,Now);gathering=true;
                Telegraph.Value=false;
                for(int i=0;i<3;i++) {var c=s.Clot(i);c.Phase=SlimeClotPhase.Resting;c.At=Now;s.Set(i,c);}
            }
            bool attacking=false;
            for(int i=0;i<3;i++) {var c=s.Clot(i);if(c.Phase==SlimeClotPhase.Windup || c.Phase==SlimeClotPhase.Attacking) attacking=true;}
            var target=!gathering && !controlled ? (attacking ? windupTarget : SelectTarget()) : null;
            if(target) ObserveTarget(target);
            Vector3 intercept=target ? Forecast(target,EffectiveWindup+.45f) : s.Anchor;
            int first=attackTurn;
            bool allNear=true;
            for(int offset=0;offset<3;offset++)
            {
                int i=(first+offset)%3;
                var c=s.Clot(i);
                if(c.Phase==SlimeClotPhase.Windup)
                {
                    float remaining=(float)(c.At+c.Duration-Now);
                    if(remaining>AimLockLead && target && target.IsSpawned && target.Health.Value>0)
                    {
                        c.Point=Vector3.MoveTowards(c.Point,BoundedClotPoint(c.Position,Forecast(target,remaining+.45f),s.Anchor),AimSlewSpeed*Mathf.Min(Time.deltaTime,.1f));
                        StrikePoint.Value=c.Point;
                    }
                    if(Now>=c.At+c.Duration)
                    {
                        c.Phase=SlimeClotPhase.Attacking;c.At=Now;c.Origin=c.Position;c.Duration=.45f;c.Sequence++;
                        EnemySoundClientRpc(GameSound.EnemyStrike,c.Origin,audioTarget);
                    }
                }
                else if(c.Phase==SlimeClotPhase.Hopping || c.Phase==SlimeClotPhase.Attacking || c.Phase==SlimeClotPhase.Falling)
                {
                    float t=Mathf.Clamp01((float)(Now-c.At)/Mathf.Max(.01f,c.Duration));
                    float jump=c.Phase==SlimeClotPhase.Attacking ? 1.2f : c.Phase==SlimeClotPhase.Falling ? 0 : .65f;
                    Vector3 next=Vector3.Lerp(c.Origin,c.Point,t)+Vector3.up*Mathf.Sin(t*Mathf.PI)*jump;
                    c.Position=SweepClot(c.Position,next);
                    if(t>=1)
                    {
                        c.Position=SweepClot(c.Position,SectorWorld.Instance.SurfacePoint(c.Position));
                        if(c.Phase==SlimeClotPhase.Attacking)
                        {
                            if(Vector3.Distance(c.Position,c.Point)<.3f) DamageArea(c.Position,SlimeClotAttackRadius);
                            else CemeteryImpactClientRpc(c.Position,Vector3.up,1,.6f);
                            RunDirector.Instance.Attacks.Release(NetworkObjectId,Now);
                            Telegraph.Value=false;
                            nextClotAttackAt=Now+Mathf.Max(.35f,Spec.Recovery*Spec.RecoveryMultiplier);attackTurn=(i+1)%3;
                        }
                        c.Phase=SlimeClotPhase.Recovery;c.At=Now;c.Duration=gathering ? .08f : .25f+i*.08f;
                    }
                }
                else if(Now>=c.At+c.Duration)
                {
                    Vector3 goal=gathering ? s.MergePoint : target ? Forecast(target,.42f) : s.Anchor;
                    float distance=Vector3.Distance(c.Position,goal);
                    Vector3 landing=BoundedClotPoint(c.Position,intercept,s.Anchor);
                    if(target && !attacking && Now>=nextClotAttackAt && Time.time>=hammerStunUntil &&
                        FlatDistance(c.Position,intercept)<5 && FlatDistance(landing,intercept)<SlimeClotAttackRadius*.72f &&
                        RunDirector.Instance.Attacks.TryAcquire(NetworkObjectId,target.NetworkObjectId,Now,EffectiveWindup+.45+Spec.Recovery))
                    {
                        c.Phase=SlimeClotPhase.Windup;c.Origin=c.Position;c.Point=landing;c.At=Now;c.Duration=EffectiveWindup;c.Sequence++;attacking=true;
                        windupTarget=target;
                        Telegraph.Value=true;StrikePoint.Value=c.Point;StrikeRadius.Value=SlimeClotAttackRadius;
                        SoundEnemyWindup(c.Origin,target);
                    }
                    else if(!controlled && distance>(gathering ? .18f : 1.3f) && Time.time>=hammerStunUntil)
                    {
                        Vector3 waypoint=SectorWorld.Instance.Route(c.Position,goal,SlimeClotRadius+.08f);
                        Vector3 step=Vector3.ClampMagnitude(waypoint-c.Position,(gathering ? 1.65f : 1.35f)*MoveSpeedFactor);
                        if(!gathering) step+=new Vector3(Mathf.Sin((float)Now+i*2),0,Mathf.Cos((float)Now+i*2))*.26f;
                        c.Origin=c.Position;c.Point=BoundedClotPoint(c.Position,c.Position+step,s.Anchor);c.At=Now;c.Duration=gathering ? .32f : .42f;c.Phase=SlimeClotPhase.Hopping;c.Sequence++;
                    }
                }
                if(gathering && (Vector3.Distance(c.Position,s.MergePoint)>.45f || c.Phase==SlimeClotPhase.Hopping)) allNear=false;
                s.Set(i,c);
            }
            if(s.Phase==SlimeBodyPhase.Scattering && Now-s.At>=.55) s.Phase=SlimeBodyPhase.Dispersed;
            if(gathering && allNear) {s.Phase=SlimeBodyPhase.Fusing;s.At=Now;}
            // If the group cannot reunite through obstacles, keep routing; never teleport clots
            // through a closed gate or re-enable an empty central hurtbox on a timeout.
            transform.position=s.Phase==SlimeBodyPhase.Fusing ? s.MergePoint : (s.A.Position+s.B.Position+s.C.Position)/3;
            s.SampleAt=Now;SlimeSwarm.Value=s;SyncSlimeBodies();
        }
        void MoveDistributedBody(Vector3 delta)
        {
            var s=SlimeSwarm.Value;
            for(int i=0;i<3;i++) {var c=s.Clot(i);c.Position=SweepClot(c.Position,BoundedClotPoint(c.Position,c.Position+delta,s.Anchor));c.Phase=SlimeClotPhase.Recovery;c.At=Now;c.Duration=.3f;s.Set(i,c);}
            s.SampleAt=Now;SlimeSwarm.Value=s;SyncSlimeBodies();
        }
        void CancelClotAttacks()
        {
            if(!HasDistributedBody) return;var s=SlimeSwarm.Value;
            for(int i=0;i<3;i++)
            {
                var c=s.Clot(i);
                if(c.Phase==SlimeClotPhase.Attacking) {c.Origin=c.Position;c.Point=SectorWorld.Instance.SurfacePoint(c.Position);c.Phase=SlimeClotPhase.Falling;c.At=Now;c.Duration=.2f;c.Sequence++;s.Set(i,c);}
                else if(c.Phase==SlimeClotPhase.Windup) {c.Phase=SlimeClotPhase.Recovery;c.At=Now;c.Duration=.4f;c.Sequence++;s.Set(i,c);}
            }
            nextClotAttackAt=Now+.4;SlimeSwarm.Value=s;
        }
        void ResetSlimeSwarm()
        {
            if(IsServer && IsSpawned) SlimeSwarm.Value=new SlimeSwarmState{Sequence=SlimeSwarm.Value.Sequence};
            if(controller) controller.enabled=true;
            foreach(var go in clotBodies) if(go) {go.SetActive(false);}
        }
    }
}
