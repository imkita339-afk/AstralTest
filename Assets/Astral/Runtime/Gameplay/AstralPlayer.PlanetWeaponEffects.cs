using UnityEngine;
using Astral.Core;

namespace Astral
{
    public sealed partial class AstralPlayer
    {
        void ResolveBattleWeaponHit(PlanetWeaponImpact hit)
        {
            if(hit.First) { NotePlanetAim(hit.Attack.Direction);RegisterPlanetWeaponHit(); }
            foreach(var state in activeBattlePlanets)
            {
                if(!state.Active) continue;
                bool special=hit.Attack.Special;
                switch(state.Kind)
                {
                    case PlanetKind.Ferrum: FerrumHit(state,hit); break;
                    case PlanetKind.Periastron:
                        if(state.Count>0 && Time.time<state.Window && PlanetAlive(hit.Enemy))
                        {
                            state.Count--;
                            if(PlanetStrike(state,hit.Enemy)>0) BattleCue(state,PlanetCueShape.Ember,hit.Point,Vector3.zero,.68f,.55f);
                        }
                        break;
                    case PlanetKind.Poltergeist:
                        if(Time.time<state.Window && state.TargetId!=hit.Target && PlanetAlive(hit.Enemy) &&
                            Ready(state,Mathf.Max(2.5f,4.5f-.1f*Stats.Reson)))
                        {
                            state.Window=0;
                            Vector3 from=state.Target ? state.Target.CombatCenter : transform.position+Vector3.up;
                            BattleCue(state,PlanetCueShape.Arc,from,hit.Point,.34f,.45f);
                            PlanetStrike(state,hit.Enemy);
                        }
                        break;
                    case PlanetKind.Accretio:
                        if(state.Charge>=35 && Ready(state,7))
                        {
                            state.Charge=0;
                            var area=AddBattleArea(state,PlanetFloor(hit.Point),3,1.55f,PlanetAreaType.Accretion);
                            area.Next=Time.time+1;
                            area.Visual=BattleCue(state,PlanetCueShape.Vortex,area.Point,Vector3.zero,area.Radius,1.25f);
                        }
                        break;
                    case PlanetKind.Vitrum:
                        if(!special && hit.SecondDistinct && Ready(state,3))
                        {
                            Vector3 end=ClipPlanetLine(hit.Point,hit.Attack.Direction,4.1f);
                            BattleCue(state,PlanetCueShape.Fan,hit.Point,end,1.55f,.52f);
                            BattleConeHit(state,hit.Point,hit.Attack.Direction,4.1f,47,1,hit.Enemy);
                        }
                        break;
                    case PlanetKind.Janssen:
                        if(hit.Attack.StillFor>=1.5f && Ready(state,7))
                        {
                            var area=AddBattleArea(state,PlanetFloor(hit.Point),PlanetAreaRadius(state.Item.InstanceId,2),2,PlanetAreaType.Magma);
                            area.Visual=BattleCue(state,PlanetCueShape.Magma,area.Point,Vector3.zero,area.Radius,2);
                        }
                        break;
                    case PlanetKind.Umbra:
                        if(!special && hit.Behind && PlanetAlive(hit.Enemy) && !state.Targets.ContainsKey(hit.Target))
                        {
                            state.Targets[hit.Target]=default;
                            BattleCue(state,PlanetCueShape.Shear,hit.Point-hit.Attack.Direction,hit.Point+hit.Attack.Direction,.74f,.43f);
                            PlanetStrike(state,hit.Enemy);
                        }
                        break;
                    case PlanetKind.Scissio: ScissioHit(state,hit); break;
                    case PlanetKind.Tylos:
                        if(special && hit.First) TylosHit(state,hit);
                        break;
                    case PlanetKind.Catena:
                        if(special && hit.First && state.ChainLength>0 && Ready(state,3)) StartBattleChain(state,hit);
                        break;
                    case PlanetKind.Coniunctio: ConiunctioHit(state,hit); break;
                    case PlanetKind.Obliqua:
                        if(!special && Time.time<state.Window)
                        {
                            state.Window=0;
                            Vector3 side=dashDirection*2.7f;
                            Vector3 from=hit.Point-side,end=hit.Point+side;
                            BattleCue(state,PlanetCueShape.Shear,from,end,.75f,.49f);
                            BattleLineHit(state,from,end,.72f);
                            float refund=Mathf.Min(.4f,.04f*Stats.Reson);
                            serverNextDash=Mathf.Max(Time.time,serverNextDash-refund);
                            PlanetDashRefundClientRpc(refund);
                        }
                        break;
                    case PlanetKind.Turbo:
                        if(!special && hit.First)
                        {
                            state.Count=Time.time<state.Window ? state.Count+1 : 1;
                            state.Window=Time.time+1.2f;
                            if(state.Count==3)
                            {
                                state.Count=0;
                                GivePlanetTempo(state,.015f,.25f,2);
                                BattleCue(state,PlanetCueShape.Shear,hit.Point+Vector3.Cross(Vector3.up,hit.Attack.Direction),hit.Point,.8f,.45f);
                                PlanetStrike(state,hit.Enemy);
                            }
                        }
                        break;
                    case PlanetKind.Exilium:
                        float distance=Vector3.Distance(hit.Attack.Origin,hit.Point);
                        if(special && distance>=8 && PlanetAlive(hit.Enemy) && Ready(state,4))
                        {
                            BattleCue(state,PlanetCueShape.Rift,hit.Attack.Origin+Vector3.up,hit.Point,.24f,.45f);
                            PlanetStrike(state,hit.Enemy,1+Mathf.InverseLerp(8,18,distance));
                        }
                        break;
                    case PlanetKind.Sulfur: TrySulfur(state,hit); break;
                    case PlanetKind.Magnes:
                        if(special && hit.First && Time.time<dashUsesUntil && PlanetAlive(hit.Enemy) && Time.time>=state.Ready)
                        {
                            var other=FindBattleTarget(hit.Point,6,hit.Enemy);
                            if(other && Ready(state,8)) AddBattleTether(state,hit.Enemy,other,2,true);
                        }
                        break;
                    case PlanetKind.Nix: NixHit(state,hit); break;
                    case PlanetKind.Infra:
                        if(special && hit.Windup && PlanetAlive(hit.Enemy) && Ready(state,6))
                        {
                            hit.Enemy.InterruptPlanetWindup();
                            BattleCue(state,PlanetCueShape.Rebirth,hit.Point,Vector3.zero,.95f,.56f);
                            PlanetStrike(state,hit.Enemy);
                        }
                        break;
                }
            }
        }

        void FerrumHit(BattlePlanet state,PlanetWeaponImpact hit)
        {
            state.Targets.TryGetValue(hit.Target,out var mark);
            if(hit.Attack.Special)
            {
                if(mark.Count<=0) return;
                state.Targets.Remove(hit.Target);
                Vector3 end=ClipPlanetLine(hit.Point,hit.Attack.Direction,4.6f);
                BattleCue(state,PlanetCueShape.Fan,hit.Point,end,1.45f,.68f);
                BattleConeHit(state,hit.Point,hit.Attack.Direction,4.6f,43,mark.Count,hit.Enemy);
            }
            else if(!hit.Killed)
            {
                mark.Count=Mathf.Min(4,mark.Count+1);
                state.Targets[hit.Target]=mark;
                if(mark.Count==1 || mark.Count==4) BattleCue(state,PlanetCueShape.Ember,hit.Point,Vector3.zero,.48f,.5f);
            }
        }

        void ScissioHit(BattlePlanet state,PlanetWeaponImpact hit)
        {
            if(!hit.First) return;
            if(Time.time>=state.Window) state.Flags=0;
            if(!hit.Attack.Special && state.Flags==3)
            {
                state.Flags=0;
                var point=PlanetFloor(hit.Point);
                BattleCue(state,PlanetCueShape.Rebirth,point,Vector3.zero,2.5f,.64f);
                BattleAreaHit(state,point,2.5f);
                return;
            }
            int charge=hit.Attack.Special && hit.Attack.Airborne ? 2 : !hit.Attack.Special && !hit.Attack.Airborne ? 1 : 0;
            if(charge==0 || (state.Flags&charge)!=0) return;
            if(state.Flags==0) state.Window=Time.time+6;
            state.Flags|=charge;
            BattleCue(state,PlanetCueShape.Orbit,transform.position+Vector3.up,Vector3.zero,.65f,.4f,follow:true);
        }

        void TylosHit(BattlePlanet state,PlanetWeaponImpact hit)
        {
            if(hit.Attack.Airborne)
            {
                var point=PlanetFloor(hit.Point);
                BattleCue(state,PlanetCueShape.Downburst,point,hit.Point+Vector3.up*3,2.4f,.64f);
                BattleAreaHit(state,point,2.4f,slow:.22f,slowTime:1.55f);
                if(AidReady(state,8)) AddPlanetRegen(state,Mathf.Min(2,.25f*Stats.Totum));
                return;
            }
            Vector3 end=ClipPlanetLine(hit.Point,hit.Attack.Direction,4.5f);
            BattleCue(state,PlanetCueShape.Fan,hit.Point,end,1.7f,.63f);
            BattleConeHit(state,hit.Point,hit.Attack.Direction,4.5f,54,1,hit.Enemy,1.8f);
            GivePlanetMove(state,.015f,.25f,2);
        }

        void ConiunctioHit(BattlePlanet state,PlanetWeaponImpact hit)
        {
            if(!PlanetAlive(hit.Enemy) || HasBattleTether(state)) return;
            if(Time.time<state.Window && PlanetAlive(state.Target) && state.Target!=hit.Enemy)
            {
                AddBattleTether(state,state.Target,hit.Enemy,3,false);
                state.Target=null;state.Window=0;
            }
            else if(Time.time>=state.Window || !PlanetAlive(state.Target))
            {
                state.Target=hit.Enemy;state.Window=Time.time+2;
            }
        }

        void NixHit(BattlePlanet state,PlanetWeaponImpact hit)
        {
            if(hit.Attack.Special || !hit.Slowed ||
                state.Targets.TryGetValue(hit.Target,out var mark) && mark.Until>Time.time) return;
            state.Targets[hit.Target]=new TargetMark{Until=Time.time+4};
            Vector3 end=ClipPlanetLine(hit.Point,hit.Attack.Direction,3.8f);
            BattleCue(state,PlanetCueShape.Frost,hit.Point,end,1.38f,.76f);
            BattleConeHit(state,hit.Point,hit.Attack.Direction,3.8f,55,1,hit.Enemy);
            if((transform.position-hit.Point).sqrMagnitude<=9 && AidReady(state,7)) HealFromPlanet(state,this,.25f,2);
        }

        [Unity.Netcode.ClientRpc] void PlanetDashRefundClientRpc(float seconds)
        {
            if(IsOwner && Motor) Motor.ShortenDash(seconds);
        }
    }
}
