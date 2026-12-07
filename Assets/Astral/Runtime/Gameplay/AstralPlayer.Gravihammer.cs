using System.Collections.Generic;
using System.Linq;
using Astral.Core;
using Unity.Netcode;
using UnityEngine;

namespace Astral
{
    public sealed partial class AstralPlayer
    {
        public readonly NetworkVariable<HammerBranch> HammerSpecialization=new NetworkVariable<HammerBranch>();
        public readonly NetworkVariable<HammerMastery> HammerTechnique=new NetworkVariable<HammerMastery>();
        public readonly NetworkVariable<HammerState> Hammer=new NetworkVariable<HammerState>();
        public GravihammerAsset HammerSpec => Catalog.Gravihammer;
        public double CombatTime => NetworkManager && NetworkManager.IsListening ? NetworkManager.ServerTime.Time : Time.timeAsDouble;
        public bool HammerBusy => Form.Value==WeaponForm.Heavy && Hammer.Value.Action!=HammerAction.Idle && CombatTime<Hammer.Value.Ends;
        public bool HammerIsAxe => HammerSpecialization.Value==HammerBranch.Axe;
        public bool HammerSpin => HammerBusy && Hammer.Value.Action==HammerAction.Spin;
        public float HammerMoveFactor => !HammerBusy ? 1 : HammerSpin ? GravihammerRules.SpinMoveFactor : Hammer.Value.Action==HammerAction.Charge ? .72f : CombatTime<Hammer.Value.HitAt ? .42f : .6f;
        public float HammerCharge => HammerSpec && Hammer.Value.Action==HammerAction.Charge ? Mathf.Clamp01((float)(CombatTime-Hammer.Value.Began)/HammerSpec.FullCharge) : 0;
        public bool HammerReady => HammerCharge>=1;
        public float HammerRate => HammerRateAt(Stats[AttributeKind.Reson]);
        internal float HammerRateAt(float reson) => GravihammerRules.AttacksPerSecond(reson)*PlanetOrdinaryRate*
            (HammerSpec.Windup+HammerSpec.Recovery)/HammerLightMotion.CycleLength(HammerSpec.Windup,HammerSpec.Recovery);
        internal float AxeSweepRadius => HammerSpec.AxeRadius+MeleeReachPadding;
        public float HammerSpecialCost => GravihammerRules.Cost(HammerSpecialization.Value!=HammerBranch.Universal);
        public CombatStats HammerStats => HammerStatsFor(Stats);
        internal CombatStats HammerStatsFor(CombatStats stats)
        {
            if(RunDirector.Instance && RunDirector.Instance.AdminTraining.Value) stats.Gravis+=AdminHammerGravis.Value;
            return stats;
        }
        public DamageFormula HammerSpecialFormula => HammerSpecialization.Value==HammerBranch.ChargedThrow ? CombatDamage.Boomerang : CombatDamage.HammerSpecial(HammerIsAxe);
        public DamageFormula HammerPassFormula => HammerSpecialFormula.Scaled(HammerTechnique.Value==HammerMastery.Ricochet ? 1 : .5f);
        public float HammerOrdinaryDamage => CombatDamage.HammerOrdinary(HammerIsAxe).Evaluate(HammerStats);
        public float HammerSpecialDamage => HammerSpecialFormula.Evaluate(HammerStats);
        public int HammerImpacts { get; private set; }
        public int HammerSpinTicks { get; private set; }
        int hammerSequence,hammerCombo;
        PlanetAttack hammerPlanetAttack;
        double hammerComboUntil,hammerHeldAt,hammerSpinSample,hammerNextSpinHit;
        float hammerFallPreviousY;
        double hammerFallLastMovement;
        bool hammerLeft,hammerRight,hammerSpecialAccepted,serverHammerHeld;
        int hammerRightSequence;
        float nextHammerPrimary,nextHammerSpecial,nextHammerHeartbeat;
        const int HammerWorldMask=~(1<<2);
        float HammerTempo => 1/(GravihammerRules.AttacksPerSecond(Stats.Reson)*PlanetOrdinaryRate*(HammerSpec.Windup+HammerSpec.Recovery));
        static HammerBranch MasteryBranch(HammerMastery mastery) => mastery switch {
            HammerMastery.Spin => HammerBranch.Axe,
            HammerMastery.Airburst or HammerMastery.Ricochet => HammerBranch.ChargedThrow,
            HammerMastery.Irritation or HammerMastery.Carapace => HammerBranch.Vibration,
            _ => HammerBranch.Universal
        };
        static bool ValidHammerMastery(HammerMastery mastery,HammerBranch branch) => branch!=HammerBranch.Universal && MasteryBranch(mastery)==branch;
        Vector3 localHammerAim;
        internal Vector3 HammerChargeAim => IsOwner && hammerRight && localHammerAim.sqrMagnitude>.5f ? localHammerAim : Hammer.Value.Aim;
        void ReadHammerInput()
        {
            bool primary=Input.GetMouseButton(0),held=Input.GetMouseButton(1),released=Input.GetMouseButtonUp(1);
            bool throwing=(held || released) && HammerSpecialization.Value==HammerBranch.ChargedThrow;
            float height=throwing ? 1.2f : .92f;
            float reach=throwing ? HammerSpec.ThrowRange : HammerIsAxe ? HammerSpec.AxeReach : HammerSpec.Reach;
            Vector3 aim=primary || held || released ? orbitCamera.WeaponSightline(transform.position+Vector3.up*height,reach) : orbitCamera.AimDirection;
            HandleHammerButtons(primary,held,Input.GetMouseButtonDown(1),released,aim);
        }
        public void HandleHammerButtons(bool primaryHeld,bool specialHeld,bool specialPressed,bool specialReleased,Vector3 aim)
        {
            if(!IsSpawned || !IsOwner) return;
            if(specialHeld && HammerValidAim(aim)) localHammerAim=aim.normalized;
            hammerLeft=primaryHeld;
            if(hammerLeft && !specialHeld && !hammerRight && Time.time>=nextHammerPrimary)
            { nextHammerPrimary=Time.time+.08f;HammerPressServerRpc(false,aim); }
            if(specialPressed)
            {
                if(HammerInFlight) { hammerRight=false;HammerAirburstServerRpc();return; }
                hammerRight=true;hammerSpecialAccepted=false;nextHammerSpecial=0;hammerRightSequence=Hammer.Value.Sequence;
            }
            if(hammerRight && Hammer.Value.Sequence!=hammerRightSequence && (Hammer.Value.Action==HammerAction.Charge || Hammer.Value.Action==HammerAction.Spin)) hammerSpecialAccepted=true;
            if(hammerRight && specialHeld && !hammerSpecialAccepted && Time.time>=nextHammerSpecial)
            { nextHammerSpecial=Time.time+.08f;HammerPressServerRpc(true,aim); }
            if(hammerRight && specialHeld && Time.time>=nextHammerHeartbeat)
            { nextHammerHeartbeat=Time.time+.12f;HammerHoldServerRpc(aim); }
            if(specialReleased && hammerRight) { hammerRight=false;HammerReleaseServerRpc(true,aim); }
        }
        void SuppressHammerInput()
        {
            if(hammerLeft || hammerRight) HammerCancelInputServerRpc();
            hammerLeft=hammerRight=false;
        }
        [ServerRpc] void HammerPressServerRpc(bool special,Vector3 aim) => TryBeginHammer(special,aim);
        [ServerRpc] void HammerReleaseServerRpc(bool special,Vector3 aim) => TryReleaseHammer(special,aim);
        [ServerRpc] void HammerCancelInputServerRpc() { if(IsServer) { serverHammerHeld=false;InterruptHammer(); } }
        [ServerRpc] void HammerAirburstServerRpc() => TryHammerAirburst();
        [ServerRpc] void HammerHoldServerRpc(Vector3 aim)
        {
            if(!HammerAllowed || !serverHammerHeld || !HammerValidAim(aim)) return;
            NotePlanetAim(aim);
            hammerHeldAt=CombatTime;
            var state=Hammer.Value;
            if(state.Action==HammerAction.Charge && Vector3.Angle(state.Aim,aim)>.5f)
            { state.Aim=aim.normalized;Hammer.Value=state; }
        }
        bool HammerAllowed => IsServer && IsSpawned && HammerSpec && Form.Value==WeaponForm.Heavy && Health.Value>0 && RunDirector.Instance && !RunDirector.Ended(RunDirector.Instance.Phase.Value);
        static bool HammerValidAim(Vector3 aim) => float.IsFinite(aim.x) && float.IsFinite(aim.y) && float.IsFinite(aim.z) && aim.sqrMagnitude>=.01f && aim.sqrMagnitude<=4;
        static Vector3 HammerPlanar(Vector3 direction) { direction.y=0;return direction.sqrMagnitude>.001f ? direction.normalized : Vector3.forward; }
        bool HammerGround(out RaycastHit hit,float depth=.45f) => Physics.Raycast(transform.position+Vector3.up*.25f,Vector3.down,out hit,depth,HammerWorldMask,QueryTriggerInteraction.Ignore) && hit.normal.y>.5f;
        bool HammerLanding(out Vector3 point)
        {
            point=default;
            if(HammerGround(out var ground,.43f)) { point=ground.point;return true; }
            // Match the motor's rounded foot probe: a center ray misses support at an
            // edge, on a slope, or on another actor's rounded CharacterController.
            float radius=controller.radius*.86f;
            var contacts=Physics.SphereCastAll(transform.position+Vector3.up*(.32f+radius),radius,Vector3.down,.48f,~0,QueryTriggerInteraction.Ignore);
            foreach(var contact in contacts.OrderBy(h=>h.distance))
            {
                if(contact.collider.GetComponentInParent<AstralPlayer>()==this || contact.normal.y<.4f) continue;
                point=contact.point;
                if(contact.collider.GetComponentInParent<AstralEnemy>() && Physics.Raycast(transform.position+Vector3.up*.2f,Vector3.down,out ground,8,HammerWorldMask,QueryTriggerInteraction.Ignore)) point=ground.point;
                return true;
            }
            bool supported=IsOwner && Motor && Motor.Grounded;
            if(!supported && CombatTime-hammerFallLastMovement>.09)
                supported=Physics.OverlapSphere(transform.position+Vector3.up*controller.radius,controller.radius+.035f,~0,QueryTriggerInteraction.Ignore)
                    .Any(c=>c.GetComponentInParent<AstralPlayer>()!=this);
            if(supported && Physics.Raycast(transform.position+Vector3.up*.3f,Vector3.down,out ground,8,HammerWorldMask,QueryTriggerInteraction.Ignore) && ground.normal.y>.4f)
            { point=ground.point;return true; }
            return false;
        }


        public bool TryBeginHammer(bool special,Vector3 aim)
        {
            if(!HammerAllowed || !HammerValidAim(aim)) return false;
            NotePlanetAim(aim);
            if(Time.time<serverNextAttack || HammerBusy) return false;
            // No charge without the Flow to release it.
            if(special && Flow.Value<HammerSpecialCost) return false;
            var state=new HammerState{Sequence=++hammerSequence,Began=CombatTime,Aim=aim.normalized,Origin=transform.position};
            if(special)
            {
                state.Action=HammerAction.Charge;state.HitAt=state.Began+HammerSpec.FullCharge;state.Ends=state.Began+Mathf.Max(HammerSpec.FullCharge+.3f,HammerSpec.ChargeLimit);
                serverHammerHeld=true;hammerHeldAt=CombatTime;
            }
            else
            {
                // Airborne LMB stays an ordinary strike. There is no third finisher.
                hammerPlanetAttack=BeginPlanetAttack(false,aim);
                hammerCombo=CombatTime<=hammerComboUntil ? (hammerCombo+1)%2 : 0;
                state.Action=HammerAction.Light;state.Combo=hammerCombo;
                state.HitAt=state.Began+HammerSpec.Windup*HammerTempo*HammerLightMotion.ContactScale;
                state.Ends=state.Began+1/HammerRate;
                hammerComboUntil=state.Ends+HammerSpec.ComboWindow;
                serverNextAttack=Time.time+(float)(state.Ends-state.Began);
            }
            Hammer.Value=state;MarkAction();
            PlayerSoundClientRpc(GameSound.HammerLift,transform.position+Vector3.up);
            return true;
        }
        public bool TryReleaseHammer(bool special,Vector3 aim)
        {
            if(!special || !IsServer) return false;
            serverHammerHeld=false;
            if(Hammer.Value.Action==HammerAction.Spin) { ResetHammerAction();return true; }
            if(!HammerAllowed || !HammerValidAim(aim)) return false;
            NotePlanetAim(aim);
            var state=Hammer.Value;
            if(state.Action!=HammerAction.Charge) return false;
            if(CombatTime-state.Began<HammerSpec.FullCharge || CombatTime>=state.Ends || Flow.Value<HammerSpecialCost)
            { ResetHammerAction();return false; }
            return ExecuteHammerSpecial(ref state,aim,false);
        }
        bool ExecuteHammerSpecial(ref HammerState state,Vector3 aim,bool spin)
        {
            if(Flow.Value<HammerSpecialCost) { ResetHammerAction();return false; }
            // Commit the action before callbacks: no charge/cancel cost and no duplicate release cost.
            Flow.Value-=HammerSpecialCost;
            hammerPlanetAttack=BeginPlanetAttack(true,aim,HammerSpecialCost);
            state.Sequence=++hammerSequence;state.Began=CombatTime;state.Aim=HammerPlanar(aim);state.Strength=1;state.Origin=transform.position;state.Resolved=false;
            state.Action=spin ? HammerAction.Spin : HammerSpecialization.Value==HammerBranch.ChargedThrow ? HammerAction.Throw : !HammerIsAxe && !HammerLanding(out _) ? HammerAction.Falling : HammerAction.Heavy;
            state.HitAt=CombatTime+HammerSpec.ChargeWindup/PlanetSpecialRate;state.Ends=state.HitAt+HammerSpec.ChargeRecovery/PlanetSpecialRate;
            if(state.Action==HammerAction.Heavy)
            {
                float prepare=HammerIsAxe ? .23f : .22f;
                state.HitAt=state.Began+HammerSpec.ChargeWindup*(prepare+(1-prepare)*HammerLightMotion.StrikeDuration)/PlanetSpecialRate;
                state.Ends=state.HitAt+HammerSpec.ChargeRecovery/PlanetSpecialRate;
            }
            if(spin)
            {
                state.Ends=CombatTime+3600;hammerSpinSample=CombatTime;hammerNextSpinHit=CombatTime+.12;
            }
            else if(state.Action==HammerAction.Falling)
            {
                state.HitAt=state.Ends=CombatTime+4;hammerFallPreviousY=transform.position.y;hammerFallLastMovement=CombatTime;HammerPlungeClientRpc();
            }
            else if(state.Action==HammerAction.Throw)
            {
                state.Aim=aim.normalized;
                state.Origin=transform.position+Vector3.up*1.2f;
                state.Point=state.Origin+state.Aim*HammerSpec.ThrowRange;
                state.Launched=state.Began+HammerSpec.ChargeWindup/PlanetSpecialRate;state.ReturnAt=state.HitAt=state.Launched+HammerSpec.ThrowFlight;
                state.FlightEnds=state.ReturnAt+HammerSpec.ThrowReturn;state.Ends=state.FlightEnds+HammerSpec.ThrowReturnGrace+.18;
                state.Projectile=state.Origin;state.ReturnOrigin=state.Point;hammerFlightSample=state.Launched;hammerGuidance=Vector3.zero;
                hammerOutboundHits.Clear();hammerReturnHits.Clear();
            }
            serverNextAttack=Time.time+(spin ? 0 : (float)(state.Ends-CombatTime));Hammer.Value=state;MarkAction();return true;
        }
        [ClientRpc] void HammerPlungeClientRpc() { if(IsOwner && Motor) Motor.StartPlunge(HammerSpec.FallSpeed); }
        public bool InterruptHammer()
        {
            if(!IsServer || !HammerBusy) return true;
            var state=Hammer.Value;
            if(state.Action==HammerAction.Charge || state.Action==HammerAction.Spin || !state.Resolved && state.Action!=HammerAction.Throw)
            { ResetHammerAction();return true; }
            return false;
        }
        void ResetHammerAction() { Hammer.Value=new HammerState{Sequence=++hammerSequence};serverHammerHeld=false;serverNextAttack=Time.time;hammerPlanetAttack=null; }
        void TickHammer()
        {
            if(!IsServer) return;
            TickVibrationEffects();
            if(!HammerAllowed) { if(Hammer.Value.Action!=HammerAction.Idle) CancelHammerCombat();return; }
            var state=Hammer.Value;if(state.Action==HammerAction.Idle) return;
            TickHammerSwingSound(state);
            if(state.Action==HammerAction.Charge)
            {
                if(CombatTime>=state.Ends) ResetHammerAction();
                else if(HammerIsAxe && Evolution.Value>=3 && HammerTechnique.Value==HammerMastery.Spin && serverHammerHeld && CombatTime-state.Began>=HammerSpec.FullCharge+.16)
                {
                    if(CombatTime-hammerHeldAt>.85) ResetHammerAction();
                    else ExecuteHammerSpecial(ref state,state.Aim,true);
                }
                return;
            }
            if(state.Action==HammerAction.Spin)
            {
                if(!serverHammerHeld || CombatTime-hammerHeldAt>.85) { ResetHammerAction();return; }
                float cost=(float)(CombatTime-hammerSpinSample)*GravihammerRules.SpinCostPerSecond;hammerSpinSample=CombatTime;
                if(Flow.Value<cost) { AccumulatePlanetFlow(Flow.Value);Flow.Value=0;ResetHammerAction();return; }
                Flow.Value-=cost;
                AccumulatePlanetFlow(cost);
                if(CombatTime>=hammerNextSpinHit) { ResolveHammer(ref state,true);hammerNextSpinHit=CombatTime+GravihammerRules.SpinHitInterval/PlanetSpecialRate;HammerSpinTicks++; }
                return;
            }
            if(!state.Resolved && state.Action==HammerAction.Falling)
            {
                if(Mathf.Abs(transform.position.y-hammerFallPreviousY)>.015f) hammerFallLastMovement=CombatTime;hammerFallPreviousY=transform.position.y;
                if(CombatTime-state.Began>.10 && HammerLanding(out var landing))
                {
                    state.Point=landing;state.HitAt=CombatTime;state.Ends=CombatTime+.6;
                    ResolveHammer(ref state);serverNextAttack=Time.time+.6f;Hammer.Value=state;
                }
            }
            else if(state.Action==HammerAction.Throw) { TickHammerBoomerang(ref state);Hammer.Value=state; }
            else if(!state.Resolved && CombatTime>=state.HitAt) { ResolveHammer(ref state);Hammer.Value=state; }
            if(CombatTime>=Hammer.Value.Ends) ResetHammerAction();
        }
        // Presentation contact only. Damage keeps its original player/landing center.
        internal static Vector3 HammerStrikeSurface(Vector3 feet,Vector3 aim,out Vector3 normal)
        {
            Vector3 offset=aim*1.58f;
            Vector3 high=feet+Vector3.up*.8f;
            if(Physics.Raycast(high,offset.normalized,out var wall,offset.magnitude,HammerWorldMask,QueryTriggerInteraction.Ignore))
                offset=offset.normalized*Mathf.Max(0,wall.distance-.12f);
            if(Physics.Raycast(high+offset,Vector3.down,out var hit,1.65f,HammerWorldMask,QueryTriggerInteraction.Ignore) && hit.normal.y>.4f)
            { normal=hit.normal;return hit.point; }
            if(Physics.Raycast(high,Vector3.down,out hit,1.25f,HammerWorldMask,QueryTriggerInteraction.Ignore) && hit.normal.y>.4f)
            { normal=hit.normal;return hit.point; }
            normal=Vector3.zero;return feet+offset;
        }
        void ResolveHammer(ref HammerState state,bool spin=false)
        {
            if(!spin) state.Resolved=true;HammerImpacts++;
            Vector3 point=state.Action==HammerAction.Falling ? state.Point : transform.position;
            float damage=spin ? CombatDamage.SpinTick.Evaluate(HammerStats) : state.Action==HammerAction.Light ? HammerOrdinaryDamage :
                state.Action==HammerAction.Falling ? CombatDamage.FallingHammer.Evaluate(HammerStats) : HammerSpecialDamage;
            bool light=state.Action==HammerAction.Light;
            float radius=HammerIsAxe && !light ? AxeSweepRadius : MeleeReachPadding+
                (state.Action==HammerAction.Falling ? HammerSpec.FallRadius : HammerIsAxe ? HammerSpec.AxeReach : HammerSpec.Reach);
            Vector3 swingOrigin=point+Vector3.up*.92f;
            Quaternion swingFrame=light ? Quaternion.LookRotation(state.Aim) : Quaternion.identity;
            var found=new List<(AstralEnemy Enemy,Vector3 Contact,float Skin,float Order)>();
            foreach(var enemy in AstralEnemy.Snapshot)
            {
                if(!enemy.IsSpawned || enemy.Health.Value<=0) continue;
                Vector3 contact;
                float skin;
                if(light)
                {
                    if(!enemy.TryBodySector(swingOrigin,state.Aim,radius,(HammerSpec.Arc+MeleeArcPadding)*.5f,out contact,out skin,.98f)) continue;
                }
                else if(!enemy.TryBodyArea(point+Vector3.up,point+Vector3.up*(enemy.HasDistributedBody ? 1 : .35f),
                    radius,enemy.HasDistributedBody ? 0 : 2.7f,out contact,out skin)) continue;
                // Light swings land along the arc (combo 0 left to right, combo 1 back); area blows spread outwards.
                float order=light ? SweepOrder(state.Aim,contact-swingOrigin,(state.Combo&1)==0) : (contact-point).sqrMagnitude;
                found.Add((enemy,contact,skin,order));
            }
            if(spin)
            {
                ResolveHammerSpin(found,point,damage);
                return;
            }
            found.Sort((a,b)=>a.Order.CompareTo(b.Order));
            var move=light ? DamageMove.Hit : state.Action==HammerAction.Falling ? DamageMove.Fall : DamageMove.Special;
            float reaction=light ? .12f : .23f;
            bool blade=light || HammerIsAxe;
            var kind=HammerIsAxe ? HammerContact.Blade : HammerContact.Face;
            double hitAt=state.HitAt;
            bool reverse=light && (state.Combo&1)!=0;
            Vector3 center=light ? swingOrigin : point+Vector3.up;
            var planetAttack=hammerPlanetAttack;
            int sequence=state.Sequence;
            var wave=light && HasVibrationHammer && found.Count>0 ? new VibrationSwing() : null;
            int chain=NewImpactChain();
            for(int i=0;i<found.Count;i++)
            {
                var (enemy,contact,skin,_)=found[i];
                int index=i;
                QueueImpact(chain,()=>
                {
                    if(!Alive(enemy)) return;
                    ulong id=enemy.NetworkObjectId;
                    var struck=new WeaponContact(enemy,contact);
                    if(enemy.TakeWeaponDamage(damage,this,move,planetAttack:planetAttack,planetContact:contact)<=0) return;
                    if(HasVibrationHammer && Hammer.Value.Sequence==sequence)
                    {
                        if(wave!=null) ApplyVibration(wave,id,enemy,contact,damage,planetAttack);
                        else if(!light && HammerTechnique.Value==HammerMastery.Irritation) DetonateIrritation(id,enemy,contact,skin,planetAttack);
                    }
                    if(light) GainMeleeFlow(index);
                    if(enemy && enemy.IsSpawned) enemy.HammerReaction(reaction);
                    Vector3 radial=(contact-center).normalized;
                    Vector3 cut=Vector3.Cross(swingFrame*Vector3.up,radial);
                    if(reverse) cut=-cut;
                    if(blade && index==0)
                    {
                        var surface=contact-radial*skin;
                        if(light) LightHammerContactClientRpc(surface,cut,kind,System.Math.Max(hitAt,CombatTime),new[]{struck});
                        else HammerContactClientRpc(surface,cut,kind,System.Math.Max(hitAt,CombatTime));
                    }
                    else HammerFollowContactClientRpc(struck,center,radial,index==0);
                });
            }
            if(blade)
            {
                if(found.Count==0) PlayerSoundClientRpc(GameSound.Miss,point+Vector3.up);
            }
            else
            {
                state.GroundContact=HammerStrikeSurface(point,state.Aim,out state.GroundNormal);
                if(found.Count>0) PlayerSoundClientRpc(GameSound.HammerHit,found[0].Contact);
                HammerWaveClientRpc(state.GroundContact,state.GroundNormal,point,radius,
                    state.Action==HammerAction.Falling ? HammerContact.Plunge : HammerContact.Ground,state.HitAt,state.Sequence);
            }
        }
        // The axe spin ticks continuously: every target of a tick is struck at once.
        void ResolveHammerSpin(List<(AstralEnemy Enemy,Vector3 Contact,float Skin,float Order)> found,Vector3 point,float damage)
        {
            Vector3 nearestContact=point+Vector3.up;
            float nearestDistance=float.PositiveInfinity,nearestSkin=0;
            int hits=0;
            foreach(var (enemy,contact,skin,_) in found)
            {
                if(enemy.TakeWeaponDamage(damage,this,DamageMove.Spin,planetAttack:hammerPlanetAttack,planetContact:contact)<=0) continue;
                float distance=(contact-point).sqrMagnitude;
                if(distance<nearestDistance) { nearestContact=contact;nearestDistance=distance;nearestSkin=skin; }
                hits++;
                if(enemy && enemy.IsSpawned) enemy.HammerReaction(.23f);
            }
            if(hits==0) { PlayerSoundClientRpc(GameSound.Miss,point+Vector3.up);return; }
            Vector3 radial=(nearestContact-(point+Vector3.up)).normalized;
            Vector3 cut=Vector3.Cross(Vector3.up,radial);
            HammerContactClientRpc(nearestContact-radial*nearestSkin,cut,HammerContact.Spin,CombatTime);
        }
        // A further target of a multi-target hammer blow: its own flash, recoil and hit-stop beat.
        [ClientRpc] void HammerFollowContactClientRpc(WeaponContact contact,Vector3 origin,Vector3 direction,bool first)
        {
            if(!first) GameplayAudio.Play(GameSound.Hit,NetworkObjectId,origin+direction,IsOwner);
            ShowWeaponContact(contact,origin,direction,first,true);
        }
        [ClientRpc] void HammerContactClientRpc(Vector3 point,Vector3 direction,HammerContact kind,double at)
        {
            if(kind!=HammerContact.Recall) PlayHammerContact(GameSound.HammerHit,point,at);
            GravihammerWorldVisual.Queue(this,point,direction,point,0,kind,at);
        }
        [ClientRpc] void LightHammerContactClientRpc(Vector3 point,Vector3 direction,HammerContact kind,double at,WeaponContact[] contacts)
        {
            PlayHammerContact(GameSound.HammerHit,point,at);
            float startsIn=Mathf.Max(0,(float)(at-CombatTime));
            Vector3 origin=transform.position+Vector3.up;
            for(int i=0;i<contacts.Length;i++) ShowWeaponContact(contacts[i],origin,direction,i==0,true,startsIn);
            GravihammerWorldVisual.Queue(this,point,direction,point,0,kind,at);
        }
        [ClientRpc] void HammerWaveClientRpc(Vector3 point,Vector3 normal,Vector3 center,float radius,HammerContact kind,double at,int sequence)
        {
            PlayHammerContact(GameSound.HammerGround,point,at);
            GravihammerWorldVisual.Queue(this,point,normal,center,radius,kind,at,sequence);
        }
        public void CancelHammerCombat()
        {
            if(!IsServer || !IsSpawned) return;
            ResetHammerAction();hammerComboUntil=0;hammerOutboundHits.Clear();hammerReturnHits.Clear();ClearVibrationEffects();
        }
        void DisposeHammer() { hammerLeft=hammerRight=false; }
    }
}
