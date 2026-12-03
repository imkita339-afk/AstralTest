using System.Collections.Generic;
using Astral.Core;
using Unity.Netcode;
using UnityEngine;

namespace Astral
{
    // Bows. The owner draws and releases the string; the server keeps the quiver (shared with the guns), checks the
    // draw time and owns arrows, beacons and the leap of III Колодец. Hail zones: AstralPlayer.BowZones.cs.
    public sealed partial class AstralPlayer
    {
        public readonly NetworkVariable<BowStage> BowNode=new NetworkVariable<BowStage>();
        public readonly NetworkVariable<bool> BowDrawn=new NetworkVariable<bool>();
        public readonly NetworkVariable<int> WellShots=new NetworkVariable<int>();
        public readonly NetworkVariable<double> WellEnds=new NetworkVariable<double>();
        // The string is already drawn: a dash toward the chosen enemy did it (III Погоня).
        public readonly NetworkVariable<bool> ChaseLoaded=new NetworkVariable<bool>();

        public bool HasBow => Form.Value==WeaponForm.Bow;
        const int BowStageCode=-9,CarbineCode=-10;
        public void ChooseBowStage(BowStage stage) => EvolveServerRpc(BowStageCode,(int)stage);
        public void ChooseCarbine() => EvolveServerRpc(CarbineCode,0);
        // Every weapon change starts clean: full quiver, no marks, no cooldown left from the previous weapon.
        void ResetBow()
        {
            BowNode.Value=BowStage.Star;BowDrawn.Value=false;WellShots.Value=0;ChaseLoaded.Value=false;ClearMark();
            SpecialReadyAt.Value=0;bowServerDraw=-1;chaseTarget=null;gunServerArmed=false;echoUntil=0;
        }

        // Owner-side input state (also read by the HUD and the hero visual of the local player).
        bool bowDrawing,bowPlacing,bowWaitRelease;
        float bowDrawBegan,bowLocalNext;
        public bool BowDrawing => HasBow && bowDrawing;
        public float BowDraw => !HasBow ? 0 : ChaseLoaded.Value ? 1 : bowDrawing ? Mathf.Clamp01((Time.time-bowDrawBegan)/GunInterval) : 0;
        public bool BowPlacing => HasBow && bowPlacing;
        public Vector3 BowPlace { get; private set; }
        public Vector3 BowPlaceFacing { get; private set; }=Vector3.forward;
        public bool WellActive => HasBow && WellShots.Value>0 && CombatTime<WellEnds.Value;
        bool BowSpecialAffordable => SpecialReady && Flow.Value>=BowRules.SpecialCost(BowNode.Value);
        float BowMoveFactor => bowDrawing && !WellActive ? BowRules.DrawMove : 1;

        void ReadBowInput()
        {
            var stage=BowNode.Value;var spec=Gun;
            if(!Input.GetMouseButton(0)) bowWaitRelease=false;
            if(Input.GetKeyDown(KeyCode.R) && GunAmmo.Value<spec.Magazine && !GunReloading) GunReloadServerRpc();
            if(WellActive)
            {
                // In the air a press (or a held button) fires a triple ray at once.
                CancelBowDraw();
                orbitCamera.AimFov=8;
                if(Input.GetMouseButton(0) && !bowWaitRelease && Time.time>=bowLocalNext)
                {
                    bowLocalNext=Time.time+BowRules.WellInterval;gunLastShot=Time.time;
                    WellFireServerRpc(orbitCamera.WeaponSightline(GunEye,spec.MaxRange));
                }
                return;
            }
            ReadBowSpecial(stage);
            bool loaded=GunAmmo.Value>0 && !GunReloading;
            if(bowDrawing && !loaded) CancelBowDraw();
            if(!bowDrawing && !bowPlacing && !bowWaitRelease && loaded && Input.GetMouseButton(0) && Time.time>=bowLocalNext)
            { bowDrawing=true;bowDrawBegan=Time.time;BowDrawServerRpc(true); }
            if(!bowDrawing) return;
            orbitCamera.AimFov=9*BowDraw;
            if(Input.GetMouseButton(0)) return;
            float draw=BowDraw;
            bowDrawing=false;bowLocalNext=Time.time+.1f;gunLastShot=Time.time;
            BowReleaseServerRpc(orbitCamera.WeaponSightline(GunEye,spec.MaxRange),draw,(uint)Random.Range(1,int.MaxValue));
        }
        void ReadBowSpecial(BowStage stage)
        {
            if(BowRules.Zoned(stage))
            {
                bool arrows=stage!=BowStage.Hail || GunAmmo.Value>=BowRules.HailArrows && !GunReloading;
                if(Input.GetMouseButtonDown(1) && BowSpecialAffordable && arrows) { CancelBowDraw();bowPlacing=true; }
                if(!bowPlacing) return;
                BowPlace=ImprintAimPoint(BowRules.ZoneReach);
                BowPlaceFacing=orbitCamera.Forward;
                // The left button takes the placing back.
                if(Input.GetMouseButtonDown(0)) { bowPlacing=false;bowWaitRelease=true;return; }
                if(Input.GetMouseButton(1)) return;
                bowPlacing=false;BowZoneServerRpc(BowPlace,BowPlaceFacing);
                return;
            }
            bowPlacing=false;
            if(!Input.GetMouseButtonDown(1)) return;
            if(stage==BowStage.Star) { GuardServerRpc();return; }
            if(!BowSpecialAffordable) return;
            Vector3 aim=orbitCamera.WeaponSightline(GunEye,BowRules.ChaseRange);
            if(stage==BowStage.Volley) BowBeaconServerRpc(aim);
            else if(stage==BowStage.Well) { CancelBowDraw();BowLeapServerRpc(); }
            else if(stage==BowStage.Chase) BowChaseServerRpc(aim);
        }
        void CancelBowDraw()
        {
            if(bowDrawing && IsSpawned) BowDrawServerRpc(false);
            bowDrawing=false;
        }
        void SuppressBowInput() { CancelBowDraw();bowPlacing=false;bowWaitRelease=true; }

        // ---------------------------------------------------------------- server: arrows
        float bowServerDraw=-1;
        bool BowAllowed => GunAllowed && HasBow;
        [ServerRpc] void BowDrawServerRpc(bool begin)
        {
            bool draws=begin && BowAllowed && GunAmmo.Value>0 && !GunReloading;
            bowServerDraw=draws ? Time.time : -1;
            BowDrawn.Value=draws;
        }
        [ServerRpc] void BowReleaseServerRpc(Vector3 aim,float draw,uint seed)
        {
            float began=bowServerDraw;bowServerDraw=-1;BowDrawn.Value=false;
            if(!BowAllowed || began<0 || GunAmmo.Value<=0 || GunReloading || !ValidAim(aim) || !float.IsFinite(draw)) return;
            bool chase=ChaseLoaded.Value;
            // A little tolerance: owner and server clocks see the same draw with network jitter.
            draw=chase ? 1 : Mathf.Clamp01(Mathf.Min(draw,(Time.time-began+.12f)/GunInterval));
            ChaseLoaded.Value=false;
            NotePlanetAim(aim);MarkAction();
            var spec=Gun;var rng=new System.Random((int)(seed&0x7fffffff));
            Vector3 origin=GunEye,line=Scatter(aim.normalized,2.6f*(1-draw),rng);
            Vector3 up=Vector3.Cross(line,Vector3.Cross(Vector3.up,line));
            float damage=spec.Shot.Evaluate(Stats)*Mathf.Lerp(BowRules.WeakDamage,1,draw),power=Mathf.Lerp(BowRules.WeakSpeed,1,draw);
            int arrows=BowNode.Value==BowStage.Volley ? Mathf.Min(3,GunAmmo.Value) : 1;
            var volley=new GunVolley{Pellets=arrows,PelletCap=3,Origin=origin,RepeatFactor=BowRules.VolleyRepeat,FlowGain=0,ChaseArrow=chase,PlanetAttack=BeginPlanetAttack(false,line)};
            GunAmmo.Value-=arrows;
            BowShotClientRpc(origin,line,draw);
            for(int i=0;i<arrows;i++)
            {
                // The middle arrow goes first, so a tie on one body counts it in full.
                float angle=i==0 ? 0 : i==1 ? -BowRules.VolleyAngle : BowRules.VolleyAngle;
                LaunchGunRound(volley,FirearmRound.Arrow,origin,Quaternion.AngleAxis(angle,up)*line,damage*(i==0 ? 1 : BowRules.VolleySide),(uint)rng.Next(1,int.MaxValue),power:power);
            }
            if(GunAmmo.Value<=0) StartGunReload();
        }
        [ClientRpc] void BowShotClientRpc(Vector3 origin,Vector3 direction,float draw)
        {
            GameplayAudio.Play(GameSound.Swing,NetworkObjectId,origin,IsOwner,Mathf.Lerp(.6f,1.1f,draw));
            if(draw>BowRules.FullDraw) GameplayAudio.Play(GameSound.Pulse,NetworkObjectId,origin,IsOwner,.5f);
            if(heroVisual) heroVisual.BowLoose(draw);
            Vector3 muzzle=heroVisual ? heroVisual.FirearmMuzzle(origin) : origin;
            FirearmRoundVfx.MuzzleFlash(this,FirearmRound.Arrow,muzzle,direction,RoundTint(FirearmRound.Arrow),draw>BowRules.FullDraw);
            if(IsOwner && orbitCamera && orbitCamera.Target==transform && !AstralSession.Instance.ReducedEffects)
            { orbitCamera.Shake(.02f+.03f*draw,.1f,-direction);orbitCamera.Kick(.25f*draw); }
        }

        bool SpendBowSpecial(BowStage stage)
        {
            if(!BowAllowed || BowNode.Value!=stage || !SpecialReady || Flow.Value<BowRules.SpecialCost(stage)) return false;
            Flow.Value-=BowRules.SpecialCost(stage);StartSpecialCooldown(BowRules.SpecialCooldown(stage));MarkAction();
            return true;
        }

        // ---------------------------------------------------------------- II Тройной залп: beacon
        [ServerRpc] void BowBeaconServerRpc(Vector3 aim)
        {
            if(!ValidAim(aim) || !SpendBowSpecial(BowStage.Volley)) return;
            NotePlanetAim(aim);
            Vector3 origin=GunEye;
            BowThrowClientRpc(origin);
            var volley=new GunVolley{Pellets=1,PelletCap=1,Origin=origin,FlowGain=0,Leaves=WeaponMarkKind.Beacon,PlanetAttack=BeginPlanetAttack(true,aim,BowRules.BeaconCost)};
            LaunchGunRound(volley,FirearmRound.Beacon,origin,aim.normalized,0,(uint)Random.Range(1,int.MaxValue));
        }
        [ClientRpc] void BowThrowClientRpc(Vector3 origin)
        {
            GameplayAudio.Play(GameSound.Swing,NetworkObjectId,origin,IsOwner,.8f);
            if(heroVisual) heroVisual.BowLoose(.4f);
        }

        // ---------------------------------------------------------------- III Погоня
        AstralEnemy chaseTarget;
        [ServerRpc] void BowChaseServerRpc(Vector3 aim)
        {
            if(!BowAllowed || !ValidAim(aim) || !SpecialReady || Flow.Value<BowRules.ChaseCost) return;
            AstralEnemy best=null;float bestAngle=float.PositiveInfinity;
            foreach(var enemy in AstralEnemy.Snapshot)
            {
                if(!enemy || !enemy.IsSpawned || enemy.Health.Value<=0) continue;
                if(!enemy.TryBodySector(GunEye,aim.normalized,BowRules.ChaseRange,BowRules.ChaseCone,out var contact,out _)) continue;
                float angle=Vector3.Angle(aim,contact-GunEye);
                if(angle<bestAngle) { bestAngle=angle;best=enemy; }
            }
            // Nobody under the reticle: the special is not spent.
            if(!best || !SpendBowSpecial(BowStage.Chase)) return;
            BeginPlanetAttack(true,aim,BowRules.ChaseCost);
            chaseTarget=best;ChaseLoaded.Value=false;SetMark(best,WeaponMarkKind.Chase,BowRules.ChaseTime);
            PlayerSoundClientRpc(GameSound.Blink,best.CombatCenter);
        }
        void ChaseDashServer(Vector3 direction)
        {
            if(!HasBow || BowNode.Value!=BowStage.Chase || !TryMarkedEnemy(WeaponMarkKind.Chase,out var enemy) || enemy!=chaseTarget) return;
            Vector3 toward=Vector3.ProjectOnPlane(enemy.ClosestDamageCenter(transform.position)-transform.position,Vector3.up);
            if(Vector3.Angle(direction,toward)>BowRules.ChaseDashCone || GunAmmo.Value<=0 || GunReloading) return;
            ClearMark();ChaseLoaded.Value=true;
        }
        void ReturnChaseDash(AstralEnemy enemy,GunVolley volley)
        {
            if(enemy!=chaseTarget) return;
            chaseTarget=null;volley.ChaseArrow=false;serverNextDash=0;
            DashReturnedClientRpc(enemy.CombatCenter);
        }
        [ClientRpc] void DashReturnedClientRpc(Vector3 from)
        {
            if(IsOwner) Motor.ShortenDash(100);
            BowVfx.Return(from,transform,RoundTint(FirearmRound.Arrow));
        }

        // ---------------------------------------------------------------- III Колодец
        [ServerRpc] void BowLeapServerRpc()
        {
            if(!SpendBowSpecial(BowStage.Well)) return;
            BeginPlanetAttack(true,transform.forward,BowRules.WellCost);
            WellShots.Value=BowRules.WellShots;WellEnds.Value=CombatTime+BowRules.WellTime;gunServerNext=0;
            BowLeapClientRpc();
        }
        [ClientRpc] void BowLeapClientRpc()
        {
            if(IsOwner) { Motor.Rebound(Vector3.ProjectOnPlane(Motor.Velocity,Vector3.up),BowRules.WellLift);bowLocalNext=Time.time+.15f; }
            GameplayAudio.Play(GameSound.Dash,NetworkObjectId,transform.position,IsOwner);
            BowVfx.Leap(transform.position,RoundTint(FirearmRound.StarRay));
        }
        [ServerRpc] void WellFireServerRpc(Vector3 aim)
        {
            if(!BowAllowed || !WellActive || Time.time<gunServerNext || !ValidAim(aim)) return;
            gunServerNext=Time.time+BowRules.WellInterval*.85f;WellShots.Value--;
            NotePlanetAim(aim);MarkAction();
            Vector3 origin=GunEye,line=aim.normalized,up=Vector3.Cross(line,Vector3.Cross(Vector3.up,line));
            var volley=new GunVolley{Pellets=BowRules.WellRays,PelletCap=BowRules.WellRays,Origin=origin,FlowGain=0,Move=DamageMove.Special,PlanetAttack=BeginPlanetAttack(true,line)};
            BowShotClientRpc(origin,line,1);
            float damage=BowRules.WellRay.Evaluate(Stats);
            for(int i=0;i<BowRules.WellRays;i++)
                FireBeam(volley,FirearmRound.StarRay,origin,Quaternion.AngleAxis((i-1)*BowRules.WellSpread,up)*line,damage,Gun.MaxRange);
        }

        public bool TryAdminEquipBow(BowStage stage,out string message)
        {
            if(!CanUseAdminPanel) { message="Только хозяин экспедиции.";return false; }
            if(Form.Value==WeaponForm.Heavy) CancelHammerCombat();
            if(HasSword) ResetSwordCombat();
            Technique.Value=WeaponTechnique.Strike;GunTuning.Value=FirearmTuning.None;
            ResetBow();BowNode.Value=stage;Form.Value=WeaponForm.Bow;Evolution.Value=BowRules.Tier(stage);serverNextAttack=0;gunServerNext=0;
            message="Экипировано: "+BowRules.Label(stage)+". Закрой F1 для боя.";
            return true;
        }
    }
}
