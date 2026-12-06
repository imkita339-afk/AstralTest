#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.IO;
using System.Linq;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    public sealed partial class GravihammerVerification
    {
        void ReadyFile(string name) => File.WriteAllText(Path.Combine(output,name+".ready"),"ready");
        bool IsReady(string name) => File.Exists(Path.Combine(output,name+".ready"));

        IEnumerator VibrationSession()
        {
            Debug.developerConsoleVisible=false;Screen.SetResolution(1440,900,FullScreenMode.Windowed);
            bool host=mode=="host";
            session=AstralSession.Instance;session.Port=7891;session.RequestedSeed=71334;session.ForcedBiome=0;
            if(!host) { yield return Until(()=>IsReady("listening"),90);session.Address="127.0.0.1:7891"; }
            int attempts=session.Attempts;session.StartSession(host);PlayerPrefs.SetInt("Astral.Attempts",attempts);
            if(host) ReadyFile("listening");
            yield return Until(()=>AstralPlayer.Local && RunDirector.Instance && RunDirector.Instance.Phase.Value==RunPhase.Sanctuary);
            player=AstralPlayer.Local;hud=session.GetComponent<AstralHUD>();
            player.ChooseStartingWeapon(WeaponForm.Heavy);
            yield return Until(()=>player.Form.Value==WeaponForm.Heavy && player.Evolution.Value==1);
            var run=RunDirector.Instance;
            if(host)
            {
                yield return Until(()=>RunDirector.Players.Length==2 && RunDirector.Players.All(p=>p.Evolution.Value==1));
                run.ClearedRooms.Value|=1<<SectorWorld.Instance.Layout.End;run.Sector.Value=2;
            }
            yield return Until(()=>run.FloorCleared && run.Sector.Value==2);
            player.ChooseHammerBranch(HammerBranch.Vibration);
            yield return Until(()=>player.Evolution.Value==2 && player.HasVibrationHammer);
            player.ChooseHammerMastery(HammerMastery.Irritation);yield return Wait(.18f);
            Check(player.Evolution.Value==2,"third tier waits for the next cleared floor");
            ReadyFile(mode+"-tier2");
            if(host) { yield return Until(()=>IsReady("client-tier2"));run.Sector.Value=3; }
            yield return Until(()=>run.Sector.Value==3);
            player.ChooseHammerMastery(HammerMastery.Spin);yield return Wait(.15f);
            Check(player.Evolution.Value==2,"a mastery from the axe is rejected");
            player.ChooseHammerMastery(HammerMastery.Irritation);
            yield return Until(()=>player.Evolution.Value==3 && player.HammerTechnique.Value==HammerMastery.Irritation);
            Check(player.HammerBranchName=="Раздражение","regular evolution reaches Irritation");
            if(!host) { yield return VibrationClient();yield break; }

            var peer=RunDirector.Players.Single(p=>p!=player);
            yield return Until(()=>peer.HammerTechnique.Value==HammerMastery.Irritation);
            player.TryAdminEquipHammer(HammerBranch.Vibration,out _);player.ChooseHammerMastery(HammerMastery.Carapace);
            Check(player.HammerTechnique.Value==HammerMastery.Carapace,"regular evolution reaches Carapace");
            hud.SetAdminOpen(true);
            typeof(AstralHUD).GetField("adminTab",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).SetValue(hud,1);
            yield return Capture("Admin-vibration-tree");hud.SetAdminOpen(false);
            Check(player.TryAdminHammerTargets(false,out _),"three live training bodies");
            origin=player.transform.position;SingleTarget(4.5f);
            var targets=Targets;var primary=targets[0];var nearby=targets[1];var distant=targets[2];
            Position(nearby.gameObject,Ground(origin+Vector3.forward*7.7f));
            Position(distant.gameObject,Ground(origin+Vector3.forward*10.8f));
            player.TryAdminEquipHammer(HammerBranch.Vibration,out _);
            float hit=player.HammerOrdinaryDamage,echo=hit*player.HammerSpec.VibrationDamageShare;
            yield return VibrationLight();
            Same(1000-primary.Health.Value,hit,"II direct hit");
            Same(1000-nearby.Health.Value,echo,"II shockwave reaches a body outside the attack sector");
            Same(distant.Health.Value,1000,"the wave does not propagate through another body");
            var wall=GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.name="Vibration review obstruction";
            wall.transform.position=Ground(origin+Vector3.forward*6.1f)+Vector3.up*1.5f;
            wall.transform.localScale=new Vector3(4,4,.2f);Physics.SyncTransforms();
            float blocked=nearby.Health.Value;yield return VibrationLight();
            Same(nearby.Health.Value,blocked,"solid cover blocks the wave from the direct target");
            Destroy(wall);yield return null;
            player.TryAdminEquipHammerMastery(HammerMastery.Irritation,out _);
            for(int count=1;count<=6;count++)
            {
                float adjacent=nearby.Health.Value;yield return VibrationLight();
                Same(adjacent-nearby.Health.Value,echo,"Irritation inherits the wave "+count);
                Check(player.IrritationStacks(primary.NetworkObjectId)==Math.Min(5,count) && player.IrritationStacks(nearby.NetworkObjectId)==0,
                    "direct charges only, capped at five, swing "+count);
            }
            yield return Capture("Irritation-five");
            peer.TeleportOwnerClientRpc(origin+Vector3.left*.8f+Vector3.up*.12f);
            ReadyFile("peer-hit");yield return Until(()=>IsReady("peer-charged"));
            Check(peer.IrritationStacks(primary.NetworkObjectId)==1 && player.IrritationStacks(primary.NetworkObjectId)==5,"each attacker owns separate charges");
            player.TeleportOwnerClientRpc(origin);player.TryAdminHammerResources(out _);yield return Wait(.2f);
            float before=primary.Health.Value;
            Check(player.TryBeginHammer(true,Vector3.forward),"start charged attack");yield return Until(()=>player.HammerReady);
            Check(player.TryReleaseHammer(true,Vector3.forward),"release charged attack");yield return Idle();
            Same(before-primary.Health.Value,player.HammerSpecialDamage+5*hit*player.HammerSpec.IrritationDamagePerStack,"special detonates all five charges once");
            Check(player.IrritationMarks.Count==0 && peer.IrritationStacks(primary.NetworkObjectId)==1,"detonation consumes only the attacking player's charges");
            ReadyFile("detonated");

            Arrange(4);Position(distant.gameObject,Ground(origin+Vector3.right*15));
            yield return VibrationLight();
            Check(player.IrritationStacks(primary.NetworkObjectId)==1 && player.IrritationStacks(nearby.NetworkObjectId)==1,
                "one broad direct swing marks both enemies individually");
            Position(nearby.gameObject,Ground(origin+Vector3.right*12));
            player.TryAdminHammerResources(out _);
            Check(player.TryBeginHammer(true,Vector3.forward),"charge falling attack");
            yield return Until(()=>player.HammerReady);
            Position(player.gameObject,origin+Vector3.up*4);player.Motor.ResetMotion();before=primary.Health.Value;
            Check(player.TryReleaseHammer(true,Vector3.forward) && player.Hammer.Value.Action==HammerAction.Falling,"charged airborne release starts the plunge");
            yield return Idle();
            Same(before-primary.Health.Value,CombatDamage.FallingHammer.Evaluate(player.HammerStats)+hit*player.HammerSpec.IrritationDamagePerStack,
                "landing on a marked enemy detonates its charge");
            Check(player.IrritationStacks(primary.NetworkObjectId)==0 && player.IrritationStacks(nearby.NetworkObjectId)==1,
                "an enemy outside the landing area keeps its charge");
            player.TryAdminEquipHammerMastery(HammerMastery.Carapace,out _);SingleTarget(4);
            Check(player.IrritationMarks.Count==0,"switching mastery clears remaining marks");
            primary.Boss.Value=true;player.AdminInvulnerable.Value=false;
            Check(player.TryBeginHammer(false,Vector3.forward),"Carapace swings at a lone boss");
            yield return Until(()=>player.CarapaceActive);
            Same(player.Carapace.Value.Health,player.HammerSpec.CarapaceBase,"lone boss grants the base shield");
            float life=player.Health.Value;player.ReceiveDamage(7);
            Same(player.Health.Value,life,"shield absorbs incoming damage before HP");
            Same(player.Carapace.Value.Health,player.HammerSpec.CarapaceBase-7,"absorbed damage is spent");
            yield return Idle();yield return VibrationLight();
            Same(player.Carapace.Value.Health,player.HammerSpec.CarapaceBase,"next direct hit refreshes a partially used shield");
            primary.Boss.Value=false;
            Arrange(4);float crowdBefore=targets.Sum(e=>e.Health.Value);
            yield return VibrationLight();
            Same(crowdBefore-targets.Sum(e=>e.Health.Value),3*(hit+echo),"overlapping waves hit each neighbour once per swing");
            Same(player.Carapace.Value.Health,player.HammerSpec.CarapaceBase+2*player.HammerSpec.CarapacePerEnemy,"crowd shield counts three distinct enemies");
            yield return Capture("Carapace-shield");
            var expiry=player.Carapace.Value.Until;Check(player.TryBeginHammer(false,Vector3.back),"swing away from all targets");
            yield return Until(()=>player.Carapace.Value.Health==0);
            Check(player.CombatTime>=expiry,"missing does not refresh the expiring shield");yield return Idle();
            yield return VibrationLight();float capacity=player.Carapace.Value.Health;
            player.ReceiveDamage(capacity+5);Same(player.Health.Value,life-5,"a broken shield passes excess damage to HP");
            yield return VibrationLight();player.CancelFloorEffects();
            Check(!player.CarapaceActive && player.Carapace.Value.Health==0,"floor change clears Carapace");
            yield return Until(()=>IsReady("peer-finished"));ReadyFile("host-finished");yield return Wait(.5f);
        }

        IEnumerator VibrationLight()
        {
            player.TeleportOwnerClientRpc(origin);yield return Wait(.12f);
            Check(player.TryBeginHammer(false,Vector3.forward),"ordinary input accepted");
            yield return Idle();
        }
        IEnumerator VibrationClient()
        {
            yield return Until(()=>IsReady("peer-hit"),90);
            var target=Targets[0];yield return Wait(.4f);
            Vector3 aim=(target.CombatCenter-player.transform.position-Vector3.up*.92f).normalized;
            player.HandleHammerButtons(true,false,false,false,aim);
            yield return Until(()=>player.IrritationStacks(target.NetworkObjectId)==1);
            Check(player.IrritationMarks.Count==1,"remote hit replicates its own stack");
            ReadyFile("peer-charged");
            var host=RunDirector.Players.Single(p=>p!=player);
            float opacity=PlanetVfxStyle.Opacity(host);
            if(opacity>.01f)
            {
                ParticleSystem fracture=null;
                yield return Until(()=>
                {
                    if(!fracture) fracture=GameObject.Find("Hammer / Fracture")?.GetComponent<ParticleSystem>();
                    return fracture && fracture.particleCount>0;
                });
                var particles=new ParticleSystem.Particle[1];
                Check(fracture.GetParticles(particles)>0 && Mathf.Abs(particles[0].startColor.a/255f-opacity*(PlanetVfxStyle.Reduced ? .7f : 1))<.01f,
                    "the remote detonation uses friendly effect opacity");
            }
            yield return Until(()=>IsReady("detonated"));
            Check(player.IrritationStacks(target.NetworkObjectId)==1,"host detonation leaves the client's stack intact");
            yield return Until(()=>host.CarapaceActive);
            Check(host.Carapace.Value.Health>0,"remote shield is visible to teammates");
            ReadyFile("peer-finished");yield return Until(()=>IsReady("host-finished"),50);
        }
    }
}
#endif
