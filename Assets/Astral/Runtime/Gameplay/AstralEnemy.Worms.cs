using UnityEngine;

namespace Astral
{
    public sealed partial class AstralEnemy
    {
        const float DrillRepeatWindup=1.05f, DrillBreachTime=1f, DrillContact=.32f;
        float WormSize => Spec.BodySize*(Boss.Value ? 1.5f : 1f);
        float DrillDepth => WormSize*2.45f+.55f;
        bool InDrillCombo => Attack.Value.DrillPass!=0;
        internal bool DrillHidden => InDrillCombo && SectorWorld.Instance &&
            CombatCenter.y<SectorWorld.Instance.HeightAt(transform.position);
        bool drillHit,drillWasHidden;
        float wyrmSpeed;

        // When and where the drill worm next breaks the surface: the server time its head crosses the ground
        // in the current breach (or the one being wound up) and the centre of that breach's damage area.
        // surfacing: where the head comes out, a little before the damage centre along the breach.
        internal bool DrillEmergence(out Vector3 point,out Vector3 surfacing,out double at,out float radius)
        {
            var s=Attack.Value;
            point=surfacing=s.Point;radius=Spec.AreaRadius;at=0;
            if(s.DrillPass==0 || (s.Phase!=EnemyAttackPhase.Windup && s.Phase!=EnemyAttackPhase.Executing)) return false;
            // The head follows y = lerp(-depth, 1.4, sin(pi t)) through the breach (TickDrillBreach).
            float depth=DrillDepth;
            float rise=Mathf.Asin(Mathf.Clamp01(depth/(1.40f+depth)))/Mathf.PI;
            at=s.At+rise*DrillBreachTime;
            surfacing=s.Point+s.Direction*(2*rise-1);
            return true;
        }

        void FlyWyrm()
        {
            var phase=Attack.Value.Phase;
            float beat=(float)Now*1.52f+NetworkObjectId%13;
            float clearance=1.40f+.49f*Mathf.Sin(beat)+.15f*Mathf.Sin(beat*.61f);
            if(phase==EnemyAttackPhase.Windup)
            {
                float progress=1-Mathf.Clamp01((float)(Attack.Value.At-Now)/EffectiveWindup);
                clearance=Mathf.Lerp(clearance+.24f,.52f,Mathf.SmoothStep(0,1,progress));
            }
            if(phase==EnemyAttackPhase.Executing) clearance=.34f;
            float y=SectorWorld.Instance.HeightAt(transform.position)+clearance;
            controller.Move(Vector3.up*(y-transform.position.y)*(1-Mathf.Exp(-Time.deltaTime*(phase==EnemyAttackPhase.Executing ? 11 : 4))));
        }

        void GlideWyrm(Vector3 center,bool circle)
        {
            var world=SectorWorld.Instance;
            Vector3 floor=world.SurfacePoint(transform.position);
            float side=(NetworkObjectId&1)==0 ? 1 : -1;
            if(Time.time>=nextFlightRoute)
            {
                nextFlightRoute=Time.time+.19f;
                Vector3 radial=Vector3.ProjectOnPlane(floor-center,Vector3.up);
                if(radial.sqrMagnitude<.01f) radial=-transform.forward;
                Vector3 goal=circle ? center+Quaternion.AngleAxis(62*side,Vector3.up)*radial.normalized*5.4f : center;
                tacticalPosition=world.ReachablePoint(center,goal,controller.radius+.12f);
                flightDestination=world.Route(floor,tacticalPosition,controller.radius+.12f);
            }
            Vector3 desired=Vector3.ProjectOnPlane(flightDestination-floor,Vector3.up);
            float dt=Time.deltaTime;
            if(desired.sqrMagnitude<.04f) { wyrmSpeed=0;return; }
            float wave=Mathf.Sin((float)Now*2.1f+NetworkObjectId%13)*22;
            Vector3 heading=Quaternion.AngleAxis(wave,Vector3.up)*desired.normalized;
            transform.rotation=Quaternion.RotateTowards(transform.rotation,Quaternion.LookRotation(heading),135*dt);
            float alignment=Mathf.Clamp01(Vector3.Dot(heading,transform.forward));
            float speed=TacticalSpeed*MoveSpeedFactor*Mathf.Lerp(.38f,1,alignment);
            wyrmSpeed=Mathf.MoveTowards(wyrmSpeed,speed,11*dt);
            Move(transform.forward*Mathf.Min(wyrmSpeed*dt,desired.magnitude));
        }

        EnemyAttackState DrillAttack(AstralPlayer target,byte pass,EnemyAttackState? current=null)
        {
            var world=SectorWorld.Instance;
            var origin=current?.Origin ?? world.SurfacePoint(transform.position);
            double at=current?.At ?? Now+(pass==1 ? EffectiveWindup : DrillRepeatWindup);
            float wind=(float)(at-Now);
            Vector3 aim=target ? Forecast(target,wind+DrillContact) : Attack.Value.Point;
            Vector3 toward=Vector3.ProjectOnPlane(aim-origin,Vector3.up);
            Vector3 point=world.ReachablePoint(origin,origin+Vector3.ClampMagnitude(toward,Spec.AttackLength),controller.radius+.12f);
            Vector3 direction=Vector3.ProjectOnPlane(point-origin,Vector3.up).normalized;
            if(direction.sqrMagnitude<.01f) direction=transform.forward;
            float span=WormSize*1.32f;
            if(pass>1 && FlatDistance(origin,point)<span*1.7f && Attack.Value.Direction.sqrMagnitude>.01f)
                direction=current.HasValue ? current.Value.Direction.normalized : Quaternion.AngleAxis(76,Vector3.up)*Attack.Value.Direction.normalized;
            float radius=controller.radius+.12f;
            float room=DrillArcRoom(origin,point,direction,span,radius);
            if(room<span*.7f)
            {
                Vector3 across=Vector3.Cross(Vector3.up,direction);
                float sideways=DrillArcRoom(origin,point,across,span,radius);
                if(sideways>room) { direction=across;room=sideways; }
            }
            direction*=room;
            return new EnemyAttackState{Phase=EnemyAttackPhase.Windup,DrillPass=pass,Origin=origin,Point=point,Direction=direction,At=at};
        }

        static float DrillArcRoom(Vector3 origin,Vector3 point,Vector3 direction,float span,float radius)
        {
            var world=SectorWorld.Instance;
            float front=FlatDistance(point,world.ReachablePoint(point,point+direction*span,radius));
            float back=FlatDistance(point,world.ReachablePoint(point,point-direction*span,radius));
            float reach=Mathf.Min(front,back);
            return world.CanTraverse(origin,point-direction*reach,radius) ? reach : 0;
        }

        void AdvanceBurrow(EnemyAttackState s)
        {
            float wind=s.DrillPass==1 ? EffectiveWindup : DrillRepeatWindup;
            float t=Mathf.Clamp01(1-(float)(s.At-Now)/wind);
            float sink=s.DrillPass==1 ? Mathf.SmoothStep(0,1,Mathf.InverseLerp(0,.42f,t)) : 1;
            float travel=Mathf.SmoothStep(0,1,1-Mathf.Clamp01((float)(s.At-Now)/AimLockLead));
            Vector3 p=Vector3.Lerp(s.Origin,s.Point-s.Direction,travel);
            transform.position=SectorWorld.Instance.SurfacePoint(p,-DrillDepth*sink);
        }

        void TickDrillBreach(EnemyAttackState s,float elapsed)
        {
            float t=Mathf.Clamp01(elapsed/DrillBreachTime);
            float crest=Mathf.Sin(t*Mathf.PI);
            float baseHeight=s.DrillPass==3 && t>.5f ? .04f : -DrillDepth;
            float y=Mathf.Lerp(baseHeight,1.40f,crest);
            transform.position=SectorWorld.Instance.SurfacePoint(s.Point+s.Direction*(2*t-1),y);
            if(!drillHit && t>=DrillContact)
            {
                drillHit=true;
                EnemySoundClientRpc(GameSound.EnemyStrike,s.Point,audioTarget);
                DamageArea(s.Point,Spec.AreaRadius);
            }
            if(t<1) return;
            if(s.DrillPass==3) { Recover();return; }
            var target=trackedTarget;
            if(target && (target.Health.Value<=0 || FlatDistance(target.transform.position,homePosition)>Spec.AwarenessRange))
                target=null;
            if(target) ObserveTarget(target);
            LockStrike(DrillAttack(target,(byte)(s.DrillPass+1)),target);
        }
    }
}
