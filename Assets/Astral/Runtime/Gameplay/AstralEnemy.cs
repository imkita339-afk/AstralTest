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
        public void NetworkSerialize<T>(BufferSerializer<T> s) where T:IReaderWriter
        { s.SerializeValue(ref Phase);s.SerializeValue(ref Origin);s.SerializeValue(ref Point);s.SerializeValue(ref Direction);s.SerializeValue(ref At);s.SerializeValue(ref DrillPass);s.SerializeValue(ref CemeteryShot); }
        public bool Equals(EnemyAttackState o) => Phase==o.Phase && Origin==o.Origin && Point==o.Point && Direction==o.Direction && At==o.At && DrillPass==o.DrillPass && CemeteryShot==o.CemeteryShot;
    }
    public sealed partial class AstralEnemy : NetworkBehaviour
    {
        public int RoleIndex;
        public bool IsBoss;
        public int HomeZoneIndex=-1;
        public readonly NetworkVariable<int> HomeZone=new NetworkVariable<int>(-1);
        public readonly NetworkVariable<float> Health=new NetworkVariable<float>();
        public readonly NetworkVariable<int> Role=new NetworkVariable<int>();
        public readonly NetworkVariable<bool> Boss=new NetworkVariable<bool>();
        public readonly NetworkVariable<bool> Telegraph=new NetworkVariable<bool>();
        public readonly NetworkVariable<Vector3> StrikePoint=new NetworkVariable<Vector3>();
        public readonly NetworkVariable<float> StrikeRadius=new NetworkVariable<float>();
        public readonly NetworkVariable<EnemyAttackState> Attack=new NetworkVariable<EnemyAttackState>();
        CharacterController controller;
        Transform body;
        Renderer bodyRenderer;
        CemeteryEnemyVisual cemeteryVisual;
        BiomeEnemyVisual biomeVisual;
        LineRenderer warning, beam;
        readonly HashSet<ulong> struck=new HashSet<ulong>();
        float slowUntil,slowAmount;
        readonly float[] decayTicks=new float[CombatDamage.DecayMaxStacks];
        float decayUntil,nextDecayTick;
        int decayCount,nextDecaySlot;
        Vector3 previousProjectile;
        AstralPlayer windupTarget;
        float recoilRemaining;
        double Now => NetworkManager.ServerTime.Time;
        public EnemyAsset Spec => AstralSession.Instance.Catalog.Enemies[Mathf.Clamp(Role.Value,0,AstralSession.Instance.Catalog.Enemies.Length-1)];
        public float AttackDamage => CombatDamage.Enemy(Spec.Damage,Spec.DamageScaling).Evaluate(Spec.AttackStats)*(Boss.Value ? 1.4f : 1);
        public float MoveSpeedFactor => (Time.time<slowUntil ? 1-slowAmount : 1)*PlanetSlowMultiplier;
        public Vector3 CombatCenter => transform.position+Vector3.up*((Charging ? WormSize*.35f : Spec.BodySize*.5f)+Spec.HoverHeight);
        bool Charging => Spec.Archetype==EnemyArchetype.InfectedWyrm || Spec.Archetype==EnemyArchetype.DrillWorm;
        bool Circular => Spec.Archetype==EnemyArchetype.StarSlime || Spec.Archetype==EnemyArchetype.Legacy;
        const int WorldMask=~(1<<2);
        void Awake() { controller=GetComponent<CharacterController>(); }
        public override void OnNetworkSpawn()
        {
            drillWasHidden=false;wyrmSpeed=0;
            Role.OnValueChanged+=OnRole;Boss.OnValueChanged+=OnBoss;
            SlimeSwarm.OnValueChanged+=OnSlimeSwarm;
            if(IsServer)
            {
                deathReported=false;decayCount=nextDecaySlot=0;ClearPlanetControl();
                Role.Value=RoleIndex;Boss.Value=IsBoss;HomeZone.Value=HomeZoneIndex;homePosition=transform.position;
                ResetCemeteryBurst();flightVelocity=groundVelocity=Vector3.zero;nextFlightRoute=0;
                trackedTarget=null;nextPositionAt=0;recoilRemaining=0;
                SlimeSwarm.Value=default;nextSlimeSplitAt=0;
                float scale=1+(RunDirector.Instance.Sector.Value-1)*.15f+Mathf.Max(0,RunDirector.Players.Length-1)*.35f;
                Health.Value=Spec.Health*scale*(IsBoss ? 4 : 1);
                Attack.Value=new EnemyAttackState{Phase=EnemyAttackPhase.Recovery,At=Now+.28+(NetworkObjectId%5)*.075};
            }
            Health.OnValueChanged+=SlimeHealthChanged;
            warning=CosmicVisuals.Line("Authoritative danger outline",transform,new Color(1,.25f,.12f),.13f);warning.useWorldSpace=true;
            beam=CosmicVisuals.Line("Attack execution",transform,new Color(1,.85f,.55f),.12f);beam.useWorldSpace=true;
            ConfigureVisual();
            SyncSlimeBodies();
        }
        void OnRole(int old,int current) => ConfigureVisual();
        void OnBoss(bool old,bool current) => ConfigureVisual();
        void ConfigureVisual()
        {
            body=transform.Find("Visual");if(!body) return;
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
            if(!Charging) DrawAttack();
            if(cemeteryVisual && !cemeteryVisual.Slime) cemeteryVisual.Present(Attack.Value,Now,EffectiveWindup,Spec.TravelTime,CemeteryLaser.Value,SlimeSwarm.Value);
            if(!IsServer || Health.Value<=0) return;
            if(!RunDirector.Instance || !SectorWorld.Instance) return;
            if(RunDirector.Ended(RunDirector.Instance.Phase.Value)) { ClearPlanetControl();CancelAttack();return; }
            TickDecay(Time.time);
            if(!IsSpawned || Health.Value<=0) return;
            if(TrainingTarget.Value) { TickPlanetControl();return; }
            if(HasDistributedBody) {bool controlled=TickPlanetControl();TickSlimeSwarm(controlled);return;}
            if(Attack.Value.DrillPass==0 && (TickPlanetControl() || Time.time<hammerStunUntil)) return;
            if(!InDrillCombo && !IsEngaged) { CancelAttack();ReturnHome();return; }
            var state=Attack.Value;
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
            bool visible=IsCemeteryStar || Spec.Archetype==EnemyArchetype.InfectedBeetle || Spec.Archetype==EnemyArchetype.EnergyCube ||
                !Physics.Linecast(CombatCenter,target.transform.position+Vector3.up*.8f,WorldMask,QueryTriggerInteraction.Ignore);
            bool spacing=Spec.Role!=EnemyRole.Artillery || delta.magnitude>=Mathf.Min(Spec.PreferredRange*.4f,Spec.Reach*.4f);
            if(delta.magnitude<=Spec.Reach+Spec.MaxLeadDistance && spacing && visible && HasAimHistory() &&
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
            if(!IsSpawned || !biomeVisual) return;
            if(Charging) DrawAttack();
            var pose=Attack.Value;
            bool buried=DrillHidden;
            if(buried!=drillWasHidden) { controller.enabled=!buried;drillWasHidden=buried; }
            float wind=pose.DrillPass>1 ? DrillRepeatWindup : EffectiveWindup;
            float charge=pose.Phase==EnemyAttackPhase.Windup ? Mathf.Clamp01(1-(float)(pose.At-Now)/wind) : 0;
            biomeVisual.Present(pose,charge,Time.deltaTime);
        }
        bool PlanStrike(AstralPlayer target,out EnemyAttackState plan,EnemyAttackState? windup=null)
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
            var point=PredictTarget(target,(float)(at-Now));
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
                    if(Physics.Linecast(CombatCenter,target.transform.position+Vector3.up*.8f,WorldMask,QueryTriggerInteraction.Ignore)) return false;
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
            return Spec.Archetype!=EnemyArchetype.InfectedBeetle || BeetleArcClear(plan);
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
                state=shot;
            }
            else if(state.DrillPass!=0) state=DrillAttack(windupTarget,state.DrillPass,state);
            else if(PlanStrike(windupTarget,out var plan,state)) state=plan;
            ApplyStrikeAim(state);
            return state;
        }
        void Execute()
        {
            var state=Attack.Value;
            if(state.DrillPass==0) EnemySoundClientRpc(GameSound.EnemyStrike,state.Origin,audioTarget);
            if(Spec.Archetype==EnemyArchetype.FlyingStar)
            {
                BeginCemeteryLaser(state);return;
            }
            if(Circular) { DamageArea(state.Point,Spec.AreaRadius);Recover();return; }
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
            else if(Spec.Archetype==EnemyArchetype.InfectedBeetle)
            {
                Vector3 next=Projectile(s,t);Vector3 travel=next-previousProjectile;
                if(travel.sqrMagnitude>0 && Physics.SphereCast(previousProjectile,BeetleProjectileRadius,travel.normalized,out var hit,travel.magnitude,WorldMask,QueryTriggerInteraction.Ignore))
                {
                    if(IsLobLanding(hit,s.Point)) DamageArea(hit.point,Spec.AreaRadius);
                    else CemeteryImpactClientRpc(hit.point,hit.normal,1,.6f);
                    Recover();return;
                }
                previousProjectile=next;
                if(t>=1) { DamageArea(next,Spec.AreaRadius);Recover(); }
            }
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
            var state=Attack.Value;state.DrillPass=0;state.Phase=EnemyAttackPhase.Recovery;state.At=Now+Mathf.Max(.35f,Spec.Recovery*Spec.RecoveryMultiplier);Attack.Value=state;Telegraph.Value=false;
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
        void DrawAttack()
        {
            if(!warning || !beam) return;
            if(HasDistributedBody) {warning.enabled=beam.enabled=false;return;}
            var s=Attack.Value;bool active=s.Phase==EnemyAttackPhase.Windup || s.Phase==EnemyAttackPhase.Executing;
            DrawAttackAnticipation(s);
            warning.enabled=active;beam.enabled=false;if(!active) return;
            Vector3 a=s.Origin+Vector3.up*.09f,b=s.Point+Vector3.up*.09f;
            if(s.DrillPass!=0)
            {
                if(s.Phase==EnemyAttackPhase.Executing && Now>s.At+DrillContact+.10f) { warning.enabled=false;return; }
                CosmicVisuals.Ring(warning,b,Spec.AreaRadius);
                for(int i=0;i<warning.positionCount;i++) warning.SetPosition(i,SectorWorld.Instance.SurfacePoint(warning.GetPosition(i),.09f));
                if(s.Phase==EnemyAttackPhase.Windup && !PlanetVfxStyle.Reduced)
                {
                    float duration=s.DrillPass==1 ? EffectiveWindup : DrillRepeatWindup;
                    float remaining=Mathf.Clamp01((float)(s.At-Now)/duration);
                    beam.enabled=true;beam.positionCount=19;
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
                beam.enabled=true;beam.positionCount=3;beam.SetPositions(new[]{b-s.Direction*1.2f+side,b,b-s.Direction*1.2f-side});
            }
            else if(Spec.Archetype==EnemyArchetype.CleanerCrab)
            {
                int n=24;warning.positionCount=n+3;warning.SetPosition(0,a);
                for(int i=0;i<=n;i++) warning.SetPosition(i+1,a+Quaternion.Euler(0,-Spec.SectorAngle*.5f+Spec.SectorAngle*i/n,0)*s.Direction*Spec.AreaRadius);
                warning.SetPosition(n+2,a);
            }
            else CosmicVisuals.Ring(warning,b,Spec.AreaRadius);
            if(!IsCemeteryStar)
            {
                ProjectWarning(warning,s.Point);
                if(beam.enabled) ProjectWarning(beam,s.Point);
            }
            if(s.Phase==EnemyAttackPhase.Executing && Spec.Archetype==EnemyArchetype.InfectedBeetle)
            {
                Vector3 p=Projectile(s,Mathf.Clamp01((float)(Now-s.At)/Spec.TravelTime));
                beam.enabled=true;CosmicVisuals.Ring(beam,p,.22f);
            }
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
        void OnGUI()
        {
            if(!IsSpawned || !Camera.main || Vector3.Distance(Camera.main.transform.position,transform.position)>35) return;
            if(Physics.Linecast(Camera.main.transform.position,CombatCenter,WorldMask,QueryTriggerInteraction.Ignore)) return;
            var p=Camera.main.WorldToScreenPoint(CombatCenter+Vector3.up*(Spec.BodySize*.5f+.3f));if(p.z<0) return;
            var r=new Rect(p.x-90,Screen.height-p.y-20,180,22);
            string label=TrainingTarget.Value ? Health.Value.ToString(CombatDamage.DisplayFormat)+" HP" : Spec.DisplayName;
            if(TrainingTarget.Value) { r.x+=56;r.width=82; }
            GUI.color=Color.black;GUI.Label(new Rect(r.x+1,r.y+1,r.width,r.height),label);GUI.color=Color.white;GUI.Label(r,label);
        }
        internal void ApplyDecay(float perTick)
        {
            if(!IsServer || !IsSpawned || Health.Value<=0 || !float.IsFinite(perTick) || perTick<=0) return;
            float now=Time.time;
            TickDecay(now);
            if(!IsSpawned || Health.Value<=0) return;
            if(decayCount==0) nextDecayTick=now+CombatDamage.DecayInterval;
            decayTicks[nextDecaySlot]=perTick; // Each stack keeps its caster's Lux at contact.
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
                float total=0;
                for(int i=0;i<decayCount;i++) total+=decayTicks[i];
                TakeDamage(total*due);
            }
            if(now>=decayUntil) decayCount=nextDecaySlot=0;
        }

        public float TakeDamage(float amount,AstralPlayer source=null,Vector3? attackOrigin=null) =>
            ApplyDamage(amount,source,attackOrigin,false);

        internal float TakeWeaponDamage(float amount,AstralPlayer source,Vector3? attackOrigin=null) =>
            ApplyDamage(amount,source,attackOrigin,true);

        float ApplyDamage(float amount,AstralPlayer source,Vector3? attackOrigin,bool visibleWeaponContact)
        {
            if(!IsServer || !IsSpawned || Health.Value<=0 || !visibleWeaponContact && DrillHidden) return 0;
            bool guarded=source && Spec.Role==EnemyRole.Warden && !Telegraph.Value &&
                Vector3.Dot(transform.forward,((attackOrigin ?? source.transform.position)-transform.position).normalized)>.4f;
            float before=Health.Value;
            float after=CombatDamage.HealthAfterHit(before,amount,guarded ? .5f : 0);
            if(after>=before) return 0;
            Health.Value=after;
            if(after<=0) Die();
            return before-after;
        }
        bool deathReported;
        void Die()
        {
            if(!IsServer || !IsSpawned || deathReported) return;
            deathReported=true;CancelAttack();ResetSlimeSwarm();ClearPlanetControl();
            Vector3 point=transform.position;
            if(RunDirector.Instance)
            {
                foreach(var player in RunDirector.Players) player.NotifyPlanetEnemyDeath(point);
                if(Boss.Value) RunDirector.Instance.OnBossDefeated(point);
            }
            ImpactClientRpc(point,1);NetworkObject.Despawn();
        }
        [ClientRpc] void ImpactClientRpc(Vector3 position,float size)
        {
            if(Spec.Archetype==EnemyArchetype.StarSlime) CemeteryImpactVfx.Emit(position,Vector3.up,1,size);
            else if(Spec.Archetype==EnemyArchetype.EnergyCube) CemeteryImpactVfx.Emit(position,Vector3.up,2,size);
            else if(Spec.Archetype==EnemyArchetype.FlyingStar) CemeteryImpactVfx.Emit(position,Vector3.up,0,size);
            else if(Spec.Archetype==EnemyArchetype.DrillWorm) CemeteryImpactVfx.Emit(position,Vector3.up,3,size);
            else CosmicVisuals.Burst(position,CosmicVisuals.Danger,size);
        }
        public override void OnNetworkDespawn()
        { Health.OnValueChanged-=SlimeHealthChanged;SlimeSwarm.OnValueChanged-=OnSlimeSwarm;ResetSlimeSwarm();ClearPlanetControl();if(IsServer && RunDirector.Instance) RunDirector.Instance.Attacks.Release(NetworkObjectId,Now); Role.OnValueChanged-=OnRole;Boss.OnValueChanged-=OnBoss;if(warning) { Destroy(warning.sharedMaterial);Destroy(warning.gameObject); }if(beam) { Destroy(beam.sharedMaterial);Destroy(beam.gameObject); } }
        public override void OnDestroy() { if(bodyRenderer && bodyRenderer.sharedMaterial) Destroy(bodyRenderer.sharedMaterial);base.OnDestroy(); }
    }
}
