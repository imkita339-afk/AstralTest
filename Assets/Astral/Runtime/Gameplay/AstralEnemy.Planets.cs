using System.Collections.Generic;
using UnityEngine;

namespace Astral
{
    public sealed partial class AstralEnemy
    {
        sealed class PlanetControl
        {
            public AstralPlayer Source;
            public int Item,Epoch;
            public float Until,Amount;
            public Vector3 Direction;
            // Set by a weapon: no planet has to stay active for it.
            public bool Weapon;
        }
        readonly List<PlanetControl> planetSlows=new List<PlanetControl>();
        PlanetControl planetFear,planetKnockback;
        internal bool HasPlanetSlow => PlanetSlowMultiplier<.999f || Time.time<slowUntil && slowAmount>0;
        internal bool IsPlanetWindup => Attack.Value.Phase==EnemyAttackPhase.Windup || Boss.Value && Telegraph.Value;

        internal void InterruptPlanetWindup()
        {
            if(!IsServer || !IsSpawned || Boss.Value || IsBoss || Attack.Value.Phase!=EnemyAttackPhase.Windup) return;
            CancelAttack();
            if(RunDirector.Instance) Recover();
        }
        float PlanetSlowMultiplier
        {
            get
            {
                float slow=0;
                foreach(var status in planetSlows) if(PlanetControlValid(status)) slow=Mathf.Max(slow,status.Amount);
                return 1-slow;
            }
        }
        bool PlanetControlValid(PlanetControl status) => status!=null && Time.time<status.Until && status.Source && (status.Weapon || status.Source.IsPlanetSourceActive(status.Item,status.Epoch));
        public void ApplyPlanetSlow(AstralPlayer source,int item,int epoch,float amount,float duration)
        {
            if(!IsServer || !IsSpawned || Health.Value<=0 || !source || !source.IsPlanetSourceActive(item,epoch)) return;
            var existing=planetSlows.Find(s=>s.Source==source && s.Item==item);
            if(existing==null) { existing=new PlanetControl{Source=source,Item=item};planetSlows.Add(existing); }
            existing.Epoch=epoch;existing.Amount=Mathf.Clamp01(amount);existing.Until=Time.time+duration;
        }
        public void ApplyPlanetFear(AstralPlayer source,int item,int epoch,float duration)
        {
            if(!IsServer || !IsSpawned || Health.Value<=0 || Boss.Value || IsBoss || InDrillCombo || TrainingTarget.Value || !source || !source.IsPlanetSourceActive(item,epoch)) return;
            CancelAttack();nextPositionAt=0;
            planetFear=new PlanetControl{Source=source,Item=item,Epoch=epoch,Until=Time.time+duration};
        }
        public void ApplyPlanetKnockback(AstralPlayer source,int item,int epoch,Vector3 origin,float distance,float duration)
        {
            if(!IsServer || !IsSpawned || Health.Value<=0 || InDrillCombo || TrainingTarget.Value || !controller || (!controller.enabled && !HasDistributedBody) || !source || !source.IsPlanetSourceActive(item,epoch)) return;
            Vector3 direction=(HasDistributedBody ? ClosestDamageCenter(origin) : transform.position)-origin;direction.y=0;
            if(direction.sqrMagnitude<.01f) direction=source.transform.forward;
            CancelAttack();nextPositionAt=0;
            planetKnockback=new PlanetControl{Source=source,Item=item,Epoch=epoch,Until=Time.time+duration,Direction=direction.normalized,Amount=distance/Mathf.Max(.05f,duration)};
        }
        // Картечь · Отбой: light enemies only, and the shove ends by itself.
        internal void WeaponShove(AstralPlayer source,float distance,float duration,float largestBody)
        {
            if(!IsServer || !IsSpawned || Health.Value<=0 || Boss.Value || IsBoss || InDrillCombo || TrainingTarget.Value || !controller || !controller.enabled && !HasDistributedBody) return;
            if(Spec.Role==EnemyRole.Warden || Spec.BodySize>largestBody) return;
            Vector3 direction=Vector3.ProjectOnPlane((HasDistributedBody ? ClosestDamageCenter(source.transform.position) : transform.position)-source.transform.position,Vector3.up);
            if(direction.sqrMagnitude<.01f) direction=source.transform.forward;
            CancelAttack();nextPositionAt=0;
            planetKnockback=new PlanetControl{Source=source,Weapon=true,Until=Time.time+duration,Direction=direction.normalized,Amount=distance/Mathf.Max(.05f,duration)};
        }
        // Runs on the server before the attack state machine. It never teleports or writes a transform.
        bool TickPlanetControl()
        {
            planetSlows.RemoveAll(s=>!PlanetControlValid(s));
            if(!PlanetControlValid(planetKnockback)) planetKnockback=null;
            if(!PlanetControlValid(planetFear) || Boss.Value || IsBoss) planetFear=null;
            if(!RunDirector.Instance || RunDirector.Ended(RunDirector.Instance.Phase.Value)) { ClearPlanetControl();return false; }
            if(TrainingTarget.Value) { planetFear=planetKnockback=null;return false; }
            if(planetKnockback!=null)
            {
                // Move dispatches to the bounded/swept clot bodies. A disabled,
                // empty root must not veto their impulse through root navigation.
                if(HasDistributedBody)
                { Move(planetKnockback.Direction*planetKnockback.Amount*Time.deltaTime);return true; }
                Vector3 start=transform.position;
                Vector3 wanted=start+planetKnockback.Direction*planetKnockback.Amount*Time.deltaTime;
                Vector3 reachable=SectorWorld.Instance.ReachablePoint(start,wanted,controller.radius+.1f);
                Move(reachable-start);
                return true;
            }
            if(planetFear==null) return false;
            Vector3 away=transform.position-planetFear.Source.transform.position;away.y=0;
            if(away.sqrMagnitude<.01f) away=transform.forward;
            away.Normalize();
            Vector3 best=transform.position;
            float bestScore=float.NegativeInfinity;
            // Test escape directions through the same terrain navigation used by regular pursuit.
            // If a wall blocks the direct escape, prefer a traversable lateral route instead.
            for(int i=0;i<7;i++)
            {
                float angle=(i==0 ? 0 : ((i+1)/2)*40*(i%2==0 ? -1 : 1));
                Vector3 direction=Quaternion.Euler(0,angle,0)*away;
                Vector3 desired=transform.position+direction*3;
                Vector3 reachable=SectorWorld.Instance.ReachablePoint(transform.position,desired,controller.radius+.12f);
                Vector3 flat=reachable-transform.position;flat.y=0;
                float score=flat.magnitude+Vector3.Dot(flat,away)*1.5f;
                if(score>bestScore) { bestScore=score;best=reachable; }
            }
            Vector3 waypoint=SectorWorld.Instance.Route(transform.position,best,controller.radius+.12f);
            Vector3 move=waypoint-transform.position;move.y=0;
            Move(Vector3.ClampMagnitude(move,TacticalSpeed*MoveSpeedFactor*Time.deltaTime));
            if(move.sqrMagnitude>.01f) transform.rotation=Quaternion.Slerp(transform.rotation,Quaternion.LookRotation(move),Time.deltaTime*12);
            return true;
        }
        void ClearPlanetControl() { planetSlows.Clear();planetFear=planetKnockback=null; }
    }
}
