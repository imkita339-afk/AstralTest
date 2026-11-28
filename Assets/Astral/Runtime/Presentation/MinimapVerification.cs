#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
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
        IEnumerator Until(Func<bool> test)
        {
            float deadline=Time.realtimeSinceStartup+45;
            while(!test()) { if(Time.realtimeSinceStartup>deadline) { Check(false,"Network coordination timeout");yield break; }yield return null; }
        }
        IEnumerator Capture(string label)
        {
            yield return new WaitForEndOfFrame();var image=ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(At((client ? "Client-" : "Host-")+label+".png"),image.EncodeToPNG());Destroy(image);
        }
        IEnumerator Start()
        {
            Directory.CreateDirectory(output);
            while(!UnityEngine.Rendering.SplashScreen.isFinished) yield return null;
            Screen.SetResolution(1440,900,FullScreenMode.Windowed);
            var session=AstralSession.Instance;int attempts=session.Attempts;
            session.Port=7847;session.Address="127.0.0.1:7847";session.RequestedSeed=71334;
            if(client) yield return Until(()=>File.Exists(At("Ready.txt")));
            session.StartSession(!client);PlayerPrefs.SetInt("Astral.Attempts",attempts);
            yield return Until(()=>AstralPlayer.Local && RunDirector.Instance && RunDirector.Instance.IsSpawned);
            var player=AstralPlayer.Local;player.enabled=false;
            var run=RunDirector.Instance;var world=SectorWorld.Instance;
            Camera.main.GetComponent<OrbitCamera>().enabled=false;
            if(!client) { run.enabled=false;File.WriteAllText(At("Ready.txt"),"ready"); }
            yield return Until(()=>RunDirector.Players.Length==2);
            var controller=player.GetComponent<CharacterController>();controller.enabled=false;
            player.transform.position=world.SurfacePoint(world.Position(0)+(client ? Vector3.right*7 : Vector3.left*5),2);
            player.transform.rotation=Quaternion.Euler(0,client ? 90 : 0,0);
            Camera.main.transform.position=world.Position(0)+new Vector3(0,12,-14);Camera.main.transform.LookAt(world.Position(0));
            yield return new WaitForSeconds(2);
            var other=RunDirector.Players.First(p=>p!=player);
            Check(Vector3.Dot(other.transform.forward,client ? Vector3.forward : Vector3.right)>.98f,"Remote heading replicated correctly");
            Check(Vector3.Distance(player.transform.position,other.transform.position)>8,"Separate player positions replicated");
            yield return Capture("initial");
            if(client)
            {
                File.WriteAllText(At("ClientReady.txt"),"ready");
                yield return Until(()=>File.Exists(At("Rotated.txt")));
                yield return new WaitForSeconds(1);
                Check(Vector3.Dot(other.transform.forward,Vector3.back)>.98f,"Remote rotation updates without movement");
                yield return Capture("rotated");File.WriteAllText(At("ClientDone.txt"),checks+" checks");
                yield return Until(()=>File.Exists(At("Done.txt")));Application.Quit(0);yield break;
            }
            yield return Until(()=>File.Exists(At("ClientReady.txt")));
            var hud=session.GetComponent<AstralHUD>();
            var projection=typeof(AstralHUD).GetMethod("MapPoint",BindingFlags.Instance|BindingFlags.NonPublic);
            Vector2 Project(Vector3 p) => (Vector2)projection.Invoke(hud,new object[]{p,Vector2.zero});
            Vector2 origin=Project(player.transform.position);
            Check(Project(player.transform.position+Vector3.forward).y<origin.y && Project(player.transform.position+Vector3.right).x>origin.x,"North/up and east/right projection");
            player.transform.rotation=Quaternion.Euler(0,180,0);File.WriteAllText(At("Rotated.txt"),"ready");
            yield return Until(()=>File.Exists(At("ClientDone.txt")));
            run.VisitedRooms.Value=(1<<world.Layout.Rooms.Count)-1;
            yield return new WaitForSeconds(1);yield return Capture("explored");
            foreach(var size in new[]{new Vector2Int(1280,720),new Vector2Int(2560,1080)})
            {
                Screen.SetResolution(size.x,size.y,FullScreenMode.Windowed);yield return new WaitForSeconds(.5f);
                yield return Capture(size.x+"x"+size.y);
            }
            player.Health.Value=0;yield return Capture("downed");player.Health.Value=player.MaxHealth;
            var old=world.Layout;world.Generate(run.Floor.Value);yield return new WaitForSeconds(.5f);
            var cached=typeof(AstralHUD).GetField("mappedLayout",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(hud);
            Check(world.Layout!=old && cached==world.Layout,"Geometry cache resets even when the same seed regenerates");
            File.WriteAllText(At("Done.txt"),checks+" checks");Application.Quit(0);
        }
    }
}
#endif
