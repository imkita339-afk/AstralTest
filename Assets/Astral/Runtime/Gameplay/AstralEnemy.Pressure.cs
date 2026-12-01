using System.Linq;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    // Pressure against ranged play and against a hero standing on props.
    // - Aggro memory: a hit from afar provokes the enemy (and its pack) and widens its leash.
    // - Kiting: far melee closes faster, more so while the target runs away, and aims at the
    //   runner's path instead of trailing it. Melee spacing and pacing inside reach are unchanged.
    // - Perched target: ground melee leaps onto the prop (Variant 2), ranged answers keep firing,
    //   and enemies with no answer leave the hero's line of fire instead of waiting under it.
    public sealed partial class AstralEnemy
    {
        // ------------------------------------------------------------------ aggro memory
        const float ProvokeMemory=9,ProvokedLeash=1.6f,PackAlertRadius=12;
        float provokedUntil;
        AstralPlayer provoker;
        bool Provoked => Time.time<provokedUntil && provoker && provoker.Health.Value>0;
        float LeashRange => Spec.AwarenessRange*(Provoked ? ProvokedLeash : 1);

        void Provoke(AstralPlayer source,bool alertPack=true)
        {
            if(!IsServer || !source) return;
            bool fresh=!Provoked;
            provoker=source;provokedUntil=Time.time+ProvokeMemory;
            if(!fresh || !alertPack) return;
            // Reacts at once instead of finishing its old plan; nearby pack members join in.
            nextPositionAt=0;
            foreach(var ally in Snapshot)
                if(ally!=this && ally.IsSpawned && ally.Health.Value>0 && FlatDistance(ally.transform.position,transform.position)<PackAlertRadius)
                    ally.Provoke(source,false);
        }

        bool Hunts(AstralPlayer player)
        {
            if(!player || player.Health.Value<=0) return false;
            Vector3 feet=player.transform.position;
            if(FlatDistance(feet,homePosition)>=LeashRange) return false;
            return FlatDistance(feet,transform.position)<Spec.AwarenessRange || Provoked && player==provoker;
        }

        // ------------------------------------------------------------------ kiting pressure
        // Positive while the target opens the gap to this enemy (m/s).
        float TargetRetreatSpeed(AstralPlayer target)
        {
            Vector3 away=Flat(target.transform.position-transform.position);
            return away.sqrMagnitude<.01f ? 0 : Vector3.Dot(Flat(targetVelocity),away.normalized);
        }

        float ClosingFactor(AstralPlayer target,float distance)
        {
            if(distance<=Spec.Reach+2) return 1;
            if(Spec.Role==EnemyRole.Artillery) return 1.22f;
            float far=Mathf.Clamp01((distance-Spec.Reach-2)/6);
            float kite=Mathf.Clamp01(TargetRetreatSpeed(target)/5);
            return 1.22f+.1f*far+.16f*kite;
        }

        // Far melee cuts a runner off instead of trailing it.
        float PursuitLead(AstralPlayer target,bool ranged)
        {
            if(ranged) return .48f;
            float distance=FlatDistance(transform.position,target.transform.position);
            return Mathf.Lerp(.72f,1.45f,Mathf.Clamp01((distance-Spec.Reach-2)/10));
        }

        // Waiting at its slot, a skirmisher sways sideways instead of standing still.
        Vector3 IdleSway(AstralPlayer target)
        {
            if(Spec.Role!=EnemyRole.Artillery && Spec.Role!=EnemyRole.Flanker) return Vector3.zero;
            Vector3 toTarget=Flat(target.transform.position-transform.position);
            if(toTarget.sqrMagnitude<.01f) return Vector3.zero;
            float side=Mathf.Sin(Time.time*1.7f+NetworkObjectId*1.3f)>0 ? 1 : -1;
            return Vector3.Cross(Vector3.up,toTarget.normalized)*side*.32f;
        }

        // ------------------------------------------------------------------ elevation
        const float PerchHeight=.85f,PerchConfirm=.35f,PerchGrace=.45f;
        AstralPlayer perchedTarget;
        float perchedSince=-1,perchSeenAt=-100,perchFrame=-1;
        bool perchedResult;

        // Standing on a prop or ledge above this enemy, for more than a hop.
        bool PerchedAbove(AstralPlayer target)
        {
            if(!target || IsCemeteryStar || Spec.Archetype==EnemyArchetype.InfectedWyrm) return false;
            if(perchFrame==Time.frameCount && perchedTarget==target) return perchedResult;
            float now=Time.time;
            if(target!=perchedTarget) { perchedTarget=target;perchedSince=-1;perchSeenAt=-100; }
            Vector3 feet=target.transform.position;
            Vector3 footing=PredictedFooting(feet,feet);
            bool standing=feet.y-footing.y<.6f;
            float ground=SectorWorld.Instance.HeightAt(feet);
            if(standing && footing.y-ground>PerchHeight && footing.y-transform.position.y>PerchHeight)
            { if(perchedSince<0) perchedSince=now;perchSeenAt=now; }
            else if(now-perchSeenAt>PerchGrace || standing && footing.y-transform.position.y<=PerchHeight) perchedSince=-1;
            perchFrame=Time.frameCount;
            perchedResult=perchedSince>=0 && now-perchedSince>PerchConfirm;
            return perchedResult;
        }

        // Standing on a prop itself (after a leap or a cube jump).
        bool OffGround => transform.position.y-SectorWorld.Instance.HeightAt(transform.position)>.3f;
        // Off the landscape the navigation grid does not apply: walk straight and fall off edges.
        void MoveOffGround(Vector3 horizontal)
        {
            horizontal.y=-Mathf.Max(.05f,12*Time.deltaTime);
            controller.Move(horizontal);
        }

        // Body-rooted ground attacks cannot reach a hero on a prop above them.
        bool GroundRooted => Circular || Spec.Archetype==EnemyArchetype.CleanerCrab;
        // Second attacks that can hit a hero standing on a prop.
        bool VariantReachesPerch => Spec.Archetype is EnemyArchetype.FlyingStar or EnemyArchetype.StarSlime or EnemyArchetype.CleanerCrab or
            EnemyArchetype.MushroomEye or EnemyArchetype.CoilRobot or EnemyArchetype.InfectedBeetle;

        // ------------------------------------------------------------------ leap strike
        const byte LeapVariant=2;
        const float LeapRange=7.5f,LeapRise=3.6f,LeapFlight=.62f,LeapRadius=1.8f,LeapCooldown=2.4f;
        double leapReadyAt;

        bool CanLeap => !Charging && !IsCemeteryStar && !HasDistributedBody && Spec.Role!=EnemyRole.Artillery &&
            Spec.Archetype is EnemyArchetype.Legacy or EnemyArchetype.CoilRobot or EnemyArchetype.CleanerCrab or EnemyArchetype.StarSlime;

        bool LeapReachable(AstralPlayer target)
        {
            Vector3 feet=target.transform.position;
            return PredictedFooting(feet,feet).y-transform.position.y<=LeapRise;
        }

        Vector3 LeapArc(Vector3 origin,Vector3 landing,float t)
        {
            float rise=Mathf.Max(0,landing.y-origin.y);
            return Vector3.Lerp(origin,landing,t)+Vector3.up*(4*t*(1-t)*(1.2f+.45f*rise));
        }

        bool LeapArcClear(Vector3 origin,Vector3 landing)
        {
            float radius=controller.radius-controller.skinWidth;
            float half=Mathf.Max(0,controller.height*.5f-controller.radius);
            Vector3 previous=origin;
            for(int i=1;i<=14;i++)
            {
                Vector3 next=LeapArc(origin,landing,i/14f),step=next-previous,center=previous+controller.center;
                if(Physics.CapsuleCast(center-Vector3.up*half,center+Vector3.up*half,radius,step.normalized,out _,step.magnitude,WorldMask,QueryTriggerInteraction.Ignore)) return false;
                previous=next;
            }
            return true;
        }

        bool PlanLeap(AstralPlayer target,Vector3 origin,float lead,out Vector3 landing)
        {
            Vector3 aim=PredictedFooting(target.transform.position,Forecast(target,lead));
            Vector3 toward=Flat(aim-origin);
            Vector3 direction=toward.sqrMagnitude>.01f ? toward.normalized : transform.forward;
            // Land beside the hero on the same surface; on a narrow top, land on the hero's spot.
            landing=PredictedFooting(aim,aim-direction*Mathf.Min(controller.radius+.45f,toward.magnitude));
            if(Mathf.Abs(landing.y-aim.y)>.35f) landing=aim;
            if(FlatDistance(origin,landing)>LeapRange+1 || landing.y-origin.y>LeapRise) return false;
            return LeapArcClear(origin,landing);
        }

        bool TryLeap(AstralPlayer target)
        {
            if(!CanLeap || Now<leapReadyAt || TrainingTarget.Value || OffGround || !HasAimHistory()) return false;
            Vector3 origin=transform.position;
            if(FlatDistance(origin,target.transform.position)>LeapRange || !LeapReachable(target)) return false;
            float windup=Mathf.Max(MinimumWindup+.1f,EffectiveWindup);
            if(!PlanLeap(target,origin,windup+LeapFlight,out var landing)) return false;
            if(!RunDirector.Instance.Attacks.TryAcquire(NetworkObjectId,target.NetworkObjectId,Now,windup+LeapFlight+.6f)) return false;
            Vector3 direction=Flat(landing-origin);
            var plan=new EnemyAttackState{Phase=EnemyAttackPhase.Windup,Variant=LeapVariant,Origin=origin,Point=landing,
                Direction=direction.sqrMagnitude>.01f ? direction.normalized : transform.forward,At=Now+windup};
            SetStrikeWarning(plan,target);
            StrikeRadius.Value=LeapRadius;
            groundVelocity=Vector3.zero;recoilRemaining=0;struck.Clear();
            leapReadyAt=Now+windup+LeapFlight+LeapCooldown+(NetworkObjectId%4)*.25;
            return true;
        }

        void TickLeap(EnemyAttackState s)
        {
            if(s.Phase==EnemyAttackPhase.Windup)
            {
                // The landing follows the hero at the readable slew speed, then locks.
                if(windupTarget && windupTarget.IsSpawned && windupTarget.Health.Value>0 && Now<s.At-AimLockLead)
                {
                    ObserveTarget(windupTarget);
                    if(PlanLeap(windupTarget,s.Origin,(float)(s.At-Now)+LeapFlight,out var landing))
                    {
                        s.Point=Vector3.MoveTowards(s.Point,landing,AimSlewSpeed*Mathf.Min(Time.deltaTime,.1f));
                        Vector3 direction=Flat(s.Point-s.Origin);
                        if(direction.sqrMagnitude>.01f) s.Direction=direction.normalized;
                        ApplyStrikeAim(s);
                    }
                }
                if(Now<s.At) return;
                if(!LeapArcClear(transform.position,s.Point)) { Recover();return; }
                EnemySoundClientRpc(GameSound.EnemyStrike,s.Origin,audioTarget);
                s.Phase=EnemyAttackPhase.Executing;s.Origin=transform.position;s.At=Now;Attack.Value=s;
                return;
            }
            float t=Mathf.Clamp01((float)(Now-s.At)/LeapFlight);
            controller.Move(LeapArc(s.Origin,s.Point,t)-transform.position);
            if(t<1) return;
            Vector3 footing=PredictedFooting(transform.position,transform.position);
            if(Vector3.Distance(footing,transform.position)<.45f) controller.Move(footing-transform.position);
            DamageArea(transform.position,LeapRadius);
            Recover();
        }

        // ------------------------------------------------------------------ cover
        // No way to reach the perched hero right now: stay out of its line of fire.
        bool ShouldTakeCover(AstralPlayer target)
        {
            if(Spec.Role==EnemyRole.Artillery || Lobs || Spec.Archetype is EnemyArchetype.EnergyCube or EnemyArchetype.InfectedWyrm) return false;
            if(CanLeap && LeapReachable(target)) return false;
            if(VariantReachesPerch && Now>=variantReadyAt-1.5) return false;
            return true;
        }

        void ChooseCoverPosition(AstralPlayer target)
        {
            var world=SectorWorld.Instance;
            Vector3 hero=target.transform.position,eye=hero+Vector3.up*1.4f;
            int zone=world.NearestRoom(transform.position);
            Vector3 away=Flat(transform.position-hero);
            float start=away.sqrMagnitude>.01f ? Mathf.Atan2(away.z,away.x) : NetworkObjectId*1.7f;
            var allies=Snapshot.Where(e=>e!=this && e.IsSpawned && e.Health.Value>0).ToArray();
            Vector3 previous=tacticalPosition,choice=transform.position;
            float best=float.NegativeInfinity;
            for(int i=0;i<10;i++)
            {
                float angle=start+(i-4.5f)*Mathf.PI/7,range=8+(i%3)*1.6f;
                Vector3 wanted=hero+new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle))*range;
                Vector3 candidate=world.FindOpenPoint(zone,wanted,controller.radius+.2f);
                if(FlatDistance(candidate,homePosition)>LeashRange+3 || FlatDistance(candidate,wanted)>3.5f) continue;
                Vector3 body=candidate+Vector3.up*(Spec.BodySize*.5f+Spec.HoverHeight);
                float score=Physics.Linecast(eye,body,WorldMask,QueryTriggerInteraction.Ignore) ? 10 : 0;
                score-=FlatDistance(candidate,transform.position)*.25f;
                foreach(var ally in allies) score-=Mathf.Max(0,2.8f-FlatDistance(candidate,ally.transform.position))*3;
                score+=Mathf.Max(0,3-FlatDistance(candidate,previous))*.8f;
                if(score>best) { best=score;choice=candidate; }
            }
            tacticalPosition=choice;
        }
    }
}
