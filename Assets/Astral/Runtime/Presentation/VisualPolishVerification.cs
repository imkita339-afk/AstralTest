#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.IO;
using System.Linq;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    // Explicit opt-in GPU review of the shipped materials and the real resource HUD.
    internal sealed class VisualPolishVerification : MonoBehaviour
    {
        string output;int checks;bool failed;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Initialize()
        {
            var args=Environment.GetCommandLineArgs();int at=Array.IndexOf(args,"-astral-visual-review");
            if(at<0 || at+1>=args.Length) return;
            new GameObject("Visual polish review").AddComponent<VisualPolishVerification>().output=args[at+1];
        }
        void Check(bool pass,string message)
        {
            File.AppendAllText(Path.Combine(output,"verification.txt"),(pass ? "PASS " : "FAIL ")+message+"\n");
            checks++;if(!pass) failed=true;
        }
        IEnumerator Capture(string name)
        {
            yield return new WaitForEndOfFrame();ScreenCapture.CaptureScreenshot(Path.Combine(output,name+".png"));
            yield return new WaitForSeconds(.2f);
        }
        Color32[] Pixels(RenderTexture target)
        {
            var previous=RenderTexture.active;RenderTexture.active=target;
            var texture=new Texture2D(target.width,target.height,TextureFormat.RGBA32,false);
            texture.ReadPixels(new Rect(0,0,target.width,target.height),0,0);texture.Apply();
            var pixels=texture.GetPixels32();Destroy(texture);RenderTexture.active=previous;return pixels;
        }
        static int Delta(Color32[] a,Color32[] b) => a.Zip(b,(x,y)=>Mathf.Abs(x.r-y.r)+Mathf.Abs(x.g-y.g)+Mathf.Abs(x.b-y.b)>6 ? 1 : 0).Sum();
        IEnumerator Start()
        {
            Directory.CreateDirectory(output);Debug.developerConsoleVisible=false;
            while(!UnityEngine.Rendering.SplashScreen.isFinished) yield return null;
            Screen.SetResolution(1440,900,FullScreenMode.Windowed);
            var session=AstralSession.Instance;int attempts=session.Attempts;
            session.Port=7852;session.RequestedSeed=71334;session.ForcedBiome=0;
            bool previousReduced=session.ReducedEffects;session.SetReducedEffects(false);session.StartSession(true);
            PlayerPrefs.SetInt("Astral.Attempts",attempts);
            float timeout=Time.realtimeSinceStartup+30;
            while(!AstralPlayer.Local || !RunDirector.Instance.IsSpawned)
            { if(Time.realtimeSinceStartup>timeout) { Check(false,"startup");Application.Quit(1);yield break; }yield return null; }
            var player=AstralPlayer.Local;player.enabled=false;RunDirector.Instance.enabled=false;
            var camera=Camera.main;camera.GetComponent<OrbitCamera>().enabled=false;
            var post=camera.GetComponent<AstralPostProcessing>();
            var shader=Resources.Load<Shader>("AstralPostProcessing");
            Check(post && post.enabled && shader && shader.isSupported,"post processing is attached to the actual game camera and supported on the GPU");
            foreach(var light in FindObjectsByType<Light>(FindObjectsSortMode.None).Where(l=>l.type==LightType.Directional))
                Check(light.shadows==LightShadows.Soft && light.shadowStrength<=.4f,"directional shadows use soft filtering and low opacity");
            using(var art=new CosmicUI())
            {
                foreach(int type in new[]{0,1})
                {
                    string id=type==0 ? "hp" : "mp";
                    var full=Resources.Load<Texture2D>("UI/nebula-"+id+"-full");
                    var empty=Resources.Load<Texture2D>("UI/nebula-"+id+"-empty");
                    var mask=Resources.Load<Texture2D>("UI/nebula-"+id+"-shape-mask");
                    Check(full && empty && mask && full.width==1254 && full.width==mask.width,"separate "+id+" artwork and original mask are packaged at matching canvas sizes");
                    art.Animate(0,true,false,1,1,1);
                    var a=Pixels((RenderTexture)(type==0 ? art.HealthCloud : art.FlowCloud));
                    yield return null;art.Animate(0,true,false,0,0,1);
                    var b=Pixels((RenderTexture)(type==0 ? art.HealthCloud : art.FlowCloud));
                    Check(Delta(a,b)>1000,id+" full and empty differ visibly");
                    Check(a.Zip(b,(x,y)=>Mathf.Abs(x.a-y.a)).Max()==0,id+" spent resource preserves the exact silhouette alpha without holes");
                    Check(a[0].a==0 && b[b.Length-1].a==0,id+" exterior stays transparent");
                    yield return null;
                }
                art.Animate(1,true,false,.5f,.5f,1);var still=Pixels((RenderTexture)art.HealthCloud);
                yield return null;art.Animate(9,true,false,.5f,.5f,1);
                Check(Delta(still,Pixels((RenderTexture)art.HealthCloud))==0,"reduced effects freezes resource motion");
            }
            for(int biome=0;biome<3;biome++)
            {
                var state=RunDirector.Instance.Floor.Value;state.Biome=(BiomeId)biome;state.LocalFloor=1;
                SectorWorld.Instance.Generate(state);var world=SectorWorld.Instance;
                Vector3 center=world.SurfacePoint(world.Position(0));
                var cc=player.GetComponent<CharacterController>();cc.enabled=false;player.transform.position=center+Vector3.up*.1f;cc.enabled=true;
                camera.transform.position=center+new Vector3(0,3.4f,-7.5f);camera.transform.LookAt(center+Vector3.forward*7+Vector3.up*1.5f);
                yield return new WaitForSeconds(.5f);yield return Capture("World-"+biome+"-flow-a");
                var wall=world.GetComponentsInChildren<MeshRenderer>().First(r=>r.name.StartsWith("Shader boundary /"));
                int originalLayer=wall.gameObject.layer;wall.gameObject.layer=31;
                var probeObject=new GameObject("Isolated boundary GPU probe");var probe=probeObject.AddComponent<Camera>();
                probe.CopyFrom(camera);probe.enabled=false;probe.cullingMask=1<<31;probe.backgroundColor=Color.black;probe.clearFlags=CameraClearFlags.SolidColor;
                probe.transform.SetPositionAndRotation(camera.transform.position,camera.transform.rotation);
                var target=new RenderTexture(320,180,24,RenderTextureFormat.ARGB32);target.Create();probe.targetTexture=target;
                probe.Render();var moving=Pixels(target);yield return new WaitForSeconds(1.5f);probe.Render();
                Check(Delta(moving,Pixels(target))>20,"biome "+biome+" room boundary itself flows on the GPU");
                session.SetReducedEffects(true);yield return null;yield return null;probe.Render();var fixedWall=Pixels(target);
                yield return new WaitForSeconds(.3f);probe.Render();
                Check(Delta(fixedWall,Pixels(target))==0,"biome "+biome+" reduced effects freezes boundary geometry and volume");
                session.SetReducedEffects(false);wall.gameObject.layer=originalLayer;
                probe.targetTexture=null;target.Release();Destroy(target);Destroy(probeObject);
                yield return new WaitForSeconds(2);yield return Capture("World-"+biome+"-flow-b");
                if(biome==0)
                {
                    var previous=camera.targetTexture;var gpu=new RenderTexture(320,180,24,RenderTextureFormat.ARGB32);gpu.Create();camera.targetTexture=gpu;
                    camera.Render();var processed=Pixels(gpu);post.enabled=false;camera.Render();
                    Check(Delta(processed,Pixels(gpu))>100,"post processing visibly changes world rendering before the HUD");
                    post.enabled=true;camera.targetTexture=previous;gpu.Release();Destroy(gpu);
                }
                post.enabled=false;yield return Capture("World-"+biome+"-without-post");post.enabled=true;
                session.SetReducedEffects(true);yield return Capture("World-"+biome+"-reduced");session.SetReducedEffects(false);
                Check(world.GetComponentsInChildren<BiomeAtmosphere>().Length>0,"biome "+biome+" atmosphere remains active");
            }
            foreach(float fraction in new[]{1,.75f,.5f,.25f,0})
            {
                player.Health.Value=player.MaxHealth*fraction;player.Flow.Value=player.MaxFlow*fraction;
                yield return new WaitForSeconds(.2f);yield return Capture("Resources-"+(fraction*100).ToString("0"));
            }
            foreach(var size in new[]{new Vector2Int(1280,720),new Vector2Int(1920,1080),new Vector2Int(2560,1080)})
            {
                Screen.SetResolution(size.x,size.y,FullScreenMode.Windowed);player.Health.Value=player.MaxHealth*.5f;player.Flow.Value=player.MaxFlow*.5f;
                yield return new WaitForSeconds(.3f);yield return Capture("HUD-"+size.x);
            }
            session.SetReducedEffects(previousReduced);
            File.AppendAllText(Path.Combine(output,"verification.txt"),checks+" checks; "+(failed ? "FAILED" : "PASSED")+"\n");
            Application.Quit(failed ? 1 : 0);
        }
    }
}
#endif
