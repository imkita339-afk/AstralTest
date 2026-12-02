using System;
using System.Collections.Generic;
using Astral.Core;
using Unity.Netcode;
using UnityEngine;

namespace Astral
{
    public sealed partial class AstralEnemy
    {
        public const float CemeteryLaserSpeed=16;
        internal const int CemeteryBurstSize=3;
        internal const float CemeteryFollowupWindup=MinimumWindup;
        const float CemeteryShotPause=.10f;
        public const float StarMinimumClearance=.65f,StarMaximumClearance=2.15f,StarPreferredClearance=1.35f;
        public readonly NetworkVariable<CemeteryLaserState> CemeteryLaser=new NetworkVariable<CemeteryLaserState>();
        readonly NetworkVariable<CemeteryLaserState> cemeterySecondLaser=new NetworkVariable<CemeteryLaserState>();
        readonly NetworkVariable<CemeteryLaserState> cemeteryThirdLaser=new NetworkVariable<CemeteryLaserState>();
        readonly Dictionary<ulong,Vector3> laserPlayerCenters=new Dictionary<ulong,Vector3>();
        Vector3 flightVelocity,flightDestination;
        RunFloorState laserFloor;
        AstralPlayer burstTarget;
        uint cemeteryShotSequence;
        float nextFlightRoute;
        public Vector3 FlightVelocity => flightVelocity;
        public Vector3 FlightDestination => flightDestination;
        public bool IsCemeteryStar => Spec.Archetype==EnemyArchetype.FlyingStar;
        float CemeteryBurstDuration => (CemeteryBurstSize-1)*(CemeteryShotPause+CemeteryFollowupWindup)+Spec.AttackLength/CemeteryLaserSpeed;

        NetworkVariable<CemeteryLaserState> CemeteryShotSlot(int index) => index switch
        {
            1 => CemeteryLaser,
            2 => cemeterySecondLaser,
            3 => cemeteryThirdLaser,
            _ => throw new ArgumentOutOfRangeException(nameof(index))
        };
        internal CemeteryLaserState CemeteryShotAt(int index) => CemeteryShotSlot(index).Value;
        bool HasCemeteryBolts => CemeteryLaser.Value.Active || cemeterySecondLaser.Value.Active || cemeteryThirdLaser.Value.Active;

        void ResetCemeteryBurst()
        {
            burstTarget=null;cemeteryShotSequence=0;laserPlayerCenters.Clear();
            for(int index=1;index<=CemeteryBurstSize;index++) CemeteryShotSlot(index).Value=default;
        }

        void ManeuverStar(AstralPlayer target,bool recovering)
        {
            var world=SectorWorld.Instance;Vector3 floor=world.SurfacePoint(transform.position);
            if(Time.time>=nextPositionAt)
            {
                nextPositionAt=Time.time+Mathf.Max(.3f,Spec.RepositionInterval);
                var enemies=AstralEnemy.Snapshot;
                bool hasNearbyStar=Array.Exists(enemies,enemy=>enemy!=this && enemy.IsSpawned && enemy.Health.Value>0 &&
                    enemy.IsCemeteryStar && enemy.HomeZone.Value==HomeZone.Value && FlatDistance(enemy.transform.position,target.transform.position)<Spec.AwarenessRange);
                if(hasNearbyStar) ChooseFormationPosition(target,target.transform.position,true);
                else
                {
                    Vector3 away=transform.position-target.transform.position;away.y=0;
                    if(away.sqrMagnitude<.1f) away=transform.forward;
                    float preferred=Mathf.Min(Spec.PreferredRange,Spec.Reach*.8f);
                    float side=((NetworkObjectId&1)==0 ? 1 : -1);
                    float orbit=Mathf.Sin((float)Now*.4f+(NetworkObjectId%13))*.4f;
                    Vector3 wanted=target.transform.position+Quaternion.Euler(0,(24+orbit*20)*side,0)*away.normalized*preferred;
                    tacticalPosition=world.FindOpenPoint(world.NearestRoom(target.transform.position),wanted,controller.radius+.2f);
                }
            }
            // Ground navigation keeps room/door topology authoritative. The local leg has a
            // real vertical steering vector and capsule sweep, instead of changing a visual Y offset.
            if(Time.time>=nextFlightRoute)
            {
                nextFlightRoute=Time.time+.22f;
                flightDestination=world.Route(floor,tacticalPosition,controller.radius+.12f);
            }
            Vector3 groundGoal=flightDestination;
            if((groundGoal-floor).sqrMagnitude<.16f) groundGoal=floor;
            float altitude=StarPreferredClearance+Mathf.Sin((float)Now*.83f+(NetworkObjectId%17))*.42f;
            Vector3 goal=groundGoal+Vector3.up*altitude;
            Vector3 feet=target.transform.position;
            float support=PredictedFooting(feet,feet).y;
            float extraClearance=0;
            if(support>world.HeightAt(feet)+.3f)
            {
                // Rise to find a firing angle on a player holding an elevated deck.
                // The same capsule sweeps still apply to ceilings and the deck itself.
                goal.y=Mathf.Max(goal.y,Mathf.Min(support+altitude,groundGoal.y+Spec.AttackLength));
                extraClearance=Mathf.Clamp(goal.y-floor.y,0,Spec.AttackLength);
            }
            SteerStar(goal,TacticalSpeed*MoveSpeedFactor*(recovering ? .95f : 1),extraClearance);
            Vector3 facing=target.transform.position-transform.position;facing.y=0;
            if(facing.sqrMagnitude>.01f) transform.rotation=Quaternion.Slerp(transform.rotation,Quaternion.LookRotation(facing),Time.deltaTime*5);
        }
        void ReturnStarHome()
        {
            var world=SectorWorld.Instance;Vector3 floor=world.SurfacePoint(transform.position);
            if(Time.time>=nextFlightRoute)
            {
                nextFlightRoute=Time.time+.3f;
                flightDestination=world.Route(floor,homePosition,controller.radius+.12f);
            }
            SteerStar(flightDestination+Vector3.up*(StarPreferredClearance+Mathf.Sin((float)Now*.7f)*.16f),Spec.Speed*MoveSpeedFactor);
        }
        void StarCapsule(Vector3 root,out Vector3 bottom,out Vector3 top,out float radius)
        {
            radius=Mathf.Max(.05f,controller.radius-.025f);
            Vector3 center=root+controller.center;
            float half=Mathf.Max(0,controller.height*.5f-controller.radius);
            bottom=center-Vector3.up*half;top=center+Vector3.up*half;
        }
        bool StarLegClear(Vector3 delta,float extra=0)
        {
            float distance=delta.magnitude;if(distance<.0001f) return true;
            StarCapsule(transform.position,out var bottom,out var top,out float radius);
            return !Physics.CapsuleCast(bottom,top,radius,delta/distance,out _,distance+extra,WorldMask,QueryTriggerInteraction.Ignore);
        }
        void SteerStar(Vector3 goal,float speed,float extraClearance=0)
        {
            float dt=Mathf.Min(Time.deltaTime,.08f);if(dt<=0 || !controller.enabled) return;
            float ceiling=StarMaximumClearance+extraClearance;
            Vector3 desired=goal-transform.position;
            // Bounded acceleration: no abrupt vertical snap when the tactical route changes.
            desired=Vector3.ClampMagnitude(desired*2,speed);desired.y=Mathf.Clamp(desired.y,-2.1f,2.1f);
            Vector3 planar=new Vector3(desired.x,0,desired.z),best=Vector3.zero;
            float bestScore=float.NegativeInfinity;
            for(int i=0;i<9;i++)
            {
                float yaw=i==0 ? 0 : i==1 || i==3 ? 42 : i==2 || i==4 ? -42 : i==5 ? 78 : i==6 ? -78 : 0;
                Vector3 candidate=Quaternion.Euler(0,yaw,0)*planar;
                candidate.y=desired.y+(i==3 || i==4 || i==7 ? 1.65f : i==8 ? -1.65f : 0);
                candidate=Vector3.ClampMagnitude(candidate,speed);
                Vector3 probe=candidate*Mathf.Max(dt,.22f);
                float floor=SectorWorld.Instance.HeightAt(transform.position+probe),height=transform.position.y+probe.y-floor;
                if(height<StarMinimumClearance && candidate.y<0 || height>ceiling && candidate.y>0) continue;
                if(!StarLegClear(probe,.08f)) continue;
                float score=Vector3.Dot(candidate,desired.normalized)-Mathf.Abs(candidate.y-desired.y)*.22f;
                if(score>bestScore) { bestScore=score;best=candidate; }
            }
            flightVelocity=Vector3.MoveTowards(flightVelocity,best,10*dt);
            Vector3 step=flightVelocity*dt;
            float ground=SectorWorld.Instance.HeightAt(transform.position+step);
            // Rising from the original ground spawn is allowed; descending beneath terrain is not.
            step.y=Mathf.Clamp(step.y,Mathf.Min(0,ground+StarMinimumClearance-transform.position.y),Mathf.Max(0,ground+ceiling-transform.position.y));
            MoveStar(step);
        }
        CollisionFlags MoveStar(Vector3 delta)
        {
            // All motion including external fear/knockback still uses the original controller.
            StarCapsule(transform.position,out var bottom,out var top,out float radius);
            float distance=delta.magnitude;
            if(distance>.0001f && Physics.CapsuleCast(bottom,top,radius,delta/distance,out var hit,distance+.025f,WorldMask,QueryTriggerInteraction.Ignore))
                delta=delta.normalized*Mathf.Max(0,hit.distance-.026f);
            var flags=controller.Move(delta);
            if((flags&(CollisionFlags.Sides|CollisionFlags.Above))!=0) flightVelocity=Vector3.zero;
            return flags;
        }

        void TrackCemeteryBurst(AstralPlayer target)
        {
            burstTarget=target;
            laserFloor=RunDirector.Instance.Floor.Value;
            ObserveTarget(target);
        }

        bool PlanCemeteryShot(AstralPlayer target,byte index,out EnemyAttackState plan,double? scheduledAt=null)
        {
            double at=scheduledAt ?? Now+(index==1 ? EffectiveWindup : CemeteryFollowupWindup);
            Vector3 origin=CombatCenter;
            Vector3 aim=PredictLaserTarget(target,(float)(at-Now)),direction=(aim-origin).normalized;
            if(direction.sqrMagnitude<.01f) direction=transform.forward;
            float length=Spec.AttackLength;
            if(Physics.SphereCast(origin,Spec.LineWidth,direction,out var hit,length,WorldMask,QueryTriggerInteraction.Ignore)) length=hit.distance;
            plan=new EnemyAttackState{Phase=EnemyAttackPhase.Windup,Origin=origin,Point=origin+direction*length,Direction=direction,At=at,CemeteryShot=index};
            return Vector3.Distance(origin,aim)<=length+Spec.LineWidth;
        }

        // A laser warning turns toward the forecast at a bounded angular speed.
        EnemyAttackState SlewBeam(EnemyAttackState current,EnemyAttackState next)
        {
            float dt=Mathf.Min(Time.deltaTime,.1f);
            Vector3 direction=Vector3.RotateTowards(current.Direction,next.Direction,AimTurnSpeed*Mathf.Deg2Rad*dt,0).normalized;
            if(direction.sqrMagnitude<.01f) return next;
            float length=Spec.AttackLength;
            if(Physics.SphereCast(next.Origin,Spec.LineWidth,direction,out var hit,length,WorldMask,QueryTriggerInteraction.Ignore)) length=hit.distance;
            next.Direction=direction;next.Point=next.Origin+direction*length;
            return next;
        }
        void BeginCemeteryLaser(EnemyAttackState attack)
        {
            var slot=CemeteryShotSlot(Mathf.Max(1,(int)attack.CemeteryShot));
            Vector3 delta=attack.Point-attack.Origin;
            var shot=new CemeteryLaserState{Sequence=++cemeteryShotSequence,Active=true,Origin=attack.Origin,End=attack.Point,Position=attack.Origin,FiredAt=Now,SampleAt=Now,Speed=CemeteryLaserSpeed,Radius=Spec.LineWidth};
            if(!HasCemeteryBolts)
            {
                laserPlayerCenters.Clear();
                foreach(var player in RunDirector.Players) laserPlayerCenters[player.NetworkObjectId]=player.transform.position+Vector3.up*.9f;
            }
            laserFloor=RunDirector.Instance.Floor.Value;
            if(delta.sqrMagnitude>.0001f && Physics.SphereCast(shot.Origin,Spec.LineWidth,delta.normalized,out var hit,delta.magnitude,WorldMask,QueryTriggerInteraction.Ignore))
                shot.End=shot.Origin+delta.normalized*hit.distance;
            slot.Value=shot;
            attack.Phase=EnemyAttackPhase.Executing;attack.At=Now;Attack.Value=attack;
            flightVelocity=Vector3.zero;
            if(delta.sqrMagnitude<.0001f || Physics.CheckSphere(shot.Origin,Spec.LineWidth,WorldMask,QueryTriggerInteraction.Ignore))
                FinishCemeteryLaser(slot,shot,shot.Origin,Vector3.up,false,null);
        }

        void TickCemeteryLaser()
        {
            var attack=Attack.Value;
            if(attack.Phase!=EnemyAttackPhase.Windup && attack.Phase!=EnemyAttackPhase.Executing) return;
            if((attack.CemeteryShot!=0 || HasCemeteryBolts) && !laserFloor.Equals(RunDirector.Instance.Floor.Value)) { CancelAttack();return; }
            bool targetAvailable=burstTarget && burstTarget.IsSpawned && burstTarget.Health.Value>0;
            if(targetAvailable) ObserveTarget(burstTarget);
            TickCemeteryBolts();
            if(attack.Phase==EnemyAttackPhase.Windup)
            {
                RefreshStrikeAim(attack);
                if(Now>=attack.At) Execute();
                return;
            }
            if(attack.CemeteryShot>0 && attack.CemeteryShot<CemeteryBurstSize && targetAvailable && burstTarget.Health.Value>0)
            {
                if(Now>=attack.At+CemeteryShotPause)
                {
                    // A later shot can be blocked by cover without extending or cancelling the burst.
                    PlanCemeteryShot(burstTarget,(byte)(attack.CemeteryShot+1),out var next);
                    SetStrikeWarning(next,burstTarget);
                }
                return;
            }
            if(!HasCemeteryBolts) { burstTarget=null;Recover(); }
        }

        void TickCemeteryBolts()
        {
            if(!HasCemeteryBolts) return;
            var players=RunDirector.Players;
            for(int index=1;index<=CemeteryBurstSize;index++)
            {
                var slot=CemeteryShotSlot(index);
                if(slot.Value.Active) TickCemeteryBolt(slot,slot.Value,players);
            }
            foreach(var player in players) laserPlayerCenters[player.NetworkObjectId]=player.transform.position+Vector3.up*.9f;
        }

        void TickCemeteryBolt(NetworkVariable<CemeteryLaserState> slot,CemeteryLaserState shot,AstralPlayer[] players)
        {
            Vector3 path=shot.End-shot.Origin;float length=path.magnitude;
            float distance=Mathf.Min(length,(float)Math.Max(0,Now-shot.FiredAt)*shot.Speed);
            Vector3 next=length>.0001f ? shot.Origin+path*(distance/length) : shot.End;
            Vector3 segment=next-shot.Position;float travel=segment.magnitude;
            float first=1.00001f;Vector3 normal=-path.normalized;AstralPlayer victim=null;bool worldHit=false;
            if(Physics.CheckSphere(shot.Position,shot.Radius,WorldMask,QueryTriggerInteraction.Ignore)) { first=0;worldHit=true; }
            else if(travel>.00001f && Physics.SphereCast(shot.Position,shot.Radius,segment/travel,out var hit,travel,WorldMask,QueryTriggerInteraction.Ignore))
            { first=hit.distance/travel;normal=hit.normal;worldHit=true; }
            foreach(var player in players)
            {
                if(player.Health.Value<=0) continue;
                Vector3 center=player.transform.position+Vector3.up*.9f;
                // Teleports/floor transitions must not sweep the player across the whole room.
                if(!laserPlayerCenters.TryGetValue(player.NetworkObjectId,out var before) || (center-before).sqrMagnitude>9) before=center;
                if(CemeteryProjectileMath.SweepSphere(shot.Position-before,next-center,shot.Radius+.38f,out float at) && at<first)
                { first=at;victim=player;worldHit=false;normal=(Vector3.Lerp(shot.Position,next,at)-Vector3.Lerp(before,center,at)).normalized; }
            }
            if(first<=1)
            {
                Vector3 point=Vector3.Lerp(shot.Position,next,first);
                // Mark stopped before callbacks; one shot can never deal repeated/piercing damage.
                FinishCemeteryLaser(slot,shot,point,normal,worldHit || victim,victim);
                if(victim && !victim.TryVelumProjectile(point)) victim.ReceiveDamage(AttackDamage,shot.Origin);
                return;
            }
            if(distance>=length-.0001f) FinishCemeteryLaser(slot,shot,next,-path.normalized,true,null);
            else { shot.Position=next;shot.SampleAt=Now;slot.Value=shot; }
        }
        void FinishCemeteryLaser(NetworkVariable<CemeteryLaserState> slot,CemeteryLaserState shot,Vector3 point,Vector3 normal,bool impact,AstralPlayer victim)
        {
            shot.Active=false;shot.Hit=impact;shot.HitPlayer=victim;shot.Position=point;shot.End=point;shot.SampleAt=Now;shot.Victim=victim ? victim.NetworkObjectId : 0;slot.Value=shot;
            if(impact) CemeteryImpactClientRpc(point,normal,0,.7f);
        }
        void CancelCemeteryLaser()
        {
            burstTarget=null;
            for(int index=1;index<=CemeteryBurstSize;index++)
            {
                var slot=CemeteryShotSlot(index);var shot=slot.Value;
                if(!shot.Active) continue;
                shot.Active=false;shot.Hit=false;shot.HitPlayer=false;shot.End=shot.Position;shot.SampleAt=Now;slot.Value=shot;
            }
            laserPlayerCenters.Clear();
        }
        [ClientRpc] void CemeteryImpactClientRpc(Vector3 point,Vector3 normal,int style,float radius)
        { CemeteryImpactVfx.Emit(point,normal,style,radius); }
    }

}
