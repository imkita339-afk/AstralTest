using System.Collections;
using System.Collections.Generic;
using Astral.Core;
using Unity.Netcode;
using UnityEngine;

namespace Astral
{
    // Carbine branch of the bow: II Карабин -> III Сингулярность / Шквал / Картечь.
    // Magazines and reloads are server state; the owner reads input, aim and spread and asks the server to fire.
    // Rounds are projectiles (AstralPlayer.FirearmRounds.cs), one flight family per line of the tree;
    // III Сингулярность (rift) and III Картечь (short lasers) are hitscan. The gun fires in every room, like melee.
    public sealed partial class AstralPlayer
    {
        public readonly NetworkVariable<FirearmTuning> GunTuning=new NetworkVariable<FirearmTuning>();
        public readonly NetworkVariable<int> GunAmmo=new NetworkVariable<int>(7);
        public readonly NetworkVariable<double> GunReloadEnds=new NetworkVariable<double>();

        public bool HasFirearm => Form.Value==WeaponForm.Firearm;
        const int FirearmTuningCode=-8;
        // Bows and guns share the magazine, its reload and the round simulation.
        public bool UsesMagazine => HasFirearm || HasBow;
        public void ChooseFirearmTuning(FirearmTuning tuning) => EvolveServerRpc(FirearmTuningCode,(int)tuning);
        public FirearmModel GunModel => FirearmRules.ModelFor(Evolution.Value,GunTuning.Value);
        public FirearmSpec Gun => HasBow ? BowRules.For(BowNode.Value) : FirearmRules.For(GunModel);
        public bool GunReloading => GunReloadEnds.Value>0;
        public float GunReloadProgress => !GunReloading ? 1 : Mathf.Clamp01(1-(float)(GunReloadEnds.Value-CombatTime)/Mathf.Max(.01f,Gun.Reload));
        public float GunInterval => Gun.Interval/((1+FirearmRules.RatePerReson*Stats.Reson)*PlanetOrdinaryRate);
        Vector3 GunEye => transform.position+Vector3.up*1.15f;

        // Owner-side input state (also read by the HUD and the hero visual of the local player).
        bool gunAiming,gunAimToggle,gunCharging;
        float gunTapAt=-1;
        float gunAimSince,gunStillSince,gunRightDown=-1,gunChargeBegan,gunLocalNext,gunLastShot=-10;
        public bool FirearmAiming => HasFirearm && gunAiming;
        public bool FirearmCharging => HasFirearm && gunCharging;
        public float FirearmCharge => gunCharging ? Mathf.Clamp01((Time.time-gunChargeBegan)/FirearmRules.MergeCharge) : 0;
        // Карабин: how far the next aimed comet is charged into a marking one.
        public float CometCharge => HasFirearm && GunModel==FirearmModel.Carbine && gunAiming && SpecialReady && Flow.Value>=FirearmRules.MarkCost
            ? Mathf.Clamp01((Time.time-gunAimSince)/FirearmRules.MarkCharge) : 0;
        public float FirearmRecentShot => Time.time-gunLastShot;
        // A gun is light: no forward carry, only a small slowdown while aiming or right after a shot.
        public float FirearmMoveFactor
        {
            get
            {
                if(HasBow) return BowMoveFactor;
                if(!HasFirearm) return 1;
                if(gunCharging) return FirearmRules.MergeMove;
                bool maneuver=GunTuning.Value==FirearmTuning.Maneuver && Evolution.Value>=2;
                float factor=gunAiming ? (maneuver ? FirearmRules.ManeuverAimMove : FirearmRules.AimMove) : 1;
                if(Time.time-gunLastShot<FirearmRules.FireMoveTime) factor=Mathf.Min(factor,maneuver ? FirearmRules.ManeuverAimMove : FirearmRules.FireMove);
                return factor;
            }
        }

        public float FirearmSpread
        {
            get
            {
                var model=GunModel;
                float hip=model==FirearmModel.Buckshot ? 7 : model==FirearmModel.Singularity ? 4.5f : 3.4f;
                float aimed=model==FirearmModel.Buckshot ? 4.2f : model==FirearmModel.Singularity ? .05f : .8f;
                bool close=GunTuning.Value==FirearmTuning.Close && Evolution.Value>=2;
                float settle=close ? FirearmRules.CloseSettleTime : FirearmRules.SettleTime;
                float t=gunAiming ? Mathf.Clamp01((Time.time-gunAimSince)/settle) : 0;
                float spread=Mathf.Lerp(hip,aimed,t);
                if(gunAiming && GunTuning.Value==FirearmTuning.Brace && Evolution.Value>=2 && Time.time-gunStillSince>=FirearmRules.BraceStill)
                    spread*=1-FirearmRules.BraceTightening;
                return spread;
            }
        }

        void ReadFirearmInput()
        {
            var spec=Gun;
            bool singularity=GunModel==FirearmModel.Singularity;
            bool rightHeld=Input.GetMouseButton(1);
            if(singularity)
            {
                // Short press toggles the scope; a long press charges the merged shot inside the scope.
                if(Input.GetMouseButtonDown(1)) gunRightDown=Time.time;
                if(gunRightDown>=0 && rightHeld && !gunCharging && Time.time-gunRightDown>=FirearmRules.MergeHoldThreshold && GunAmmo.Value>=2 && !GunReloading)
                { gunCharging=true;gunChargeBegan=Time.time;gunAimToggle=true;GunChargeServerRpc(true); }
                if(Input.GetMouseButtonUp(1) && gunRightDown>=0)
                {
                    if(gunCharging)
                    {
                        if(Time.time-gunChargeBegan>=FirearmRules.MergeCharge)
                            GunMergeServerRpc(orbitCamera.WeaponSightline(GunEye,spec.MaxRange));
                        else GunChargeServerRpc(false);
                        gunCharging=false;
                    }
                    else gunAimToggle=!gunAimToggle;
                    gunRightDown=-1;
                }
                if(gunCharging && (GunAmmo.Value<2 || GunReloading)) { gunCharging=false;GunChargeServerRpc(false); }
            }
            else { gunAimToggle=false;gunCharging=false;gunRightDown=-1; }
            bool aiming=singularity ? gunAimToggle : rightHeld;
            // Картечь: a tap instead of a hold throws the enemies back (Отбой).
            if(GunModel==FirearmModel.Buckshot)
            {
                if(Input.GetMouseButtonDown(1)) gunTapAt=Time.time;
                if(Input.GetMouseButtonUp(1) && gunTapAt>=0)
                {
                    if(Time.time-gunTapAt<=FirearmRules.RepelTap && SpecialReady && Flow.Value>=FirearmRules.RepelCost && GunAmmo.Value>0 && !GunReloading)
                    {
                        Vector3 aim=orbitCamera.WeaponSightline(GunEye,spec.MaxRange);
                        Motor.Surge(-Vector3.ProjectOnPlane(aim,Vector3.up).normalized*FirearmRules.RepelStep,FirearmRules.RepelStepTime);
                        gunLastShot=Time.time;GunRepelServerRpc(aim);
                    }
                    gunTapAt=-1;
                }
            }
            if(aiming && !gunAiming) gunAimSince=Time.time;
            gunAiming=aiming;
            Vector3 planar=Motor.Velocity;planar.y=0;
            if(planar.sqrMagnitude>.16f || !Motor.Grounded) gunStillSince=Time.time;
            // Zoom by reach: the short-range Картечь barely zooms, the long-range Сингулярность scopes in.
            orbitCamera.AimFov=!gunAiming ? 0 : singularity ? 24 : GunModel==FirearmModel.Buckshot ? 7 : 12;

            if(Input.GetKeyDown(KeyCode.R) && GunAmmo.Value<spec.Magazine && !GunReloading) GunReloadServerRpc();
            // The gun fires in every room, like the melee weapons: only enemies make a shot count.
            if(Input.GetMouseButton(0) && !gunCharging && Time.time>=gunLocalNext && GunAmmo.Value>0 && !GunReloading)
            {
                gunLocalNext=Time.time+GunInterval;gunLastShot=Time.time;
                Vector3 aim=orbitCamera.WeaponSightline(GunEye,spec.MaxRange,out float focus);
                bool marking=CometCharge>=1;
                if(marking) gunAimSince=Time.time;
                GunFireServerRpc(aim,FirearmSpread,(uint)Random.Range(1,int.MaxValue),focus,marking);
            }
        }
        void SuppressFirearmInput()
        {
            if(gunCharging && IsSpawned) GunChargeServerRpc(false);
            gunCharging=false;gunAiming=false;gunRightDown=-1;gunTapAt=-1;
            SuppressBowInput();
            if(orbitCamera) orbitCamera.AimFov=0;
        }
        void CancelLocalFirearmCharge()
        {
            if(!gunCharging) return;
            gunCharging=false;gunRightDown=-1;
        }

        // ---------------- server ----------------
        float gunServerNext,gunServerCharge=-1;
        int gunServerModel;bool gunServerArmed;
        readonly Dictionary<ulong,float> gunStaggered=new Dictionary<ulong,float>();

        void TickFirearm()
        {
            TickGunRounds(Time.deltaTime);TickBow();
            if(!UsesMagazine) { gunServerArmed=false;gunServerCharge=-1;return; }
            int model=HasBow ? 100 : (int)GunModel;
            if(!gunServerArmed || model!=gunServerModel)
            {
                // A new gun arrives loaded.
                gunServerArmed=true;gunServerModel=model;GunAmmo.Value=Gun.Magazine;GunReloadEnds.Value=0;gunServerCharge=-1;
            }
            if(GunReloadEnds.Value>0 && CombatTime>=GunReloadEnds.Value) { GunAmmo.Value=Gun.Magazine;GunReloadEnds.Value=0; }
            if(GunAmmo.Value>Gun.Magazine) GunAmmo.Value=Gun.Magazine;
        }
        void StartGunReload()
        {
            if(GunReloadEnds.Value>0) return;
            GunReloadEnds.Value=CombatTime+Gun.Reload;gunServerCharge=-1;
        }
        void CancelGunCharge() => gunServerCharge=-1;
        bool GunAllowed => IsServer && UsesMagazine && Health.Value>0 && RunDirector.Instance && !RunDirector.Ended(RunDirector.Instance.Phase.Value);
        static bool ValidAim(Vector3 aim) => float.IsFinite(aim.x) && float.IsFinite(aim.y) && float.IsFinite(aim.z) && aim.sqrMagnitude>=.01f && aim.sqrMagnitude<=4;

        [ServerRpc] void GunReloadServerRpc()
        {
            if(UsesMagazine && Health.Value>0 && GunAmmo.Value<Gun.Magazine) StartGunReload();
        }
        [ServerRpc] void GunChargeServerRpc(bool begin)
        {
            gunServerCharge=begin && HasFirearm && GunModel==FirearmModel.Singularity && GunAmmo.Value>=2 && !GunReloading ? Time.time : -1;
        }
        [ServerRpc] void GunFireServerRpc(Vector3 aim,float spread,uint seed,float focus,bool marking)
        {
            // A little tolerance: owner and server clocks see the same interval with network jitter.
            if(!GunAllowed || !HasFirearm || Time.time<gunServerNext || GunAmmo.Value<=0 || GunReloading || !ValidAim(aim)) return;
            var spec=Gun;
            gunServerNext=Time.time+GunInterval*.9f;gunServerCharge=-1;
            NotePlanetAim(aim);MarkAction();
            spread=Mathf.Clamp(float.IsFinite(spread) ? spread : 0,0,12);
            focus=Mathf.Clamp(float.IsFinite(focus) ? focus : spec.MaxRange,1,spec.MaxRange);
            int rounds=Mathf.Min(spec.Burst,GunAmmo.Value);
            marking&=GunModel==FirearmModel.Carbine && SpecialReady && Flow.Value>=FirearmRules.MarkCost;
            bool crossfire=GunModel==FirearmModel.Squall && Time.time<echoUntil && GunAmmo.Value>rounds;
            float cost=marking ? FirearmRules.MarkCost : 0;
            if(marking) { Flow.Value-=cost;StartSpecialCooldown(FirearmRules.MarkCooldown); }
            var planetAttack=BeginPlanetAttack(marking || crossfire,aim,cost);
            if(marking)
            {
                GunAmmo.Value--;
                Vector3 line=aim.normalized;
                GunShotClientRpc(GunEye,line,(byte)GunModel,(byte)FirearmRound.MarkComet,false);
                LaunchGunRound(new GunVolley{Pellets=1,PelletCap=1,Origin=GunEye,PlanetAttack=planetAttack,Leaves=WeaponMarkKind.Comet,Move=DamageMove.Special},
                    FirearmRound.MarkComet,GunEye,line,spec.Shot.Evaluate(Stats)*FirearmRules.MarkFactor,seed);
                if(GunAmmo.Value<=0) StartGunReload();
            }
            else if(GunModel==FirearmModel.Squall)
            {
                StartCoroutine(TempestBurst(aim.normalized,spread,seed,focus,rounds,spec.BurstStep,planetAttack,GunEye));
                if(crossfire)
                {
                    // The echo fires the rest of the burst from where the dash began, into the same aim point.
                    Vector3 target=GunEye+aim.normalized*Mathf.Max(FirearmRules.EchoReachMin,focus),way=target-echoEye;
                    echoUntil=0;GunEchoClientRpc(echoEye,way.normalized,false);
                    StartCoroutine(TempestBurst(way.normalized,spread*.5f,seed+31337,Mathf.Min(way.magnitude,spec.MaxRange),Mathf.Min(spec.Burst,GunAmmo.Value-rounds),spec.BurstStep,planetAttack,echoEye));
                }
            }
            else if(rounds>1) StartCoroutine(GunBurst(aim.normalized,spread,seed,rounds,spec.BurstStep,planetAttack));
            else FireRound(aim.normalized,spread,seed,planetAttack);
        }
        IEnumerator GunBurst(Vector3 aim,float spread,uint seed,int rounds,float step,PlanetAttack planetAttack)
        {
            var model=GunModel;
            for(int i=0;i<rounds;i++)
            {
                if(!GunAllowed || GunModel!=model || GunAmmo.Value<=0) yield break;
                FireRound(aim,spread,seed+(uint)i*7919,planetAttack);
                if(i<rounds-1) yield return new WaitForSeconds(step);
            }
        }
        // III Шквал: one scattered line per burst. The middle round flies straight along it; the outer two bow out
        // to opposite sides of a plane picked at random for this burst and meet the middle one at the aim point.
        IEnumerator TempestBurst(Vector3 aim,float spread,uint seed,float focus,int rounds,float step,PlanetAttack planetAttack,Vector3 origin)
        {
            var model=GunModel;bool echo=(origin-GunEye).sqrMagnitude>1;
            var rng=new System.Random((int)(seed&0x7fffffff));
            Vector3 line=Scatter(aim,spread,rng);
            focus=Mathf.Max(FirearmRules.TempestFocusMin,focus);
            Vector3 side=Vector3.Cross(Vector3.up,line);if(side.sqrMagnitude<.01f) side=Vector3.right;side.Normalize();
            Vector3 up=Vector3.Cross(line,side);
            float plane=(float)(rng.NextDouble()*System.Math.PI);
            Vector3 bow=side*Mathf.Cos(plane)+up*Mathf.Sin(plane);
            float reach=Mathf.Clamp(focus*FirearmRules.TempestBow,FirearmRules.TempestBowMin,FirearmRules.TempestBowMax);
            // The middle round goes second, so the burst opens and closes on the arcs.
            float[] sides={1,0,-1};
            for(int i=0;i<rounds;i++)
            {
                if(!GunAllowed || GunModel!=model || GunAmmo.Value<=0) yield break;
                Vector3 offset=bow*(sides[Mathf.Min(i,2)]*reach);
                // Bowing into the floor ends the round on it: the lower arc stays flatter.
                if(offset.y<0) offset.y*=.5f;
                FireTempestRound(echo ? origin : GunEye,line,focus,offset,(uint)rng.Next(1,int.MaxValue),planetAttack);
                if(i<rounds-1) yield return new WaitForSeconds(step);
            }
        }
        void FireTempestRound(Vector3 origin,Vector3 line,float focus,Vector3 bow,uint seed,PlanetAttack planetAttack)
        {
            var spec=Gun;var model=GunModel;
            float perRound=spec.Shot.Evaluate(Stats);
            GunAmmo.Value--;
            GunShotClientRpc(origin,line,(byte)model,(byte)FirearmRound.Tempest,false);
            var volley=new GunVolley{Pellets=1,PelletCap=spec.PelletCap,Origin=origin,PlanetAttack=planetAttack};
            LaunchGunRound(volley,FirearmRound.Tempest,origin,line,perRound,seed,bow.sqrMagnitude>.0001f ? origin+line*focus : Vector3.zero,bow);
            if(GunAmmo.Value<=0) StartGunReload();
        }
        static Vector3 Scatter(Vector3 aim,float degrees,System.Random rng)
        {
            if(degrees<=0) return aim;
            // Uniform in the cone's disc, so the reticle marks are the real edge.
            double angle=rng.NextDouble()*System.Math.PI*2,radius=System.Math.Sqrt(rng.NextDouble())*degrees;
            Vector3 side=Vector3.Cross(aim,Mathf.Abs(aim.y)>.95f ? Vector3.right : Vector3.up).normalized,up=Vector3.Cross(side,aim);
            var tilt=Quaternion.AngleAxis((float)(radius*System.Math.Cos(angle)),up)*Quaternion.AngleAxis((float)(radius*System.Math.Sin(angle)),side);
            return (tilt*aim).normalized;
        }
        void FireRound(Vector3 aim,float spread,uint seed,PlanetAttack planetAttack)
        {
            var spec=Gun;var model=GunModel;var stats=Stats;
            var family=FirearmRules.RoundFor(Evolution.Value,GunTuning.Value);
            var rng=new System.Random((int)(seed&0x7fffffff));
            Vector3 origin=GunEye;
            float perRound=spec.Shot.Evaluate(stats);
            GunAmmo.Value--;
            GunShotClientRpc(origin,aim,(byte)model,(byte)family,false);
            if(family==FirearmRound.Rift) FireRift(origin,Scatter(aim,spread,rng),perRound,false,planetAttack);
            else
            {
                var volley=new GunVolley{Pellets=spec.Pellets,PelletCap=spec.PelletCap,Origin=origin,PlanetAttack=planetAttack};
                for(int p=0;p<spec.Pellets;p++)
                {
                    if(family==FirearmRound.Beam) FireBeam(volley,family,origin,Scatter(aim,spread,rng),perRound,spec.MaxRange);
                    else LaunchGunRound(volley,family,origin,Scatter(aim,spread,rng),perRound,(uint)rng.Next(1,int.MaxValue));
                }
            }
            if(GunAmmo.Value<=0) StartGunReload();
        }
        // III Картечь and the rays of III Колодец: an instant laser that stops at the first wall or body. Returns the body.
        AstralEnemy FireBeam(GunVolley volley,FirearmRound family,Vector3 origin,Vector3 direction,float damage,float reach)
        {
            var spec=Gun;var ballistics=FirearmRules.BeamRound;
            Vector3 wallNormal=Vector3.zero;
            int count=Physics.RaycastNonAlloc(origin,direction,gunRayHits,reach,GunWorldMask,QueryTriggerInteraction.Ignore);
            for(int h=0;h<count;h++)
            {
                var hit=gunRayHits[h];
                if(hit.distance>=reach || hit.collider.GetComponentInParent<AstralPlayer>() || hit.collider.GetComponentInParent<AstralEnemy>()) continue;
                reach=hit.distance;wallNormal=hit.normal;
            }
            Vector3 end=origin+direction*reach;
            AstralEnemy target=null;float along=reach;
            foreach(var enemy in AstralEnemy.Snapshot)
            {
                if(!enemy || !enemy.IsSpawned || enemy.Health.Value<=0) continue;
                if(!enemy.TryBodySegment(origin,end,ballistics.Radius,out var contact)) continue;
                float at=Mathf.Clamp(Vector3.Dot(contact-origin,direction),0,reach);
                if(at<along || !target) { along=at;target=enemy; }
            }
            if(!target) { GunBeamClientRpc((byte)family,origin,end,wallNormal,default,false,false,false);return null; }
            Vector3 point=origin+direction*along;
            bool counted=StrikeGunVolley(volley,spec,target,point,damage,along,out bool first);
            GunBeamClientRpc((byte)family,origin,point,Vector3.zero,counted ? new WeaponContact(target,point) : default,true,counted,first);
            return target;
        }
        [ClientRpc] void GunBeamClientRpc(byte family,Vector3 origin,Vector3 end,Vector3 wallNormal,WeaponContact struck,bool body,bool counted,bool first)
        {
            Vector3 muzzle=heroVisual ? heroVisual.FirearmMuzzle(origin) : origin;
            Color tint=RoundTint((FirearmRound)family);
            FirearmRoundVfx.Beam(muzzle,end,wallNormal,tint,body,counted);
            if(!counted) return;
            if(first) GameplayAudio.Play(GameSound.Hit,NetworkObjectId,end,IsOwner);
            ShowWeaponContact(struck,origin,end-origin,first,false);
        }
        // Singularity: an instant rift along the line. Pierces the first body like the needle of Упор; the next takes 60%.
        void FireRift(Vector3 origin,Vector3 direction,float damage,bool merged,PlanetAttack planetAttack)
        {
            var spec=Gun;var ballistics=FirearmRules.RiftRound;
            float reach=spec.MaxRange;
            int count=Physics.RaycastNonAlloc(origin,direction,gunRayHits,reach,GunWorldMask,QueryTriggerInteraction.Ignore);
            Vector3 wallNormal=-direction;bool wall=false;
            for(int h=0;h<count;h++)
            {
                var hit=gunRayHits[h];
                if(hit.distance>=reach || hit.collider.GetComponentInParent<AstralPlayer>() || hit.collider.GetComponentInParent<AstralEnemy>()) continue;
                reach=hit.distance;wallNormal=hit.normal;wall=true;
            }
            Vector3 end=origin+direction*reach;
            var bodies=new List<(AstralEnemy Enemy,float Along)>();
            foreach(var enemy in AstralEnemy.Snapshot)
            {
                if(!enemy || !enemy.IsSpawned || enemy.Health.Value<=0) continue;
                if(!enemy.TryBodySegment(origin,end,ballistics.Radius,out var contact)) continue;
                bodies.Add((enemy,Mathf.Clamp(Vector3.Dot(contact-origin,direction),0,reach)));
            }
            bodies.Sort((a,b)=>a.Along.CompareTo(b.Along));
            int allowed=1+ballistics.Pierce,hits=0;
            Vector3 stop=end;
            for(int i=0;i<bodies.Count && i<allowed;i++)
            {
                var (enemy,along)=bodies[i];
                Vector3 point=origin+direction*along;
                bool counted=enemy.TakeWeaponDamage(damage*spec.Falloff(along),this,merged ? DamageMove.Special : DamageMove.Hit,origin,planetAttack,point)>0;
                if(counted)
                {
                    if(hits==0) Flow.Value=Mathf.Min(MaxFlow,Flow.Value+3);
                    GunRiftHitClientRpc(origin,point,new WeaponContact(enemy,point),hits==0,merged);
                    hits++;
                }
                damage*=ballistics.PierceFactor;
                if(i==allowed-1) { stop=point;wall=false; }
            }
            GunRiftClientRpc(origin,stop,wall ? wallNormal : Vector3.zero,merged);
        }
        [ServerRpc] void GunMergeServerRpc(Vector3 aim)
        {
            float began=gunServerCharge;gunServerCharge=-1;
            if(!GunAllowed || GunModel!=FirearmModel.Singularity || began<0 || Time.time-began<FirearmRules.MergeCharge-.15f) return;
            if(GunAmmo.Value<2 || GunReloading || Flow.Value<FirearmRules.MergeCost || !ValidAim(aim)) return;
            var spec=Gun;
            int rounds=GunAmmo.Value;
            Flow.Value-=FirearmRules.MergeCost;GunAmmo.Value=0;
            gunServerNext=Time.time+GunInterval*.9f;
            NotePlanetAim(aim);MarkAction();
            Vector3 origin=GunEye,direction=aim.normalized;
            float damage=spec.Shot.Evaluate(Stats)*FirearmRules.MergeFactor*rounds;
            GunShotClientRpc(origin,direction,(byte)FirearmModel.Singularity,(byte)FirearmRound.Rift,true);
            FireRift(origin,direction,damage,true,BeginPlanetAttack(true,direction,FirearmRules.MergeCost));
            StartGunReload();
        }

        [ClientRpc] void GunShotClientRpc(Vector3 origin,Vector3 direction,byte model,byte family,bool merged)
        {
            var gun=(FirearmModel)model;
            GameplayAudio.Play(GameSound.Pulse,NetworkObjectId,origin,IsOwner,merged ? 1.4f : gun==FirearmModel.Squall ? .7f : gun==FirearmModel.Buckshot ? 1.15f : 1);
            // The echo of Шквал fires from its own place: no recoil in the hero's hands.
            bool held=(origin-GunEye).sqrMagnitude<6;
            if(heroVisual && held) heroVisual.FirearmRecoil(merged ? 1.4f : gun==FirearmModel.Buckshot ? 1.2f : gun==FirearmModel.Squall ? .5f : .8f);
            Vector3 muzzle=heroVisual ? heroVisual.FirearmMuzzle(origin) : origin;
            Color tint=RoundTint((FirearmRound)family);
            FirearmRoundVfx.MuzzleFlash(this,(FirearmRound)family,muzzle,direction,tint,merged);
            if(IsOwner && held && orbitCamera && orbitCamera.Target==transform && !AstralSession.Instance.ReducedEffects)
            {
                orbitCamera.Shake(merged ? .16f : gun==FirearmModel.Buckshot ? .1f : gun==FirearmModel.Singularity ? .07f : .04f,.12f,-direction);
                // A light gun barely climbs; the view settles back by itself before the next shot.
                orbitCamera.Kick(merged ? 1.6f : gun==FirearmModel.Buckshot ? .9f : gun==FirearmModel.Singularity ? .7f : gun==FirearmModel.Squall ? .25f : .45f);
            }
        }
        [ClientRpc] void GunRiftClientRpc(Vector3 origin,Vector3 end,Vector3 wallNormal,bool merged)
        {
            Vector3 muzzle=heroVisual ? heroVisual.FirearmMuzzle(origin) : origin;
            Color tint=FirearmRules.RoundTint(FirearmRound.Rift);tint.a=PlanetVfxStyle.Opacity(this);
            FirearmRoundVfx.Rift(this,muzzle,end,wallNormal,tint,merged);
        }
        [ClientRpc] void GunRiftHitClientRpc(Vector3 origin,Vector3 point,WeaponContact struck,bool first,bool merged)
        {
            Color tint=FirearmRules.RoundTint(FirearmRound.Rift);tint.a=PlanetVfxStyle.Opacity(this);
            if(first) GameplayAudio.Play(GameSound.Hit,NetworkObjectId,point,IsOwner);
            ShowWeaponContact(struck,origin,point-origin,first,false);
            FirearmRoundVfx.RiftImpact(point,(point-origin).normalized,tint,merged,first);
        }

        public bool TryAdminEquipFirearm(int tier,FirearmTuning tuning,out string message)
        {
            if(!CanUseAdminPanel) { message="Только хозяин экспедиции.";return false; }
            if(tier<2 || tier>3 || tier==3 && tuning==FirearmTuning.None) { message="Выбери ступень.";return false; }
            if(Form.Value==WeaponForm.Heavy) CancelHammerCombat();
            if(HasSword) ResetSwordCombat();
            Technique.Value=WeaponTechnique.Strike;
            GunTuning.Value=tier>2 ? tuning : FirearmTuning.None;
            Form.Value=WeaponForm.Firearm;Evolution.Value=tier;serverNextAttack=0;gunServerNext=0;gunServerArmed=false;
            message="Экипировано: "+FirearmRules.Label(tier,GunTuning.Value)+". Закрой F1 для боя.";
            return true;
        }
    }
}
