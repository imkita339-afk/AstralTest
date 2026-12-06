#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    // Explicit, opt-in standalone integration test. Uses the real server attack entry points.
    public sealed partial class GravihammerVerification : MonoBehaviour
    {
        string output,mode;
        int checks;
        bool running;
        double deadline;
        readonly Stack<IEnumerator> jobs=new Stack<IEnumerator>();
        AstralPlayer player;
        AstralSession session;
        AstralHUD hud;
        Vector3 origin;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Initialize()
        {
            var args=Environment.GetCommandLineArgs();int at=Array.IndexOf(args,"-astral-hammer-review"),directory=Array.IndexOf(args,"-astral-hammer-output");
            if(at<0 || at+1>=args.Length || directory<0 || directory+1>=args.Length) return;
            var test=new GameObject("Gravihammer integration review").AddComponent<GravihammerVerification>();
            test.mode=args[at+1];test.output=args[directory+1];
            Directory.CreateDirectory(test.output);test.deadline=Time.realtimeSinceStartupAsDouble+240;
            test.jobs.Push(test.Exercise());test.running=true;
        }
        void Update()
        {
            if(!running) return;
            try
            {
                if(Time.realtimeSinceStartupAsDouble>deadline) throw new Exception("Review timeout");
                if(jobs.Count==0) { Finish(0);return; }
                var job=jobs.Peek();
                if(!job.MoveNext()) jobs.Pop();else if(job.Current is IEnumerator nested) jobs.Push(nested);
            }
            catch(Exception error) { File.AppendAllText(Path.Combine(output,mode+".txt"),"FAIL "+error+"\n");Debug.LogException(error);Finish(1); }
        }
        void Finish(int code)
        {
            running=false;File.AppendAllText(Path.Combine(output,mode+".txt"),"RESULT "+code+" / checks "+checks+"\n");Application.Quit(code);
        }
        void Check(bool pass,string message)
        {
            if(!pass) throw new Exception(message);
            checks++;File.AppendAllText(Path.Combine(output,mode+".txt"),"PASS "+message+"\n");
        }
        static IEnumerator Wait(float duration) { float end=Time.time+duration;while(Time.time<end) yield return null; }
        static IEnumerator Until(Func<bool> ready,float seconds=20)
        { double end=Time.realtimeSinceStartupAsDouble+seconds;while(!ready()) { if(Time.realtimeSinceStartupAsDouble>end) throw new Exception("Condition timed out");yield return null; } }
        IEnumerator Capture(string name)
        {
            bool panel=(bool)typeof(AstralHUD).GetField("adminOpen",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(hud);
            if(!name.StartsWith("Admin")) hud.SetAdminOpen(false);
            yield return Wait(.15f);
            // Scheduled capture occurs after the current game's GUI pass.
            ScreenCapture.CaptureScreenshot(Path.Combine(output,name+".png"));yield return Wait(.25f);
            if(panel) hud.SetAdminOpen(true);
        }
        static void Position(GameObject go,Vector3 point)
        { var cc=go.GetComponent<CharacterController>();if(cc) cc.enabled=false;go.transform.position=point;if(cc) cc.enabled=true;Physics.SyncTransforms(); }
        AstralEnemy[] Targets => FindObjectsByType<AstralEnemy>(FindObjectsSortMode.None).Where(e=>e.IsSpawned).OrderBy(e=>e.NetworkObjectId).ToArray();
        Vector3 Ground(Vector3 point) => SectorWorld.Instance.SurfacePoint(point,.02f);
        void Arrange(float distance=2)
        {
            Position(player.gameObject,origin);player.Motor.ResetMotion();
            int i=0;foreach(var target in Targets) { Position(target.gameObject,Ground(origin+Vector3.forward*distance+Vector3.right*(i-1)*.9f));target.Health.Value=1000;i++; }
            player.transform.rotation=Quaternion.identity;
        }
        void Same(float actual,float expected,string message) => Check(Mathf.Abs(actual-expected)<.06f,message+" ("+actual+" / "+expected+")");
        float Damage(AstralEnemy target,float before) => before-target.Health.Value;
        void SingleTarget(float distance=2)
        {
            Arrange(distance);var targets=Targets;
            Position(targets[0].gameObject,Ground(origin+Vector3.forward*distance));
            for(int i=1;i<targets.Length;i++) Position(targets[i].gameObject,Ground(origin+Vector3.right*(12+i*2)));
        }
        IEnumerator Idle() { yield return Until(()=>player.Hammer.Value.Action==HammerAction.Idle,7);yield return Wait(.18f); }
        IEnumerator Charged(HammerBranch branch,HammerMastery mastery=HammerMastery.None)
        {
            player.TryAdminEquipHammer(branch,out _);if(mastery!=HammerMastery.None) player.TryAdminEquipHammerMastery(mastery,out _);
            player.TryAdminHammerResources(out _);Check(player.TryBeginHammer(true,Vector3.forward),"charge starts "+branch+" / "+mastery);
            yield return Wait(player.HammerSpec.FullCharge+.03f);
            Check(player.HammerReady,"full charge exposes readiness");
        }
        IEnumerator StartSpin()
        {
            player.HandleHammerButtons(false,false,false,true,Vector3.forward);
            player.TryAdminEquipHammerMastery(HammerMastery.Spin,out _);player.TryAdminHammerResources(out _);hud.SetAdminOpen(false);
            player.HandleHammerButtons(false,true,true,false,Vector3.forward);yield return Hold(player.HammerSpec.FullCharge+.35f);
            Check(player.HammerSpin,"cleanup fixture starts with an active spin");
        }
        IEnumerator EquippedModels()
        {
            var spec=player.HammerSpec;
            var cases=new[] {
                (HammerBranch.Universal,HammerMastery.None,spec.Model),
                (HammerBranch.ChargedThrow,HammerMastery.None,spec.BoomerangModel),
                (HammerBranch.ChargedThrow,HammerMastery.Airburst,spec.AirburstModel),
                (HammerBranch.ChargedThrow,HammerMastery.Ricochet,spec.RicochetModel),
                (HammerBranch.Axe,HammerMastery.None,spec.AxeModel),
                (HammerBranch.Axe,HammerMastery.Spin,spec.SpinModel),
                (HammerBranch.Vibration,HammerMastery.None,spec.VibrationModel),
                (HammerBranch.Vibration,HammerMastery.Irritation,spec.IrritationModel),
                (HammerBranch.Vibration,HammerMastery.Carapace,spec.CarapaceModel)
            };
            Check(cases.Select(c=>c.Item3).Distinct().Count()==cases.Length && cases.All(c=>c.Item3),"nine different stage prefabs in the live catalog");
            var atlas=spec.VibrationModel.transform.Find("Body").GetComponent<Renderer>().sharedMaterial;
            var witness=gameObject.AddComponent<HammerMotionWitness>();
            witness.Player=player;witness.Output=output;witness.Role=mode;
            foreach(var (branch,mastery,prefab) in cases)
            {
                Check(player.TryAdminEquipHammer(branch,out _) &&
                    (mastery==HammerMastery.None || player.TryAdminEquipHammerMastery(mastery,out _)),"equip "+prefab.name);
                var expected=prefab.transform.Find("Body").GetComponent<MeshFilter>().sharedMesh;
                var visual=player.GetComponentInChildren<GravihammerVisual>();
                MeshFilter[] Bodies() => visual.GetComponentsInChildren<MeshFilter>().Where(m=>m.name=="Body").ToArray();
                yield return Until(()=>Bodies().Length==1 && Bodies()[0].sharedMesh==expected);
                var model=Bodies()[0].transform.parent;
                var painted=Bodies()[0].GetComponent<Renderer>().sharedMaterials.Where(m=>m.mainTexture).ToArray();
                Check((branch==HammerBranch.Vibration ? painted.Length==1 : painted.Length>=3) && painted.All(m=>m.GetTexture("_BumpMap") && m.GetTexture("_MetallicGlossMap")),
                    "equipped mesh and textured PBR materials "+prefab.name);
                if(branch==HammerBranch.Vibration)
                {
                    Check(expected.subMeshCount==1 && painted[0]==atlas && atlas.mainTexture.width<=2048 &&
                        atlas.GetTexture("_BumpMap").width<=1024 && atlas.GetTexture("_MetallicGlossMap").width<=1024,
                        "one shared, bounded texture set on "+prefab.name);
                }
                Check(visual.Holding && model.Find("Core_Origin") && model.Find("Impact_Right") &&
                    (bool)model.Find("Grip_Offhand")==(branch!=HammerBranch.ChargedThrow),"active grip and impact anchors "+prefab.name);
                var camera=Camera.main;
                var oldPosition=camera.transform.position;
                float oldSize=camera.orthographicSize;
                try
                {
                    var center=Bodies()[0].GetComponent<Renderer>().bounds.center;
                    camera.transform.position=center-camera.transform.forward*5f;
                    camera.orthographicSize=2.3f;
                    HammerMotionWitness.CaptureFrame(Path.Combine(output,prefab.name+".png"),false);
                }
                finally { camera.transform.position=oldPosition;camera.orthographicSize=oldSize; }
                if(branch!=HammerBranch.ChargedThrow) continue;
                player.TryAdminHammerResources(out _);
                Check(player.TryBeginHammer(true,Vector3.forward),"charge "+prefab.name);
                yield return Until(()=>player.HammerReady);
                witness.FlightSamples=0;witness.FlightError=0;
                Check(player.TryReleaseHammer(true,Vector3.forward),"throw "+prefab.name);
                yield return Until(()=>!visual.Holding && player.HammerInFlight);
                Check(Bodies().Length==1 && Bodies()[0].sharedMesh==expected,"same model in flight "+prefab.name);
                yield return Idle();
                Check(witness.FlightSamples>0 && witness.FlightError<.15f,"rendered wing midpoint follows "+prefab.name+
                    " ("+witness.FlightSamples+" samples, "+witness.FlightError.ToString("0.000")+" m)");
                yield return Until(()=>visual.Holding);
                Check(Bodies().Length==1 && Bodies()[0].sharedMesh==expected,"same model after catch "+prefab.name);
            }
        }
        IEnumerator Exercise()
        {
            while(!UnityEngine.Rendering.SplashScreen.isFinished) yield return null;
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"-astral-vibration")>=0)
            { yield return VibrationSession();yield break; }
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"-astral-hammer-motion")>=0)
            { yield return MotionSession();yield break; }
            Debug.developerConsoleVisible=false;Screen.SetResolution(1440,900,FullScreenMode.Windowed);
            session=AstralSession.Instance;int attempts=session.Attempts;session.Port=mode=="models" ? (ushort)7894 : (ushort)7865;session.RequestedSeed=71334;session.ForcedBiome=0;
            hud=session.GetComponent<AstralHUD>();hud.enabled=false;
            if(mode=="client") { yield return Until(()=>File.Exists(Path.Combine(output,"NetworkReady.txt")),180);session.Address="127.0.0.1:7865"; }
            session.StartSession(mode!="client");PlayerPrefs.SetInt("Astral.Attempts",attempts);
            yield return Until(()=>AstralPlayer.Local && RunDirector.Instance.IsSpawned);
            player=AstralPlayer.Local;hud.enabled=true;hud.SetAdminOpen(false);
            Check(mode=="client" ? !session.Manager.IsServer && session.Manager.IsClient : session.Manager.IsHost,"network role: "+mode);
            if(mode=="client") { yield return Client();yield break; }
            yield return Until(()=>RunDirector.Instance.Phase.Value==RunPhase.Sanctuary);
            if(mode=="models") { yield return EquippedModels();yield break; }
            if(mode=="impact") { yield return ImpactArt();yield break; }
            Check(player.Inventory.Count==0 && player.Build.Fill==0 && player.Build.ActivePlanets.Count==0,"empty field and storage; own attributes cannot activate planets");
            var stats=player.Stats;
            foreach(AttributeKind kind in Enum.GetValues(typeof(AttributeKind))) Same(player.Stats[kind],5,"own "+kind);
            Same(player.MaxHealth,120,"base 60 plus Totum health");Same(player.MaxFlow,60,"base 20 plus Lux mana");Same(session.Catalog.FlowRegen,3,"mana regeneration");
            var spec=player.HammerSpec;
            Same(player.HammerRate,.525f*(spec.Windup+spec.Recovery)/HammerLightMotion.CycleLength(spec.Windup,spec.Recovery),"Reson attack rate with faster contact");
            Same(CombatDamage.HammerOrdinary(false).Evaluate(stats),25,"ordinary formula");Same(CombatDamage.HammerSpecial(false).Evaluate(stats),36.66667f,"special formula");Same(CombatDamage.FallingHammer.Evaluate(stats),40,"fall formula");
            Same(CombatDamage.Boomerang.Evaluate(stats),41.66667f,"boomerang formula");Same(CombatDamage.Airburst.Evaluate(stats),20,"explosion formula");Same(CombatDamage.HammerOrdinary(true).Evaluate(stats),30,"axe ordinary formula");Same(CombatDamage.HammerSpecial(true).Evaluate(stats),46.66667f,"axe special formula");
            Check(player.HammerSpec.Model && player.HammerSpec.AxeModel && player.HammerSpec.Model!=player.HammerSpec.AxeModel,"separate axe prefab; original hammer retained");
            Check(player.TryAdminHammerTargets(false,out _),"host spawns training targets");origin=player.transform.position;SingleTarget(5.5f);yield return Wait(.3f);
            player.TryAdminEquipHammer(HammerBranch.Universal,out _);var target=Targets[0];float hp=target.Health.Value;
            for(int i=0;i<4;i++)
            {
                Check(player.TryBeginHammer(false,Vector3.forward),"ordinary begins "+i);Check(player.Hammer.Value.Action==HammerAction.Light && player.Hammer.Value.Combo==i%2,"two-swing combo "+i);
                Same((float)(player.Hammer.Value.Ends-player.Hammer.Value.Began),1/player.HammerRate,"ordinary scheduled interval "+i);
                Same((float)(player.Hammer.Value.HitAt-player.Hammer.Value.Began)*(1-HammerLightMotion.DriveShare),
                    spec.Windup*.68f/(.525f*(spec.Windup+spec.Recovery)),"ordinary preparation duration "+i);
                Check(!player.TryBeginHammer(false,Vector3.forward),"duplicate ordinary input during windup rejected "+i);yield return Idle();
            }
            Same(Damage(target,hp),4*25,"four ordinary contacts apply the displayed damage");
            hp=target.Health.Value;yield return Wait(.25f);Same(target.Health.Value,hp,"recovery cannot repeat damage");
            float mana=player.Flow.Value;Check(player.TryBeginHammer(true,Vector3.forward),"charge begins without cost");Same(player.Flow.Value,mana,"no charge-entry mana");yield return Wait(.3f);
            mana=player.Flow.Value;Check(!player.TryReleaseHammer(true,Vector3.forward),"early release cancels");Same(player.Flow.Value,mana,"no early-release cost");Same(target.Health.Value,hp,"early release causes no damage");yield return Wait(.2f);
            Check(player.TryBeginHammer(true,Vector3.forward),"second charge begins");mana=player.Flow.Value;Check(player.InterruptHammer(),"charge interruption accepted");Same(player.Flow.Value,mana,"no interruption cost");yield return Wait(.2f);
            yield return Charged(HammerBranch.Universal);yield return Capture("Hammer-ready");mana=player.Flow.Value;hp=target.Health.Value;
            Check(player.TryReleaseHammer(true,Vector3.forward) && player.Hammer.Value.Action==HammerAction.Heavy,"full ground release executes heavy");Same(player.Flow.Value,mana-30,"ground special costs exactly 30");
            Check(!player.TryReleaseHammer(true,Vector3.forward),"duplicate release rejected");Same(player.Flow.Value,mana-30,"duplicate release has no cost");yield return Idle();Same(Damage(target,hp),36.66667f,"ground special exact damage");
            yield return Charged(HammerBranch.Universal);mana=player.Flow.Value;Check(player.InterruptHammer(),"full charge can be cancelled");Same(player.Flow.Value,mana,"full charge cancellation has no mana cost");
            yield return Charged(HammerBranch.Universal);player.Flow.Value=29;Check(!player.TryReleaseHammer(true,Vector3.forward),"insufficient mana rejects execution");Same(player.Flow.Value,29,"rejected execution keeps mana");yield return Wait(.2f);
            SingleTarget(4);Position(player.gameObject,origin+Vector3.up*4);player.Motor.ResetMotion();player.TryAdminEquipHammer(HammerBranch.Universal,out _);
            Check(player.TryBeginHammer(false,Vector3.forward) && player.Hammer.Value.Action==HammerAction.Light,"airborne LMB remains ordinary");player.CancelHammerCombat();yield return Wait(.2f);
            yield return Charged(HammerBranch.Universal);Position(player.gameObject,origin+Vector3.up*4);player.Motor.ResetMotion();hp=target.Health.Value;
            Check(player.TryReleaseHammer(true,Vector3.forward) && player.Hammer.Value.Action==HammerAction.Falling,"fully charged airborne RMB starts plunge");yield return Idle();Same(Damage(target,hp),40,"plunge resolves once on landing");
            SingleTarget(4.5f);yield return Charged(HammerBranch.ChargedThrow);hp=target.Health.Value;mana=player.Flow.Value;
            Check(player.TryReleaseHammer(true,Vector3.forward),"boomerang released");Same(player.Flow.Value,mana-35,"boomerang costs 35");Check(!player.HammerInFlight,"throw windup respected");yield return Until(()=>player.HammerFlightHits>0,3);yield return Capture("Boomerang-flight");yield return Idle();
            Same(Damage(target,hp),41.66667f,"outbound and return together equal one formula");
            // A real collider between the hero and target rejects through-wall damage.
            SingleTarget(5);var wall=GameObject.CreatePrimitive(PrimitiveType.Cube);wall.name="Review-only throw obstruction";
            wall.transform.position=origin+Vector3.forward*3+Vector3.up*1.5f;wall.transform.localScale=new Vector3(5,3,.3f);Physics.SyncTransforms();
            yield return Charged(HammerBranch.ChargedThrow);hp=target.Health.Value;player.TryReleaseHammer(true,Vector3.forward);yield return Idle();
            Same(target.Health.Value,hp,"boomerang cannot hit target behind a wall");Destroy(wall);yield return null;
            SingleTarget(5);yield return Charged(HammerBranch.ChargedThrow,HammerMastery.Airburst);player.TryReleaseHammer(true,Vector3.forward);yield return Until(()=>player.HammerInFlight,2);
            player.Flow.Value=0;int bursts=player.HammerAirbursts;Check(player.TryHammerAirburst(),"airburst requires no extra mana");Check(player.Hammer.Value.Returning && player.Hammer.Value.Exploded,"explosion starts return to hero");
            Check(player.Hammer.Value.FlightEnds-player.Hammer.Value.ReturnAt<player.HammerSpec.ThrowReturn,"explosion accelerates return");Check(!player.TryHammerAirburst() && player.HammerAirbursts==bursts+1,"one explosion per throw");yield return Capture("Boomerang-explosion");yield return Idle();
            // Five stationary targets ensure first contact plus all four bounces can be observed.
            for(int i=0;i<2;i++) { var go=Instantiate(session.EnemyPrefab,Ground(origin+Vector3.forward*5),Quaternion.identity);var enemy=go.GetComponent<AstralEnemy>();enemy.RoleIndex=0;go.GetComponent<Unity.Netcode.NetworkObject>().Spawn();enemy.TrainingTarget.Value=true;enemy.Health.Value=1000; }
            int n=0;foreach(var enemy in Targets) { Position(enemy.gameObject,Ground(origin+Vector3.forward*(3.5f+n*1.25f)+Vector3.right*(n%2==0 ? 0 : 1.5f)));enemy.Health.Value=1000;n++; }
            Position(player.gameObject,origin);yield return Charged(HammerBranch.ChargedThrow,HammerMastery.Ricochet);int hits=player.HammerFlightHits;
            player.TryReleaseHammer(true,Vector3.forward);yield return Until(()=>player.Hammer.Value.Ricochets==4,4);yield return Capture("Boomerang-ricochet");yield return Idle();
            Check(player.HammerFlightHits-hits==5,"ricochet hits exactly five unique targets, never on return");foreach(var enemy in Targets) Same(1000-enemy.Health.Value,41.66667f,"ricochet per-target formula");
            SingleTarget(4);yield return Charged(HammerBranch.ChargedThrow,HammerMastery.Ricochet);hits=player.HammerFlightHits;player.TryReleaseHammer(true,Vector3.forward);yield return Idle();
            Check(player.HammerFlightHits-hits==1,"ricochet with no additional visible target returns without re-hitting its first target");
            SingleTarget(7);yield return Charged(HammerBranch.Axe);hp=target.Health.Value;mana=player.Flow.Value;player.TryReleaseHammer(true,Vector3.back);Same(player.Flow.Value,mana-35,"axe special costs 35");yield return Idle();Same(Damage(target,hp),46.66667f,"axe circular special hits at seven metres behind aim");
            player.TryAdminEquipHammerMastery(HammerMastery.Spin,out _);player.TryAdminHammerResources(out _);hud.SetAdminOpen(false);
            player.HandleHammerButtons(false,true,true,false,Vector3.forward);
            yield return Hold(player.HammerSpec.FullCharge+.35f);Check(player.HammerSpin,"continued charged hold starts spin");Same(player.HammerMoveFactor,.65f,"spin slows movement by 35 percent");
            var ribbon=player.GetComponentsInChildren<LineRenderer>().First(r=>r.name=="Axe sweep 0" && r.enabled);
            float reach=Vector3.ProjectOnPlane(ribbon.GetPosition(ribbon.positionCount-1)-player.transform.position,Vector3.up).magnitude;
            Same(reach,player.AxeSweepRadius,"outer edge of the spin matches its server radius");
            int ticks=player.HammerSpinTicks;hp=target.Health.Value;mana=player.Flow.Value;double at=player.CombatTime;
            yield return Hold(.9f);int dealt=player.HammerSpinTicks-ticks;Check(dealt>=1 && dealt<=2,"spin rate capped at two contacts per second");Same(Damage(target,hp),dealt*46.66667f*.5f,"spin damage uses bounded ticks");
            Check(player.Flow.Value<mana-8 && player.Flow.Value>mana-16,"spin drains 15 per second with normal regen");yield return Capture("Axe-spin");player.HandleHammerButtons(false,false,false,true,Vector3.forward);Check(!player.HammerSpin,"release stops spin");yield return Wait(.2f);
            player.TryAdminHammerResources(out _);player.HandleHammerButtons(false,true,true,false,Vector3.forward);yield return Hold(player.HammerSpec.FullCharge+.3f);player.Flow.Value=0;yield return Hold(.15f);Check(!player.HammerSpin,"mana exhaustion stops spin");player.HandleHammerButtons(false,false,false,true,Vector3.forward);
            yield return StartSpin();ticks=player.HammerSpinTicks;player.CancelFloorEffects();player.HandleHammerButtons(false,false,false,true,Vector3.forward);yield return Wait(.6f);
            Check(!player.HammerSpin && player.HammerSpinTicks==ticks && player.HammerMoveFactor==1,"floor cancellation stops an active spin, movement slow and future contacts");
            yield return StartSpin();player.Form.Value=WeaponForm.Twin;yield return Wait(.1f);ticks=player.HammerSpinTicks;yield return Wait(.6f);
            Check(player.Hammer.Value.Action==HammerAction.Idle && player.HammerSpinTicks==ticks && player.HammerMoveFactor==1,"weapon change stops active spin without repeated damage");
            yield return StartSpin();RunDirector.Instance.enabled=false;player.Health.Value=0;yield return Wait(.1f);ticks=player.HammerSpinTicks;yield return Wait(.6f);
            Check(player.Hammer.Value.Action==HammerAction.Idle && player.HammerSpinTicks==ticks,"death stops an active spin and all later ticks");player.Recover(1);RunDirector.Instance.enabled=true;
            yield return StartSpin();yield return Wait(1.1f);Check(!player.HammerSpin,"missing owner heartbeat stops an active spin");player.HandleHammerButtons(false,false,false,true,Vector3.forward);
            player.CancelFloorEffects();Check(player.Hammer.Value.Action==HammerAction.Idle,"floor transition clears weapon state");player.TryAdminEquipHammer(HammerBranch.Universal,out _);player.TryAdminHammerResources(out _);player.TryBeginHammer(true,Vector3.forward);
            // Isolate the weapon death hook from the separate all-players-dead defeat rule.
            RunDirector.Instance.enabled=false;player.Health.Value=0;yield return Wait(.1f);Check(player.Hammer.Value.Action==HammerAction.Idle,"death cancels charge");player.Recover(1);RunDirector.Instance.enabled=true;
            Check(!player.TryBeginHammer(true,new Vector3(float.NaN,0,1)),"invalid aim rejected");
            Check(!RunDirector.Ended(RunDirector.Instance.Phase.Value),"weapon death fixture preserves the run for network verification");
            File.WriteAllText(Path.Combine(output,"NetworkReady.txt"),"ready");yield return Until(()=>RunDirector.Players.Count()==2,50);
            var remote=RunDirector.Players.First(p=>p!=player);remote.Form.Value=WeaponForm.Heavy;remote.Evolution.Value=3;remote.HammerSpecialization.Value=HammerBranch.ChargedThrow;remote.HammerTechnique.Value=HammerMastery.Airburst;remote.Flow.Value=60;
            remote.TeleportOwnerClientRpc(origin+Vector3.right*4);File.WriteAllText(Path.Combine(output,"RemoteSetup.txt"),"ready");
            yield return Until(()=>remote.Hammer.Value.Action==HammerAction.Charge,15);Check(remote.Flow.Value>58,"remote charge has no upfront cost");
            yield return Until(()=>remote.HammerAirbursts==1,15);Check(remote.Hammer.Value.Exploded && remote.Hammer.Value.Returning,"client RPC explosion is authoritative and replicated");Check(remote.Flow.Value<35,"remote release spends special mana once");
            yield return Until(()=>File.Exists(Path.Combine(output,"ClientDone.txt")),15);remote.CancelFloorEffects();player.TryAdminEndHammerTest(out _);
            foreach(var enemy in Targets) if(enemy.IsSpawned) enemy.NetworkObject.Despawn();
            File.WriteAllText(Path.Combine(output,"HostDone.txt"),"PASS");yield return Wait(1);
        }
        IEnumerator Hold(float seconds)
        {
            double until=player.CombatTime+seconds;
            while(player.CombatTime<until) { player.HandleHammerButtons(false,true,false,false,Vector3.forward);yield return null; }
        }
        IEnumerator Client()
        {
            Check(!player.CanUseAdminPanel && !player.TryAdminEquipHammer(HammerBranch.Axe,out _),"client cannot use host admin");
            Check(!player.TryBeginHammer(true,Vector3.forward),"client cannot mutate authoritative weapon directly");
            Same(player.Stats[AttributeKind.Lux],5,"client own stats");Same(player.MaxFlow,60,"client derived max mana");
            yield return Until(()=>File.Exists(Path.Combine(output,"RemoteSetup.txt")) && player.HammerTechnique.Value==HammerMastery.Airburst && player.Form.Value==WeaponForm.Heavy,15);
            yield return Until(()=>!AstralHUD.CapturesInput,5);yield return Wait(.2f);
            Check(player.IsOwner && !AstralHUD.CapturesInput,"remote owner input is enabled after connecting UI closes");
            player.HandleHammerButtons(false,true,true,false,Vector3.forward);
            double chargeDeadline=player.CombatTime+5;
            while(!player.HammerReady && player.CombatTime<chargeDeadline)
            { player.HandleHammerButtons(false,true,false,false,Vector3.forward);yield return null; }
            Check(player.HammerReady,"client sees replicated charge readiness (action "+player.Hammer.Value.Action+", input captured "+AstralHUD.CapturesInput+")");
            player.HandleHammerButtons(false,false,false,true,Vector3.forward);yield return Until(()=>player.HammerInFlight,5);yield return Wait(.08f);player.HandleHammerButtons(false,true,true,false,Vector3.forward);
            yield return Until(()=>player.Hammer.Value.Exploded,5);Check(player.Hammer.Value.Returning,"client sees accelerated return after own explosion RPC");yield return Capture("Client-explosion");
            Check(!player.TryHammerAirburst(),"client cannot directly repeat server explosion");
            File.WriteAllText(Path.Combine(output,"ClientDone.txt"),"PASS");yield return Until(()=>File.Exists(Path.Combine(output,"HostDone.txt")),15);
        }
    }
}
#endif
