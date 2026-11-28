#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Astral
{
    public sealed partial class GravihammerVerification
    {
        IEnumerator MotionSession()
        {
            Debug.developerConsoleVisible=false;Screen.SetResolution(960,600,FullScreenMode.Windowed);
            session=AstralSession.Instance;hud=session.GetComponent<AstralHUD>();
            int attempts=session.Attempts;bool host=mode=="host";
            string portFile=Path.Combine(output,"port.txt");
            session.Port=7918;session.RequestedSeed=71334;session.ForcedBiome=0;
            if(!host)
            {
                yield return Until(()=>File.Exists(portFile),90);
                session.Address="127.0.0.1:"+File.ReadAllText(portFile);
            }
            session.StartSession(host);PlayerPrefs.SetInt("Astral.Attempts",attempts);
            yield return Until(()=>AstralPlayer.Local && RunDirector.Instance && RunDirector.Instance.IsSpawned);
            player=AstralPlayer.Local;hud.SetAdminOpen(false);
            if(host) File.WriteAllText(portFile,session.Port.ToString());
            yield return Until(()=>RunDirector.Players.Length==2,60);
            var subject=RunDirector.Players.Single(p=>p.OwnerClientId==Unity.Netcode.NetworkManager.ServerClientId);
            Check(subject.IsOwner==host && session.Manager.IsHost==host,"observing the host's equipped weapon from "+mode);
            var witness=gameObject.AddComponent<HammerMotionWitness>();witness.Player=subject;witness.Output=output;witness.Role=mode;
            var trace=gameObject.AddComponent<HammerContactTrace>();trace.Player=subject;
            if(host)
            {
                yield return Until(()=>RunDirector.Instance.Phase.Value==RunPhase.Sanctuary);
                Check(player.TryAdminHammerTargets(false,out _),"training targets spawned through the F1 game entry");
                origin=player.transform.position;SingleTarget();
                var spectator=RunDirector.Players.Single(p=>p!=player);
                spectator.TeleportOwnerClientRpc(Ground(origin+new Vector3(-1.8f,0,-1.8f)));
                yield return Until(()=>File.Exists(Path.Combine(output,"watching.txt")),15);
                yield return Until(()=>!AstralHUD.CapturesInput);
                Check(player.TryAdminEquipHammer(HammerBranch.Universal,out _),"equipped the base hammer");
                int impacts=player.HammerImpacts;var target=Targets[0];float hp=target.Health.Value,distantHp=hp;bool extended=false;
                while(player.HammerImpacts<impacts+4)
                {
                    if(!extended && player.HammerImpacts==impacts+2)
                    {
                        Position(target.gameObject,Ground(origin+Vector3.forward*3.05f));extended=true;distantHp=target.Health.Value;
                    }
                    player.HandleHammerButtons(true,false,false,false,Vector3.forward);yield return null;
                }
                player.HandleHammerButtons(false,false,false,false,Vector3.forward);yield return Idle();
                Check(player.HammerImpacts==impacts+4 && Targets[0].Health.Value<hp,"held primary resolves four attacks against a target");
                Check(extended && target.Health.Value<distantHp,"held primary reaches the repositioned target");
                yield return MotionCharge(HammerBranch.Universal);
                player.HandleHammerButtons(false,false,false,true,Vector3.forward);yield return Idle();
                yield return MotionCharge(HammerBranch.Universal);
                float floor=player.transform.position.y;
                var catalog=session.Catalog;
                player.Motor.Tick(new MotorInput{JumpPressed=true,JumpHeld=true},catalog.MoveSpeed,catalog.SprintMultiplier,catalog.JumpHeight,catalog.DashSpeed,catalog.DashCooldown,Time.deltaTime);
                yield return Until(()=>player.transform.position.y>floor+.4f,2);
                player.HandleHammerButtons(false,false,false,true,Vector3.forward);yield return Idle();
                SingleTarget(4);yield return MotionCharge(HammerBranch.ChargedThrow);
                player.HandleHammerButtons(false,false,false,true,Vector3.forward);yield return Idle();
                yield return MotionCharge(HammerBranch.ChargedThrow,HammerMastery.Airburst);
                player.HandleHammerButtons(false,false,false,true,Vector3.forward);
                yield return Until(()=>player.HammerInFlight,3);yield return Wait(.21f);
                player.HandleHammerButtons(false,true,true,false,Vector3.forward);yield return Until(()=>player.Hammer.Value.Exploded,3);yield return Idle();
                Arrange(4);yield return MotionCharge(HammerBranch.ChargedThrow,HammerMastery.Ricochet);
                player.HandleHammerButtons(false,false,false,true,Vector3.forward);yield return Idle();
                SingleTarget();Check(player.TryAdminEquipHammer(HammerBranch.Axe,out _),"equipped the axe for ordinary attacks");
                impacts=player.HammerImpacts;hp=target.Health.Value;
                while(player.HammerImpacts<impacts+2) { player.HandleHammerButtons(true,false,false,false,Vector3.forward);yield return null; }
                player.HandleHammerButtons(false,false,false,false,Vector3.forward);yield return Idle();
                Check(player.HammerImpacts==impacts+2 && target.Health.Value<hp,"held axe primary resolves two attacks against a target");
                yield return MotionCharge(HammerBranch.Axe);
                player.HandleHammerButtons(false,false,false,true,Vector3.forward);yield return Idle();
                yield return MotionCharge(HammerBranch.Axe,HammerMastery.Spin);
                yield return Hold(.96f);Check(player.HammerSpin,"held special sustains spin");
                player.HandleHammerButtons(false,false,false,true,Vector3.forward);yield return Wait(.35f);
                Check(!player.HammerBusy,"released spin returns control");File.WriteAllText(Path.Combine(output,"finished.txt"),"done");
            }
            else
            {
                File.WriteAllText(Path.Combine(output,"watching.txt"),"ready");
                yield return Until(()=>File.Exists(Path.Combine(output,"finished.txt")),125);
            }
            yield return Wait(.25f);trace.Save(Path.Combine(output,mode+"-contact.csv"));
            Check(witness.Combos.SequenceEqual(new[]{0,1,0,1}),"rendered four alternating ordinary attacks");
            Check(witness.AxeCombos.SequenceEqual(new[]{0,1}) && witness.AxeEdges.SetEquals(new[]{0,1}),"rendered both alternating axe edges and their ribbons");
            Check(witness.AxeReachSamples>0 && witness.AxeReach<1.9f,"axe torso follows its grip, maximum planar reach at contact "+witness.AxeReach.ToString("F3")+" at unit scale");
            Check(trace.ContactSamples.All(n=>n>0) && trace.CorrectOrder && trace.MinimumAlignment>.93f,"both striking faces follow measured motion, minimum dot "+trace.MinimumAlignment.ToString("F3"));
            Check(witness.GripSamples>0 && witness.GripError<.002f,"both floating hands track their grip anchors");
            Check(witness.GroundSamples>0 && witness.PlungeSamples>0 && witness.GroundError<.025f,"ground and landing faces plant at the confirmed point, "+witness.GroundSamples+"/"+witness.PlungeSamples+" frames, maximum error "+witness.GroundError.ToString("F4")+" m");
            Check(witness.FlightSamples>0 && witness.FlightError<.025f,"midpoint of the two wing tips follows the swept projectile");
            Check(witness.StrokeSamples>0 && witness.StrokeError<.03f,"ribbon starts at the rendered striking surface");
            foreach(string label in new[]{"reach","ready","ground","plunge","outbound","return","burst","ricochet","sweep","spin"})
                Check(witness.Seen.Contains(label),"observed "+label);
            if(host)
            {
                yield return Until(()=>File.Exists(Path.Combine(output,"observer-done.txt")),15);
                player.TryAdminEquipHammer(HammerBranch.Universal,out _);
                Check(player.TryAdminEndHammerTest(out _),"left training before entering the floor encounter");
            }
            else File.WriteAllText(Path.Combine(output,"observer-done.txt"),"done");
            yield return FloorEncounter(host,witness);
        }

        IEnumerator FloorEncounter(bool host,HammerMotionWitness witness)
        {
            var run=RunDirector.Instance;var world=SectorWorld.Instance;
            if(host)
            {
                int room=Enumerable.Range(1,world.Layout.Rooms.Count-1).First(i=>world.Layout.Rooms[i].Kind==Astral.Core.RoomKind.Combat);
                Position(player.gameObject,world.FindOpenPoint(room,world.Position(room)+Vector3.back*3,.6f));player.Motor.ResetMotion();
            }
            yield return Until(()=>!run.AdminTraining.Value && run.ActiveEncounters.Value!=0 && Targets.Any(e=>!e.TrainingTarget.Value && e.Health.Value>0),15);
            var pack=Targets.Where(e=>!e.TrainingTarget.Value && e.Health.Value>0).ToArray();
            float[] hp=pack.Select(e=>e.Health.Value).ToArray();
            bool Hit() => Enumerable.Range(0,pack.Length).Any(i=>!pack[i] || !pack[i].IsSpawned || pack[i].Health.Value<hp[i]);
            string watching=Path.Combine(output,"encounter-watching.txt"),done=Path.Combine(output,"encounter-seen.txt");
            if(host)
            {
                yield return Until(()=>File.Exists(watching),15);
                var catalog=session.Catalog;double deadline=player.CombatTime+16;
                while(!Hit() && player.CombatTime<deadline && player.Health.Value>0)
                {
                    var nearest=pack.OrderBy(e=>(e.CombatCenter-player.transform.position).sqrMagnitude).First();
                    Vector3 direction=nearest.CombatCenter-player.transform.position;direction.y=0;
                    if(direction.magnitude>1.9f)
                        player.Motor.Tick(new MotorInput{Move=direction.normalized},catalog.MoveSpeed,catalog.SprintMultiplier,catalog.JumpHeight,catalog.DashSpeed,catalog.DashCooldown,Time.deltaTime);
                    player.HandleHammerButtons(direction.magnitude<3,false,false,false,direction.normalized);
                    yield return null;
                }
                player.HandleHammerButtons(false,false,false,false,Vector3.forward);
            }
            else { File.WriteAllText(watching,"ready");yield return Until(Hit,20); }
            Check(Hit() && witness.Combos.Count>4,"ordinary attack damages a live enemy spawned by the floor encounter on "+mode);
            witness.Shot("encounter");yield return Wait(.55f);
            if(host) { yield return Until(()=>File.Exists(done),15);yield return Wait(.25f); }
            else File.WriteAllText(done,"done");
        }

        IEnumerator MotionCharge(HammerBranch branch,HammerMastery mastery=HammerMastery.None)
        {
            Check(player.TryAdminEquipHammer(branch,out _),"equipped "+branch);
            if(mastery!=HammerMastery.None) Check(player.TryAdminEquipHammerMastery(mastery,out _),"equipped "+mastery);
            player.TryAdminHammerResources(out _);hud.SetAdminOpen(false);
            player.HandleHammerButtons(false,true,true,false,Vector3.forward);
            yield return Hold(player.HammerSpec.FullCharge+.06f);
            Check(player.HammerReady,"owner held charge until ready");
        }
    }

    [DefaultExecutionOrder(1500)]
    sealed class HammerMotionWitness : MonoBehaviour
    {
        public AstralPlayer Player;
        public string Output,Role;
        public readonly List<int> Combos=new List<int>();
        public readonly List<int> AxeCombos=new List<int>();
        public readonly HashSet<int> AxeEdges=new HashSet<int>();
        public readonly HashSet<string> Seen=new HashSet<string>();
        public float GripError,GroundError,FlightError,StrokeError,AxeReach;
        public int GroundSamples,PlungeSamples,GripSamples,FlightSamples,StrokeSamples,AxeReachSamples;
        GravihammerVisual visual;
        Transform lead,support,core,leftWing,rightWing;
        MeshFilter ribbon;
        int sequence=-1;
        double filmStart,filmNext;
        public void Shot(string label)
        {
            if(!Seen.Add(label)) return;
            CaptureFrame(Path.Combine(Output,Role+"-"+label+".png"),false);
        }
        internal static void CaptureFrame(string path,bool movie)
        {
            var camera=Camera.main;
            var target=RenderTexture.GetTemporary(960,600,24,RenderTextureFormat.ARGB32);
            var original=camera.targetTexture;var active=RenderTexture.active;
            var image=new Texture2D(target.width,target.height,TextureFormat.RGB24,false);
            try
            {
                camera.targetTexture=target;camera.Render();RenderTexture.active=target;
                image.ReadPixels(new Rect(0,0,target.width,target.height),0,0);image.Apply();
                File.WriteAllBytes(path,movie ? image.EncodeToJPG(88) : image.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture=original;RenderTexture.active=active;
                RenderTexture.ReleaseTemporary(target);Destroy(image);
            }
        }
        void LateUpdate()
        {
            if(!Player || !Player.IsSpawned) return;
            double now=Player.CombatTime;
            if(filmStart>0 && now>=filmNext)
            {
                filmNext=now+1.0/16;
                int ms=(int)((now-filmStart)*1000);
                CaptureFrame(Path.Combine(Output,"play-"+ms.ToString("D5")+".jpg"),true);
            }
            if(!Player.HammerBusy) return;
            if(!visual) visual=Player.GetComponentInChildren<GravihammerVisual>();
            if(!visual) return;
            if(!lead)
            {
                var parts=Player.GetComponentsInChildren<Transform>();lead=parts.First(t=>t.name=="Floating hand 1");support=parts.First(t=>t.name=="Floating hand 0");
            }
            if(!core || !core.gameObject.activeInHierarchy)
            {
                core=visual.GetComponentsInChildren<Transform>().First(t=>t.name=="Core_Origin");
                leftWing=core.parent.Find("Impact_Left");rightWing=core.parent.Find("Impact_Right");
                ribbon=core.GetComponentsInChildren<MeshFilter>().First(f=>f.name=="Hammer / swept ribbon 0");
            }
            var state=Player.Hammer.Value;
            if(visual.Holding)
            {
                GripError=Mathf.Max(GripError,Mathf.Max(Vector3.Distance(visual.MainHand,lead.position),Vector3.Distance(visual.OtherHand,support.position)));GripSamples++;
            }
            if(state.Action==HammerAction.Light)
            {
                bool axe=Player.HammerIsAxe;
                if(sequence!=state.Sequence)
                {
                    (axe ? AxeCombos : Combos).Add(state.Combo);sequence=state.Sequence;
                    if(!axe && Role=="client" && Combos.Count==2) filmStart=now;
                }
                if(!axe && Combos.Count>=3 && state.Resolved && !Seen.Contains("reach") && FindFirstObjectByType<HammerReachImpulse>()) Shot("reach");
                string prefix=axe ? "axe-" : "";
                if(now<state.HitAt-.12 && now>state.HitAt-.3) Shot(prefix+"wind-"+state.Combo);
                if(now-state.HitAt>.19 && now-state.HitAt<.36) Shot(prefix+"follow-"+state.Combo);
                if(Math.Abs(now-state.HitAt)<.075 && visual.LightDrive)
                {
                    if(axe && Math.Abs(now-state.HitAt)<.05)
                    {
                        Vector3 reach=(visual.MainHand+visual.OtherHand)*.5f-visual.transform.position;
                        reach.y=0;AxeReachSamples++;AxeReach=Mathf.Max(AxeReach,reach.magnitude/visual.transform.lossyScale.y);
                    }
                    if(state.Resolved && now>=state.HitAt) Shot(prefix+"strike-"+state.Combo);
                    if(ribbon.GetComponent<Renderer>().enabled)
                    {
                        var v=ribbon.sharedMesh.vertices;
                        Vector3 head=ribbon.transform.TransformPoint((v[0]+v[1])*.5f);
                        StrokeSamples++;StrokeError=Mathf.Max(StrokeError,Vector3.Distance(head,visual.StrikingPoint));
                        if(axe) AxeEdges.Add(state.Combo);
                    }
                }
            }
            if(state.Action==HammerAction.Charge && Player.HammerReady) Shot("ready");
            if(state.Action==HammerAction.Falling && !state.Resolved) Shot("dive");
            if(state.Resolved && !Player.HammerIsAxe && (state.Action==HammerAction.Heavy || state.Action==HammerAction.Falling) && now-state.HitAt>.12 && now-state.HitAt<.25)
                Shot(state.Action==HammerAction.Falling ? "landing-dust" : "ground-wave");
            if(state.Resolved && visual.GroundPlanted && now>=state.HitAt)
            {
                bool plunge=state.Action==HammerAction.Falling;
                var wave=FindFirstObjectByType<WeaponImpactMatter>();
                if(wave)
                {
                    if(plunge) PlungeSamples++;else GroundSamples++;
                    GroundError=Mathf.Max(GroundError,Vector3.Distance(wave.transform.position,visual.StrikingPoint),
                        Vector3.Distance(state.GroundContact,visual.StrikingPoint));
                    Shot(plunge ? "plunge" : "ground");
                }
            }
            if(!visual.Holding && state.Action==HammerAction.Throw)
            {
                FlightSamples++;FlightError=Mathf.Max(FlightError,Vector3.Distance((leftWing.position+rightWing.position)*.5f,state.Projectile));
                if(now-state.Began>.46 && (!state.Exploded || now-state.ReturnAt>.045))
                    Shot(state.Exploded ? "burst" : state.Ricochets>0 ? "ricochet" : state.Returning ? "return" : "outbound");
            }
            if(Player.HammerIsAxe && state.Action==HammerAction.Heavy && Math.Abs(now-state.HitAt)<.09) Shot("sweep");
            if(state.Action==HammerAction.Spin && now-state.Began>.30) Shot("spin");
        }
    }
}
#endif
