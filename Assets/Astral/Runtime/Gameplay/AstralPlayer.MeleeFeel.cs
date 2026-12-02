using System;
using System.Collections.Generic;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    // Shared feel of the close-range weapons: wider hit regions, Flow per struck target,
    // a short queue that lands multi-target impacts in swing order, the weapon's weight on
    // the body and a local hit-stop of the hero's presentation clock.
    public sealed partial class AstralPlayer
    {
        // ------------------------------------------------------------ hit regions
        // Added to the reach and sector of every melee hit test (not to the drawn weapon).
        internal const float MeleeReachPadding=.45f, MeleeArcPadding=18;

        // ------------------------------------------------------------ Flow per target
        // The first target of an ordinary attack pays 3 Flow, every further one 2 more.
        const int MeleeFlowTargets=6;
        internal static float MeleeFlowFor(int index) => index<=0 ? 3 : index<MeleeFlowTargets ? 2 : 0;
        internal static float MeleeFlowForTargets(int count)
        {
            float total=0;
            for(int i=0;i<count;i++) total+=MeleeFlowFor(i);
            return total;
        }
        void GainMeleeFlow(int index)
        {
            if(!IsServer) return;
            float gain=MeleeFlowFor(index);
            if(gain>0) Flow.Value=Mathf.Min(MaxFlow,Flow.Value+gain);
        }

        // ------------------------------------------------------------ impact queue (server)
        // Several targets of one swing are struck one after another along the swing,
        // so the contact flashes and damage numbers read as a sweep rather than a single pop.
        const float ImpactSpacing=.045f, ImpactChainLimit=.24f;
        readonly List<(double At,int Order,Action Apply)> queuedImpacts=new List<(double,int,Action)>();
        int impactChain=int.MinValue, impactOrder, impactChainSerial;
        double impactChainStart, impactChainLast;
        int NewImpactChain() => --impactChainSerial;

        void QueueImpact(int chain,Action apply)
        {
            double now=CombatTime;
            if(chain!=impactChain || now-impactChainLast>ImpactChainLimit)
            { impactChain=chain;impactChainStart=now;impactChainLast=now-ImpactSpacing; }
            double at=Math.Max(now,Math.Min(impactChainLast+ImpactSpacing,impactChainStart+ImpactChainLimit));
            impactChainLast=at;
            if(at<=now) { apply();return; }
            queuedImpacts.Add((at,++impactOrder,apply));
        }
        void TickQueuedImpacts()
        {
            if(queuedImpacts.Count==0) return;
            if(Health.Value<=0 || !IsSpawned) { queuedImpacts.Clear();return; }
            double now=CombatTime;
            while(true)
            {
                int pick=-1;
                for(int i=0;i<queuedImpacts.Count;i++)
                {
                    var item=queuedImpacts[i];
                    if(item.At>now) continue;
                    if(pick<0 || item.At<queuedImpacts[pick].At || item.At==queuedImpacts[pick].At && item.Order<queuedImpacts[pick].Order) pick=i;
                }
                if(pick<0) return;
                var apply=queuedImpacts[pick].Apply;
                queuedImpacts.RemoveAt(pick);
                apply();
            }
        }
        // Ascending along a swing that travels left to right as seen from behind the hero.
        static float SweepOrder(Vector3 forward,Vector3 offset,bool leftToRight)
        {
            forward.y=0;offset.y=0;
            if(forward.sqrMagnitude<.0001f || offset.sqrMagnitude<.0001f) return 0;
            float angle=Vector3.SignedAngle(forward,offset,Vector3.up);
            return leftToRight ? angle : -angle;
        }
        static bool Alive(AstralEnemy enemy) => enemy && enemy.IsSpawned && enemy.Health.Value>0;

        // Ordinary sector attack of the remaining melee forms (and the Emitter beam).
        int StrikeSector(Vector3 source,Vector3 direction,List<(AstralEnemy Enemy,Vector3 Point)> contacts,float damage,float decay,
            bool alternate,bool ranged,WeaponTechnique technique,PlanetAttack planetAttack)
        {
            if(ranged) contacts.Sort((a,b)=>(a.Point-source).sqrMagnitude.CompareTo((b.Point-source).sqrMagnitude));
            else contacts.Sort((a,b)=>SweepOrder(direction,a.Point-source,true).CompareTo(SweepOrder(direction,b.Point-source,true)));
            int count=ranged && !alternate ? Mathf.Min(1,contacts.Count) : contacts.Count;
            int chain=NewImpactChain();
            for(int i=0;i<count;i++)
            {
                var (enemy,contact)=contacts[i];
                int index=i;
                QueueImpact(chain,()=>
                {
                    if(!Alive(enemy)) return;
                    var struck=new WeaponContact(enemy,contact);
                    if(enemy.TakeWeaponDamage(damage,this,alternate ? DamageMove.Alternate : DamageMove.Hit,
                        planetAttack:planetAttack,planetContact:contact)<=0) return;
                    PresentNonHammerContact(source,contact,technique,struck,index==0);
                    if(decay>0 && enemy && enemy.IsSpawned) enemy.ApplyDecay(decay,this,WeaponDamage(DamageMove.Decay));
                    GainMeleeFlow(index);
                });
            }
            return count;
        }

        // ------------------------------------------------------------ hit-stop (every client)
        // The hero's weapon pose reads a presentation clock that halts for a few frames on a
        // contact and then catches up slightly faster. Gameplay time and the world never slow.
        const float MaxHitStopLag=.13f, HitStopRecovery=.55f;
        float hitStopLag, hitStopFrom, hitStopUntil;
        int hitStopFrame=-1;
        internal double PresentationTime
        {
            get
            {
                AdvanceHitStop();
                return CombatTime-hitStopLag;
            }
        }
        void AdvanceHitStop()
        {
            if(hitStopFrame==Time.frameCount) return;
            hitStopFrame=Time.frameCount;
            float now=Time.time,dt=Time.deltaTime;
            if(now>=hitStopFrom && now-dt<hitStopUntil && hitStopUntil>hitStopFrom)
            {
                float frozen=Mathf.Min(now,hitStopUntil)-Mathf.Max(now-dt,hitStopFrom);
                hitStopLag=Mathf.Min(MaxHitStopLag,hitStopLag+Mathf.Max(0,frozen));
                if(now>=hitStopUntil) hitStopLag=Mathf.MoveTowards(hitStopLag,0,(now-hitStopUntil)*HitStopRecovery);
            }
            else hitStopLag=Mathf.MoveTowards(hitStopLag,0,dt*HitStopRecovery);
        }
        internal void BeginHitStop(bool heavy,bool first,float startsIn=0)
        {
            if(AstralSession.Instance && AstralSession.Instance.ReducedEffects) return;
            float seconds=heavy ? .085f : .055f;
            float from=Time.time+Mathf.Max(0,startsIn);
            if(from<hitStopUntil && from>=hitStopFrom-.02f)
            {
                // Later targets of the same swing add a short beat each.
                hitStopUntil=Mathf.Max(hitStopUntil,Mathf.Min(from+(first ? seconds : seconds*.4f),hitStopFrom+MaxHitStopLag));
                return;
            }
            if(!first) seconds*=.45f;
            hitStopFrom=from;hitStopUntil=from+seconds;
        }
        internal static float HitStopHold(bool heavy,bool first) => (heavy ? .085f : .055f)*(first ? 1 : .55f);

        // ------------------------------------------------------------ weapon weight (owner)
        // Each blow carries the body a little forward and drags the step while the attack
        // plays: light blades a little, the hammer a lot.
        float weightSlow=1, weightSlowUntil;
        int weightSwordSeen, weightHammerSeen;
        internal float MeleeMoveFactor => Time.time<weightSlowUntil ? weightSlow : 1;

        void ApplyWeaponWeight(Vector3 aim,float distance,float seconds,float slow,float slowFor,float delay=0)
        {
            if(!IsOwner || !Motor || Health.Value<=0) return;
            Vector3 flat=Vector3.ProjectOnPlane(aim,Vector3.up);
            if(flat.sqrMagnitude<.0001f) flat=transform.forward;
            flat.y=0;flat.Normalize();
            if(distance>0 && seconds>0) Motor.Surge(flat*(2*distance/seconds),seconds,delay);
            if(slow<1)
            {
                weightSlow=Time.time<weightSlowUntil ? Mathf.Min(weightSlow,slow) : slow;
                weightSlowUntil=Mathf.Max(weightSlowUntil,Time.time+delay+slowFor);
            }
        }
        // Called every owner frame before the motor moves.
        void TickWeaponWeight()
        {
            if(!IsOwner) return;
            if(HasSword)
            {
                var stroke=Sword.Value;
                if(stroke.Action==SwordAction.Slash && stroke.Sequence!=weightSwordSeen)
                {
                    weightSwordSeen=stroke.Sequence;
                    float into=SwordMotion.SlashStart*stroke.Duration;
                    float lead=Mathf.Max(0,into-(float)(CombatTime-stroke.Began))*.8f;
                    // Sword and katana: a medium blade. The katana is a touch lighter.
                    if(HasKatana) ApplyWeaponWeight(stroke.Aim,.30f,.17f,.74f,stroke.Duration,lead);
                    else ApplyWeaponWeight(stroke.Aim,.36f,.18f,.68f,stroke.Duration,lead);
                }
            }
            else if(Form.Value==WeaponForm.Heavy && HammerSpec)
            {
                var state=Hammer.Value;
                if(state.Sequence!=weightHammerSeen && (state.Action==HammerAction.Light || state.Action==HammerAction.Heavy || state.Action==HammerAction.Throw))
                {
                    weightHammerSeen=state.Sequence;
                    float delay=Mathf.Max(0,(float)(state.HitAt-CombatTime)-.07f);
                    // The head drags the whole body after it; the axe is longer but a little lighter.
                    if(state.Action==HammerAction.Light) ApplyWeaponWeight(state.Aim,HammerIsAxe ? .72f : .85f,.24f,1,0,delay);
                    else if(state.Action==HammerAction.Heavy && !HammerIsAxe) ApplyWeaponWeight(state.Aim,.6f,.22f,1,0,delay);
                    else if(state.Action==HammerAction.Throw) ApplyWeaponWeight(state.Aim,.42f,.2f,.7f,.35f,Mathf.Max(0,(float)(state.Launched-CombatTime)-.05f));
                }
            }
        }
        // The remaining hand-held forms, applied when the owner swings.
        void ApplyFormWeight(Vector3 aim,bool alternate)
        {
            float interval=Weapon.Interval/(1+Stats[AttributeKind.Reson]*StarProgression.AttackPerPoint);
            float scale=alternate ? 1.4f : 1;
            switch(Form.Value)
            {
                case WeaponForm.Twin: ApplyWeaponWeight(aim,.22f*scale,.12f,.86f,interval*.6f,.04f);break;
                case WeaponForm.Aegis: ApplyWeaponWeight(aim,.48f*scale,.2f,.6f,interval*.8f,.06f);break;
                case WeaponForm.Emitter: ApplyWeaponWeight(aim,0,0,.9f,interval*.4f);break;
                case WeaponForm.Imprint: ApplyWeaponWeight(aim,.12f,.12f,.88f,.25f);break;
                default: ApplyWeaponWeight(aim,.3f*scale,.16f,.78f,interval*.6f,.05f);break;
            }
        }

        // ------------------------------------------------------------ lunge slide (owner)
        // A lunge that started in the air and touched a surface glides a little further.
        int slideSequence;
        bool slideAirborneStart, slideTouched, slideDone;
        const float LungeSlideSpeed=6.2f, LungeSlideSeconds=.3f;
        void TrackLungeStart(SwordStroke stroke)
        {
            if(stroke.Sequence==slideSequence) return;
            slideSequence=stroke.Sequence;slideDone=false;slideTouched=false;
            slideAirborneStart=Motor && !Motor.Grounded && !HammerGround(out _,.35f);
        }
        void StartLungeSlide(Vector3 aim)
        {
            if(slideDone) return;
            slideDone=true;
            Vector3 flat=Vector3.ProjectOnPlane(aim,Vector3.up);
            if(flat.sqrMagnitude<.0001f) return;
            Motor.Surge(flat.normalized*LungeSlideSpeed,LungeSlideSeconds);
        }
    }
}
