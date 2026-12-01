using System.Linq;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    public sealed partial class AstralEnemy
    {
        Vector3 homePosition,tacticalPosition,previousTargetPosition,targetVelocity,lastSampleVelocity;
        AstralPlayer trackedTarget;
        float previousTargetAt,nextPositionAt,nextTargetAt,turnRate,observedSince;
        Vector3 groundVelocity;
        public const float AimLockLead=.5f;
        const float MinimumWindup=AimLockLead+.15f;
        public float EffectiveWindup => Mathf.Max(MinimumWindup,Spec.Windup*Spec.WindupMultiplier);
        public Vector3 EstimatedTargetVelocity => targetVelocity;
        public Vector3 TacticalDestination => tacticalPosition;
        public float TacticalSpeed => Mathf.Clamp(Spec.Speed*Spec.TacticalSpeedMultiplier,4.8f,8.2f);
        public bool IsEngaged => IsSpawned && Health.Value>0 && RunDirector.Players.Any(Hunts);
        static float FlatDistance(Vector3 a,Vector3 b) { a.y=b.y=0;return Vector3.Distance(a,b); }
        AstralPlayer SelectTarget()
        {
            if(trackedTarget && Hunts(trackedTarget) && Time.time<nextTargetAt) return trackedTarget;
            nextTargetAt=Time.time+.35f;
            var allies=AstralEnemy.Snapshot;
            bool provoked=Provoked;
            return RunDirector.Players.Where(Hunts)
                .OrderBy(p=>FlatDistance(p.transform.position,transform.position)+allies.Count(e=>e!=this && e.trackedTarget==p)*3-(p==trackedTarget ? 2 : 0)-(provoked && p==provoker ? 4 : 0)).FirstOrDefault();
        }
        // Windowed motion samples: owner-authoritative remote transforms arrive in bursts, so a
        // frame-to-frame difference is noise. The estimate spans ~0.3 s and reports how steady it is.
        const int AimSampleCapacity=10;
        const float AimWindow=.32f,MaxObservedSpeed=11,MaxTurnRate=1.8f,MaxLeadSweep=1.1f,AbsoluteLeadCap=7;
        readonly Vector3[] aimSamplePosition=new Vector3[AimSampleCapacity];
        readonly float[] aimSampleTime=new float[AimSampleCapacity];
        int aimSampleCount,aimSampleHead;
        float aimSteadiness=1;
        public float AimSteadiness => aimSteadiness;
        void PushAimSample(Vector3 position,float time)
        {
            aimSampleHead=(aimSampleHead+1)%AimSampleCapacity;
            aimSamplePosition[aimSampleHead]=position;aimSampleTime[aimSampleHead]=time;
            aimSampleCount=Mathf.Min(aimSampleCount+1,AimSampleCapacity);
        }
        int AimSample(int age) => (aimSampleHead-age+AimSampleCapacity*2)%AimSampleCapacity;
        void ObserveTarget(AstralPlayer target)
        {
            float now=Time.time,dt=now-previousTargetAt;
            if(target==trackedTarget && dt<.05f) return;
            Vector3 position=target.transform.position;
            Vector3 movement=position-previousTargetPosition;
            if(target!=trackedTarget || dt>.55f || movement.magnitude>32*dt+.45f)
            {
                observedSince=now;
                targetVelocity=lastSampleVelocity=Vector3.zero;
                turnRate=0;aimSteadiness=1;aimSampleCount=0;
                PushAimSample(position,now);
            }
            else
            {
                PushAimSample(position,now);
                // The oldest sample inside the window, and one near its middle.
                int oldest=0;
                for(int age=1;age<aimSampleCount;age++) { if(now-aimSampleTime[AimSample(age)]>AimWindow) break;oldest=age; }
                if(oldest>=2)
                {
                    int middle=oldest/2;
                    Vector3 a=aimSamplePosition[AimSample(oldest)],m=aimSamplePosition[AimSample(middle)],b=position;
                    float ta=aimSampleTime[AimSample(oldest)],tm=aimSampleTime[AimSample(middle)];
                    Vector3 early=m-a,late=b-m;early.y=late.y=0;
                    early/=Mathf.Max(.02f,tm-ta);late/=Mathf.Max(.02f,now-tm);
                    Vector3 window=b-a;window.y=0;window/=Mathf.Max(.04f,now-ta);
                    // A dash is evidence of a heading, not sustained travel at dash speed.
                    Vector3 sample=Vector3.ClampMagnitude(window*.4f+late*.6f,MaxObservedSpeed);
                    float rate=0,steady;
                    if(early.sqrMagnitude>2.25f && late.sqrMagnitude>2.25f)
                    {
                        float angle=Vector3.SignedAngle(early,late,Vector3.up);
                        steady=Mathf.Clamp01(Vector3.Dot(early.normalized,late.normalized));
                        if(Mathf.Abs(angle)<35) rate=Mathf.Clamp(angle*Mathf.Deg2Rad/Mathf.Max(.04f,(now-ta)*.5f),-MaxTurnRate,MaxTurnRate);
                    }
                    else steady=early.sqrMagnitude<2.25f && late.sqrMagnitude<2.25f ? 1 : .45f; // standing still is predictable; starting/stopping is not
                    float blend=1-Mathf.Exp(-14*dt);
                    targetVelocity=Vector3.Lerp(targetVelocity,sample,blend);
                    turnRate=Mathf.Lerp(turnRate,rate,1-Mathf.Exp(-6*dt));
                    aimSteadiness=Mathf.Lerp(aimSteadiness,steady,1-Mathf.Exp(-5*dt));
                    lastSampleVelocity=sample;
                }
            }
            trackedTarget=target;previousTargetPosition=position;previousTargetAt=now;
        }
        bool HasAimHistory()
        {
            float age=Time.time-observedSince;
            if(targetVelocity.sqrMagnitude<=4) return age>=.14f;
            // The drill locks an eruption point before it dives.
            if(Spec.Archetype==EnemyArchetype.DrillWorm && Mathf.Abs(turnRate)>.35f) return age>=.62f;
            return age>=.38f;
        }
        Vector3 Forecast(AstralPlayer target,float seconds)
        {
            float t=Mathf.Max(0,seconds)*Spec.AimLead;
            // Lead only as far as the observed motion is steady and recent: erratic strafing is
            // aimed at the body, so the danger marker stays attached to the player.
            float trust=Mathf.Lerp(.3f,1,aimSteadiness)*Mathf.Clamp01((Time.time-observedSince)/.45f);
            Vector3 velocity=targetVelocity*trust;
            Vector3 lead=velocity*t;
            if(Mathf.Abs(turnRate)>.3f && velocity.sqrMagnitude>2.25f)
            {
                // Integrate a bounded constant turn. An unbounded sweep wraps behind the player.
                float sweep=Mathf.Clamp(turnRate*t,-MaxLeadSweep,MaxLeadSweep),rate=sweep/Mathf.Max(.001f,t);
                lead=(velocity*Mathf.Sin(sweep)+Vector3.Cross(Vector3.up,velocity)*(1-Mathf.Cos(sweep)))/rate;
            }
            Vector3 position=target.transform.position;
            float cap=Mathf.Min(Spec.MaxLeadDistance,AbsoluteLeadCap,2.5f+.32f*FlatDistance(transform.position,position));
            return position+Vector3.ClampMagnitude(lead,cap);
        }
        public Vector3 PredictTarget(AstralPlayer target) => PredictTarget(target,EffectiveWindup);
        Vector3 PredictTarget(AstralPlayer target,float windup)
        {
            if(IsCemeteryStar) return PredictLaserTarget(target,windup);
            float time=windup;
            if(Spec.Archetype==EnemyArchetype.DrillWorm) time+=DrillContact;
            else if(Charging)
            {
                // The charge moves along the ground, unlike the star's bolt.
                float speed=Mathf.Max(1,Spec.ChargeSpeed*MoveSpeedFactor);
                float lo=0,hi=Spec.AttackLength/speed;
                for(int i=0;i<7;i++)
                {
                    float mid=(lo+hi)*.5f;
                    if(FlatDistance(transform.position,Forecast(target,time+mid))>speed*mid) lo=mid;
                    else hi=mid;
                }
                time+=hi;
            }
            else if(Lobs || Spec.Archetype==EnemyArchetype.EnergyCube)
                time+=Spec.TravelTime;
            else if(Spec.Archetype==EnemyArchetype.InfectedBeetle)
                time+=FlatDistance(transform.position,target.transform.position)/BeetleDartSpeed;
            return PredictedFooting(target.transform.position,Forecast(target,time));
        }
        Vector3 PredictLaserTarget(AstralPlayer target,float windup)
        {
            Vector3 muzzle=CombatCenter,feet=target.transform.position;
            float airborne=Mathf.Max(0,feet.y-PredictedFooting(feet,feet).y);
            Vector3 Aim(float flight)
            {
                Vector3 point=target==trackedTarget ? Forecast(target,windup+flight) : feet;
                return PredictedFooting(feet,point)+Vector3.up*(.9f+airborne);
            }
            float lo=0,hi=Spec.AttackLength/CemeteryLaserSpeed;
            for(int i=0;i<8;i++)
            {
                float mid=(lo+hi)*.5f;
                if(Vector3.Distance(muzzle,Aim(mid))>CemeteryLaserSpeed*mid) lo=mid;
                else hi=mid;
            }
            return Aim(hi);
        }
        static bool TryFooting(Vector3 feet,float rise,float drop,out RaycastHit support)
        {
            return Physics.Raycast(feet+Vector3.up*rise,Vector3.down,out support,rise+drop,WorldMask,QueryTriggerInteraction.Ignore) &&
                support.normal.y>=.707f;
        }
        static Vector3 PredictedFooting(Vector3 feet,Vector3 point)
        {
            var world=SectorWorld.Instance;
            Vector3 ground=world.SurfacePoint(point);
            if(TryFooting(feet,.35f,2.6f,out var support) && support.point.y>world.HeightAt(feet)+.18f)
            {
                // Only keep the elevated support while the observed path remains over it.
                var above=new Vector3(point.x,support.point.y+1,point.z);
                if(support.collider.Raycast(new Ray(above,Vector3.down),out var landing,2) && landing.normal.y>=.707f)
                    return landing.point;
            }
            return ground;
        }
        bool FiringLaneClear(Vector3 aim)
        {
            if(Spec.Role!=EnemyRole.Artillery) return true;
            Vector3 from=CombatCenter,to=IsCemeteryStar ? aim : aim+Vector3.up*.9f;
            Vector3 d=to-from;
            foreach(var ally in AstralEnemy.Snapshot)
            {
                if(ally==this || !ally.IsSpawned || ally.Health.Value<=0) continue;
                float t=Vector3.Dot(ally.CombatCenter-from,d)/Mathf.Max(.01f,d.sqrMagnitude);
                if(t>.08f && t<.9f && Vector3.Distance(ally.CombatCenter,from+d*t)<ally.Spec.BodySize*.5f+.5f) return false;
            }
            return true;
        }
        void Maneuver(bool recovering)
        {
            var target=SelectTarget();if(!target) { ReturnHome();return; }
            ObserveTarget(target);
            if(Spec.Archetype==EnemyArchetype.InfectedWyrm) { GlideWyrm(Forecast(target,.3f),recovering);return; }
            if(Time.time-observedSince<.15f) return;
            if(IsCemeteryStar) { ManeuverStar(target,recovering);return; }
            if(Time.time>=nextPositionAt)
            {
                nextPositionAt=Time.time+Mathf.Max(.3f,Spec.RepositionInterval)+(NetworkObjectId%3)*.06f;
                bool ranged=Spec.Role==EnemyRole.Artillery;
                Vector3 predicted=Forecast(target,PursuitLead(target,ranged));
                if(PerchedAbove(target) && ShouldTakeCover(target)) ChooseCoverPosition(target);
                else if(Spec.Archetype==EnemyArchetype.StarSlime || Spec.Archetype==EnemyArchetype.CleanerCrab)
                {
                    // Cut the chord across a runner's path. These attacks are rooted at the body.
                    float arrival=Mathf.Clamp(FlatDistance(transform.position,target.transform.position)/TacticalSpeed,.25f,1.3f);
                    var world=SectorWorld.Instance;
                    Vector3 intercept=Forecast(target,arrival+EffectiveWindup);
                    // Keep the precise intercept on walkable slopes. The navigation grid is
                    // only a fallback when the direct route is obstructed.
                    tacticalPosition=world.CanTraverse(transform.position,intercept,controller.radius+.12f) ? intercept :
                        world.FindOpenPoint(world.NearestRoom(intercept),intercept,controller.radius+.15f);
                }
                else ChooseFormationPosition(target,predicted,ranged);
            }
            bool offGround=OffGround;
            Vector3 waypoint;
            if(offGround)
            {
                // On a prop beside the hero: hold close instead of walking back to a ground slot.
                Vector3 toHero=Flat(target.transform.position-transform.position);
                bool sameLevel=Mathf.Abs(target.transform.position.y-transform.position.y)<.6f;
                waypoint=sameLevel ? transform.position+toHero-toHero.normalized*Mathf.Min(toHero.magnitude,1.3f) : tacticalPosition;
            }
            else waypoint=SectorWorld.Instance.Route(transform.position,tacticalPosition,controller.radius+.12f);
            Vector3 direction=waypoint-transform.position;direction.y=0;
            Vector3 separation=Vector3.zero;
            foreach(var other in AstralEnemy.Snapshot)
            {
                if(other==this || !other.IsSpawned) continue;
                Vector3 d=transform.position-other.transform.position;d.y=0;float safe=(Spec.BodySize+other.Spec.BodySize)*.5f+.6f;
                if(d.sqrMagnitude>.01f && d.magnitude<safe) separation+=d.normalized*(safe-d.magnitude);
            }
            Vector3 movement=Vector3.ClampMagnitude(direction,.9f)+separation;
            if(direction.magnitude<.4f && separation.sqrMagnitude<.01f) movement=recovering ? Vector3.zero : IdleSway(target);
            float closing=ClosingFactor(target,FlatDistance(transform.position,target.transform.position));
            movement=Vector3.ClampMagnitude(movement,1)*TacticalSpeed*closing*MoveSpeedFactor*(recovering ? .95f : 1);
            if(Spec.Archetype==EnemyArchetype.StarSlime) movement=SlimeCrawlVelocity(movement,Time.deltaTime);
            else movement=PursuitVelocity(movement,Time.deltaTime);
            if(offGround) MoveOffGround(movement*Time.deltaTime);
            else
            {
                Vector3 end=SectorWorld.Instance.ReachablePoint(transform.position,transform.position+movement*Time.deltaTime,controller.radius+.08f);
                Move(end-transform.position);
            }
            // Moving fast: look along the path, then turn to the target when closing in.
            Vector3 toTarget=target.transform.position-transform.position;toTarget.y=0;
            float travel=Mathf.Clamp01((movement.magnitude-1.5f)/4)*Mathf.Clamp01((toTarget.magnitude-Spec.Reach)/6);
            Vector3 facing=Spec.Archetype==EnemyArchetype.StarSlime && movement.sqrMagnitude>.4f ? movement : Vector3.Slerp(toTarget.normalized,movement.normalized,travel);facing.y=0;
            if(facing.sqrMagnitude>.01f) transform.rotation=Quaternion.RotateTowards(transform.rotation,Quaternion.LookRotation(facing),Time.deltaTime*Mathf.Lerp(420,160,travel));
        }
        // Bounded acceleration and braking: no frame-to-frame snaps when the waypoint changes.
        Vector3 PursuitVelocity(Vector3 desired,float dt)
        {
            bool braking=Vector3.Dot(groundVelocity,desired)<groundVelocity.sqrMagnitude*.5f;
            groundVelocity=Vector3.MoveTowards(groundVelocity,desired,dt*(braking ? 30 : 19));
            return groundVelocity;
        }
        void ChooseFormationPosition(AstralPlayer target,Vector3 predicted,bool ranged)
        {
            float preferred=ranged ? Mathf.Min(Spec.PreferredRange,Spec.Reach*.8f) : Circular ? Spec.AreaRadius*.65f : Charging ? 6 : 1.6f;
            var allies=AstralEnemy.Snapshot.Where(e=>e!=this && e.IsSpawned && e.Health.Value>0).ToArray();
            int zone=SectorWorld.Instance.NearestRoom(predicted);
            Vector3 current=transform.position-predicted;current.y=0;
            float start=Mathf.Atan2(current.z,current.x),best=float.NegativeInfinity;
            // Pack members reserve different sectors: pressure, a flank, and the escape lane.
            int slot=(int)(NetworkObjectId%3)-1;
            float travelAngle=targetVelocity.sqrMagnitude>1 ? Mathf.Atan2(targetVelocity.z,targetVelocity.x) : start;
            float desired=ranged ? travelAngle+Mathf.PI+slot*1.9f : travelAngle+slot*1.25f;
            Vector3 previousChoice=tacticalPosition;
            bool keepsChoice=trackedTarget==target && previousChoice!=Vector3.zero && FlatDistance(previousChoice,predicted)<preferred+4;
            tacticalPosition=transform.position;
            // Evaluate a ring, rather than all enemies collapsing onto the player's current position.
            for(int i=0;i<12;i++)
            {
                float angle=start+(i-5.5f)*Mathf.PI/6;
                Vector3 wanted=predicted+new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle))*preferred;
                Vector3 candidate=SectorWorld.Instance.FindOpenPoint(zone,wanted,controller.radius+.2f);
                if(FlatDistance(candidate,homePosition)>Spec.AwarenessRange+3 || FlatDistance(candidate,wanted)>3) continue;
                float score=-FlatDistance(candidate,transform.position)*.12f-Mathf.Abs(FlatDistance(candidate,predicted)-preferred)*2;
                score-=Mathf.Abs(Mathf.DeltaAngle(angle*Mathf.Rad2Deg,desired*Mathf.Rad2Deg))*.028f;
                if(Physics.Linecast(candidate+Vector3.up*(Spec.BodySize*.5f+Spec.HoverHeight),target.transform.position+Vector3.up,WorldMask,QueryTriggerInteraction.Ignore)) score-=15;
                foreach(var ally in allies)
                {
                    float allyDistance=FlatDistance(candidate,ally.transform.position);
                    score-=Mathf.Max(0,2.8f-allyDistance)*3;
                    bool hasReservedPosition=ally.trackedTarget==target && ally.tacticalPosition!=Vector3.zero;
                    if(hasReservedPosition)
                        score-=Mathf.Max(0,2.8f-FlatDistance(candidate,ally.tacticalPosition))*3;
                    if(ranged && ally.Spec.Role==EnemyRole.Artillery)
                    {
                        Vector3 allyPosition=hasReservedPosition ? ally.tacticalPosition : ally.transform.position;
                        float difference=Vector3.Angle(Vector3.ProjectOnPlane(candidate-predicted,Vector3.up),
                            Vector3.ProjectOnPlane(allyPosition-predicted,Vector3.up));
                        score-=Mathf.Max(0,75-difference)*.15f;
                    }
                }
                // Stable alternating preference creates flanks without frame-random dithering.
                score+=Mathf.Sin(angle+(NetworkObjectId%7)*.9f)*.8f;
                // Hysteresis: a slightly better slot is not worth turning around for.
                if(keepsChoice) score+=Mathf.Max(0,3-FlatDistance(candidate,previousChoice))*.9f;
                if(score>best) { best=score;tacticalPosition=candidate; }
            }
        }
        void DrawAttackAnticipation(EnemyAttackState state)
        {
            if(!body) return;
            body.localRotation=Quaternion.identity;
            float size=Spec.BodySize*(Boss.Value ? 1.5f : 1);
            float charge=state.Phase==EnemyAttackPhase.Windup ? Mathf.Clamp01(1-(float)(state.At-Now)/EffectiveWindup) : 0;
            Vector3 scale=new Vector3(1+charge*.12f,1-charge*.16f,1+charge*.12f)*size;
            body.localScale=Vector3.Lerp(body.localScale,scale,1-Mathf.Exp(-18*Time.deltaTime));
            body.localPosition=Vector3.up*(body.localScale.y*.5f+Spec.HoverHeight);
        }
        void ReturnHome()
        {
            targetVelocity=groundVelocity=Vector3.zero;trackedTarget=null;nextPositionAt=0;
            if(Spec.Archetype==EnemyArchetype.InfectedWyrm) { GlideWyrm(homePosition,true);return; }
            if(IsCemeteryStar) { ReturnStarHome();return; }
            if(FlatDistance(transform.position,homePosition)<1) return;
            if(OffGround) { MoveOffGround(Vector3.ClampMagnitude(Flat(homePosition-transform.position),Spec.Speed*Time.deltaTime));return; }
            Vector3 waypoint=SectorWorld.Instance.Route(transform.position,homePosition,controller.radius+.12f);
            Vector3 d=waypoint-transform.position;d.y=0;Move(Vector3.ClampMagnitude(d,Spec.Speed*Time.deltaTime));
        }
    }
}
