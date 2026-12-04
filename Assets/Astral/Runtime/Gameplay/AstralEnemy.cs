using System;
using System.Collections.Generic;
using System.Linq;
using Astral.Core;
using Unity.Netcode;
using UnityEngine;

namespace Astral
{
    public enum EnemyAttackPhase { Hunting, Windup, Executing, Recovery }
    public struct EnemyAttackState : INetworkSerializable, IEquatable<EnemyAttackState>
    {
        public EnemyAttackPhase Phase;
        public Vector3 Origin, Point, Direction;
        public double At;
        public byte DrillPass,CemeteryShot;
        // 0: the main attack; 1: the archetype's second attack (AstralEnemy.Variants).
        public byte Variant;
        public void NetworkSerialize<T>(BufferSerializer<T> s) where T:IReaderWriter
        { s.SerializeValue(ref Phase);s.SerializeValue(ref Origin);s.SerializeValue(ref Point);s.SerializeValue(ref Direction);s.SerializeValue(ref At);s.SerializeValue(ref DrillPass);s.SerializeValue(ref CemeteryShot);s.SerializeValue(ref Variant); }
        public bool Equals(EnemyAttackState o) => Phase==o.Phase && Origin==o.Origin && Point==o.Point && Direction==o.Direction && At==o.At && DrillPass==o.DrillPass && CemeteryShot==o.CemeteryShot && Variant==o.Variant;
    }
    public sealed partial class AstralEnemy : NetworkBehaviour
    {
        public int RoleIndex;
        public bool IsBoss;
        public int HomeZoneIndex=-1;
        public readonly NetworkVariable<int> HomeZone=new NetworkVariable<int>(-1);
        public readonly NetworkVariable<float> Health=new NetworkVariable<float>();
        // The spawn health, for the health bar above the enemy.
        public readonly NetworkVariable<float> HealthCap=new NetworkVariable<float>();
        internal static readonly List<AstralEnemy> Live=new List<AstralEnemy>();
        public readonly NetworkVariable<int> Role=new NetworkVariable<int>();
        public readonly NetworkVariable<bool> Boss=new NetworkVariable<bool>();
        public readonly NetworkVariable<bool> Telegraph=new NetworkVariable<bool>();
        public readonly NetworkVariable<Vector3> StrikePoint=new NetworkVariable<Vector3>();
        public readonly NetworkVariable<float> StrikeRadius=new NetworkVariable<float>();
        public readonly NetworkVariable<EnemyAttackState> Attack=new NetworkVariable<EnemyAttackState>();
        // Server time of the spawn. Clients play the entrance from it; the server keeps the enemy
        // passive (no movement, no attacks) for SpawnGrace so nothing strikes from inside a rift.
        public readonly NetworkVariable<double> BornAt=new NetworkVariable<double>();
        public const float SpawnGrace=EnemySpawnVfx.Duration-.1f;
        public bool Spawning => IsSpawned && !TrainingTarget.Value && Now<BornAt.Value+SpawnGrace;
        CharacterController controller;
        Transform body;
        Renderer bodyRenderer;
        CemeteryEnemyVisual cemeteryVisual;
        BiomeEnemyVisual biomeVisual;
        LineRenderer warning, beam;
        EnemyDangerZone dangerZone;
        readonly HashSet<ulong> struck=new HashSet<ulong>();
        float slowUntil,slowAmount;
        readonly float[] decayTicks=new float[CombatDamage.DecayMaxStacks];
        readonly AstralPlayer[] decayCasters=new AstralPlayer[CombatDamage.DecayMaxStacks];
        readonly DamageSource[] decaySources=new DamageSource[CombatDamage.DecayMaxStacks];
        float decayUntil,nextDecayTick;
        int decayCount,nextDecaySlot;
        Vector3 previousProjectile;
        AstralPlayer windupTarget;
        float recoilRemaining;
        double Now => NetworkManager.ServerTime.Time;
        public EnemyAsset Spec => AstralSession.Instance.Catalog.Enemies[Mathf.Clamp(Role.Value,0,AstralSession.Instance.Catalog.Enemies.Length-1)];
        public float AttackDamage => CombatDamage.Enemy(Spec.Damage,Spec.DamageScaling).Evaluate(Spec.AttackStats)*(Boss.Value ? 1.4f : 1);
        public float MoveSpeedFactor => (Time.time<slowUntil ? 1-slowAmount : 1)*PlanetSlowMultiplier;
        public Vector3 CombatCenter => IsCibarius ? CibariusCenter : IsKarax ? KaraxCenter : IsAnomaly ? AnomalyCenterPoint : transform.position+Vector3.up*((Charging ? WormSize*.35f : Spec.BodySize*.5f)+Spec.HoverHeight);
        bool Charging => Spec.Archetype==EnemyArchetype.InfectedWyrm || Spec.Archetype==EnemyArchetype.DrillWorm;
        // Body-rooted area attacks: the slime's slam and the coil robot's ground ring.
        bool Circular => Spec.Archetype==EnemyArchetype.StarSlime || Spec.Archetype==EnemyArchetype.Legacy || Spec.Archetype==EnemyArchetype.CoilRobot;
        // Lobbed projectile with a splash and a lingering cloud: the mushroom eye's spore bomb.
        internal bool Lobs => Spec.Archetype==EnemyArchetype.MushroomEye;
        // Shots that gather on the body during the windup (EnemyLobVfx): the spore bomb and the beetle's acid.
        internal bool GathersShot => Lobs || Spec.Archetype==EnemyArchetype.InfectedBeetle;
        const int WorldMask=~(1<<2);
        void Awake() { controller=GetComponent<CharacterController>();KaraxMotes=new NetworkList<KaraxMote>();KaraxStrikeList=new NetworkList<KaraxStrike>(); }
        public override void OnNetworkSpawn()
        {
            drillWasHidden=false;wyrmSpeed=0;deathPresented=false;
            Role.OnValueChanged+=OnRole;Boss.OnValueChanged+=OnBoss;
            SlimeSwarm.OnValueChanged+=OnSlimeSwarm;
            if(IsServer)
            {
                deathReported=false;decayCount=nextDecaySlot=0;ClearPlanetControl();
                Role.Value=RoleIndex;Boss.Value=IsBoss;HomeZone.Value=HomeZoneIndex;homePosition=transform.position;BornAt.Value=Now;
                ResetCemeteryBurst();flightVelocity=groundVelocity=Vector3.zero;nextFlightRoute=0;
                trackedTarget=null;nextPositionAt=0;recoilRemaining=0;
                SlimeSwarm.Value=default;nextSlimeSplitAt=0;
                float scale=1+(RunDirector.Instance.Sector.Value-1)*.15f+Mathf.Max(0,RunDirector.Players.Length-1)*.35f;
                Health.Value=Spec.Health*scale*(IsBoss ? 4 : 1);HealthCap.Value=Health.Value;
                Attack.Value=new EnemyAttackState{Phase=EnemyAttackPhase.Recovery,At=Now+SpawnGrace+.2+(NetworkObjectId%5)*.075};
                ResetVariants();
            }
            Health.OnValueChanged+=SlimeHealthChanged;
            warning=CosmicVisuals.Line("Authoritative danger outline",transform,new Color(1,.25f,.12f),.13f);warning.useWorldSpace=true;
            beam=CosmicVisuals.Line("Attack execution",transform,new Color(1,.85f,.55f),.12f);beam.useWorldSpace=true;
            if(IsClient && !dangerZone) dangerZone=EnemyDangerZone.Create(transform);
            ConfigureVisual();
            SyncSlimeBodies();
            if(IsClient) { EnemySpawnVfx.Attach(this);EnemyMotionVfx.Attach(this);EnemyLobVfx.Attach(this);EnemyVariantTelegraphVfx.Attach(this); }
            if(!Live.Contains(this)) Live.Add(this);
        }
        void OnRole(int old,int current) => ConfigureVisual();
        void OnBoss(bool old,bool current) => ConfigureVisual();
        void ConfigureVisual()
        {
            body=transform.Find("Visual");if(!body) return;
            if(ConfigureCibarius()) return;
            if(ConfigureKarax()) return;
            if(ConfigureAnomaly()) return;
            float size=Spec.BodySize*(Boss.Value ? 1.5f : 1);
            body.localScale=Vector3.one*size;body.localRotation=Quaternion.identity;
            body.localPosition=Vector3.up*(size*.5f+Spec.HoverHeight);
            if(!bodyRenderer) { bodyRenderer=body.GetComponent<Renderer>();bodyRenderer.material=CosmicVisuals.Material(Spec.Tint); }
            else bodyRenderer.material.color=Spec.Tint;
            if(!cemeteryVisual) cemeteryVisual=gameObject.AddComponent<CemeteryEnemyVisual>();
            bool modeled=cemeteryVisual.Configure(Spec.Archetype,size,Spec.HoverHeight);
            if(!modeled && !biomeVisual) biomeVisual=gameObject.AddComponent<BiomeEnemyVisual>();
            if(biomeVisual) modeled|=biomeVisual.Configure(Spec.Archetype,size,Spec.HoverHeight);
            bodyRenderer.enabled=!modeled;
            controller.height=size+Spec.HoverHeight;controller.radius=size*.5f;controller.center=Vector3.up*((size+Spec.HoverHeight)*.5f);
            controller.stepOffset=Mathf.Min(.3f,size*.2f);
        }
        public void ApplySlow(float amount,float duration)
        {
            if(!IsServer) return;
            slowAmount=Mathf.Max(Time.time<slowUntil ? slowAmount : 0,Mathf.Clamp01(amount));slowUntil=Mathf.Max(slowUntil,Time.time+duration);
        }
        void Update()
        {
            if(!IsSpawned || AstralSession.SimulationPaused) return;
            if(IsServer && Spec.Archetype==EnemyArchetype.InfectedWyrm && SectorWorld.Instance && controller.enabled && !TrainingTarget.Value)
                FlyWyrm();
            if(deathPresented) return;
            if(IsCibarius) { TickCibarius();return; }
            if(IsKaraxKind) { TickKaraxKind();return; }
            if(IsAnomaly) { TickAnomalyKind();return; }
            if(!Charging) DrawAttack();
            if(cemeteryVisual && !cemeteryVisual.Slime) cemeteryVisual.Present(Attack.Value,Now,EffectiveWindup,Spec.TravelTime,CemeteryLaser.Value,SlimeSwarm.Value);
            if(!IsServer || Health.Value<=0) return;
            if(!RunDirector.Instance || !SectorWorld.Instance) return;
            if(RunDirector.Ended(RunDirector.Instance.Phase.Value)) { ClearPlanetControl();CancelAttack();return; }
            TickDecay(Time.time);
            if(!IsSpawned || Health.Value<=0) return;
            if(Spawning) return;
            if(TrainingTarget.Value) { TickPlanetControl();return; }
            if(HasDistributedBody) {bool controlled=TickPlanetControl();TickSlimeSwarm(controlled);return;}
            if(Attack.Value.DrillPass==0 && (TickPlanetControl() || Time.time<hammerStunUntil)) return;
            if(!InDrillCombo && !IsEngaged) { CancelAttack();ReturnHome();return; }
            var state=Attack.Value;
            if(state.Variant!=0 && (state.Phase==EnemyAttackPhase.Windup || state.Phase==EnemyAttackPhase.Executing))
            { TickVariant(state);return; }
            if(IsCemeteryStar && (state.Phase==EnemyAttackPhase.Windup || state.Phase==EnemyAttackPhase.Executing))
            { TickCemeteryLaser();return; }
            if(state.Phase==EnemyAttackPhase.Windup)
            {
                state=RefreshStrikeAim(state);
                if(state.DrillPass!=0) AdvanceBurrow(state);
                else if(Spec.Archetype==EnemyArchetype.InfectedWyrm)
                {
                    float remaining=Mathf.Max(0,FlatDistance(state.Point,transform.position)-1.1f);
                    Move(state.Direction*Mathf.Min(1.65f*MoveSpeedFactor*Time.deltaTime,remaining));
                }
                if(Now>=state.At) Execute();
                return;
            }
            if(state.Phase==EnemyAttackPhase.Executing) { TickExecution();return; }
            if(state.Phase==EnemyAttackPhase.Recovery)
            {
                if(Now<state.At)
                {
                    if(recoilRemaining>0)
                    {
                        float step=Mathf.Min(recoilRemaining,Spec.RecoilDistance*Time.deltaTime/.26f);
                        Move(-state.Direction*step);recoilRemaining-=step;
                    }
                    else Maneuver(true);
                    return;
                }
                state.Phase=EnemyAttackPhase.Hunting;Attack.Value=state;
            }
            var target=SelectTarget();
            if(!target) { CancelAttack();ReturnHome();return; }
            ObserveTarget(target);
            Vector3 delta=target.transform.position-transform.position;delta.y=0;
            // These attacks check their own trajectory, including moves over low cover.
            bool visible=IsCemeteryStar || Lobs || Spec.Archetype==EnemyArchetype.EnergyCube ||
                !Physics.Linecast(CombatCenter,target.transform.position+Vector3.up*.8f,WorldMask,QueryTriggerInteraction.Ignore);
            if(TryLuredStrike(target)) return;
            // A hero on a prop above: leap up to it; a body-rooted slam from below would only miss.
            bool perched=PerchedAbove(target);
            if(perched && TryLeap(target)) return;
            if(TryVariant(target,delta.magnitude)) return;
            bool spacing=Spec.Role!=EnemyRole.Artillery || delta.magnitude>=Mathf.Min(Spec.PreferredRange*.4f,Spec.Reach*.4f);
            if(!(perched && GroundRooted) && delta.magnitude<=Spec.Reach+Spec.MaxLeadDistance && spacing && visible && HasAimHistory() &&
                PlanStrike(target,out var plan) && FiringLaneClear(plan.Point))
            {
                double execution=Charging ? Spec.AttackLength/Mathf.Max(1,Spec.ChargeSpeed*MoveSpeedFactor)+1 : IsCemeteryStar ? CemeteryBurstDuration : Spec.TravelTime;
                double lease=plan.DrillPass!=0 ? EffectiveWindup+2*DrillRepeatWindup+3*DrillBreachTime+.5 : EffectiveWindup+execution+.5;
                if(RunDirector.Instance.Attacks.TryAcquire(NetworkObjectId,target.NetworkObjectId,Now,lease))
                { LockStrike(plan,target);return; }
            }
            else RunDirector.Instance.Attacks.Release(NetworkObjectId,Now);
            Maneuver(false);
        }
        void PresentBiomeEnemy()
        {
            if(!IsSpawned || !biomeVisual || deathPresented) return;
            if(Charging) DrawAttack();
            var pose=Attack.Value;
            bool buried=DrillHidden;
            if(buried!=drillWasHidden) { controller.enabled=!buried;drillWasHidden=buried; }
            float wind=pose.DrillPass>1 ? DrillRepeatWindup : EffectiveWindup;
            float charge=pose.Phase==EnemyAttackPhase.Windup ? Mathf.Clamp01(1-(float)(pose.At-Now)/wind) : 0;
            biomeVisual.Present(pose,charge,Time.deltaTime);
        }
        bool PlanStrike(AstralPlayer target,out EnemyAttackState plan,EnemyAttackState? windup=null,Vector3? lure=null)
        {
            plan=default;
            if(IsCemeteryStar) return PlanCemeteryShot(target,1,out plan);
            var world=SectorWorld.Instance;
            var origin=windup?.Origin ?? PredictedFooting(transform.position,transform.position);
            double at=windup?.At ?? Now+EffectiveWindup;
            if(Spec.Archetype==EnemyArchetype.DrillWorm)
            {
                plan=DrillAttack(target,1);
                var forecast=PredictTarget(target);
                return FlatDistance(plan.Point,forecast)<=Spec.AreaRadius && AreaHeightMatches(plan.Point,forecast,Spec.AreaRadius);
            }
            var point=lure ?? PredictTarget(target,(float)(at-Now));
            Vector3 aim=point;
            Vector3 direction=point-origin;direction.y=0;direction.Normalize();if(direction.sqrMagnitude<.01f) direction=transform.forward;
            if(Circular || Spec.Archetype==EnemyArchetype.CleanerCrab)
            {
                if(!windup.HasValue && (FlatDistance(origin,aim)>Spec.AreaRadius*.83f || !AreaHeightMatches(origin,aim,Spec.AreaRadius))) return false;
                point=origin;
            }
            else if(Spec.Archetype==EnemyArchetype.EnergyCube)
            {
                // Land beside the target so two character capsules can occupy the impact area.
                float gap=Mathf.Min(Spec.AreaRadius*.55f,controller.radius+.48f);
                Vector3 nearby=PredictedFooting(aim,aim-direction*gap);
                if(aim.y>world.HeightAt(aim)+.18f)
                {
                    if(Mathf.Abs(nearby.y-aim.y)<.35f && CubeLandingInRange(origin,nearby) && CubeArcClear(origin,nearby)) point=nearby;
                    else if(!CubeLandingInRange(origin,aim) || !CubeArcClear(origin,aim)) return false;
                }
                else
                {
                    if(Physics.Linecast(CombatCenter,(lure ?? target.transform.position)+Vector3.up*.8f,WorldMask,QueryTriggerInteraction.Ignore)) return false;
                    Vector3 displacement=nearby-origin;displacement.y=0;
                    point=world.ReachablePoint(origin,origin+Vector3.ClampMagnitude(displacement,Spec.AttackLength),controller.radius+.12f);
                    if(FlatDistance(point,aim)>Spec.AreaRadius*.78f || !AreaHeightMatches(point,aim,Spec.AreaRadius)) return false;
                }
            }
            else if(Charging)
            {
                float length=Mathf.Min(Spec.AttackLength,FlatDistance(origin,aim)+Spec.BodySize);
                point=world.ReachablePoint(origin,origin+direction*length,controller.radius+.12f);
                if(FlatDistance(origin,aim)>FlatDistance(origin,point)+Spec.BodySize*.35f) return false;
            }
            else if(FlatDistance(origin,point)>Spec.Reach) return false;
            plan=new EnemyAttackState{Phase=EnemyAttackPhase.Windup,Origin=origin,Point=point,Direction=direction,At=at};
            return !Lobs || BeetleArcClear(plan);
        }
        // Explicit playtest entry. Normal hunting also goes through PlanStrike and LockStrike.
        void Prepare(AstralPlayer target) { if(PlanStrike(target,out var plan)) LockStrike(plan,target); }
        void LockStrike(EnemyAttackState plan,AstralPlayer target)
        {
            if(plan.DrillPass==1) ObserveTarget(target);
            if(IsCemeteryStar) TrackCemeteryBurst(target);
            SetStrikeWarning(plan,target);
            groundVelocity=Vector3.zero;recoilRemaining=0;struck.Clear();
        }
        void SetStrikeWarning(EnemyAttackState plan,AstralPlayer target)
        {
            windupTarget=target;
            SoundEnemyWindup(plan.DrillPass==0 ? plan.Origin : plan.Point,target);
            StrikeRadius.Value=Spec.AreaRadius;Telegraph.Value=true;
            ApplyStrikeAim(plan);
        }
        void ApplyStrikeAim(EnemyAttackState plan)
        {
            Attack.Value=plan;StrikePoint.Value=plan.Point;
            Vector3 facing=new Vector3(plan.Direction.x,0,plan.Direction.z);
            if(facing.sqrMagnitude>.0001f) transform.rotation=Quaternion.LookRotation(facing);
        }
        EnemyAttackState RefreshStrikeAim(EnemyAttackState state)
        {
            if(Now>=state.At-AimLockLead || !windupTarget || !windupTarget.IsSpawned || windupTarget.Health.Value<=0) return state;
            ObserveTarget(windupTarget);
            if(state.CemeteryShot!=0)
            {
                PlanCemeteryShot(windupTarget,state.CemeteryShot,out var shot,state.At);
                state=SlewBeam(state,shot);
            }
            else if(state.DrillPass!=0) state=DrillAttack(windupTarget,state.DrillPass,state);
            else if(PlanStrike(windupTarget,out var plan,state)) state=SlewStrike(state,plan);
            ApplyStrikeAim(state);
            return state;
        }
        // The published warning follows the player at a readable, bounded speed instead of
        // jumping to each new forecast. It still locks AimLockLead before execution.
        public const float AimSlewSpeed=8.5f,AimTurnSpeed=150;
        EnemyAttackState SlewStrike(EnemyAttackState current,EnemyAttackState next)
        {
            float dt=Mathf.Min(Time.deltaTime,.1f);
            if(Circular || Spec.Archetype==EnemyArchetype.CleanerCrab)
            {
                // Body-rooted areas: the point is the body; only the sector heading turns.
                Vector3 heading=Vector3.RotateTowards(Flat(current.Direction),Flat(next.Direction),AimTurnSpeed*Mathf.Deg2Rad*dt,0);
                if(heading.sqrMagnitude>.01f) next.Direction=heading.normalized;
                return next;
            }
            Vector3 point=Vector3.MoveTowards(current.Point,next.Point,AimSlewSpeed*dt);
            Vector3 direction=Flat(point-next.Origin);
            next.Point=point;
            if(direction.sqrMagnitude>.01f) next.Direction=direction.normalized;
            return next;
        }
        static Vector3 Flat(Vector3 v) { v.y=0;return v; }
        void Execute()
        {
            var state=Attack.Value;
            mainSinceVariant=true;
            ResolveLure();
            if(state.DrillPass==0) EnemySoundClientRpc(GameSound.EnemyStrike,state.Origin,audioTarget);
            if(Spec.Archetype==EnemyArchetype.FlyingStar)
            {
                BeginCemeteryLaser(state);return;
            }
            if(Circular) { DamageArea(state.Point,Spec.AreaRadius);Recover();return; }
            if(Spec.Archetype==EnemyArchetype.InfectedBeetle) { FireBeetleVolley(state);Recover();return; }
            if(Spec.Archetype==EnemyArchetype.CleanerCrab) { DamageArea(state.Origin,Spec.AreaRadius,true);Recover();return; }
            state.Phase=EnemyAttackPhase.Executing;state.At=Now;Attack.Value=state;
            if(state.DrillPass!=0) { drillHit=false;return; }
            previousProjectile=state.Origin+Vector3.up*(Spec.BodySize*.5f+Spec.HoverHeight);
        }
        ulong audioTarget;
        void SoundEnemyWindup(Vector3 point,AstralPlayer target)
        {
            if(target) audioTarget=target.OwnerClientId;
            EnemySoundClientRpc(GameSound.EnemyWindup,point,audioTarget);
        }
        [ClientRpc] void EnemySoundClientRpc(GameSound sound,Vector3 point,ulong target)
            => GameplayAudio.Play(sound,NetworkObjectId,point,target==NetworkManager.LocalClientId);

        // Where a lobbed shot is now, for its visual (the mushroom eye's spore bomb). Every client reads the replicated attack.
        internal bool LobInFlight(out Vector3 position)
        {
            position=default;var s=Attack.Value;
            if(!Lobs || s.Phase!=EnemyAttackPhase.Executing) return false;
            position=Projectile(s,Mathf.Clamp01((float)(Now-s.At)/Mathf.Max(.01f,Spec.TravelTime)));
            return true;
        }
        Vector3 Projectile(EnemyAttackState s,float t) => Vector3.Lerp(s.Origin+Vector3.up*(Spec.BodySize*.5f+Spec.HoverHeight),s.Point,t)+Vector3.up*Mathf.Sin(t*Mathf.PI)*Spec.JumpHeight;
        Vector3 CubeJump(Vector3 origin,Vector3 landing,float t) => Vector3.Lerp(origin,landing,t)+Vector3.up*Mathf.Sin(t*Mathf.PI)*Spec.JumpHeight;
        bool CubeLandingInRange(Vector3 origin,Vector3 landing) => FlatDistance(origin,landing)<=Spec.AttackLength && landing.y-origin.y<=Spec.JumpHeight;
        bool CubeArcClear(Vector3 origin,Vector3 landing)
        {
            float radius=controller.radius-controller.skinWidth;
            float half=Mathf.Max(0,controller.height*.5f-controller.radius);
            Vector3 previous=origin;
            for(int i=1;i<=12;i++)
            {
                Vector3 next=CubeJump(origin,landing,i/12f),step=next-previous,center=previous+controller.center;
                if(Physics.CapsuleCast(center-Vector3.up*half,center+Vector3.up*half,radius,step.normalized,out _,step.magnitude,WorldMask,QueryTriggerInteraction.Ignore)) return false;
                previous=next;
            }
            return true;
        }
        const float BeetleProjectileRadius=.18f;
        static bool IsLobLanding(RaycastHit hit,Vector3 point) => hit.normal.y>=.707f &&
            Mathf.Abs(hit.point.y-point.y)<.45f && FlatDistance(hit.point,point)<.65f;
        bool BeetleArcClear(EnemyAttackState state)
        {
            Vector3 previous=Projectile(state,0);
            for(int i=1;i<=12;i++)
            {
                Vector3 next=Projectile(state,i/12f),step=next-previous;
                if(Physics.SphereCast(previous,BeetleProjectileRadius,step.normalized,out var hit,step.magnitude,WorldMask,QueryTriggerInteraction.Ignore))
                    return IsLobLanding(hit,state.Point);
                previous=next;
            }
            return true;
        }
        void TickExecution()
        {
            var s=Attack.Value;float elapsed=(float)(Now-s.At);
            if(s.DrillPass!=0) { TickDrillBreach(s,elapsed);return; }
            if(IsCemeteryStar) { TickCemeteryLaser();return; }
            if(Charging)
            {
                Vector3 delta=s.Point-transform.position;delta.y=0;
                Vector3 before=CombatCenter;
                var flags=Move(Vector3.ClampMagnitude(delta,Spec.ChargeSpeed*MoveSpeedFactor*Time.deltaTime));
                DamageSegment(before,CombatCenter,Spec.BodySize*.5f+.35f);
                if(delta.magnitude<.2f || (flags&CollisionFlags.Sides)!=0 || elapsed>Spec.AttackLength/Mathf.Max(1,Spec.ChargeSpeed)+1) Recover();
                return;
            }
            float t=Mathf.Clamp01(elapsed/Spec.TravelTime);
            if(Spec.Archetype==EnemyArchetype.EnergyCube)
            {
                Vector3 next=CubeJump(s.Origin,s.Point,t);
                controller.Move(next-transform.position);
                if(t>=1)
                {
                    Vector3 landing=PredictedFooting(transform.position,transform.position);
                    if(Vector3.Distance(landing,transform.position)<.45f) controller.Move(landing-transform.position);
                    if(Vector3.Distance(transform.position,s.Point)<.55f) DamageArea(landing,Spec.AreaRadius);
                    else CemeteryImpactClientRpc(transform.position,Vector3.up,1,.7f);
                    Recover();
                }
            }
            else if(Lobs)
            {
                Vector3 next=Projectile(s,t);Vector3 travel=next-previousProjectile;
                float distance=travel.magnitude;
                var hit=default(RaycastHit);
                bool wall=distance>0 && Physics.SphereCast(previousProjectile,BeetleProjectileRadius,travel/distance,out hit,distance,WorldMask,QueryTriggerInteraction.Ignore);
                Vector3 end=wall ? previousProjectile+travel*(hit.distance/distance) : next;
                if(distance>0 && CatchLob(previousProjectile,end)) { Recover();return; }
                if(wall)
                {
                    if(IsLobLanding(hit,s.Point)) { DamageArea(hit.point,Spec.AreaRadius);SporeCloud(hit.point); }
                    else CemeteryImpactClientRpc(hit.point,hit.normal,1,.6f);
                    Recover();return;
                }
                previousProjectile=next;
                if(t>=1) { DamageArea(next,Spec.AreaRadius);SporeCloud(next);Recover(); }
            }
        }

        static bool CatchLob(Vector3 from,Vector3 end)
        {
            foreach(var player in RunDirector.Players)
            {
                if(!player || player.Health.Value<=0) continue;
                Vector3 center=player.transform.position+Vector3.up*.9f;
                if(SegmentDistance(center,from,end)<=BeetleProjectileRadius+.38f && player.TryVelumProjectile(center)) return true;
            }
            return false;
        }
        CollisionFlags Move(Vector3 delta)
        {
            if(HasDistributedBody) {MoveDistributedBody(delta);return CollisionFlags.None;}
            if(IsCemeteryStar) return MoveStar(new Vector3(delta.x,0,delta.z));
            if(Spec.Archetype==EnemyArchetype.InfectedWyrm)
            {
                Vector3 next=SectorWorld.Instance.ReachablePoint(transform.position,transform.position+delta,controller.radius+.08f);
                return controller.Move(Vector3.ProjectOnPlane(next-transform.position,Vector3.up));
            }
            float ground=SectorWorld.Instance.HeightAt(transform.position+delta);
            delta.y=Mathf.Clamp(ground-transform.position.y,-.35f,.35f)-.04f;
            return controller.Move(delta);
        }
        void Recover()
        {
            windupTarget=null;
            RunDirector.Instance.Attacks.Release(NetworkObjectId,Now);
            nextPositionAt=0;
            var state=Attack.Value;state.DrillPass=0;state.Phase=EnemyAttackPhase.Recovery;state.At=Now+Mathf.Max(.35f,Spec.Recovery*Spec.RecoveryMultiplier*(Spec.Role==EnemyRole.Artillery ? .8f : 1));Attack.Value=state;Telegraph.Value=false;
            recoilRemaining=Spec.Archetype==EnemyArchetype.CleanerCrab || Spec.Archetype==EnemyArchetype.EnergyCube ? Spec.RecoilDistance : 0;
        }
        public void CancelAttack()
        {
            if(!IsServer) return;
            windupTarget=null;
            if(InDrillCombo && SectorWorld.Instance)
            {
                transform.position=SectorWorld.Instance.SurfacePoint(transform.position,.04f);
                controller.enabled=true;
            }
            CancelCemeteryLaser();
            CancelClotAttacks();
            lureOwner=null;lureDecoy=0;
            recoilRemaining=0;groundVelocity=Vector3.zero;
            RunDirector.Instance.Attacks.Release(NetworkObjectId,Now);
            Telegraph.Value=false;
            if(Attack.Value.Phase!=EnemyAttackPhase.Hunting) Attack.Value=new EnemyAttackState();
            struck.Clear();
        }
        static float SegmentDistance(Vector3 p,Vector3 a,Vector3 b)
        { var ab=b-a;return Vector3.Distance(p,a+ab*Mathf.Clamp01(Vector3.Dot(p-a,ab)/Mathf.Max(.0001f,ab.sqrMagnitude))); }
        void DamageSegment(Vector3 a,Vector3 b,float radius)
        {
            foreach(var player in RunDirector.Players)
            {
                // Body centres and a small player radius keep jumps and hovering attacks three dimensional.
                Vector3 center=player.transform.position+Vector3.up*.9f;
                if(player.Health.Value<=0 || struck.Contains(player.NetworkObjectId) || SegmentDistance(center,a,b)>radius+.38f) continue;
                if(Physics.Linecast(a,center,WorldMask,QueryTriggerInteraction.Ignore)) continue;
                struck.Add(player.NetworkObjectId);player.ReceiveDamage(AttackDamage,a);
            }
        }
        static bool AreaHeightMatches(Vector3 point,Vector3 footing,float radius) => Mathf.Abs(footing.y-point.y)<=Mathf.Max(2.5f,radius*.8f);
        void DamageArea(Vector3 point,float radius,bool sector=false)
        {
            foreach(var player in RunDirector.Players)
            {
                Vector3 delta=player.transform.position-point;
                if(player.Health.Value<=0 || new Vector2(delta.x,delta.z).magnitude>radius+.38f) continue;
                var feet=player.transform.position;
                var footing=PredictedFooting(feet,feet);
                if(Mathf.Abs(feet.y-footing.y)>1.7f || !AreaHeightMatches(point,footing,radius)) continue;
                if(sector && Vector3.Angle(Attack.Value.Direction,new Vector3(delta.x,0,delta.z))>Spec.SectorAngle*.5f) continue;
                if(Physics.Linecast(point+Vector3.up*.4f,player.transform.position+Vector3.up*.8f,WorldMask,QueryTriggerInteraction.Ignore)) continue;
                player.ReceiveDamage(AttackDamage,point);
            }
            ImpactClientRpc(point,radius);
        }
        // Ground markers of where an attack will land (outline, filled danger zone, arrow). Off: players read the
        // enemy's own windup instead, and the drill worm's emergence is announced by the ground (EnemyMotionVfx).
        internal static bool ShowAttackTelegraphs=false;
        void DrawAttack()
        {
            if(!warning || !beam) return;
            if(!ShowAttackTelegraphs)
            {
                DrawAttackAnticipation(Attack.Value);
                warning.enabled=beam.enabled=false;
                if(dangerZone) dangerZone.Hide();
                return;
            }
            if(HasDistributedBody) {warning.enabled=beam.enabled=false;if(dangerZone) dangerZone.Hide();return;}
            var s=Attack.Value;bool active=s.Phase==EnemyAttackPhase.Windup || s.Phase==EnemyAttackPhase.Executing;
            DrawAttackAnticipation(s);
            warning.enabled=active;beam.enabled=false;
            if(dangerZone) dangerZone.Hide();
            if(!active) return;
            // Once the aim is locked the outline thickens: from here on, stepping out is the dodge.
            bool locked=s.Phase==EnemyAttackPhase.Executing || Now>=s.At-AimLockLead;
            warning.widthMultiplier=locked ? 1.5f : 1;
            float progress=s.Phase==EnemyAttackPhase.Windup ? Mathf.Clamp01(1-(float)(s.At-Now)/Mathf.Max(.01f,s.DrillPass>1 ? DrillRepeatWindup : s.CemeteryShot>1 ? CemeteryFollowupWindup : EffectiveWindup)) : 1;
            Vector3 a=s.Origin+Vector3.up*.09f,b=s.Point+Vector3.up*.09f;
            var footing=s.Point;
            Func<Vector3,Vector3> drape=p=>PredictedFooting(footing,p)+Vector3.up*.07f;
            if(s.DrillPass!=0)
            {
                if(s.Phase==EnemyAttackPhase.Executing && Now>s.At+DrillContact+.10f) { warning.enabled=false;return; }
                if(dangerZone) dangerZone.Area(s.Point,s.Direction,Spec.AreaRadius,360,progress,locked,p=>SectorWorld.Instance.SurfacePoint(p,.07f));
                CosmicVisuals.Ring(warning,b,Spec.AreaRadius);
                for(int i=0;i<warning.positionCount;i++) warning.SetPosition(i,SectorWorld.Instance.SurfacePoint(warning.GetPosition(i),.09f));
                if(s.Phase==EnemyAttackPhase.Windup && !PlanetVfxStyle.Reduced)
                {
                    float duration=s.DrillPass==1 ? EffectiveWindup : DrillRepeatWindup;
                    float remaining=Mathf.Clamp01((float)(s.At-Now)/duration);
                    beam.enabled=true;beam.widthMultiplier=1;beam.positionCount=19;
                    for(int i=0;i<19;i++)
                    {
                        float u=i/18f,theta=u*4.5f-remaining*4;
                        Vector3 ring=new Vector3(Mathf.Cos(theta),0,Mathf.Sin(theta));
                        beam.SetPosition(i,SectorWorld.Instance.SurfacePoint(b+ring*Spec.AreaRadius*(.15f+.78f*remaining)*(.68f+.32f*u),.11f));
                    }
                }
                return;
            }
            if(Spec.Archetype==EnemyArchetype.FlyingStar || Charging)
            {
                Vector3 side=Vector3.Cross(Vector3.up,(b-a).normalized).normalized*(Charging ? Spec.BodySize*.5f+.35f : Spec.LineWidth);
                warning.positionCount=5;warning.SetPositions(new[]{a+side,b+side,b-side,a-side,a+side});
                // Arrowhead makes locked direction readable without relying on colour.
                beam.enabled=true;beam.widthMultiplier=1;beam.positionCount=3;beam.SetPositions(new[]{b-s.Direction*1.2f+side,b,b-s.Direction*1.2f-side});
                if(Charging && dangerZone) dangerZone.Lane(s.Origin,s.Point,Spec.BodySize*.5f+.35f,progress,locked,drape);
            }
            else if(Spec.Archetype==EnemyArchetype.CleanerCrab)
            {
                int n=24;warning.positionCount=n+3;warning.SetPosition(0,a);
                for(int i=0;i<=n;i++) warning.SetPosition(i+1,a+Quaternion.Euler(0,-Spec.SectorAngle*.5f+Spec.SectorAngle*i/n,0)*s.Direction*Spec.AreaRadius);
                warning.SetPosition(n+2,a);
                // The sweep fills outward from the crab's body.
                if(dangerZone) dangerZone.Area(s.Origin,s.Direction,Spec.AreaRadius,Spec.SectorAngle,progress,locked,drape);
            }
            else
            {
                CosmicVisuals.Ring(warning,b,Spec.AreaRadius);
                // The area fills from its centre as the windup runs: impact when the fill meets the rim.
                if(dangerZone) dangerZone.Area(s.Point,s.Direction,Spec.AreaRadius,360,progress,locked,drape);
            }
            if(!IsCemeteryStar)
            {
                ProjectWarning(warning,s.Point);
                if(beam.enabled) ProjectWarning(beam,s.Point);
            }
            // The lobbed shot itself (glob, bomb, trail) is drawn by EnemyLobVfx.
        }
        static void ProjectWarning(LineRenderer line,Vector3 footing)
        {
            // Subdivide rectangles and arrow edges before draping them over actual terrain.
            var points=new System.Collections.Generic.List<Vector3>();
            for(int i=0;i<line.positionCount-1;i++)
            {
                Vector3 a=line.GetPosition(i),b=line.GetPosition(i+1);
                int count=Mathf.Max(1,Mathf.CeilToInt(Vector3.Distance(a,b)));
                for(int k=0;k<count;k++) points.Add(PredictedFooting(footing,Vector3.Lerp(a,b,k/(float)count))+Vector3.up*.09f);
            }
            if(line.positionCount>0) points.Add(PredictedFooting(footing,line.GetPosition(line.positionCount-1))+Vector3.up*.09f);
            line.positionCount=points.Count;line.SetPositions(points.ToArray());
        }
        internal void ApplyDecay(float perTick,AstralPlayer caster=null,DamageSource source=default)
        {
            if(!IsServer || !IsSpawned || Health.Value<=0 || !float.IsFinite(perTick) || perTick<=0) return;
            float now=Time.time;
            TickDecay(now);
            if(!IsSpawned || Health.Value<=0) return;
            if(decayCount==0) nextDecayTick=now+CombatDamage.DecayInterval;
            decayTicks[nextDecaySlot]=perTick; // Each stack keeps its caster's Lux at contact.
            decayCasters[nextDecaySlot]=caster;source.Move=DamageMove.Decay;decaySources[nextDecaySlot]=source;
            nextDecaySlot=(nextDecaySlot+1)%decayTicks.Length;
            decayCount=Math.Min(decayCount+1,decayTicks.Length);
            decayUntil=now+CombatDamage.DecayDuration;
        }

        void TickDecay(float now)
        {
            if(decayCount==0) return;
            int due=Mathf.FloorToInt((Mathf.Min(now,decayUntil)-nextDecayTick)/CombatDamage.DecayInterval)+1;
            if(due>0)
            {
                nextDecayTick+=due*CombatDamage.DecayInterval;
                // Stacks of one caster's weapon land as one hit, so each source keeps its own share.
                int count=decayCount;
                var done=new bool[count];
                for(int i=0;i<count;i++)
                {
                    if(done[i]) continue;
                    float total=0;
                    for(int k=i;k<count;k++)
                        if(!done[k] && decayCasters[k]==decayCasters[i] && decaySources[k].Equals(decaySources[i])) { total+=decayTicks[k];done[k]=true; }
                    ApplyDamage(total*due,null,null,false,decaySources[i],decayCasters[i]);
                    if(!IsSpawned || Health.Value<=0) break;
                }
            }
            if(now>=decayUntil) decayCount=nextDecaySlot=0;
        }

        public float TakeDamage(float amount,AstralPlayer source=null,Vector3? attackOrigin=null) =>
            ApplyDamage(amount,source,attackOrigin,false,default);
        internal float TakeDamage(float amount,AstralPlayer source,DamageSource kind) =>
            ApplyDamage(amount,source,null,false,kind);

        internal float TakeWeaponDamage(float amount,AstralPlayer source,Vector3? attackOrigin=null) =>
            ApplyDamage(amount,source,attackOrigin,true,source ? source.WeaponDamage(DamageMove.Hit) : default);
        internal float TakeWeaponDamage(float amount,AstralPlayer source,DamageMove move,Vector3? attackOrigin=null,
            PlanetAttack planetAttack=null,Vector3? planetContact=null) =>
            ApplyDamage(amount,source,attackOrigin,true,source ? source.WeaponDamage(move) : default,
                planetAttack:planetAttack,planetContact:planetContact);

        float ApplyDamage(float amount,AstralPlayer source,Vector3? attackOrigin,bool visibleWeaponContact,DamageSource kind,
            AstralPlayer credit=null,PlanetAttack planetAttack=null,Vector3? planetContact=null)
        {
            if(!IsServer || !IsSpawned || Health.Value<=0 || !visibleWeaponContact && DrillHidden) return 0;
            if(IsCibarius && !((amount=CibariusDamage(amount))>0)) return 0;
            if(IsKarax && !((amount=KaraxDamage(amount,source ? source : credit))>0)) return 0;
            bool covered=false;
            if(IsAnomaly && !((amount=AnomalyDamage(amount,source ? source : credit,attackOrigin,out covered))>0)) return 0;
            bool guarded=source && Spec.Role==EnemyRole.Warden && !Telegraph.Value &&
                Vector3.Dot(transform.forward,((attackOrigin ?? source.transform.position)-transform.position).normalized)>.4f;
            float reduction=guarded ? .5f : 0;
            if(KaraxShieldGuards(source ? source : credit,attackOrigin)) { guarded=true;reduction=1-ShieldGuardShare; }
            guarded|=covered;
            float before=Health.Value;
            float after=CombatDamage.HealthAfterHit(before,amount,reduction);
            if(after>=before) return 0;
            if(source && planetAttack!=null)
                source.SavePlanetWeaponImpact(planetAttack,this,planetContact ?? CombatCenter,after<=0,IsPlanetWindup);
            Health.Value=after;
            Provoke(source ? source : credit);
            ReportDamage(before-after,credit ? credit : source,kind,after<=0,guarded);
            if(after<=0)
            {
                // The killing blow's direction drives the death reaction on every client.
                Vector3 from=attackOrigin ?? (source ? source.transform.position : transform.position-transform.forward);
                Die(transform.position-from);
            }
            return before-after;
        }
        // Every client shows the number and the source's owner counts it in the run statistics.
        void ReportDamage(float dealt,AstralPlayer source,DamageSource kind,bool lethal,bool guarded)
        {
            Vector3 point=CombatCenter+Vector3.up*(Spec.BodySize*(Boss.Value ? .75f : .5f));
            ulong owner=source ? source.NetworkObjectId : ulong.MaxValue;
            byte flags=(byte)((lethal ? 1 : 0)|(guarded ? 2 : 0));
            if(IsClient) DamageFeed.Report(this,dealt,point,owner,kind,flags);
            DamageClientRpc(dealt,point,owner,kind,flags);
        }
        [ClientRpc] void DamageClientRpc(float dealt,Vector3 point,ulong owner,DamageSource kind,byte flags)
        {
            if(IsServer) return;
            DamageFeed.Report(this,dealt,point,owner,kind,flags);
        }
        bool deathReported;
        void Die(Vector3 blow=default)
        {
            if(!IsServer || !IsSpawned || deathReported) return;
            deathReported=true;
            // Capture the authoritative body before the attack/swarm reset: a split slime dies
            // where its three clots are, not at a reunited centre.
            bool split=HasDistributedBody;var swarm=SlimeSwarm.Value;
            Vector3 point=transform.position;
            Vector3 a=split ? swarm.A.Position : point,b=split ? swarm.B.Position : point,c=split ? swarm.C.Position : point;
            blow.y=0;if(blow.sqrMagnitude<.0001f) blow=-transform.forward;blow.Normalize();
            if(IsClient) PresentDeath(point,split,a,b,c,blow);
            DeathClientRpc(point,split,a,b,c,blow);
            CancelAttack();ResetSlimeSwarm();ClearPlanetControl();
            if(IsCibarius) DismissCibariusMinions();
            if(IsKaraxKind) OnKaraxDeath();
            if(RunDirector.Instance)
            {
                foreach(var player in RunDirector.Players) player.NotifyPlanetEnemyDeath(point);
                if(Boss.Value) RunDirector.Instance.OnBossDefeated(point);
            }
            NetworkObject.Despawn();
        }
        bool deathPresented;
        public bool DeathPresented => deathPresented;
        [ClientRpc] void DeathClientRpc(Vector3 point,bool split,Vector3 a,Vector3 b,Vector3 c,Vector3 blow) => PresentDeath(point,split,a,b,c,blow);
        // Every client (host included) detaches the visible body and animates it locally.
        void PresentDeath(Vector3 point,bool split,Vector3 a,Vector3 b,Vector3 c,Vector3 blow)
        {
            if(deathPresented) return;
            deathPresented=true;
            var entrance=GetComponent<EnemySpawnVfx>();if(entrance) entrance.Cancel();
            if(PresentCibariusDeath(blow)) return;
            if(PresentKaraxDeath(blow)) return;
            if(PresentAnomalyDeath(blow)) return;
            if(dangerZone) dangerZone.Hide();
            if(warning) warning.enabled=false;
            if(beam) beam.enabled=false;
            var parts=new List<Transform>();var owned=new List<UnityEngine.Object>();
            Vector3 staggerFrom=point;
            Transform leftover=null;
            if(cemeteryVisual) leftover=cemeteryVisual.DetachForDeath(split,parts);
            if(parts.Count==0 && biomeVisual) leftover=biomeVisual.DetachForDeath(parts,out staggerFrom);
            if(parts.Count==0 && body && bodyRenderer && bodyRenderer.enabled)
            {
                parts.Add(body);
                if(bodyRenderer.sharedMaterial) owned.Add(bodyRenderer.sharedMaterial);
                bodyRenderer=null;body=null;
            }
            split&=parts.Count==3 && parts[0]!=leftover;
            if(split)
            {
                // Clot presentation interpolates; settle each clot on its authoritative position.
                var points=new[]{a,b,c};
                for(int i=0;i<3;i++) parts[i].position=points[i];
            }
            var archetype=Spec.Archetype;
            var style=archetype==EnemyArchetype.StarSlime ? EnemyDeathVfx.Style.Melt :
                archetype==EnemyArchetype.FlyingStar ? EnemyDeathVfx.Style.Fall :
                archetype==EnemyArchetype.InfectedWyrm || archetype==EnemyArchetype.DrillWorm ? EnemyDeathVfx.Style.Unravel :
                archetype==EnemyArchetype.EnergyCube || archetype==EnemyArchetype.CleanerCrab || archetype==EnemyArchetype.CoilRobot ? EnemyDeathVfx.Style.Shatter : EnemyDeathVfx.Style.Collapse;
            int impact=archetype==EnemyArchetype.StarSlime ? 1 : archetype==EnemyArchetype.EnergyCube ? 2 : archetype==EnemyArchetype.DrillWorm ? 3 : 0;
            float size=Spec.BodySize*(Boss.Value ? 1.5f : 1)*(split ? .55f : 1);
            float stagger=style==EnemyDeathVfx.Style.Unravel ? .45f : split ? .08f : 0;
            // Blood bursts from along a long body (worm segments, slime clots) or from the body centre.
            var bleeding=new List<Vector3>();
            if(split) { bleeding.Add(a);bleeding.Add(b);bleeding.Add(c); }
            else if(parts.Count>1) foreach(var part in parts) { if(part) bleeding.Add(part.position); }
            if(bleeding.Count==0) bleeding.Add(CombatCenter);
            EnemyBloodVfx.Death(archetype,bleeding,size,blow);
            Vector3 center=split ? (a+b+c)/3 : point;
            if(parts.Count>0) EnemyDeathVfx.Play(parts,style,Spec.Tint,size,center,impact,stagger,staggerFrom,owned,blow);
            // A kill close to the local hero lands with a small kick of the camera.
            var local=AstralPlayer.Local;var view=Camera.main ? Camera.main.GetComponent<OrbitCamera>() : null;
            if(local && view && view.Target==local.transform && Vector3.Distance(local.transform.position,center)<10)
                view.Shake(Boss.Value ? .16f : .06f,Boss.Value ? .4f : .2f,blow);
            else ImpactClientRpcLocal(point,1);
            if(leftover) { leftover.gameObject.SetActive(false);Destroy(leftover.gameObject); }
        }
        void ImpactClientRpcLocal(Vector3 position,float size)
        {
            // The real damage radius flashes once where the attack landed.
            AttackImpactVfx.Shock(position,Mathf.Max(.6f,size),Color.Lerp(new Color(1,.42f,.2f),Spec.Tint,.3f));
            if(Spec.Archetype==EnemyArchetype.StarSlime) CemeteryImpactVfx.Emit(position,Vector3.up,1,size);
            else if(Spec.Archetype==EnemyArchetype.EnergyCube) CemeteryImpactVfx.Emit(position,Vector3.up,2,size);
            else if(Spec.Archetype==EnemyArchetype.FlyingStar) CemeteryImpactVfx.Emit(position,Vector3.up,0,size);
            else if(Spec.Archetype==EnemyArchetype.DrillWorm) CemeteryImpactVfx.Emit(position,Vector3.up,3,size);
            else if(!Lobs) CosmicVisuals.Burst(position,CosmicVisuals.Danger,size);   // a lobbed shot bursts in EnemyLobVfx
        }
        [ClientRpc] void ImpactClientRpc(Vector3 position,float size) => ImpactClientRpcLocal(position,size);
        public override void OnNetworkDespawn()
        { Live.Remove(this);Health.OnValueChanged-=SlimeHealthChanged;SlimeSwarm.OnValueChanged-=OnSlimeSwarm;ResetSlimeSwarm();ClearPlanetControl();if(IsServer && RunDirector.Instance) RunDirector.Instance.Attacks.Release(NetworkObjectId,Now); Role.OnValueChanged-=OnRole;Boss.OnValueChanged-=OnBoss;if(warning) { Destroy(warning.sharedMaterial);Destroy(warning.gameObject); }if(beam) { Destroy(beam.sharedMaterial);Destroy(beam.gameObject); } }
        public override void OnDestroy() { Live.Remove(this);DestroyCibariusAnchor();if(bodyRenderer && bodyRenderer.sharedMaterial) Destroy(bodyRenderer.sharedMaterial);base.OnDestroy(); }
    }
}
