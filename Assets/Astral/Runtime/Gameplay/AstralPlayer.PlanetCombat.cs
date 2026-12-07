using System;
using System.Collections.Generic;
using System.Linq;
using Astral.Core;
using Unity.Netcode;
using UnityEngine;

namespace Astral
{
    // One instance per accepted weapon use, carried through every delayed contact and projectile.
    internal sealed class PlanetAttack
    {
        public readonly int Epoch;
        public readonly Vector3 Origin, Direction;
        public readonly bool Special, Airborne;
        public readonly float StillFor;
        internal int Contacts;
        internal ulong FirstTarget;
        internal bool SecondTarget;

        internal PlanetAttack(int epoch, Vector3 origin, Vector3 direction, bool special, bool airborne, float stillFor)
        {
            Epoch=epoch;Origin=origin;Direction=direction;Special=special;Airborne=airborne;
            StillFor=stillFor;
        }
    }

    public sealed partial class AstralPlayer
    {
        sealed class BattlePlanet
        {
            public InventoryItem Item;
            public PlanetKind Kind;
            public DamageFormula Damage;
            public DamageSource Credit;
            public PlanetPair Pair;
            public bool Active;
            public float Ready, Interval, AidReady, Window, Charge, FarSince=-1, MoveUntil, MoveBonus, AttackUntil, AttackBonus;
            public int Count, Flags, ChainLength;
            public AstralEnemy Target;
            public ulong TargetId;
            public BattleArea Trail;
            public readonly Dictionary<ulong,TargetMark> Targets=new Dictionary<ulong,TargetMark>();
        }

        struct TargetMark
        {
            public int Count, Source;
            public float Until;
        }

        readonly struct PlanetWeaponImpact
        {
            public readonly PlanetAttack Attack;
            public readonly AstralEnemy Enemy;
            public readonly ulong Target;
            public readonly Vector3 Point;
            public readonly bool Killed, Windup, Behind, Slowed;
            public readonly bool First, SecondDistinct;

            public PlanetWeaponImpact(PlanetAttack attack, AstralEnemy enemy, Vector3 point, bool killed, bool windup)
            {
                Attack=attack;Enemy=enemy;Target=enemy.NetworkObjectId;Point=point;Killed=killed;Windup=windup;
                Slowed=enemy.HasPlanetSlow;
                First=attack.Contacts++==0;
                if(First) attack.FirstTarget=Target;
                SecondDistinct=!First && !attack.SecondTarget && Target!=attack.FirstTarget;
                if(SecondDistinct) attack.SecondTarget=true;
                Vector3 side=Vector3.ProjectOnPlane(attack.Origin-enemy.transform.position,Vector3.up);
                Behind=Vector3.Dot(side.normalized,enemy.transform.forward)<-.45f;
            }
        }

        readonly Dictionary<int,BattlePlanet> battlePlanets=new Dictionary<int,BattlePlanet>();
        readonly List<BattlePlanet> activeBattlePlanets=new List<BattlePlanet>();
        readonly List<PlanetWeaponImpact> weaponPlanetHits=new List<PlanetWeaponImpact>();
        readonly List<int> staleBattleItems=new List<int>();
        readonly NetworkVariable<float> planetMoveBonus=new NetworkVariable<float>();
        readonly NetworkVariable<float> planetAttackBonus=new NetworkVariable<float>();
        readonly NetworkVariable<float> planetOrdinaryBonus=new NetworkVariable<float>();
        int battleBoardRevision=-1, battleEpoch=-1;
        float battlePositionSince, nextBattleMotion;
        Vector3 battlePosition;
        float dashFinish, dashUsesUntil;
        Vector3 dashOrigin,dashDirection;
        bool dashCrossCheck, secondJumpForPlanets;
        float battleShield, battleShieldUntil;
        int battleShieldItem;

        float ExtraPlanetMove => planetMoveBonus.Value;
        float PlanetOrdinaryRate => 1+Mathf.Max(planetOrdinaryBonus.Value,planetAttackBonus.Value);
        float PlanetSpecialRate => 1+planetAttackBonus.Value;
        bool BattleInProgress => IsServer && IsSpawned && Health.Value>0 && RunDirector.Instance &&
            RunDirector.Instance.Phase.Value==RunPhase.Combat && SectorWorld.Instance;

        void SyncBattlePlanets()
        {
            if(battleBoardRevision==InventoryRevision && battleEpoch==planetEpoch) return;
            if(battleEpoch!=planetEpoch)
            {
                ResetBattlePlanets();
                battleEpoch=planetEpoch;
            }
            battleBoardRevision=InventoryRevision;
            activeBattlePlanets.Clear();
            foreach(var item in Inventory)
            {
                if(!item.IsPlanet || !Build.ActivePlanets.Contains(item.InstanceId)) continue;
                var kind=PlanetRules.Kind(item.Spec.Id);
                if(kind==PlanetKind.None) continue;
                if(!battlePlanets.TryGetValue(item.InstanceId,out var state) || state.Kind!=kind)
                {
                    CombatDamage.TryPlanet(item.Spec,out var damage);
                    state=new BattlePlanet{Item=item,Kind=kind,Damage=damage,Credit=DamageSource.ForItem(item.Spec.Id)};
                    battlePlanets[item.InstanceId]=state;
                }
                state.Active=true;
                activeBattlePlanets.Add(state);
            }
            staleBattleItems.Clear();
            foreach(var pair in battlePlanets)
            {
                var state=pair.Value;
                if(Build.ActivePlanets.Contains(pair.Key)) continue;
                if(!Inventory.Contains(state.Item)) { staleBattleItems.Add(pair.Key);continue; }
                state.Active=false;state.Window=0;state.AttackUntil=0;state.MoveUntil=0;
                state.Charge=0;state.Count=0;state.Flags=0;state.Target=null;state.FarSince=-1;
            }
            foreach(int id in staleBattleItems) battlePlanets.Remove(id);
            RebuildPlanetNeighbors();
            UpdateMethuselah(false);
            PublishBattleBuffs();
        }

        BattlePlanet ActivePlanet(int item) =>
            battlePlanets.TryGetValue(item,out var state) && state.Active && Build.ActivePlanets.Contains(item) ? state : null;

        internal PlanetAttack BeginPlanetAttack(bool special, Vector3 direction, float spent=0)
        {
            if(!BattleInProgress) return null;
            SyncBattlePlanets();
            if(activeBattlePlanets.Count==0) return null;
            Vector3 origin=transform.position;
            if(spent>0) BattleFlowSpent(special,spent,origin,direction);
            float stillFor=(origin-battlePosition).sqrMagnitude<=.035f ? Time.time-battlePositionSince : 0;
            return new PlanetAttack(planetEpoch,origin,FlatPlanetDirection(direction),special,!HammerGround(out _,.43f),stillFor);
        }

        internal void SavePlanetWeaponImpact(PlanetAttack attack, AstralEnemy enemy, Vector3 point, bool killed, bool windup)
        {
            if(attack==null || attack.Epoch!=planetEpoch || !IsServer || Health.Value<=0) return;
            weaponPlanetHits.Add(new PlanetWeaponImpact(attack,enemy,point,killed,windup));
        }

        void TickBattlePlanets()
        {
            if(!IsServer || !IsSpawned || Health.Value<=0 || !RunDirector.Instance ||
                RunDirector.Ended(RunDirector.Instance.Phase.Value)) return;
            SyncBattlePlanets();
            bool fighting=BattleInProgress;
            Vector3 here=transform.position;
            if(!fighting || (here-battlePosition).sqrMagnitude>.035f)
            { battlePosition=here;battlePositionSince=Time.time; }
            if(fighting) UpdateMethuselah(true);
            ShowMethuselahUpgrade();
            if(activeBattlePlanets.Count==0)
            {
                weaponPlanetHits.Clear();
                ClearInactiveBattleEffects();
                return;
            }
            if(dashCrossCheck && Time.time>=dashFinish)
            {
                dashCrossCheck=false;
                if(fighting) EndBattleDash(here);
            }
            if(Time.time>=nextBattleMotion)
            {
                nextBattleMotion=Time.time+.08f;
                UpdatePlanetProximity(fighting,here);
            }
            for(int i=0;i<weaponPlanetHits.Count;i++)
            {
                var hit=weaponPlanetHits[i];
                if(hit.Attack.Epoch==planetEpoch && Health.Value>0) ResolveBattleWeaponHit(hit);
            }
            weaponPlanetHits.Clear();
            TickBattleWorld();
            ResolvePlanetHitSignals();
            PublishBattleBuffs();
        }

        void ResetBattlePlanets()
        {
            battlePlanets.Clear();activeBattlePlanets.Clear();weaponPlanetHits.Clear();
            ClearBattleWorld();
            dashCrossCheck=false;dashUsesUntil=0;nextBattleMotion=0;
            battleShield=0;battleShieldUntil=0;battleShieldItem=0;
            battlePosition=transform.position;battlePositionSince=Time.time;
            ClearPlanetBuffValues();
        }

        void ClearPlanetBuffValues()
        {
            if(!IsServer || !IsSpawned) return;
            if(planetMoveBonus.Value!=0) planetMoveBonus.Value=0;
            if(planetAttackBonus.Value!=0) planetAttackBonus.Value=0;
            if(planetOrdinaryBonus.Value!=0) planetOrdinaryBonus.Value=0;
        }

        void PublishBattleBuffs()
        {
            if(!IsServer || !IsSpawned) return;
            float move=0,attack=0,ordinary=0;
            foreach(var state in activeBattlePlanets)
            {
                if(Time.time<state.MoveUntil) move=Mathf.Max(move,state.MoveBonus);
                if(Time.time>=state.AttackUntil) continue;
                if(state.Kind==PlanetKind.Turbo) ordinary=Mathf.Max(ordinary,state.AttackBonus);
                else attack=Mathf.Max(attack,state.AttackBonus);
            }
            if(!Mathf.Approximately(planetMoveBonus.Value,move)) planetMoveBonus.Value=move;
            if(!Mathf.Approximately(planetAttackBonus.Value,attack)) planetAttackBonus.Value=attack;
            if(!Mathf.Approximately(planetOrdinaryBonus.Value,ordinary)) planetOrdinaryBonus.Value=ordinary;
        }

        void UpdatePlanetProximity(bool fighting, Vector3 here)
        {
            foreach(var state in activeBattlePlanets)
            {
                if(state.Kind==PlanetKind.Spatium && fighting && state.Flags==0)
                {
                    state.Flags=1;
                    BattleCue(state,PlanetCueShape.Spatial,here+Vector3.up*.6f,Vector3.zero,2.1f,1.25f,follow:true);
                }
                if(state.Kind!=PlanetKind.Periastron) continue;
                if(!fighting)
                { state.FarSince=-1;state.Flags=0;state.Count=0;continue; }
                float nearest=float.PositiveInfinity;
                foreach(var enemy in AstralEnemy.Snapshot)
                {
                    if(!PlanetAlive(enemy)) continue;
                    nearest=Mathf.Min(nearest,(enemy.ClosestDamageCenter(here)-here).sqrMagnitude);
                }
                if(nearest>49 && !float.IsPositiveInfinity(nearest))
                {
                    if(state.FarSince<0) state.FarSince=Time.time;
                    if(Time.time-state.FarSince>=3) state.Flags=1;
                }
                else state.FarSince=-1;
                if(nearest>9 || state.Flags==0) continue;
                state.Flags=0;state.Window=Time.time+3;state.Count=3;
                GivePlanetTempo(state,.02f,.30f,3);
                BattleCue(state,PlanetCueShape.Orbit,here,Vector3.zero,1.05f,.68f,follow:true);
            }
        }

        internal void OnPlanetLocalJump(int jump) { if(IsOwner && jump==2) secondJumpForPlanets=true; }

        void OnPlanetLanding()
        {
            if(!secondJumpForPlanets) return;
            secondJumpForPlanets=false;
            if(!IsSpawned || !IsOwner || !RunDirector.Instance || !Build.ActivePlanets.Any(id=>Inventory.Any(item=>item.InstanceId==id && item.Spec.Id=="nimbus"))) return;
            PlanetLandingServerRpc(transform.position,RunDirector.Instance.Floor.Value.Revision);
        }

        [ServerRpc] void PlanetLandingServerRpc(Vector3 contact,int floor)
        {
            if(!BattleInProgress || !PlanetFinite(contact) || floor!=RunDirector.Instance.Floor.Value.Revision ||
                (contact-transform.position).sqrMagnitude>9) return;
            Vector3 ground=PlanetFloor(contact);
            if(Mathf.Abs(ground.y-contact.y)>.65f) return;
            SyncBattlePlanets();
            foreach(var state in activeBattlePlanets)
            {
                if(state.Kind!=PlanetKind.Nimbus || !Ready(state,3)) continue;
                BattleCue(state,PlanetCueShape.Mist,ground,Vector3.zero,2.5f,.85f);
                if(BattleAreaHit(state,ground,2.5f)>0 && AidReady(state,8)) HealFromPlanet(state,this,.25f,2);
            }
        }

        void BeginBattleDash(Vector3 direction,Vector3 aim)
        {
            if(!BattleInProgress) return;
            SyncBattlePlanets();
            if(activeBattlePlanets.Count==0) return;
            NotePlanetAim(aim);
            dashOrigin=transform.position;dashDirection=FlatPlanetDirection(direction);
            dashFinish=Time.time+(Catalog.Movement ? Catalog.Movement.DashDuration : .18f)+.12f;
            dashUsesUntil=Time.time+2;dashCrossCheck=true;
            foreach(var state in activeBattlePlanets)
            {
                if(state.Kind==PlanetKind.Velum && Time.time>=state.Ready)
                {
                    state.Window=Time.time+1.2f;
                    BattleCue(state,PlanetCueShape.Veil,transform.position+Vector3.up,Vector3.zero,.85f,1.2f,follow:true);
                }
                if(state.Kind==PlanetKind.Obliqua && Mathf.Abs(Vector3.Dot(dashDirection,NeptuneAim()))<=.55f)
                    state.Window=dashUsesUntil;
            }
        }

        void EndBattleDash(Vector3 here)
        {
            foreach(var state in activeBattlePlanets)
            {
                var trail=state.Trail;
                if(state.Kind!=PlanetKind.Cauda || trail==null || trail.Ends<=Time.time ||
                    !PlanetCrossesTrail(dashOrigin,here,trail.Point,trail.End)) continue;
                state.Trail=null;
                RemoveBattleArea(trail);
                Flow.Value=Mathf.Min(MaxFlow,Flow.Value+Mathf.Min(.3f*trail.Spent,2*Stats.Lux));
                GivePlanetMove(state,.02f,.30f,1.5f);
                BattleCue(state,PlanetCueShape.Rift,trail.Point,trail.End,.9f,.62f);
                BattleLineHit(state,trail.Point,trail.End,.76f);
            }
        }

        void BattleFlowSpent(bool special,float spent,Vector3 origin,Vector3 direction)
        {
            foreach(var state in activeBattlePlanets)
            {
                if(state.Kind==PlanetKind.Accretio) state.Charge=Mathf.Min(35,state.Charge+spent);
                if(!special) continue;
                if(state.Kind==PlanetKind.Cauda)
                {
                    if(state.Trail!=null) RemoveBattleArea(state.Trail);
                    Vector3 flat=FlatPlanetDirection(direction);
                    Vector3 end=PlanetFloor(ClipPlanetLine(origin,-flat,4.6f));
                    Vector3 first=PlanetFloor(origin-flat*.6f);
                    if((first-end).sqrMagnitude<.36f) continue;
                    state.Trail=AddBattleArea(state,first,.72f,3,PlanetAreaType.Trail);
                    state.Trail.End=end;state.Trail.Spent=spent;
                    state.Trail.Visual=BattleCue(state,PlanetCueShape.Trail,first,end,.72f,3);
                }
                if(state.Kind==PlanetKind.Siphon && Time.time<state.Window && Ready(state,5))
                {
                    state.Window=0;
                    Flow.Value=Mathf.Min(MaxFlow,Flow.Value+Mathf.Min(Mathf.Min(3,.45f*Stats.Lux),.2f*spent));
                    BattleCue(state,PlanetCueShape.Motes,origin+Vector3.up,Vector3.zero,.78f,.75f,follow:true);
                }
            }
        }

        internal bool TryVelumProjectile(Vector3 point)
        {
            if(!BattleInProgress) return false;
            SyncBattlePlanets();
            foreach(var state in activeBattlePlanets)
            {
                if(state.Kind!=PlanetKind.Velum || state.Window<=Time.time || !Ready(state,8)) continue;
                state.Window=0;
                Vector3 direction=NeptuneAim();
                Vector3 spawn=transform.position+Vector3.up*.92f;
                StartBattleShard(state,spawn,direction,18,24*PlanetProjectileSpeed(state.Item.InstanceId),null,true);
                BattleCue(state,PlanetCueShape.Glint,point,Vector3.zero,.72f,.42f);
                return true;
            }
            return false;
        }

        void AccumulatePlanetFlow(float spent)
        {
            if(spent<=0 || !BattleInProgress) return;
            SyncBattlePlanets();
            foreach(var state in activeBattlePlanets)
                if(state.Kind==PlanetKind.Accretio) state.Charge=Mathf.Min(35,state.Charge+spent);
        }

        float AbsorbPlanetShield(float damage)
        {
            if(battleShield<=0 || Time.time>=battleShieldUntil || ActivePlanet(battleShieldItem)==null) return damage;
            float absorbed=Mathf.Min(damage,battleShield);
            battleShield-=absorbed;
            var state=ActivePlanet(battleShieldItem);
            BattleCue(state,PlanetCueShape.Veil,transform.position+Vector3.up,Vector3.zero,.92f,.38f,follow:true);
            return damage-absorbed;
        }

        bool TryNucleus()
        {
            SyncBattlePlanets();
            var nucleus=activeBattlePlanets.Find(state=>state.Kind==PlanetKind.Nucleus);
            if(nucleus==null) return false;
            var choices=Catalog.Stars.Where(asset=>asset && asset.Spec.Kind==ItemKind.Planet && asset.Spec.Rarity==1 &&
                !acquiredPlanets.Contains(asset.Spec.Id)).ToArray();
            BattleCue(nucleus,PlanetCueShape.Rebirth,transform.position+Vector3.up*.55f,Vector3.zero,2.25f,1.3f,linger:true,follow:true);
            CancelInventoryDragForFloor();
            int replaced=nucleus.Item.InstanceId;
            if(choices.Length==0) Inventory.Remove(nucleus.Item);
            else
            {
                nucleus.Item.Spec=choices[UnityEngine.Random.Range(0,choices.Length)].Spec;
                nucleus.Item.Detached=false;
                nucleus.Item.BoundItems.Clear();
            }
            foreach(var item in Inventory) item.BoundItems.Remove(replaced);
            FreeField.SettleOverflow(Inventory);FreeField.RememberLinks(Inventory);
            PublishBoard();
            Health.Value=MaxHealth*.5f;
            return true;
        }

        bool Ready(BattlePlanet state,float interval)
        {
            if(Time.time<state.Ready) return false;
            state.Interval=interval;state.Ready=Time.time+interval;return true;
        }

        bool AidReady(BattlePlanet state,float interval)
        {
            if(Time.time<state.AidReady) return false;
            state.AidReady=Time.time+interval;return true;
        }

        void GivePlanetMove(BattlePlanet state,float perPoint,float limit,float duration)
        { state.MoveBonus=Mathf.Min(limit,perPoint*Stats.Reson);state.MoveUntil=Time.time+duration; }

        void GivePlanetTempo(BattlePlanet state,float perPoint,float limit,float duration)
        { state.AttackBonus=Mathf.Min(limit,perPoint*Stats.Reson);state.AttackUntil=Time.time+duration; }

        void HealFromPlanet(BattlePlanet state,AstralPlayer target,float perPoint,float cap)
            => PlanetHeal(state,target,Mathf.Min(cap,perPoint*Stats.Totum));

        void PlanetHeal(BattlePlanet state, AstralPlayer target,float amount)
        {
            if(!target || !target.IsSpawned || target.Health.Value<=0 || target.Health.Value>=target.MaxHealth || amount<=0) return;
            target.Health.Value=Mathf.Min(target.MaxHealth,target.Health.Value+amount);
            BattleCue(state,PlanetCueShape.Motes,target.transform.position+Vector3.up*.5f,Vector3.zero,.72f,.8f,follow:target==this);
        }

        Vector3 FlatPlanetDirection(Vector3 vector)
        {
            vector.y=0;
            if(vector.sqrMagnitude<.001f) vector=transform.forward;
            return vector.normalized;
        }

        static bool PlanetFinite(Vector3 point) => float.IsFinite(point.x) && float.IsFinite(point.y) && float.IsFinite(point.z);
        static bool PlanetAlive(AstralEnemy enemy) => enemy && enemy.IsSpawned && enemy.Health.Value>0;
        static Vector3 PlanetFloor(Vector3 point) => SectorWorld.Instance ? SectorWorld.Instance.SurfacePoint(point,.04f) : point;
    }
}
