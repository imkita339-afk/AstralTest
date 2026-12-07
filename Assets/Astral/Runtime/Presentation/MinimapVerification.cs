#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    // Opt-in real host/client capture of map projection, headings and floor regeneration.
    internal sealed class MinimapVerification : MonoBehaviour
    {
        string output;bool client;int checks;
        string At(string file) => Path.Combine(output,file);
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Initialize()
        {
            var args=Environment.GetCommandLineArgs();int option=Array.IndexOf(args,"-astral-map-review");
            if(option<0 || option+1>=args.Length) return;
            var v=new GameObject("Minimap verification").AddComponent<MinimapVerification>();
            v.output=args[option+1];v.client=args.Contains("-astral-map-client");
        }
        void Check(bool value,string label)
        {
            File.AppendAllText(At(client ? "Client.txt" : "Host.txt"),(value ? "PASS " : "FAIL ")+label+"\n");
            if(!value) { Application.Quit(1);throw new Exception(label); }checks++;
        }
        IEnumerator Until(Func<bool> test,[CallerLineNumber] int line=0)
        {
            float deadline=Time.realtimeSinceStartup+45;
            while(!test()) { if(Time.realtimeSinceStartup>deadline) { Check(false,"Network coordination timeout at map review line "+line);yield break; }yield return null; }
        }
        IEnumerator Capture(string label)
        {
            yield return new WaitForEndOfFrame();var image=ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(At((client ? "Client-" : "Host-")+label+".png"),image.EncodeToPNG());Destroy(image);
        }
        IEnumerator MapClick(AstralHUD hud,Vector2 point)
        {
            hud.SetInterfaceReviewPointer(point);
            foreach(var type in new[]{EventType.MouseDown,EventType.MouseUp})
            {
                int serial=hud.InterfaceReviewSerial;
                hud.QueueInterfaceReviewEvent(new Event{type=type,mousePosition=point,button=0});
                yield return Until(()=>hud.InterfaceReviewSerial>serial);
                Check(hud.InterfaceReviewUsed,"Map consumed "+type+" on an earned room");
            }
            hud.SetInterfaceReviewPointer(null);
        }
        IEnumerator Start()
        {
            Directory.CreateDirectory(output);
            while(!Application.isBatchMode && !UnityEngine.Rendering.SplashScreen.isFinished) yield return null;
            Screen.SetResolution(1440,900,FullScreenMode.Windowed);
            var session=AstralSession.Instance;int attempts=session.Attempts;
            session.Port=7847;session.RequestedSeed=71334;
            if(client)
            {
                yield return Until(()=>File.Exists(At("Ready.txt")));
                session.Address="127.0.0.1:"+File.ReadAllText(At("Ready.txt"));
            }
            session.StartSession(!client);PlayerPrefs.SetInt("Astral.Attempts",attempts);
            yield return Until(()=>AstralPlayer.Local && RunDirector.Instance && RunDirector.Instance.IsSpawned);
            var player=AstralPlayer.Local;player.enabled=false;
            var run=RunDirector.Instance;var world=SectorWorld.Instance;
            var hud=session.GetComponent<AstralHUD>();
            Camera.main.GetComponent<OrbitCamera>().enabled=false;
            if(!client) { run.enabled=false;File.WriteAllText(At("Ready.txt"),session.Port.ToString()); }
            yield return Until(()=>RunDirector.Players.Length==2);
            player.ChooseStartingWeapon(WeaponForm.Heavy);
            yield return Until(()=>player.Evolution.Value>=1);
            var controller=player.GetComponent<CharacterController>();controller.enabled=false;
            var sync=player.GetComponent<OwnerNetworkTransform>();
            sync.Teleport(world.SurfacePoint(world.Position(0)+(client ? Vector3.right*7 : Vector3.left*5),2),
                Quaternion.Euler(0,client ? 90 : 0,0),player.transform.localScale);
            Camera.main.transform.position=world.Position(0)+new Vector3(0,12,-14);Camera.main.transform.LookAt(world.Position(0));
            File.WriteAllText(At(client ? "ClientPose.txt" : "HostPose.txt"),"ready");
            yield return Until(()=>File.Exists(At(client ? "HostPose.txt" : "ClientPose.txt")));
            var other=RunDirector.Players.First(p=>p!=player);
            var projection=typeof(AstralHUD).GetMethod("MapPoint",BindingFlags.Instance|BindingFlags.NonPublic);
            Vector2 Project(Vector3 p) => (Vector2)projection.Invoke(hud,new object[]{p,Vector2.zero});
            int treasure=world.Layout.Treasure,revision=run.Floor.Value.Revision;
            yield return Until(()=>Vector3.Dot(other.transform.forward,client ? Vector3.forward : Vector3.right)>.98f &&
                Vector3.Distance(player.transform.position,other.transform.position)>8);
            Check(Vector3.Dot(other.transform.forward,client ? Vector3.forward : Vector3.right)>.98f,"Remote heading replicated correctly");
            Check(Vector3.Distance(player.transform.position,other.transform.position)>8,"Separate player positions replicated");
            yield return Capture("initial");
            if(client)
            {
                File.WriteAllText(At("ClientReady.txt"),"ready");
                yield return Until(()=>File.Exists(At("Rotated.txt")));
                yield return Until(()=>Vector3.Dot(other.transform.forward,Vector3.back)>.98f);
                Check(Vector3.Dot(other.transform.forward,Vector3.back)>.98f,"Remote rotation updates without movement");
                yield return Capture("rotated");
                yield return Until(()=>File.Exists(At("Explore.txt")));
                // Visit the actual peaceful room; the server records and clears it through its usual entry path.
                var landing=world.InnerPoint(treasure,world.Position(treasure));
                player.GetComponent<OwnerNetworkTransform>().Teleport(landing,player.transform.rotation,player.transform.localScale);
                yield return Until(()=>player.HasTravelDestination(run,treasure) && player.HasTravelDestination(run,0));
                hud.SetFloorMapOpen(true);yield return new WaitForSeconds(.65f);
                Check(AstralHUD.CapturesInput,"Expanded map captures the client's input");
                float scale=Mathf.Min(Screen.width/1440f,Screen.height/900f);
                var center=new Vector2(Screen.width,Screen.height)*(.5f/scale);
                yield return Capture("expanded");
                var targetPointer=center+Project(world.Position(0));
                hud.SetInterfaceReviewPointer(targetPointer);
                yield return Capture("expanded-hover");
                yield return MapClick(hud,targetPointer);
                yield return Until(()=>world.EncounterRoomAt(player.transform.position)==0 && !AstralHUD.CapturesInput);
                Check(Vector3.Distance(player.transform.position,landing)>20,"Room click moved the client and closed its map after server confirmation");
                File.WriteAllText(At("ClientDone.txt"),checks+" checks");
                yield return Until(()=>File.Exists(At("Done.txt")));Application.Quit(0);yield break;
            }
            yield return Until(()=>File.Exists(At("ClientReady.txt")));
            Vector2 origin=Project(player.transform.position);
            Check(Project(player.transform.position+Vector3.forward).y<origin.y && Project(player.transform.position+Vector3.right).x>origin.x,"North/up and east/right projection");
            player.transform.rotation=Quaternion.Euler(0,180,0);File.WriteAllText(At("Rotated.txt"),"ready");
            run.Phase.Value=RunPhase.Sanctuary;run.enabled=true;
            yield return Until(()=>player.HasTravelDestination(run,0) && other.HasTravelDestination(run,0));
            Vector3 atStart=player.transform.position;
            void ExpectRefusal(int room,int requestRevision,string label)
            {
                player.FastTravelServerRpc(room,requestRevision);
                Check((player.transform.position-atStart).sqrMagnitude<.01f,label);
            }
            File.WriteAllText(At("Explore.txt"),"ready");
            yield return Until(()=>other.HasTravelDestination(run,treasure));
            ExpectRefusal(treasure,revision,"A room visited and cleared only by a teammate is refused");
            yield return Until(()=>File.Exists(At("ClientDone.txt")));
            Check((player.transform.position-atStart).sqrMagnitude<.01f && world.EncounterRoomAt(other.transform.position)==0,
                "Fast travel replicated the owner's arrival without moving its ally");
            run.enabled=false;
            player.PersonalRoomVisits.Value|=1<<treasure;
            ExpectRefusal(32+treasure,revision,"An out-of-range destination cannot wrap its visited bit");
            ExpectRefusal(treasure,revision-1,"A request from another floor revision is refused");
            run.ClearedRooms.Value&=~(1<<treasure);
            ExpectRefusal(treasure,revision,"A personally visited but uncleared room is refused");
            run.ClearedRooms.Value|=1<<treasure;
            run.ActiveEncounters.Value=1<<treasure;
            ExpectRefusal(treasure,revision,"An active room seal prevents travel between waves");
            run.ActiveEncounters.Value=0;run.Phase.Value=RunPhase.Combat;
            ExpectRefusal(treasure,revision,"Travel is refused during combat");
            run.Phase.Value=RunPhase.Sanctuary;player.Health.Value=0;
            ExpectRefusal(treasure,revision,"A downed player cannot travel");
            player.Health.Value=player.MaxHealth;
            run.VisitedRooms.Value=(1<<world.Layout.Rooms.Count)-1;
            yield return new WaitForSeconds(1);yield return Capture("explored");
            hud.SetFloorMapOpen(true);yield return new WaitForSeconds(.45f);
            Check(AstralHUD.CapturesInput,"Expanded host map captures input");
            yield return Capture("expanded");
            foreach(var size in new[]{new Vector2Int(1280,720),new Vector2Int(2560,1080)})
            {
                Screen.SetResolution(size.x,size.y,FullScreenMode.Windowed);yield return new WaitForSeconds(.5f);
                yield return Capture(size.x+"x"+size.y);
            }
            hud.HandleEscape();yield return new WaitForSeconds(.45f);
            Check(!AstralHUD.CapturesInput,"Escape closes the map and returns to play");
            player.Health.Value=0;yield return Capture("downed");player.Health.Value=player.MaxHealth;
            var old=world.Layout;world.Generate(run.Floor.Value);yield return new WaitForSeconds(.5f);
            var cached=typeof(AstralHUD).GetField("mappedLayout",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(hud);
            Check(world.Layout!=old && cached==world.Layout,"Geometry cache resets even when the same seed regenerates");
            run.BeginRun(run.Floor.Value.RunSeed);
            Check(player.PersonalRoomVisits.Value==0 && !player.HasTravelDestination(run,treasure),"Personal destinations reset with the floor");
            File.WriteAllText(At("Done.txt"),checks+" checks");Application.Quit(0);
        }
    }
}
#endif
