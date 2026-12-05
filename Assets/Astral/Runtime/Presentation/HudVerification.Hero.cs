#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.IO;
using System.Linq;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    internal sealed partial class HudVerification
    {
        bool heroReview,driveHero,heroRunning,requestDash;
        Vector3 heroHeading;

        IEnumerator ReviewHero()
        {
            // The observer inspects the very same network object through its replicated field.
            yield return WaitForHero(()=>RunDirector.Players.Count()==2,"both players spawned");
            var actor=RunDirector.Players.Single(p=>p.IsOwnedByServer);
            var companion=RunDirector.Players.Single(p=>p!=actor);
            var companionFeet=companion.GetComponentInChildren<ProceduralFootIK>();
            // Sample the join before waiting for motion or a network correction.
            float clearance=GroundClearance(companionFeet);
            Check(Mathf.Abs(clearance)<=.08f,$"Joining hero spawns on the floor ({clearance:F3} m)");
            var visual=actor.GetComponentInChildren<NebulaHeroVisual>();
            var feet=visual.GetComponent<ProceduralFootIK>();
            var root=visual.transform.Find("Nebula silhouette");
            var dust=root.Find("Nebula head/Stellar dust").GetComponent<ParticleSystem>();
            var orbit=root.Find("Active planet orbit").GetComponent<Renderer>();
            var stream=root.Find("Nebula stream 2");
            var eye=root.Find("Nebula head/White eye 0");
            var gameCamera=Camera.main;
            Vector3 runStart=actor.transform.position;
            var catalog=AstralSession.Instance.Catalog;
            if(!client)
            {
                Check(actor==player && actor.CanUseAdminPanel,"the host owns the reviewed hero");
                int index=Array.FindIndex(catalog.Stars,s=>s && s.Spec.Id=="lumen_1");
                Check(actor.TryAdminGiveStar(index,36,-1,out _),"36 Lux +1 stars entered storage through the host inventory");
                // The weapon picker covers the hero at the start of a run: take the sword and keep it out of the frame.
                if(actor.CanChooseWeaponAtStart) actor.ChooseStartingWeapon(WeaponForm.Sword);
                yield return WaitForHero(()=>!actor.CanChooseWeaponAtStart,"starting weapon chosen");
                heroHeading=Quaternion.AngleAxis(138,Vector3.up)*Camera.main.GetComponent<OrbitCamera>().Forward;
                actor.transform.rotation=Quaternion.LookRotation(heroHeading);
                actor.enabled=false;driveHero=true;
            }
            else Check(actor!=player && !actor.IsOwner,"the second process observes the remote hero");

            int restDust=-1;
            foreach(string state in new[]{"Idle-empty","Idle-packed","Run-packed","Run-empty"})
            {
                bool packed=state.EndsWith("packed",StringComparison.Ordinal);
                bool running=state.StartsWith("Run",StringComparison.Ordinal);
                string captured=Path.Combine(shared,state+".host"),observed=Path.Combine(shared,state+".client");
                if(!client)
                {
                    if(state=="Idle-packed" || state=="Run-empty")
                    {
                        var stars=actor.Inventory.ToArray();
                        float diameter=stars[0].Radius*2;
                        for(int i=0;i<stars.Length;i++)
                            actor.MoveItem(stars[i].InstanceId,(i%6-2.5f)*diameter,(i/6-2.5f)*diameter,packed);
                    }
                    if(running) actor.TeleportOwnerClientRpc(runStart);
                    heroRunning=running;
                    yield return new WaitForSeconds(running ? .48f : .22f);
                }
                else yield return WaitForHero(()=>File.Exists(captured),state+" host capture");

                bool InPose()
                {
                    Vector3 velocity=feet.Velocity;
                    float planarSpeedSquared=velocity.x*velocity.x+velocity.z*velocity.z;
                    return feet.Supported && (running ? planarSpeedSquared>4 : planarSpeedSquared<.01f);
                }
                yield return WaitForHero(()=>actor.Inventory.Count==36 && (packed ? actor.Build.Fill>.5f : actor.Build.Fill==0)
                    && stream.gameObject.activeSelf==running && InPose(),state+" field and grounded motion");
                Check(actor.Build[AttributeKind.Lux]==(packed ? 72 : 0) && (actor.Build.Links.Count>0)==packed,state+" power and contacts follow the real field");
                Check(root.localScale==Vector3.one*visual.Appearance.Scale && !orbit.enabled,state+" hero scale and planet cue");
                if(restDust<0) restDust=dust.particleCount;
                Check(restDust>0 && dust.particleCount==restDust,state+" constant stellar dust count "+restDust);
                clearance=GroundClearance(companionFeet);
                Check(companionFeet.Supported && Mathf.Abs(clearance)<=.08f,
                    $"{state} joining hero stands on the floor ({clearance:F3} m)");
                Debug.Log($"HERO FIELD {state} id={actor.NetworkObjectId} fill={actor.Build.Fill:F4} links={actor.Build.Links.Count} scale={root.localScale.x:F3} grounded={feet.Supported} velocity={feet.Velocity}");
                if(client) File.WriteAllText(observed,"ok");
                else
                {
                    if(state=="Idle-packed") runStart=actor.transform.position;
                    // Capture the same run-up from normal follow distance, between blinks.
                    yield return Capture(state+".png",()=>InPose() && eye.localScale.y>.21f &&
                        Vector3.Distance(gameCamera.transform.position,visual.transform.position)>4.8f);
                    File.WriteAllText(captured,"ok");
                    yield return WaitForHero(()=>File.Exists(observed),state+" remote confirmation");
                }
            }
            heroRunning=false;
            string dashReady=Path.Combine(shared,"StandingDash.ready");
            string dashSeen=Path.Combine(shared,"StandingDash.seen");
            yield return WaitForHero(()=>feet.Supported && feet.Velocity.sqrMagnitude<.04f && !stream.gameObject.activeSelf,"rest before the standing dash");
            var renderedFrame=new WaitForEndOfFrame();
            if(client)
            {
                File.WriteAllText(dashReady,"ready");
                float deadline=Time.realtimeSinceStartup+15;
                while(Get<float>(visual,"dashBlend")<=.1f && Time.realtimeSinceStartup<deadline) yield return renderedFrame;
                Check(Get<float>(visual,"dashBlend")>.1f,"Observer sees the standing dash pose");
                File.WriteAllText(dashSeen,"ok");
            }
            else
            {
                yield return WaitForHero(()=>File.Exists(dashReady),"observer ready for the standing dash");
                // Dash back down the stretch both players just saw the host run through.
                actor.transform.rotation=Quaternion.LookRotation(-heroHeading);
                requestDash=true;
                float peak=0;
                int dashFrames=0;
                do
                {
                    yield return renderedFrame;
                    if(actor.Motor.Dashing)
                    {
                        dashFrames++;
                        peak=Mathf.Max(peak,Get<float>(visual,"dashBlend"));
                    }
                } while(requestDash || actor.Motor.Dashing);
                Check(peak>.1f,$"Standing dash enters its pose while the motor is dashing ({dashFrames} frames, blend {peak:F2})");
                yield return WaitForHero(()=>File.Exists(dashSeen),"observer saw the standing dash");
                player.enabled=true;
            }
            driveHero=false;
            Finish();
        }

        static float GroundClearance(ProceduralFootIK feet)
        {
            const float lift=.25f;
            Vector3 from=feet.Root.position+Vector3.up*lift;
            return Physics.Raycast(from,Vector3.down,out var hit,3,feet.Profile.GroundMask,QueryTriggerInteraction.Ignore)
                ? hit.distance-lift : float.PositiveInfinity;
        }

        void DriveHero()
        {
            var catalog=AstralSession.Instance.Catalog;
            player.Motor.Tick(new MotorInput{Move=heroRunning ? heroHeading : Vector3.zero,Sprint=heroRunning,DashPressed=requestDash},
                catalog.MoveSpeed,catalog.SprintMultiplier,catalog.JumpHeight,catalog.DashSpeed,catalog.DashCooldown,Time.deltaTime);
            requestDash=false;
        }

        IEnumerator WaitForHero(Func<bool> ready,string label)
        {
            float deadline=Time.realtimeSinceStartup+40;
            while(!ready())
            {
                if(Time.realtimeSinceStartup>=deadline) Check(false,"Hero review timed out waiting for "+label);
                yield return null;
            }
        }
    }
}
#endif
