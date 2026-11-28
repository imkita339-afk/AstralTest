#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    sealed partial class VisualReworkCapture
    {
        const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
        bool driveHammer,holdHammer,jumpFrame,holdJump;
        Vector3 captureWalk;
        float nextHold;
        static object Call(object target,string method,params object[] args)
        {
            var found=target.GetType().GetMethod(method,Hidden);
            if(found==null) throw new MissingMethodException(target.GetType().Name,method);
            return found.Invoke(target,args);
        }
        void TickCaptureGameplay()
        {
            if(!driveHammer || !player || !player.IsSpawned) return;
            // Use the real authoritative controller while keeping desktop input out of this fixture.
            if(holdHammer && Time.time>=nextHold) { nextHold=Time.time+.18f;Call(player,"HammerHoldServerRpc"); }
            Call(player,"TickHammer");
            var catalog=session.Catalog;
            player.Motor.Tick(new MotorInput{Move=captureWalk,JumpPressed=jumpFrame,JumpHeld=holdJump},catalog.MoveSpeed,catalog.SprintMultiplier,catalog.JumpHeight,catalog.DashSpeed,catalog.DashCooldown,Time.deltaTime);
            jumpFrame=false;if(polishHammerCamera) HammerPolishCamera();else GameCamera(player.transform.position,22);
        }
        AstralEnemy EvidenceTarget(Vector3 point)
        {
            int role=Array.FindIndex(session.Catalog.Enemies,e=>e.Archetype==EnemyArchetype.FlyingStar);
            var go=Instantiate(session.EnemyPrefab,SectorWorld.Instance.SurfacePoint(point,.02f),Quaternion.Euler(0,180,0));
            var enemy=go.GetComponent<AstralEnemy>();enemy.RoleIndex=role;enemy.HomeZoneIndex=0;enemy.NetworkObject.Spawn();
            enemy.TrainingTarget.Value=true;enemy.Health.Value=1000;enemy.enabled=false;return enemy;
        }
        IEnumerator MotionScene()
        {
            RestoreWorldLighting();run.BeginRun(71334,0);run.enabled=false;yield return Wait(.4f);ClearEnemies();
            run.Phase.Value=RunPhase.Combat;run.AdminTraining.Value=true;player.AdminInvulnerable.Value=true;player.enabled=false;
            Vector3 point=SectorWorld.Instance.SurfacePoint(SectorWorld.Instance.Position(0),.05f);Position(player.gameObject,point);player.Motor.ResetMotion();GameCamera(point,22);
        }
        VisualFrameRecorder Record(string name,Func<string> state=null)
        {
            title=name;return VisualFrameRecorder.Begin(FileAt(name),15,state);
        }
        IEnumerator EndRecord(VisualFrameRecorder recorder)
        {
            recorder.Stop();Check(recorder.FrameCount>=8,"rendered sequence: "+title+" / "+recorder.FrameCount);
            Destroy(recorder.gameObject);yield return Wait(.25f);
        }
        IEnumerator PlanetMotion()
        {
            yield return MotionScene();
            foreach(bool reduced in new[]{false,true})
            {
                session.SetReducedEffects(reduced);string suffix=reduced ? "reduced" : "full";
                Vector3 point=SectorWorld.Instance.SurfacePoint(player.transform.position+Vector3.forward*3);
                string phase="before";var recorder=Record("VFX-Mars-presentation-"+suffix,()=>phase);
                yield return Wait(.3f);phase="preparation";
                var mars=MarsSpearEffect.Create(point,1.8f,1,7,1);
                yield return Wait(1);phase="authoritative-resolve-API";mars.Resolve(true);
                yield return Wait(1.65f);phase="expired";yield return Wait(.3f);yield return EndRecord(recorder);
                foreach(var kind in new[]{AstralPlanetEffectKind.Moon,AstralPlanetEffectKind.Wave,AstralPlanetEffectKind.Cloud,AstralPlanetEffectKind.Missile,AstralPlanetEffectKind.Fear})
                {
                    ClearEnemies();var target=EvidenceTarget(player.transform.position+Vector3.forward*4);
                    float duration=kind==AstralPlanetEffectKind.Wave ? .4f : kind==AstralPlanetEffectKind.Cloud ? 4 : 2;
                    float radius=kind==AstralPlanetEffectKind.Moon ? 4 : kind==AstralPlanetEffectKind.Fear ? .5f : kind==AstralPlanetEffectKind.Missile ? .18f : 2;
                    phase="before";recorder=Record("VFX-"+kind+"-presentation-"+suffix,()=>phase);yield return Wait(.25f);
                    phase="visual-create-API";int token=9000+(int)kind;
                    Vector3 source=kind==AstralPlanetEffectKind.Missile ? player.transform.position+Vector3.up : point;
                    AstralPlanetEffect.Create(player,token,-1,kind,source,target.CombatCenter,radius,duration,target.NetworkObjectId);
                    if(kind==AstralPlanetEffectKind.Missile)
                    {
                        yield return Wait(.23f);phase="visual-contact-API";
                        var missile=player.GetComponentsInChildren<AstralPlanetEffect>().FirstOrDefault(e=>e.Token==token);
                        if(missile) missile.Resolve(target.CombatCenter,true);
                        yield return Wait(.8f);
                    }
                    else { yield return Wait(Mathf.Min(.3f,duration*.5f));yield return Wait(duration+.3f); }
                    phase="expired";yield return Wait(.25f);yield return EndRecord(recorder);
                    foreach(var effect in player.GetComponentsInChildren<AstralPlanetEffect>()) Destroy(effect.gameObject);ClearEnemies();
                }
                phase="inactive";recorder=Record("VFX-owner-states-presentation-"+suffix,()=>phase);yield return Wait(.2f);
                phase="replicated-state-API";player.VenusAuraActive.Value=true;player.MercuryMoveBonus.Value=.15f;
                Vector3 began=player.transform.position;double at=Time.realtimeSinceStartupAsDouble;
                while(Time.realtimeSinceStartupAsDouble-at<2)
                { float t=(float)(Time.realtimeSinceStartupAsDouble-at);Position(player.gameObject,SectorWorld.Instance.SurfacePoint(began+Vector3.right*Mathf.Sin(t*1.5f)*1.3f,.05f));yield return null; }
                player.VenusAuraActive.Value=false;player.MercuryMoveBonus.Value=0;phase="inactive";yield return Wait(.5f);yield return EndRecord(recorder);Position(player.gameObject,began);
                foreach(var form in new[]{WeaponForm.Twin,WeaponForm.Emitter,WeaponForm.Aegis})
                {
                    ClearEnemies();var target=EvidenceTarget(player.transform.position+Vector3.forward*2);
                    player.Form.Value=form;player.Evolution.Value=1;player.Recover(1);phase="before";
                    recorder=Record("VFX-"+form+"-actual-attack-"+suffix,()=>phase);yield return Wait(.25f);
                    phase="accepted-server-attack";Call(player,"AttackServerRpc",Vector3.forward,false);yield return Wait(1.3f);yield return EndRecord(recorder);ClearEnemies();
                }
            }
            player.VenusAuraActive.Value=false;player.MercuryMoveBonus.Value=0;session.SetReducedEffects(false);
        }
        IEnumerator WeaponMotion()
        {
            yield return MotionScene();driveHammer=true;
            try
            {
                foreach(bool reduced in new[]{false,true})
                {
                    session.SetReducedEffects(reduced);string suffix=reduced ? "reduced" : "full";
                    ClearEnemies();EvidenceTarget(player.transform.position+Vector3.forward*2);
                    Check(player.TryAdminEquipHammer(HammerBranch.Universal,out _),"capture equips ordinary hammer");player.Recover(1);
                    var ordinary=Record("Weapon-two-strike-combo-actual-"+suffix,()=>player.Hammer.Value.Action+"-combo-"+player.Hammer.Value.Combo);
                    for(int attack=0;attack<2;attack++)
                    {
                        Check(player.TryBeginHammer(false,Vector3.forward),"capture accepted ordinary strike "+attack);
                        yield return Until(()=>player.Hammer.Value.Action==HammerAction.Idle,4);
                    }
                    yield return Wait(.3f);yield return EndRecord(ordinary);
                    foreach(var branch in new[]{HammerBranch.Universal,HammerBranch.ChargedThrow,HammerBranch.Axe})
                    {
                        ClearEnemies();EvidenceTarget(player.transform.position+Vector3.forward*(branch==HammerBranch.ChargedThrow ? 4 : 2));
                        Check(player.TryAdminEquipHammer(branch,out _),"capture equips real branch: "+branch);player.Recover(1);
                        var recorder=Record("Weapon-"+branch+"-actual-special-"+suffix,()=>player.Hammer.Value.Action.ToString());yield return Wait(.2f);
                        holdHammer=true;Check(player.TryBeginHammer(true,Vector3.forward),"capture starts accepted charge: "+branch);
                        yield return Until(()=>player.HammerReady,3);yield return Wait(.15f);holdHammer=false;
                        Check(player.TryReleaseHammer(true,Vector3.forward),"capture releases accepted special: "+branch);
                        yield return Until(()=>player.Hammer.Value.Action==HammerAction.Idle,6);yield return Wait(.8f);yield return EndRecord(recorder);
                    }
                    ClearEnemies();EvidenceTarget(player.transform.position+Vector3.forward*2);
                    Check(player.TryAdminEquipHammer(HammerBranch.Universal,out _),"capture equips real plunge branch");player.Recover(1);
                    var plunge=Record("Weapon-plunge-actual-jump-"+suffix,()=>player.Hammer.Value.Action+"-grounded-"+player.Motor.Grounded);
                    holdHammer=true;Check(player.TryBeginHammer(true,Vector3.forward),"capture charges before real motor jump");yield return Until(()=>player.HammerReady,3);
                    float floorY=player.transform.position.y;jumpFrame=holdJump=true;
                    yield return Until(()=>!player.Motor.Grounded && player.transform.position.y>floorY+.6f,2);
                    holdHammer=holdJump=false;Check(player.TryReleaseHammer(true,Vector3.forward) && player.Hammer.Value.Action==HammerAction.Falling,"capture executes real airborne RMB plunge");
                    yield return Until(()=>player.Hammer.Value.Action==HammerAction.Idle,5);yield return Wait(.8f);yield return EndRecord(plunge);
                    ClearEnemies();
                    foreach(var offset in new[]{new Vector3(.5f,0,2.7f),new Vector3(2,0,4),new Vector3(-1,0,5),new Vector3(-2,0,3),new Vector3(0,0,6.5f)}) EvidenceTarget(player.transform.position+offset);
                    Check(player.TryAdminEquipHammerMastery(HammerMastery.Ricochet,out _),"capture equips real ricochet branch");player.Recover(1);
                    int flightHits=player.HammerFlightHits,maxBounces=0;
                    var ricochet=Record("Weapon-four-ricochets-actual-"+suffix,()=>{ maxBounces=Math.Max(maxBounces,player.Hammer.Value.Ricochets);return player.Hammer.Value.Action+"-bounces-"+maxBounces; });
                    holdHammer=true;Check(player.TryBeginHammer(true,Vector3.forward),"capture charges real ricochet");yield return Until(()=>player.HammerReady,3);holdHammer=false;
                    Check(player.TryReleaseHammer(true,Vector3.forward),"capture releases real ricochet");yield return Until(()=>player.Hammer.Value.Action==HammerAction.Idle,6);
                    Check(maxBounces==4 && player.HammerFlightHits-flightHits==5,"capture recorded four extra unique ricochets");yield return Wait(.5f);yield return EndRecord(ricochet);
                    ClearEnemies();EvidenceTarget(player.transform.position+Vector3.forward*4);
                    Check(player.TryAdminEquipHammerMastery(HammerMastery.Airburst,out _),"capture equips real explosive branch");player.Recover(1);
                    var burst=Record("Weapon-airburst-actual-"+suffix,()=>player.Hammer.Value.Action+"-"+player.Hammer.Value.Exploded);
                    holdHammer=true;player.TryBeginHammer(true,Vector3.forward);yield return Until(()=>player.HammerReady,3);holdHammer=false;player.TryReleaseHammer(true,Vector3.forward);
                    yield return Until(()=>player.HammerInFlight,3);yield return Wait(.13f);Check(player.TryHammerAirburst(),"capture triggers accepted explosion");yield return Until(()=>player.Hammer.Value.Action==HammerAction.Idle,5);yield return Wait(.8f);yield return EndRecord(burst);
                    ClearEnemies();EvidenceTarget(player.transform.position+Vector3.forward*2);
                    Check(player.TryAdminEquipHammerMastery(HammerMastery.Spin,out _),"capture equips real spinning branch");player.Recover(1);
                    var spin=Record("Weapon-spin-actual-"+suffix,()=>player.Hammer.Value.Action.ToString());holdHammer=true;player.TryBeginHammer(true,Vector3.forward);
                    yield return Until(()=>player.HammerSpin,3);yield return Wait(1.2f);holdHammer=false;player.TryReleaseHammer(true,Vector3.forward);yield return Wait(.8f);yield return EndRecord(spin);
                }
            }
            finally { driveHammer=holdHammer=jumpFrame=holdJump=false;player.CancelHammerCombat();ClearEnemies();session.SetReducedEffects(oldReduced); }
        }
    }
}
#endif
