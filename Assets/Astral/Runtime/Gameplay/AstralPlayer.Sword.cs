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
        public float SwordChargeTime => (HasKatana ? Blade.KatanaChargeTime : Blade.SwordChargeTime)/PlanetSpecialRate;
        // Katana: one blink per ПКМ. Shadow: the same blink repeated by the Shadow a second later.
        public float SwordCost => HasShadow ? 30+Stats.Lux : HasKatana ? 26 : Blade.SwordSpecialCost;
        public int SwordCharges => Sword.Value.Action==SwordAction.Charge ? ReadyCharges(Sword.Value) : 0;
        public const int MaxKatanaStrokes=1;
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
        readonly Dictionary<int,PlanetAttack> echoPlanetAttacks = new Dictionary<int,PlanetAttack>();
        PlanetAttack bladePlanetAttack;
        int swordSequence, nextCut, ownerReboundSequence;
        double comboExpires, chargeHeartbeat;
        float localNextCut, localNextHeartbeat, previousBladePhase, activeBladeDamage;
        bool localSwordCharge,slashHit;
        Vector3 localChargeAim;
        internal Vector3 SwordChargeAim => IsOwner && localSwordCharge && localChargeAim.sqrMagnitude>.5f ? localChargeAim : Sword.Value.Aim;
        const int SwordWorldMask=~(1<<2);
        const float BlinkDistanceMultiplier=2.2f;
        float BladeReach => Blade.Range+.34f;
        // Hit test only: the blade's reach and thickness are padded beyond the drawn model.
        float BladeHitReach => BladeReach+.2f;
        const float SlashHitRadius=.44f, ThrustHitRadius=.34f, MinGroundLunge=2.2f;
        bool SwordAllowed => IsServer && IsSpawned && HasSword && Health.Value>0 && RunDirector.Instance && !RunDirector.Ended(RunDirector.Instance.Phase.Value);

        int ReadyCharges(SwordStroke stroke)
        {
            int prepared=Mathf.FloorToInt((float)(CombatTime-stroke.Began)/stroke.Duration);
            return Flow.Value<SwordCost ? 0 : Mathf.Clamp(prepared,0,1);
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
            // No charge without the Flow to release it.
            if(special && Flow.Value<SwordCost) return;
            var stroke=new SwordStroke { Sequence=++swordSequence,Aim=direction,Origin=transform.position,Began=CombatTime };
            if(special)
            {
                stroke.Action=SwordAction.Charge;stroke.Duration=SwordChargeTime;chargeHeartbeat=CombatTime;
                nextCut=0;comboExpires=0;
            }
            else
            {
                stroke.Action=SwordAction.Slash;stroke.Combo=CombatTime<=comboExpires ? nextCut : 0;
                stroke.Duration=Mathf.Max(.18f,Blade.Interval/((1+Stats.Reson*StarProgression.AttackPerPoint)*PlanetOrdinaryRate));
                bladePlanetAttack=BeginPlanetAttack(false,direction);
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
            float cost=SwordCost;
            Flow.Value-=cost;
            bladePlanetAttack=BeginPlanetAttack(true,direction,cost);
            recordedThrusts.Clear();activeBladeDamage=SwordFormula(true).Evaluate(Stats);
            BeginThrust(LungeAim(direction),0,count);MarkAction();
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
            else stroke.StopAt=SwordLungeDistance(aim,LungeGrounded);
            stroke.Travel=stroke.StopAt;
            Sword.Value=stroke;previousBladePhase=0;
            PlayerSoundClientRpc(stroke.Blink ? GameSound.Blink : GameSound.Thrust,stroke.Origin+Vector3.up);
        }
        bool LungeGrounded => HammerGround(out _,.5f) || IsOwner && Motor && Motor.Grounded;
        // On a surface a lunge aimed into the floor runs along it instead of digging in.
        Vector3 LungeAim(Vector3 aim)
        {
            if(aim.y>=0 || !LungeGrounded) return aim;
            Vector3 flat=Vector3.ProjectOnPlane(aim,Vector3.up);
            if(flat.sqrMagnitude<.04f) flat=Vector3.ProjectOnPlane(transform.forward,Vector3.up);
            return flat.sqrMagnitude>.0001f ? flat.normalized : aim;
        }
        float SwordLungeDistance(Vector3 aim,bool grounded)
        {
            float limit=Blade.LungeDistance;
            // Only walls stop the lunge. Floors and slopes are slid along: the body follows the ground.
            float wall=limit;
            foreach(var hit in Physics.RaycastAll(transform.position+Vector3.up*.92f,aim,limit,SwordWorldMask,QueryTriggerInteraction.Ignore))
                if(hit.normal.y<=.55f && !hit.collider.transform.IsChildOf(transform)) wall=Mathf.Min(wall,Mathf.Max(0,hit.distance-.025f));
            float distance=wall;
            var center=transform.TransformPoint(controller.center);
            float radius=controller.radius*.94f;
            var half=Vector3.up*(controller.height*.5f-controller.radius);
            // The body stops at solid obstacles. Characters share layer 2 with the player.
            foreach(var hit in Physics.CapsuleCastAll(center-half+Vector3.up*.09f,center+half,radius,aim,distance,~0,QueryTriggerInteraction.Ignore))
            {
                if(hit.collider.transform.IsChildOf(transform) || hit.normal.y>.55f) continue;
                float stop=Mathf.Max(0,hit.distance-.035f);
                distance=Mathf.Min(distance,stop);
                if(hit.collider.gameObject.layer!=2) wall=Mathf.Min(wall,stop);
            }
            // On a surface the lunge always covers a minimum distance unless a wall is in the way.
            if(grounded) distance=Mathf.Max(distance,Mathf.Min(MinGroundLunge,Mathf.Min(wall,limit)));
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
                if(previousBladePhase<contactEnd && phase>=contactEnd && !(stroke.Action==SwordAction.Slash ? slashHit || slashTargets.Count>0 : stroke.Hit))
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
                if(phase>=1) { SwordEchoes.RemoveAt(i);echoDamage.Remove(echo.Sequence);echoPlanetAttacks.Remove(echo.Sequence); }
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
                echoDamage.Add(echo.Sequence,activeBladeDamage);echoPlanetAttacks.Add(echo.Sequence,bladePlanetAttack);SwordEchoes.Add(echo);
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
            var planetAttack=echo ? echoPlanetAttacks[stroke.Sequence] : bladePlanetAttack;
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
                var foot=thrust ? SwordMotion.LungeFoot(stroke,advance) : transform.position;
                var hilt=foot+SwordMotion.ChestOffset(facing)+facing*pose.Grip;
                var axis=facing*pose.Axis;
                var heel=hilt+axis*SwordMotion.EdgeStart;var tip=hilt+axis*BladeHitReach;
                AstralEnemy closest=null;Vector3 nearest=default;float best=float.PositiveInfinity;
                foreach(var enemy in enemies)
                {
                    if(!enemy || !enemy.IsSpawned || enemy.Health.Value<=0 || !thrust && slashTargets.Contains(enemy.NetworkObjectId)) continue;
                    if(!enemy.TryBodySegment(heel,tip,thrust ? ThrustHitRadius : SlashHitRadius,out var point,sightOrigin:foot+Vector3.up*.92f)) continue;
                    if(!thrust)
                    {
                        // Targets land in the order the edge reaches them, a beat apart; Flow grows per target.
                        slashTargets.Add(enemy.NetworkObjectId);
                        int index=slashTargets.Count-1;
                        var target=enemy;var contact=point;var grip=hilt;float amount=damage;
                        QueueImpact(stroke.Sequence,()=>
                        {
                            if(!Alive(target) || !ApplyBladeContact(target,grip,contact,amount,index==0,DamageMove.Slash,planetAttack)) return;
                            slashHit=true;GainMeleeFlow(index);
                        });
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
                if(!ApplyBladeContact(closest,hilt,nearest,damage,true,echo ? DamageMove.Echo : DamageMove.Thrust,planetAttack)) continue;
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
            var cut=new List<(AstralEnemy Enemy,Vector3 Point,float Along)>();
            foreach(var enemy in AstralEnemy.Snapshot)
            {
                if(!enemy || !enemy.IsSpawned || enemy.Health.Value<=0 || !enemy.TryBodySegment(start,end,SwordMotion.BlinkCutRadius,out var point,room)) continue;
                cut.Add((enemy,point,Vector3.Dot(point-start,stroke.Aim)));
            }
            // The cut lands along the route: the nearest target first.
            cut.Sort((a,b)=>a.Along.CompareTo(b.Along));
            if(cut.Count>0) stroke.Hit=true;
            var move=echo ? DamageMove.Echo : DamageMove.Blink;
            var planetAttack=echo ? echoPlanetAttacks[stroke.Sequence] : bladePlanetAttack;
            Vector3 origin=stroke.Origin;
            for(int i=0;i<cut.Count;i++)
            {
                var target=cut[i].Enemy;var point=cut[i].Point;
                bool first=i==0;
                QueueImpact(stroke.Sequence,()=>{ if(Alive(target)) ApplyBladeContact(target,start,point,damage,first,move,planetAttack,origin); });
            }
        }
        bool ApplyBladeContact(AstralEnemy enemy,Vector3 from,Vector3 point,float damage,bool first,DamageMove move,PlanetAttack planetAttack,Vector3? attackOrigin=null)
        {
            var contact=new WeaponContact(enemy,point);
            if(enemy.TakeWeaponDamage(damage,this,move,attackOrigin,planetAttack,point)<=0) return false;
            PresentNonHammerContact(from,point,WeaponTechnique.Strike,contact,first);
            return true;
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
            TrackLungeStart(stroke);
            float phase=stroke.Phase(CombatTime);
            if(!stroke.Blink)
            {
                if(Motor.Grounded && phase>SwordMotion.ThrustStart+.03f) slideTouched=true;
                // A lunge that came down onto a surface glides on instead of halting at the end of its path.
                if(phase>=SwordMotion.ThrustEnd && slideAirborneStart && slideTouched && !stroke.Hit)
                { StartLungeSlide(stroke.Aim);return false; }
                Motor.StopPlanarMotion();
                float advance=SwordMotion.Advance(stroke,phase);
                MoveSwordBody(stroke.Origin+stroke.Aim*advance,stroke.Aim);
                input=new MotorInput{Suspended=true};return true;
            }
            Motor.StopPlanarMotion();
            // A blink from the air that ends on a surface slides out of the exit.
            if(phase>=SwordMotion.BlinkPhase+.06f && slideAirborneStart && !slideDone && HammerGround(out _,.6f)) StartLungeSlide(stroke.Aim);
            input=new MotorInput{Suspended=false};return true;
        }
        void ResetSwordCombat()
        {
            if(!IsServer) return;
            if(Sword.Value.Action!=SwordAction.Idle) Sword.Value=default;
            if(SwordEchoes.Count>0) SwordEchoes.Clear();
            echoDamage.Clear();echoPlanetAttacks.Clear();bladePlanetAttack=null;recordedThrusts.Clear();slashTargets.Clear();
            comboExpires=0;nextCut=0;
        }
    }
}
