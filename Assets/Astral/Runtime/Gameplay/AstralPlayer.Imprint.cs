using System;
using System.Collections.Generic;
using Astral.Core;
using Unity.Netcode;
using UnityEngine;

namespace Astral
{
    public sealed partial class AstralPlayer
    {
        public NetworkList<ImprintSummon> ImprintSummons;
        public readonly NetworkVariable<ImprintKind> ImprintNode=new NetworkVariable<ImprintKind>();
        public readonly NetworkVariable<ImprintLash> Lash=new NetworkVariable<ImprintLash>();
        public readonly NetworkVariable<double> ImprintReadyAt=new NetworkVariable<double>();
        public readonly NetworkVariable<byte> ImprintShell=new NetworkVariable<byte>();
        const int ImprintBranchCode=-7, ImprintWorldMask=~(1<<2);
        ImprintAsset imprintDefinition;
        public ImprintAsset ImprintSpec => imprintDefinition ? imprintDefinition : (imprintDefinition=Catalog.Weapon(WeaponForm.Imprint) as ImprintAsset);
        public bool HasImprint => Form.Value==WeaponForm.Imprint && Evolution.Value>=1;
        public string ImprintLabel => ImprintForms.Label(ImprintNode.Value);
        public static readonly DamageFormula SealFormula=new DamageFormula(12,gravis:.5f,lux:.5f);
        public static DamageFormula SummonFormula(ImprintKind kind) => SealFormula.Scaled(kind switch
        {
            ImprintKind.Guardian => 1.25f, ImprintKind.Hunter => 1.12f, ImprintKind.ViseWarden => 2.2f,
            ImprintKind.Bastion => 1.1f, ImprintKind.PackHound => .45f, _ => 1f
        });

        readonly List<AstralEnemy> whipTargets=new List<AstralEnemy>();
        readonly HashSet<ulong> struckByLash=new HashSet<ulong>();
        readonly double[] nextSummonStrike=new double[3], nextRoute=new double[3];
        readonly Vector3[] routePoint=new Vector3[3];
        readonly AstralEnemy[] committedTarget=new AstralEnemy[3];
        ImprintLash predictedLash;
        PlanetAttack lashAttack;
        double marksUntil, nextSummonThink, lastSummonThink, nextHop;
        float lastSweep=1;
        int summonRoom=-1;
        internal ImprintLash VisibleLash => IsOwner && predictedLash.Started>Lash.Value.Started && CombatTime-predictedLash.Started<.20 ? predictedLash : Lash.Value;
        bool CanUseImprint => HasImprint && ImprintSpec && Health.Value>0 && RunDirector.Instance && !RunDirector.Ended(RunDirector.Instance.Phase.Value);

        public void ChooseImprint(ImprintKind node) => EvolveServerRpc(ImprintBranchCode,(int)node);
        bool CanEvolveImprint(int choice,int sector) =>
            choice>=0 && choice<=(int)ImprintKind.Packleader && ImprintForms.Tier((ImprintKind)choice)==Evolution.Value+1 &&
            ImprintForms.Parent((ImprintKind)choice)==ImprintNode.Value && sector>=Evolution.Value+1;

        public bool TryAdminEquipImprint(ImprintKind kind,out string message)
        {
            if(!CanUseAdminPanel) { message="Только хозяин экспедиции."; return false; }
            int tier=ImprintForms.Tier(kind);
            if(tier==0 || !ImprintSpec || !ImprintSpec.Summon(kind)) { message="Эта ступень недоступна."; return false; }
            if(Form.Value==WeaponForm.Heavy) CancelHammerCombat();
            if(HasSword) ResetSwordCombat();
            ResetImprint(); Technique.Value=WeaponTechnique.Strike;
            Form.Value=WeaponForm.Imprint; ImprintNode.Value=kind; Evolution.Value=tier;
            serverNextAttack=0; message="Экипировано "+ImprintLabel+"."; return true;
        }

        void ReadImprintInput()
        {
            if(!ImprintSpec) return;
            Vector3 eye=transform.position+Vector3.up;
            if(Input.GetMouseButtonDown(0))
                PressImprint(eye+orbitCamera.WeaponSightline(eye,ImprintMotion.Reach)*ImprintMotion.Reach);
            if(Input.GetMouseButtonDown(1))
            {
                var ray=orbitCamera.WeaponSightline(eye,ImprintSpec.OrderRange,out float distance);
                ImprintSpecialServerRpc(eye+ray*distance);
            }
        }

        float LashDuration => ImprintMotion.Cycle/Mathf.Clamp((1+Stats[AttributeKind.Reson]*StarProgression.AttackPerPoint)*PlanetOrdinaryRate,.6f,2);
        internal void PressImprint(Vector3 point)
        {
            if(!IsOwner || !CanUseImprint || !PlanetFinite(point)) return;
            var visible=VisibleLash;
            if(visible.Side!=0 && CombatTime<visible.Started+visible.Duration) return;
            Vector3 aim=point-transform.position-Vector3.up;
            if(aim.sqrMagnitude<.001f) aim=transform.forward;
            predictedLash=MakeLash(aim,visible.Side);
            ImprintLashServerRpc(aim);
        }

        ImprintLash MakeLash(Vector3 direction,int lastSide)
        {
            var flat=FlatFacing(Vector3.zero,direction,transform.forward);
            float pitch=Mathf.Clamp(direction.normalized.y,-.32f,.72f);
            return new ImprintLash{Started=CombatTime,Side=lastSide==1 ? -1 : 1,
                Aim=flat*Mathf.Sqrt(1-pitch*pitch)+Vector3.up*pitch,Duration=LashDuration};
        }

        [ServerRpc] void ImprintLashServerRpc(Vector3 aim)
        {
            if(!CanUseImprint || !PlanetFinite(aim) || aim.sqrMagnitude<.001f || Time.time<serverNextAttack) return;
            var lash=MakeLash(aim,Lash.Value.Side);
            Lash.Value=lash; serverNextAttack=Time.time+lash.Duration;
            struckByLash.Clear(); lastSweep=ImprintMotion.ContactStart;
            lashAttack=BeginPlanetAttack(false,lash.Aim);
            MarkAction(); LashSoundClientRpc(ImprintMotion.Grip(transform.position,lash.Aim,lash.Side,0),ImprintMotion.Cycle/lash.Duration);
        }

        [ClientRpc] void LashSoundClientRpc(Vector3 at,float rate) =>
            GameplayAudio.Play(GameSound.Whip,NetworkObjectId,at,IsOwner,rate:rate);

        static Vector3 FlatFacing(Vector3 from,Vector3 to,Vector3 fallback)
        {
            Vector3 d=to-from; d.y=0; return d.sqrMagnitude>.0025f ? d.normalized : fallback;
        }
        Vector3 ImprintAimPoint(float range)
        {
            var camera=orbitCamera ? orbitCamera.GetComponent<Camera>() : Camera.main;
            Vector3 hero=transform.position,forward=orbitCamera ? orbitCamera.Forward : transform.forward;
            forward.y=0;if(forward.sqrMagnitude<.01f) forward=transform.forward;
            Vector3 point=hero+forward.normalized*range;
            if(camera)
            {
                var ray=camera.ViewportPointToRay(new Vector3(.5f,.5f));
                point=Physics.Raycast(ray,out var hit,80,ImprintWorldMask,QueryTriggerInteraction.Ignore) ? hit.point : ray.GetPoint(Vector3.Distance(camera.transform.position,hero)+range);
            }
            return ImprintClamp(hero,point,range);
        }
        static Vector3 ImprintClamp(Vector3 hero,Vector3 point,float range)
        {
            Vector3 flat=point-hero;flat.y=0;
            return ImprintGround(hero+Vector3.ClampMagnitude(flat,range),hero.y);
        }
        static Vector3 ImprintGround(Vector3 point,float reference)
        {
            float top=Mathf.Max(point.y,reference)+2.5f;
            if(Physics.Raycast(new Vector3(point.x,top,point.z),Vector3.down,out var hit,top-Mathf.Min(point.y,reference)+6,ImprintWorldMask,QueryTriggerInteraction.Ignore))
                return hit.point;
            return SectorWorld.Instance ? SectorWorld.Instance.SurfacePoint(point) : point;
        }
        static Vector3 SummonGround(Vector3 p,float reference)
        {
            var world=SectorWorld.Instance;
            if(world && world.Layout!=null) return world.SurfacePoint(p,.025f);
            if(Physics.Raycast(new Vector3(p.x,reference+2,p.z),Vector3.down,out var hit,8,ImprintWorldMask,QueryTriggerInteraction.Ignore)) return hit.point;
            return p;
        }
        static bool SummonClear(Vector3 p) => !Physics.CheckCapsule(p+Vector3.up*.34f,p+Vector3.up*.86f,.24f,ImprintWorldMask,QueryTriggerInteraction.Ignore);
        [ServerRpc] internal void ImprintSpecialServerRpc(Vector3 point)
        {
            if(!CanUseImprint || !PlanetFinite(point) || CombatTime<ImprintReadyAt.Value || Flow.Value<ImprintSpec.SpecialCost) return;
            var world=SectorWorld.Instance;
            Vector3 feet=transform.position;
            Vector3 delta=Vector3.ProjectOnPlane(point-feet,Vector3.up);
            point=SummonGround(feet+Vector3.ClampMagnitude(delta,ImprintSpec.OrderRange),feet.y);
            int room=world.RoomAt(feet);
            if(!SummonClear(point) || Physics.Linecast(feet+Vector3.up,point+Vector3.up*.48f,ImprintWorldMask,QueryTriggerInteraction.Ignore) ||
                room>=0 && (RunDirector.Instance.ActiveEncounters.Value & (1<<room))!=0 && !world.InsideSeals(room,point)) return;
            PlaceSummons(point,room,FlatFacing(feet,point,transform.forward));
            Flow.Value-=ImprintSpec.SpecialCost; ImprintReadyAt.Value=CombatTime+ImprintSpec.SpecialCooldown;
            BeginPlanetAttack(true,FlatFacing(feet,point,transform.forward),ImprintSpec.SpecialCost);
            MarkAction(); PlayerSoundClientRpc(GameSound.Blink,point);
        }

        internal void GatherImprintInRoom(int room,Vector3 hero)
        {
            if(!IsServer || !CanUseImprint || ImprintSummons.Count==0 || room<0) return;
            var world=SectorWorld.Instance;
            Vector3 inward=FlatFacing(hero,world.Position(room),transform.forward);
            var point=world.InnerPoint(room,hero+inward*1.65f);
            whipTargets.Clear();
            PlaceSummons(SummonGround(point,hero.y),room,inward);
        }

        void PlaceSummons(Vector3 point,int room,Vector3 facing)
        {
            var kind=ImprintNode.Value;
            int count=kind==ImprintKind.Packleader ? 3 : kind==ImprintKind.ViseWarden ? 2 : 1;
            var right=Vector3.Cross(Vector3.up,facing);
            double now=CombatTime;
            bool relocating=ImprintSummons.Count==count;
            var world=SectorWorld.Instance;
            bool sealedRoom=room>=0 && (RunDirector.Instance.ActiveEncounters.Value & (1<<room))!=0;
            for(int i=0;i<count;i++)
            {
                float offset=kind==ImprintKind.ViseWarden ? (i==0 ? -1 : 1)*ImprintSpec.ViseSpan*.5f : i==0 ? 0 : i==1 ? -.96f : .96f;
                Vector3 p=point+right*offset-(kind==ImprintKind.Packleader && i>0 ? facing*.55f : Vector3.zero);
                Vector3 outward=p-point;
                if(outward.sqrMagnitude>.01f && Physics.SphereCast(point+Vector3.up*.55f,.22f,outward.normalized,out var wall,outward.magnitude,ImprintWorldMask,QueryTriggerInteraction.Ignore))
                    p=point+outward.normalized*Mathf.Max(0,wall.distance-.06f);
                p=SummonGround(p,point.y);
                if(sealedRoom && !world.InsideSeals(room,p)) p=SummonGround(world.InnerPoint(room,p),point.y);
                if(!SummonClear(p)) p=room>=0 ? SummonGround(world.FindOpenPoint(room,p,.45f),point.y) : point;
                var orientation=kind==ImprintKind.ViseWarden ? FlatFacing(p,point,facing) : facing;
                var unit=new ImprintSummon{Kind=kind==ImprintKind.Packleader && i>0 ? ImprintKind.PackHound : kind,
                    Position=p,From=p,To=p,Facing=orientation,BaseFacing=orientation,PlacedAt=now,StruckAt=relocating ? ImprintSummons[i].StruckAt : 0};
                if(relocating) ImprintSummons[i]=unit; else ImprintSummons.Add(unit);
                nextSummonStrike[i]=Math.Max(relocating ? nextSummonStrike[i] : 0,now+.36+i*.12);
                nextRoute[i]=0; committedTarget[i]=null;
            }
            summonRoom=room; lastSummonThink=now; nextSummonThink=now; nextHop=now+.65;
        }

        void ResetImprint()
        {
            if(!IsServer || ImprintSummons==null) return;
            if(ImprintSummons.Count>0) ImprintSummons.Clear();
            Lash.Value=default; predictedLash=default; ImprintShell.Value=0; ImprintReadyAt.Value=0;
            lashAttack=null; lastSweep=1; whipTargets.Clear(); struckByLash.Clear(); marksUntil=0;
            Array.Clear(committedTarget,0,committedTarget.Length); summonRoom=-1;
        }
    }
}
