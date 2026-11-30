using System.Collections.Generic;
using Astral.Core;
using Unity.Netcode;
using UnityEngine;

namespace Astral
{
    public sealed partial class AstralPlayer
    {
        public readonly NetworkVariable<SwordStroke> Sword = new NetworkVariable<SwordStroke>();
        public NetworkList<SwordStroke> SwordEchoes;
        SwordAsset swordDefinition;
        public SwordAsset Blade
        {
            get
            {
                if(!swordDefinition) swordDefinition=Catalog.Weapon(WeaponForm.Sword) as SwordAsset;
                return swordDefinition;
            }
        }
        public bool HasSword => Form.Value==WeaponForm.Sword;
        public bool HasKatana => HasSword && Evolution.Value>=2;
        public bool HasShadow => HasSword && Evolution.Value>=3;
        internal static string SwordTierLabel(int tier) => tier switch
        {
            3 => "III · Катана «Тень»",
            2 => "II · Катана",
            _ => "I · Одноручный меч"
        };
        public float SwordChargeTime => HasKatana ? Blade.KatanaChargeTime : Blade.SwordChargeTime;
        public float SwordCost => HasShadow ? 40+2*Stats.Lux : HasKatana ? 40 : Blade.SwordSpecialCost;
        public int SwordCharges => Sword.Value.Action==SwordAction.Charge ? ReadyCharges(Sword.Value) : 0;
        public const int MaxKatanaStrokes=3;
        public DamageFormula SwordFormula(bool thrust) => thrust
            ? new DamageFormula(Blade.ThrustBaseDamage,gravis:.65f,reson:.35f,totum:.25f,lux:.5f)
            : new DamageFormula(Blade.Damage,gravis:.55f,reson:.45f);

        public bool CanChooseSwordAtStart => Evolution.Value==0 && Health.Value>0 && RunDirector.Instance &&
            RunDirector.Instance.Phase.Value==RunPhase.Sanctuary && RunDirector.Instance.Sector.Value==1 && RunDirector.Instance.VisitedRooms.Value==1;
        public bool CanAdvanceSword
        {
            get
            {
                var run=RunDirector.Instance;
                if(!HasSword || Health.Value<=0 || !run || run.Phase.Value!=RunPhase.Sanctuary) return false;
                if(Evolution.Value==1) return run.Sector.Value>1 || run.FloorCleared;
                if(Evolution.Value!=2 || run.Sector.Value<2) return false;
                if(run.Sector.Value>2 || run.FloorCleared) return true;
                var rooms=SectorWorld.Instance.Layout.Rooms;
                for(int i=0;i<rooms.Count;i++) if(rooms[i].Kind==RoomKind.Treasure && run.IsCleared(i)) return true;
                return false;
            }
        }
        void EquipFirstSword()
        {
            if(!Blade || Blade.UnlockVictories>reportedVictories) return;
            Form.Value=WeaponForm.Sword;Evolution.Value=1;
        }
        public void AdvanceSword() => EvolveServerRpc(-5,Evolution.Value+1);

        readonly HashSet<ulong> slashTargets = new HashSet<ulong>();
        readonly List<SwordStroke> recordedThrusts = new List<SwordStroke>();
        readonly Dictionary<int,float> echoDamage = new Dictionary<int,float>();
        int swordSequence, nextCut, ownerReboundSequence;
        double comboExpires, chargeHeartbeat;
        float localNextCut, localNextHeartbeat, previousBladePhase, activeBladeDamage;
        bool localSwordCharge,slashHit;
        Vector3 localChargeAim;
        internal Vector3 SwordChargeAim => IsOwner && localSwordCharge && localChargeAim.sqrMagnitude>.5f ? localChargeAim : Sword.Value.Aim;
        const int SwordWorldMask=~(1<<2);
        const float BlinkDistanceMultiplier=2.2f;
        float BladeReach => Blade.Range+.34f;
        bool SwordAllowed => IsServer && IsSpawned && HasSword && Health.Value>0 && RunDirector.Instance && !RunDirector.Ended(RunDirector.Instance.Phase.Value);

        int ReadyCharges(SwordStroke stroke)
        {
            int prepared=Mathf.FloorToInt((float)(CombatTime-stroke.Began)/stroke.Duration);
            int affordable=HasKatana ? Mathf.Min(MaxKatanaStrokes,Mathf.FloorToInt(Flow.Value/40)) : 1;
            return Flow.Value<SwordCost ? 0 : Mathf.Clamp(prepared,0,affordable);
        }
        void ReadSwordInput()
        {
            bool primary=Input.GetMouseButton(0),held=Input.GetMouseButton(1),released=Input.GetMouseButtonUp(1);
            if(!primary && !held && !released) return;
            float reach=BladeReach+.85f;
            if(held || released) reach=HasKatana ? Blade.LungeDistance*BlinkDistanceMultiplier :
                Blade.LungeDistance+BladeReach+SwordAttackAnimation.ThrustExtension;
            Vector3 aim=orbitCamera.WeaponSightline(transform.position+Vector3.up*.92f,reach);
            HandleSwordButtons(primary,held,Input.GetMouseButtonDown(1),released,aim);
        }
        internal void HandleSwordButtons(bool primaryHeld,bool held,bool pressed,bool released,Vector3 aim)
        {
            if(!IsSpawned || !IsOwner || !HasSword) return;
            if(pressed) { localSwordCharge=true;localNextHeartbeat=0; }
            if(localSwordCharge && TrySwordAim(aim,true,out var direction)) localChargeAim=direction;
            if(localSwordCharge && held && Time.time>=localNextHeartbeat)
            {
                localNextHeartbeat=Time.time+.12f;
                SwordPressServerRpc(true,aim);
            }
            if(localSwordCharge && released) { localSwordCharge=false;SwordReleaseServerRpc(aim); }
            if(primaryHeld && !held && !released && Time.time>=localNextCut)
            {
                localNextCut=Time.time+.07f;
                SwordPressServerRpc(false,aim);
            }
        }
        void SuppressSwordInput()
        {
            if(localSwordCharge) SwordCancelChargeServerRpc();
            localSwordCharge=false;
        }
        [ServerRpc] void SwordCancelChargeServerRpc() => CancelSwordCharge();
        void CancelSwordCharge()
        {
            if(Sword.Value.Action==SwordAction.Charge) Sword.Value=default;
        }
        bool TrySwordAim(Vector3 aim,bool special,out Vector3 direction)
        {
            direction=default;
            if(!float.IsFinite(aim.sqrMagnitude) || aim.sqrMagnitude>4 || aim.sqrMagnitude<.0001f) return false;
            direction=special ? aim.normalized : RaisedMeleeAim(aim);
            return true;
        }
        [ServerRpc] void SwordPressServerRpc(bool special,Vector3 aim)
        {
            if(!SwordAllowed || !TrySwordAim(aim,special,out var direction)) return;
            NotePlanetAim(aim);
            var current=Sword.Value;
            if(special && current.Action==SwordAction.Charge)
            {
                chargeHeartbeat=CombatTime;
                if(Vector3.Angle(current.Aim,direction)>.5f) { current.Aim=direction;Sword.Value=current; }
                return;
            }
            if(current.Action!=SwordAction.Idle || Time.time<serverNextAttack) return;
            var stroke=new SwordStroke { Sequence=++swordSequence,Aim=direction,Origin=transform.position,Began=CombatTime };
            if(special)
            {
                stroke.Action=SwordAction.Charge;stroke.Duration=SwordChargeTime;chargeHeartbeat=CombatTime;
                nextCut=0;comboExpires=0;
            }
            else
            {
                stroke.Action=SwordAction.Slash;stroke.Combo=CombatTime<=comboExpires ? nextCut : 0;
                stroke.Duration=Mathf.Max(.18f,Blade.Interval/(1+Stats.Reson*StarProgression.AttackPerPoint));
                nextCut=(stroke.Combo+1)%3;comboExpires=stroke.Began+stroke.Duration+.52;
                slashTargets.Clear();slashHit=false;previousBladePhase=0;activeBladeDamage=SwordFormula(false).Evaluate(Stats);
                PlayerSoundClientRpc(GameSound.Swing,stroke.Origin+Vector3.up);
            }
            Sword.Value=stroke;MarkAction();
        }
        [ServerRpc] void SwordReleaseServerRpc(Vector3 aim)
        {
            if(!SwordAllowed || Sword.Value.Action!=SwordAction.Charge) return;
            if(TrySwordAim(aim,true,out _)) NotePlanetAim(aim);
            int count=ReadyCharges(Sword.Value);
            if(count==0 || CombatTime-chargeHeartbeat>.9 || !TrySwordAim(aim,true,out var direction)) { CancelSwordCharge();return; }
            Flow.Value-=HasKatana && !HasShadow ? 40*count : SwordCost;
            recordedThrusts.Clear();activeBladeDamage=SwordFormula(true).Evaluate(Stats);
            BeginThrust(direction,0,count);MarkAction();
        }
        void BeginThrust(Vector3 aim,int index,int remaining,Vector3? chainOrigin=null)
        {
            var stroke=new SwordStroke { Action=SwordAction.Thrust,Sequence=++swordSequence,Combo=index,Remaining=remaining,
                Aim=aim,Origin=chainOrigin ?? transform.position,Began=CombatTime,Duration=SwordMotion.ThrustDuration,Blink=HasKatana };
            if(stroke.Blink)
            {
                stroke.StopAt=Blade.LungeDistance*BlinkDistanceMultiplier;
                ClipBlinkPath(ref stroke,false);
                stroke.ContactPhase=SwordMotion.BlinkPhase;
            }
            else stroke.StopAt=SwordLungeDistance(aim);
            stroke.Travel=stroke.StopAt;
            Sword.Value=stroke;previousBladePhase=0;
            PlayerSoundClientRpc(stroke.Blink ? GameSound.Blink : GameSound.Thrust,stroke.Origin+Vector3.up);
        }
        float SwordLungeDistance(Vector3 aim)
        {
            float distance=BladeRayDistance(transform.position,aim,Blade.LungeDistance);
            var center=transform.TransformPoint(controller.center);
            float radius=controller.radius*.94f;
            var half=Vector3.up*(controller.height*.5f-controller.radius);
            // The body stops at solid obstacles. Characters share layer 2 with the player.
            foreach(var hit in Physics.CapsuleCastAll(center-half+Vector3.up*.09f,center+half,radius,aim,distance,~0,QueryTriggerInteraction.Ignore))
            {
                if(hit.collider.transform.IsChildOf(transform) || hit.normal.y>.55f) continue;
                distance=Mathf.Min(distance,Mathf.Max(0,hit.distance-.035f));
            }
            return distance;
        }
        static float BladeRayDistance(Vector3 feet,Vector3 aim,float limit)
        {
            return Physics.Raycast(feet+Vector3.up*.92f,aim,out var obstacle,limit,SwordWorldMask,QueryTriggerInteraction.Ignore)
                ? Mathf.Max(0,obstacle.distance-.025f) : limit;
        }
        void ClipBlinkPath(ref SwordStroke stroke,bool replay)
        {
            var world=SectorWorld.Instance;
            Vector3 origin=stroke.Origin;
            float radius=controller.radius,limit=stroke.StopAt,savedRise=stroke.Rise;
            stroke.StopAt=stroke.Rise=0;
            if(limit<=0 || !world || world.Layout==null || !world.OnLandscape(origin,radius)) return;
            float ground=world.HeightAt(origin);
            if(origin.y<ground-controller.radius) return;

            // Navigation rejects void, steep ground and sealed crossings, including gaps between valid endpoints.
            float distance=BladeRayDistance(origin,stroke.Aim,limit);
            int room=world.RoomAt(origin);
            int steps=Mathf.CeilToInt(distance/.35f);
            for(int i=1;i<=steps;i++)
            {
                Vector3 sample=origin+stroke.Aim*(distance*i/steps);
                if(world.RoomAt(sample)==room && world.OnLandscape(sample,radius)) continue;
                distance=distance*(i-1)/steps;break;
            }
            if(distance<=0) return;
            Vector3 end=origin+stroke.Aim*distance;
            float rise=replay ? savedRise*(distance/limit) : Mathf.Max(0,world.HeightAt(end)-end.y);
            Vector3 delta=stroke.Aim*distance+Vector3.up*rise;
            // Check at the player's actual height too: a grounded navigation probe misses low cover and overhead beams.
            var center=origin+transform.TransformVector(controller.center);
            var half=Vector3.up*(controller.height*.5f-radius);
            var bottom=center-half+Vector3.up*(controller.skinWidth+.06f);
            var top=center+half;
            if(delta.sqrMagnitude<.0001f || Physics.CheckCapsule(bottom,top,radius,SwordWorldMask,QueryTriggerInteraction.Ignore)) return;
            float fraction=1;
            if(Physics.CapsuleCast(bottom,top,radius,delta.normalized,out var hit,delta.magnitude,SwordWorldMask,QueryTriggerInteraction.Ignore))
                fraction=Mathf.Clamp01((hit.distance-controller.skinWidth)/delta.magnitude);
            stroke.StopAt=distance*fraction;stroke.Rise=rise*fraction;
        }
        void TickSword()
        {
            var stroke=Sword.Value;
            if(stroke.Action==SwordAction.Idle && SwordEchoes.Count==0) return;
            if(!SwordAllowed) { ResetSwordCombat();return; }
            double now=CombatTime;
            if(stroke.Action==SwordAction.Charge && now-chargeHeartbeat>.9) CancelSwordCharge();
            if(stroke.Action==SwordAction.Slash || stroke.Action==SwordAction.Thrust)
            {
                float phase=stroke.Phase(now);
                if(stroke.Action==SwordAction.Thrust && !stroke.Blink &&
                    previousBladePhase<SwordMotion.ThrustStart && phase>=SwordMotion.ThrustStart) TriggerDashItems();
                if(SweepBlade(ref stroke,previousBladePhase,phase,activeBladeDamage,false)) Sword.Value=stroke;
                float contactEnd=stroke.Blink ? SwordMotion.BlinkPhase :
                    stroke.Action==SwordAction.Slash ? SwordMotion.SlashEnd : SwordMotion.ThrustEnd;
                if(previousBladePhase<contactEnd && phase>=contactEnd && !(stroke.Action==SwordAction.Slash ? slashHit : stroke.Hit))
                    PlayerSoundClientRpc(GameSound.Miss,transform.position+Vector3.up);
                previousBladePhase=phase;
                if(phase>=1)
                {
                    if(stroke.Action==SwordAction.Thrust)
                    {
                        if(HasShadow) recordedThrusts.Add(stroke);
                        if(stroke.Remaining>1) BeginThrust(stroke.Aim,stroke.Combo+1,stroke.Remaining-1,stroke.BlinkDestination);
                        else { ScheduleSwordEchoes(stroke.Began+stroke.Duration+1);Sword.Value=default; }
                    }
                    else Sword.Value=default;
                }
            }
            for(int i=SwordEchoes.Count-1;i>=0;i--)
            {
                var echo=SwordEchoes[i];
                if(now<echo.Began) continue;
                float phase=echo.Phase(now);
                float previous=echo.Phase(lastEchoTick);
                if(!echo.Hit && SweepBlade(ref echo,previous,phase,echoDamage[echo.Sequence],true)) SwordEchoes[i]=echo;
                if(phase>=1) { SwordEchoes.RemoveAt(i);echoDamage.Remove(echo.Sequence); }
            }
            lastEchoTick=now;
        }
        double lastEchoTick;
        void ScheduleSwordEchoes(double firstAt)
        {
            if(recordedThrusts.Count==0) return;
            double start=recordedThrusts[0].Began;
            foreach(var original in recordedThrusts)
            {
                var echo=original;echo.Sequence=++swordSequence;echo.Began=firstAt+(original.Began-start);echo.Hit=false;
                echoDamage.Add(echo.Sequence,activeBladeDamage);SwordEchoes.Add(echo);
            }
            recordedThrusts.Clear();
        }
        bool SweepBlade(ref SwordStroke stroke,float from,float to,float damage,bool echo)
        {
            if(stroke.Blink)
            {
                if(from>=SwordMotion.BlinkPhase || to<SwordMotion.BlinkPhase) return false;
                ResolveBlink(ref stroke,damage,echo);
                return true;
            }
            bool thrust=stroke.Action==SwordAction.Thrust;
            float start=thrust ? SwordMotion.ThrustStart : SwordMotion.SlashStart;
            float end=thrust ? SwordMotion.ThrustEnd : SwordMotion.SlashEnd;
            if(to<start || from>=end || thrust && stroke.Hit) return false;
            from=Mathf.Max(start,from);to=Mathf.Min(end,to);
            var enemies=AstralEnemy.Snapshot;
            var facing=Quaternion.LookRotation(stroke.Aim);
            int steps=Mathf.Max(1,Mathf.CeilToInt((to-from)/(thrust ? .010f : .026f)));
            // Let the lunge advance before the wider hit region can trigger the rebound.
            float minAdvance=thrust ? Mathf.Min(.42f,stroke.Travel*.25f) : 0;
            for(int step=0;step<=steps;step++)
            {
                float p=Mathf.Lerp(from,to,(float)step/steps);
                float advance=thrust ? SwordMotion.Advance(stroke,p) : 0;
                if(advance<minAdvance) continue;
                var pose=SwordMotion.Pose(stroke,p,HasKatana,Blade.Range,Blade.Arc);
                var foot=thrust ? stroke.Origin+stroke.Aim*advance : transform.position;
                var hilt=foot+SwordMotion.ChestOffset(facing)+facing*pose.Grip;
                var axis=facing*pose.Axis;
                var heel=hilt+axis*SwordMotion.EdgeStart;var tip=hilt+axis*BladeReach;
                AstralEnemy closest=null;Vector3 nearest=default;float best=float.PositiveInfinity;
                foreach(var enemy in enemies)
                {
                    if(!enemy || !enemy.IsSpawned || enemy.Health.Value<=0 || !thrust && slashTargets.Contains(enemy.NetworkObjectId)) continue;
                    if(!enemy.TryBodySegment(heel,tip,thrust ? .22f : .30f,out var point,sightOrigin:foot+Vector3.up*.92f)) continue;
                    if(!thrust)
                    {
                        slashTargets.Add(enemy.NetworkObjectId);
                        if(ApplyBladeContact(enemy,hilt,point,damage,!slashHit,DamageMove.Slash)) slashHit=true;
                        continue;
                    }
                    float distance=(point-hilt).sqrMagnitude;
                    if(distance<best)
                    {
                        best=distance;closest=enemy;
                        nearest=point;
                    }
                }
                if(!closest) continue;
                if(!ApplyBladeContact(closest,hilt,nearest,damage,true,echo ? DamageMove.Echo : DamageMove.Thrust)) continue;
                stroke.Hit=true;stroke.ContactPhase=p;
                stroke.StopAt=advance;
                if(!echo && stroke.Remaining==1) SwordReboundClientRpc(stroke.Sequence,stroke.Aim,stroke.Origin+stroke.Aim*stroke.StopAt);
                return true;
            }
            return false;
        }
        void ResolveBlink(ref SwordStroke stroke,float damage,bool echo)
        {
            // A landing or room recall during the wind-up changes the live start. Echoes retain the recorded start.
            if(!echo)
            {
                stroke.Origin=transform.position;
                stroke.StopAt=Blade.LungeDistance*BlinkDistanceMultiplier;
            }
            Physics.SyncTransforms();
            ClipBlinkPath(ref stroke,echo);
            stroke.Travel=stroke.StopAt;
            if(stroke.StopAt<=0) return;
            Vector3 destination=stroke.BlinkDestination;
            if(!echo)
            {
                TriggerDashItems();
                if(!IsOwner) TeleportBody(destination);
                TeleportOwnerClientRpc(destination);
            }
            var world=SectorWorld.Instance;
            int room=world.RoomAt(stroke.Origin);
            Vector3 start=stroke.Origin+Vector3.up*.92f,end=start+stroke.CutDisplacement;
            // Each network enemy is visited once, including a slime with several damageable clots.
            foreach(var enemy in AstralEnemy.Snapshot)
            {
                if(!enemy || !enemy.IsSpawned || enemy.Health.Value<=0 || !enemy.TryBodySegment(start,end,SwordMotion.BlinkCutRadius,out var point,room)) continue;
                if(ApplyBladeContact(enemy,start,point,damage,!stroke.Hit,echo ? DamageMove.Echo : DamageMove.Blink,stroke.Origin)) stroke.Hit=true;
            }
        }
        bool ApplyBladeContact(AstralEnemy enemy,Vector3 from,Vector3 point,float damage,bool first,DamageMove move,Vector3? attackOrigin=null)
        {
            var contact=new WeaponContact(enemy,point);
            if(enemy.TakeWeaponDamage(damage,this,move,attackOrigin)<=0) return false;
            PresentNonHammerContact(from,point,WeaponTechnique.Strike,contact,first);
            RegisterPlanetWeaponHit();return true;
        }
        [ClientRpc] void SwordReboundClientRpc(int sequence,Vector3 aim,Vector3 contactFoot)
        {
            if(!IsOwner || !HasSword || Health.Value<=0 || sequence<=ownerReboundSequence) return;
            ownerReboundSequence=sequence;
            MoveSwordBody(contactFoot,aim,true);
            Motor.Rebound(-Vector3.ProjectOnPlane(aim,Vector3.up)*SwordMotion.ReboundSpeed,SwordMotion.ReboundLift);
        }
        void MoveSwordBody(Vector3 target,Vector3 aim,bool reconcile=false)
        {
            Vector3 step=target-transform.position;
            if(SectorWorld.Instance) step.y=Mathf.Max(target.y,SectorWorld.Instance.HeightAt(target))-transform.position.y;
            if(controller.enabled && (Vector3.Dot(step,aim)>0 || reconcile))
                controller.Move(Vector3.ClampMagnitude(step,Blade.LungeDistance));
        }
        bool DriveSwordMovement(ref MotorInput input)
        {
            var stroke=Sword.Value;
            if(!HasSword || stroke.Action!=SwordAction.Thrust || stroke.Sequence<=ownerReboundSequence) return false;
            Motor.StopPlanarMotion();
            if(!stroke.Blink)
            {
                float advance=SwordMotion.Advance(stroke,stroke.Phase(CombatTime));
                MoveSwordBody(stroke.Origin+stroke.Aim*advance,stroke.Aim);
            }
            input=new MotorInput{Suspended=!stroke.Blink};return true;
        }
        void ResetSwordCombat()
        {
            if(!IsServer) return;
            if(Sword.Value.Action!=SwordAction.Idle) Sword.Value=default;
            if(SwordEchoes.Count>0) SwordEchoes.Clear();
            echoDamage.Clear();recordedThrusts.Clear();slashTargets.Clear();
            comboExpires=0;nextCut=0;
        }
    }
}
