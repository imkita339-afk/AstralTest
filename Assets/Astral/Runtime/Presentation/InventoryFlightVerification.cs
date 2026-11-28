#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    // Opt-in standalone review. Only the test expedition receives the fixture inventory.
    internal sealed class InventoryFlightVerification : MonoBehaviour
    {
        const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
        string folder,role,report;
        AstralHUD hud;
        AstralPlayer local;
        OrbitCamera orbit;
        AstralSession session;
        Transform core;
        bool pair,finished;
        float deadline;
        VisualFrameRecorder recorder;
        MaterialPropertyBlock shellProperties;
        float Depth => hud.InventoryDepth;
        float Distance => Vector3.Distance(core.position,orbit.transform.position);
        string Marker(string name) => Path.Combine(folder,name);
        float OpeningOf(AstralPlayer player)
        {
            var skin=player.GetComponentInChildren<NebulaHeroVisual>().LivingCore.GetComponent<Renderer>();
            shellProperties??=new MaterialPropertyBlock();
            skin.GetPropertyBlock(shellProperties);
            return shellProperties.GetFloat("_InventoryOpening");
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Launch()
        {
            string[] args=Environment.GetCommandLineArgs();
            int i=Array.IndexOf(args,"-astral-flight-review");
            if(i<0 || i+1>=args.Length) return;
            var test=new GameObject("Local inventory flight review").AddComponent<InventoryFlightVerification>();
            test.folder=Path.GetFullPath(args[i+1]);
            test.role=args.Contains("-astral-flight-client") ? "client" : "host";
            test.pair=args.Contains("-astral-flight-pair");
        }
        void Check(bool ok,string label)
        {
            File.AppendAllText(report,(ok ? "PASS " : "FAIL ")+label+Environment.NewLine);
            if(ok) return;
            Finish(1);
            throw new InvalidOperationException(label);
        }
        void Finish(int code)
        {
            finished=true;
            if(recorder) recorder.Stop();
            File.AppendAllText(report,"RESULT "+code+Environment.NewLine);
            Application.Quit(code);
        }
        void Update()
        {
            if(!finished && deadline>0 && Time.realtimeSinceStartup>deadline) Check(false,"Review timed out");
        }
        static void Seed(AstralPlayer player,bool first)
        {
            var catalog=AstralSession.Instance.Catalog;
            var ids=first ? new[]{"mars","anchor","anchor","pulse","lumen","neptune"} : new[]{"earth","shell"};
            Vector2[] points={new Vector2(.16f,.12f),new Vector2(-.204f,-.03f),new Vector2(.43f,-.17f),new Vector2(.04f,.495f),new Vector2(-.54f,-.40f),new Vector2(-.59f,.53f)};
            if(first)
            {
                foreach(var id in ids.Append("venus"))
                {
                    if(!player.TryAdminGiveStar(Array.IndexOf(catalog.Stars,catalog.Star(id)),1,-1,out var error))
                        throw new InvalidOperationException(error);
                }
                for(int i=0;i<points.Length;i++)
                    player.MoveItem(player.Inventory[i].InstanceId,points[i].x,points[i].y,true);
                return;
            }
            for(int i=0;i<ids.Length;i++)
                player.Inventory.Add(new InventoryItem(80+i,catalog.Star(ids[i]).Spec,new Cell(-1,-1)){X=points[i].x,Y=points[i].y,OnField=true});
            typeof(AstralPlayer).GetField("nextItemId",Private).SetValue(player,100);
            typeof(AstralPlayer).GetMethod("PublishBoard",Private).Invoke(player,null);
        }
        IEnumerator Start()
        {
            Directory.CreateDirectory(folder);report=Marker(role+"-checks.txt");
            deadline=Time.realtimeSinceStartup+180;
            while(!UnityEngine.Rendering.SplashScreen.isFinished) yield return null;
            // As in the other HUD reviews, initialize the standalone backbuffer before
            // recording. A hidden launch can tick the simulation without repainting IMGUI.
            int width=Screen.width,height=Screen.height;
            Screen.SetResolution(width-2,height-2,FullScreenMode.Windowed);
            yield return new WaitForSecondsRealtime(.3f);
            Screen.SetResolution(width,height,FullScreenMode.Windowed);
            yield return new WaitForSecondsRealtime(.3f);
            Debug.developerConsoleVisible=false;
            session=AstralSession.Instance;
            bool host=role=="host";
            session.Port=7987;
            if(!host)
            {
                yield return new WaitUntil(()=>File.Exists(Marker("host.port")));
                session.Address="127.0.0.1:"+File.ReadAllText(Marker("host.port"));
            }
            int attempts=session.Attempts;
            session.RequestedSeed=71334;session.ForcedBiome=0;session.StartSession(host);
            PlayerPrefs.SetInt("Astral.Attempts",attempts);
            yield return new WaitUntil(()=>AstralPlayer.Local && RunDirector.Instance && RunDirector.Instance.IsSpawned);
            local=AstralPlayer.Local;hud=session.GetComponent<AstralHUD>();
            orbit=Camera.main.GetComponent<OrbitCamera>();core=local.GetComponentInChildren<NebulaHeroVisual>().LivingCore;
            // Exercise the runtime preference without persisting a change to the user's settings.
            var reduced=typeof(AstralSession).GetProperty(nameof(session.ReducedEffects));
            reduced.SetValue(session,false);
            if(!pair && host)
            {
                yield return new WaitForSecondsRealtime(.65f);
                Check(local.Inventory.Count==0,"The expedition starts with an empty field and storage");
                recorder=VisualFrameRecorder.Begin(Marker("empty-frames"),24,()=>Depth.ToString("F4",CultureInfo.InvariantCulture));
                hud.SetBoardOpen(true);
                yield return new WaitUntil(()=>Depth>.36f);
                yield return new WaitForEndOfFrame();
                Check(OpeningOf(local)>.12f && Depth<1,"The empty hero opens its gas shell during the approach");
                yield return new WaitUntil(()=>Depth==1);
                yield return new WaitForSecondsRealtime(.24f);
                hud.SetBoardOpen(false);
                yield return new WaitUntil(()=>Depth==0);
                yield return new WaitForEndOfFrame();
                Check(OpeningOf(local)==0 && !AstralHUD.CapturesInput && local.Inventory.Count==0,"The empty field closes and the shell and input recover");
                recorder.Stop();
            }
            typeof(OrbitCamera).GetField("yaw",Private).SetValue(orbit,154f);
            typeof(OrbitCamera).GetField("pitch",Private).SetValue(orbit,14f);
            if(host)
            {
                Seed(local,true);
                // Publish the port only after its writer has closed the file.
                string portFile=Marker("host.port"),stagedPort=Marker("host.port.tmp");
                File.WriteAllText(stagedPort,session.Port.ToString());
                if(File.Exists(portFile)) File.Replace(stagedPort,portFile,null);
                else File.Move(stagedPort,portFile);
                if(pair)
                {
                    yield return new WaitUntil(()=>RunDirector.Players.Length==2);
                    Seed(RunDirector.Players.Single(p=>p!=local),false);
                }
            }
            yield return new WaitUntil(()=>local.Inventory.Count==(host ? 7 : 2));
            yield return new WaitForSecondsRealtime(.65f);
            Check(local.IsOwner && orbit.Target==local.transform && Distance>2,"Orbit belongs to the local player");
            Quaternion view=orbit.transform.rotation;Vector3 position=orbit.transform.position;
            if(!host)
            {
                yield return new WaitUntil(()=>File.Exists(Marker("host.inside")));
                Check(Depth==0 && Distance>2 && !AstralHUD.CapturesInput,"Host entered while the remote player's orbit and input stayed in gameplay");
                File.WriteAllText(Marker("client.outside"),"ok");
                yield return new WaitUntil(()=>File.Exists(Marker("host.outside")));
            }
            if(!pair)
            {
                recorder=VisualFrameRecorder.Begin(Marker("frames"),30,()=>Depth.ToString("F4",CultureInfo.InvariantCulture));
                yield return new WaitForSecondsRealtime(.45f);
            }
            var fieldPlanet=local.Inventory.First(i=>i.OnField && i.IsPlanet);
            hud.SetInterfaceReviewTarget(fieldPlanet.InstanceId);
            hud.SetBoardOpen(true);
            yield return new WaitUntil(()=>Depth>.38f);
            yield return new WaitForEndOfFrame();
            float shell=OpeningOf(local);
            Check(shell>.2f && Mathf.Approximately(shell,hud.MatterOpening) && hud.InterfaceReviewNodeDraws>0,
                $"The actual field planet is drawn during the opening of the local material (depth {Depth:F3}, shell {shell:F3}/{hud.MatterOpening:F3}, draws {hud.InterfaceReviewNodeDraws})");
            if(pair) Check(OpeningOf(RunDirector.Players.Single(p=>p!=local))==0,"The peer's material stays closed in this camera");
            Check(Depth<1 && Distance<Vector3.Distance(position,core.position)-.5f,"Camera approaches the live body before the field settles");
            yield return new WaitUntil(()=>Depth==1);
            yield return new WaitForEndOfFrame();
            var drawn=(System.Collections.Generic.IReadOnlyList<InventoryItem>)typeof(AstralHUD).GetField("drawnItems",Private).GetValue(hud);
            Check(Distance<.15f && drawn!=null && drawn.Select(i=>i.Spec.Id).SequenceEqual(local.Inventory.Select(i=>i.Spec.Id)),
                "Inside the local core with the owner's replicated stars and planet on the live field");
            if(host) Check(local.Build.ActivePlanets.Contains(fieldPlanet.InstanceId) && drawn.Count(i=>i.OnField)==6 &&
                !drawn.Single(i=>i.Spec.Id=="venus").OnField,"Mars has three actual contacts and the stored Venus stays in storage");
            Check(AstralHUD.CapturesInput && Time.timeScale==1,"The board captures input while the world runs");
            if(pair)
            {
                File.WriteAllText(Marker(role+".inside"),"ok");
                yield return new WaitUntil(()=>File.Exists(Marker((host ? "client" : "host")+".outside")));
                ScreenCapture.CaptureScreenshot(Marker(role+"-field.png"));
            }
            yield return new WaitForSecondsRealtime(.7f);
            hud.SetBoardOpen(false);
            Check(AstralHUD.CapturesInput,"Return flight retains input capture");
            yield return new WaitUntil(()=>Depth==0);yield return new WaitForEndOfFrame();
            Check(OpeningOf(local)==0 && !AstralHUD.CapturesInput && Quaternion.Angle(view,orbit.transform.rotation)<.15f &&
                Vector3.Distance(position,orbit.transform.position)<.12f,"Closing restores the orbit position, direction and gameplay input");
            if(pair && host)
            {
                File.WriteAllText(Marker("host.outside"),"ok");
                yield return new WaitUntil(()=>File.Exists(Marker("client.inside")));
                Check(Depth==0 && Distance>2 && !AstralHUD.CapturesInput,"Client entered while the host retained control of its own orbit");
                yield return new WaitUntil(()=>File.Exists(Marker("client.finished")));
            }
            if(pair)
            {
                File.WriteAllText(Marker(role+".finished"),"ok");Finish(0);yield break;
            }
            yield return new WaitForSecondsRealtime(.45f);recorder.Stop();
            hud.SetBoardOpen(true);yield return new WaitUntil(()=>Depth>.5f);
            float turn=Depth,opening=hud.MatterOpening;hud.SetBoardOpen(false);
            Check(Depth==turn && hud.MatterOpening==opening,"Reversal preserves the exact flight position and shell opening");
            yield return new WaitUntil(()=>Depth<turn-.09f);
            turn=Depth;hud.SetBoardOpen(true);
            Check(Depth==turn && Depth>0 && AstralHUD.CapturesInput,"Reopening during retreat resumes from the current depth");
            yield return new WaitUntil(()=>Depth==1);hud.SetBoardOpen(false);
            yield return new WaitUntil(()=>Depth==0);yield return new WaitForEndOfFrame();
            reduced.SetValue(session,true);position=orbit.transform.position;view=orbit.transform.rotation;
            hud.SetBoardOpen(true);
            yield return new WaitUntil(()=>Depth>0);float maxShift=0,maxAngle=0,maxOpening=0;
            while(Depth<1)
            {
                yield return new WaitForEndOfFrame();
                maxOpening=Mathf.Max(maxOpening,OpeningOf(local));
                maxShift=Mathf.Max(maxShift,Vector3.Distance(position,orbit.transform.position));
                maxAngle=Mathf.Max(maxAngle,Quaternion.Angle(view,orbit.transform.rotation));
            }
            hud.SetBoardOpen(false);
            while(Depth>0)
            {
                yield return new WaitForEndOfFrame();
                maxShift=Mathf.Max(maxShift,Vector3.Distance(position,orbit.transform.position));
                maxAngle=Mathf.Max(maxAngle,Quaternion.Angle(view,orbit.transform.rotation));
            }
            Check(maxShift<.03f && maxAngle<.1f && maxOpening==0 && Distance>2 && !AstralHUD.CapturesInput,"Reduced effects open and close at the gameplay viewpoint with a quiet shell");
            reduced.SetValue(session,false);
            if(Environment.GetCommandLineArgs().Contains("-astral-flight-input"))
            {
                File.WriteAllText(Marker("input.ready"),"ready");deadline=Time.realtimeSinceStartup+600;
                Vector3 walkStart=local.transform.position;
                while(!File.Exists(Marker("input.done")))
                {
                    if(Input.GetKeyDown(KeyCode.W)) walkStart=local.transform.position;
                    if(Input.GetKeyUp(KeyCode.W))
                        Check(Depth==0 && !AstralHUD.CapturesInput && Vector3.Distance(walkStart,local.transform.position)>.06f,
                            "Native forward input moves the player after returning to the world");
                    if(Input.GetKeyDown(KeyCode.Tab) || Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.LeftAlt) || Input.GetMouseButtonUp(0))
                        File.AppendAllText(Marker("native-input.txt"),$"{Time.unscaledTime:F2} Tab={Input.GetKeyDown(KeyCode.Tab)} Esc={Input.GetKeyDown(KeyCode.Escape)} Alt={Input.GetKeyDown(KeyCode.LeftAlt)} Click={Input.GetMouseButtonUp(0)} depth={Depth:F2} opening={hud.MatterOpening:F2} captured={AstralHUD.CapturesInput}\n");
                    yield return null;
                }
            }
            Finish(0);
        }
    }
}
#endif
