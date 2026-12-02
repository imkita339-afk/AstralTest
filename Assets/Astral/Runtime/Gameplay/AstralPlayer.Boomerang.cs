using System;
using System.Collections.Generic;
using Astral.Core;
using Unity.Netcode;
using UnityEngine;

namespace Astral
{
    public sealed partial class AstralPlayer
    {
        readonly HashSet<ulong> hammerOutboundHits=new HashSet<ulong>(),hammerReturnHits=new HashSet<ulong>();
        double hammerFlightSample;
        Vector3 hammerGuidance;
        public int HammerFlightHits { get; private set; }
        public int HammerAirbursts { get; private set; }
        public bool HammerInFlight => Hammer.Value.Action==HammerAction.Throw && !Hammer.Value.Resolved && CombatTime>=Hammer.Value.Launched && CombatTime<Hammer.Value.Ends;
        internal Vector3 HammerCatchPoint => transform.TransformPoint(new Vector3(.74f,1.32f,.32f));

        Vector3 HammerFlightPoint(HammerState state,double at,bool returning)
        {
            Vector3 side=Vector3.Cross(Vector3.up,state.Aim).normalized;
            float t=returning ? Mathf.Clamp01((float)((at-state.ReturnAt)/Math.Max(.05,state.FlightEnds-state.ReturnAt))) : Mathf.Clamp01((float)((at-state.Launched)/Math.Max(.05,state.ReturnAt-state.Launched)));
            return Vector3.Lerp(returning ? state.ReturnOrigin : state.Origin,returning ? HammerCatchPoint : state.Point,t)
                +side*(Mathf.Sin(t*Mathf.PI)*(state.Exploded ? 0 : HammerSpec.ThrowCurve)*(returning ? -1 : 1))+Vector3.up*(Mathf.Sin(t*Mathf.PI)*.18f);
        }
        Vector3 FindHammerGuidance(HammerState state,double at,AstralEnemy[] enemies)
        {
            const float maxOffset=.85f;
            Vector3 start=state.Projectile;
            Vector3 ahead=HammerFlightPoint(state,Math.Min(at+.14,state.ReturnAt),false);
            Vector3 bestOffset=Vector3.zero;
            float best=float.PositiveInfinity;
            foreach(var enemy in enemies)
            {
                if(!enemy || !enemy.IsSpawned || enemy.Health.Value<=0 || hammerOutboundHits.Contains(enemy.NetworkObjectId) ||
                    !enemy.TryBodySegment(start,ahead,HammerSpec.ThrowHitRadius+maxOffset,out var body) ||
                    Vector3.Dot(body-start,state.Aim)<=0 || Physics.Linecast(start,body,HammerWorldMask,QueryTriggerInteraction.Ignore)) continue;
                Vector3 offset=Vector3.ProjectOnPlane(body-ahead,state.Aim);
                float score=offset.sqrMagnitude+.05f*(body-start).sqrMagnitude;
                if(score>=best) continue;
                best=score;bestOffset=Vector3.ClampMagnitude(offset,maxOffset);
            }
            return bestOffset;
        }
        void BeginHammerReturn(ref HammerState state,double at)
        {
            state.Returning=true;state.ReturnOrigin=state.Projectile;state.ReturnAt=state.HitAt=at;
            state.FlightEnds=at+HammerSpec.ThrowReturn/(state.Exploded ? Mathf.Max(1,HammerSpec.BlastReturnMultiplier) : 1);state.Ends=state.FlightEnds+HammerSpec.ThrowReturnGrace+.18;
            hammerFlightSample=at;
        }
        void TickHammerBoomerang(ref HammerState state)
        {
            if(state.Resolved || CombatTime<state.Launched) return;
            var enemies=AstralEnemy.Snapshot;
            // Subdivide time so a long frame checks the curved path, not just its chord.
            if(!state.Returning)
            {
                double end=Math.Min(CombatTime,state.ReturnAt),start=hammerFlightSample;
                Vector3 guidance=state.Ricochets==0 ? FindHammerGuidance(state,end,enemies) : Vector3.zero;
                int steps=Mathf.Clamp(Mathf.CeilToInt((float)(end-start)/.008f),1,48);
                for(int i=1;i<=steps && !state.Returning;i++)
                {
                    double sample=start+(end-start)*i/steps;
                    hammerGuidance=Vector3.MoveTowards(hammerGuidance,guidance,7.5f*(float)(sample-hammerFlightSample));
                    Vector3 desired=HammerFlightPoint(state,sample,false)+hammerGuidance;
                    bool blocked=HammerFlightStep(ref state,desired,false,enemies,sample);
                    hammerFlightSample=sample;
                    if(blocked)
                    {
                        PlayerSoundClientRpc(GameSound.HammerGround,state.Projectile);
                        BeginHammerReturn(ref state,sample);
                    }
                    if(state.Launched==sample) break; // Ricochet starts a new swept segment next tick.
                }
                if(!state.Returning && CombatTime>=state.ReturnAt) BeginHammerReturn(ref state,state.ReturnAt);
            }
            if(state.Returning)
            {
                double end=CombatTime,start=hammerFlightSample;
                int steps=Mathf.Clamp(Mathf.CeilToInt((float)(end-start)/.008f),1,48);
                for(int i=1;i<=steps;i++) HammerFlightStep(ref state,HammerFlightPoint(state,start+(end-start)*i/steps,true),true,enemies);
                hammerFlightSample=end;
                bool caught=CombatTime>state.ReturnAt+.1 && Vector3.Distance(state.Projectile,HammerCatchPoint)<.5f && !Physics.Linecast(state.Projectile,HammerCatchPoint,HammerWorldMask,QueryTriggerInteraction.Ignore);
                bool recalled=CombatTime>=state.FlightEnds+HammerSpec.ThrowReturnGrace;
                if(caught || recalled)
                {
                    if(hammerOutboundHits.Count==0 && hammerReturnHits.Count==0 && !state.Exploded)
                        PlayerSoundClientRpc(GameSound.Miss,state.Projectile);
                    state.Resolved=true;state.Ends=CombatTime+.18;
                    serverNextAttack=Time.time+.18f;
                    if(recalled && !caught) HammerContactClientRpc(state.Projectile,HammerCatchPoint-state.Projectile,HammerContact.Recall,CombatTime);
                }
            }
        }
        bool HammerFlightStep(ref HammerState state,Vector3 desired,bool returning,AstralEnemy[] enemies,double sample=0)
        {
            Vector3 start=state.Projectile,travel=desired-start;RaycastHit obstacle=default;
            bool blocked=travel.sqrMagnitude>.000001f && Physics.SphereCast(start,.16f,travel.normalized,out obstacle,travel.magnitude,HammerWorldMask,QueryTriggerInteraction.Ignore);
            Vector3 end=blocked ? start+travel.normalized*Mathf.Max(0,obstacle.distance-.025f) : desired;
            Vector3 segment=end-start;
            bool ricochet=HammerTechnique.Value==HammerMastery.Ricochet;
            var hitSet=returning ? hammerReturnHits : hammerOutboundHits;
            AstralEnemy bounceTarget=null;
            float firstProgress=float.PositiveInfinity;
            float damage=returning ? HammerSpecialFormula.Scaled(.5f).Evaluate(HammerStats) : HammerPassFormula.Evaluate(HammerStats);
            foreach(var enemy in enemies)
            {
                if(!enemy || !enemy.IsSpawned || enemy.Health.Value<=0 || hitSet.Contains(enemy.NetworkObjectId) ||
                    returning && ricochet && hammerOutboundHits.Contains(enemy.NetworkObjectId) ||
                    !enemy.TryBodySegment(start,end,HammerSpec.ThrowHitRadius+MeleeReachPadding*.5f,out var body)) continue;
                float progress=Mathf.Clamp01(Vector3.Dot(body-start,segment)/Mathf.Max(.00001f,segment.sqrMagnitude));
                if(ricochet && !returning)
                {
                    if(progress<firstProgress) { firstProgress=progress;bounceTarget=enemy; }
                    continue;
                }
                HitHammerFlight(enemy,hitSet,damage,start+segment*progress,travel,
                    returning ? HammerContact.Return : HammerContact.Outbound,returning ? CombatTime : sample);
            }
            if(bounceTarget)
            {
                Vector3 contact=start+segment*firstProgress;
                if(HitHammerFlight(bounceTarget,hitSet,damage,contact,travel,HammerContact.Ricochet,sample))
                {
                    state.Projectile=contact;
                    ContinueHammerRicochet(ref state,enemies,sample);
                    return false;
                }
            }
            state.Projectile=end;return blocked;
        }
        bool HitHammerFlight(AstralEnemy enemy,HashSet<ulong> hits,float damage,Vector3 contact,Vector3 travel,HammerContact kind,double at)
        {
            ulong id=enemy.NetworkObjectId;
            if(enemy.TakeWeaponDamage(damage,this,DamageMove.Throw,planetAttack:hammerPlanetAttack,planetContact:contact)<=0) return false;
            hits.Add(id);HammerFlightHits++;
            // Every further target of one throw returns a little Flow.
            int struck=hammerOutboundHits.Count+hammerReturnHits.Count-1;
            if(struck>0 && struck<MeleeFlowTargets) Flow.Value=Mathf.Min(MaxFlow,Flow.Value+1.5f);
            if(enemy && enemy.IsSpawned) enemy.HammerReaction(.16f);
            HammerContactClientRpc(contact,travel,kind,at);
            return true;
        }
        void ContinueHammerRicochet(ref HammerState state,AstralEnemy[] enemies,double sample)
        {
            Vector3 contact=state.Projectile;
            Vector3 next=default;
            float best=float.PositiveInfinity;
            if(state.Ricochets<HammerSpec.RicochetCount)
            {
                foreach(var enemy in enemies)
                {
                    if(!enemy || !enemy.IsSpawned || enemy.Health.Value<=0 || hammerOutboundHits.Contains(enemy.NetworkObjectId) ||
                        !enemy.TryBodySphere(contact,HammerSpec.RicochetRadius,out var body)) continue;
                    float distance=(body-contact).sqrMagnitude;
                    if(distance<best) { best=distance;next=body; }
                }
            }
            if(best==float.PositiveInfinity) { BeginHammerReturn(ref state,sample);return; }
            hammerGuidance=Vector3.zero;
            state.Ricochets++;state.Origin=contact;state.Point=next;state.Launched=sample;
            state.Aim=HammerPlanar(next-contact);state.ReturnAt=sample+Mathf.Max(.08f,Mathf.Sqrt(best)/HammerSpec.RicochetSpeed);
            state.FlightEnds=state.ReturnAt+HammerSpec.ThrowReturn;state.Ends=state.FlightEnds+HammerSpec.ThrowReturnGrace+.18;
        }
        public bool TryHammerAirburst()
        {
            if(!HammerAllowed || HammerSpecialization.Value!=HammerBranch.ChargedThrow || Evolution.Value<3 || HammerTechnique.Value!=HammerMastery.Airburst || !HammerInFlight) return false;
            var state=Hammer.Value;
            if(state.Exploded) return false;
            // Consume the one-per-throw event before damage, including repeated RPCs in one tick.
            state.Exploded=true;Hammer.Value=state;HammerAirbursts++;
            Vector3 point=state.Projectile;
            var planetAttack=BeginPlanetAttack(true,state.Aim);
            bool confirmed=false;
            foreach(var enemy in AstralEnemy.Snapshot)
            {
                if(!enemy || !enemy.IsSpawned || enemy.Health.Value<=0 || !enemy.TryBodySphere(point,HammerSpec.ThrowBlastRadius,out var contact)) continue;
                float amount=CombatDamage.Airburst.Evaluate(HammerStats);
                if(enemy.TakeWeaponDamage(amount,this,DamageMove.Airburst,planetAttack:planetAttack,planetContact:contact)<=0) continue;
                if(!confirmed) { PlayerSoundClientRpc(GameSound.HammerHit,contact);confirmed=true; }
                if(enemy && enemy.IsSpawned) enemy.HammerReaction(.25f);
            }
            BeginHammerReturn(ref state,CombatTime);Hammer.Value=state;serverNextAttack=Time.time+(float)(state.Ends-CombatTime);
            HammerWaveClientRpc(point,Vector3.up,point,HammerSpec.ThrowBlastRadius,HammerContact.Airburst,CombatTime,state.Sequence);MarkAction();return true;
        }
    }
}
