#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Astral
{
    // Opt-in review of the actual shader and client geometry; normal games never create this.
    // Run only from the integration chat's new development player, not an older executable.
    sealed class PlanetVfxVerification : MonoBehaviour
    {
        string output,captureStage="setup";
        VisualFrameRecorder recorder;
        int checks;
        bool failed,showAtlas;
        AstralSession reviewSession;
        bool originalReduced,restoreSettings;
        float deadline;
        readonly string[] ids={"mercury","venus","earth","moon","mars","phobos","neptune","pluto","spatium"};
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Initialize()
        {
            var args=Environment.GetCommandLineArgs();int at=Array.IndexOf(args,"-astral-planet-vfx-review");
            if(at<0 || at+1>=args.Length) return;
            var review=new GameObject("Planet VFX / explicit review").AddComponent<PlanetVfxVerification>();
            review.output=args[at+1];Directory.CreateDirectory(review.output);review.deadline=Time.realtimeSinceStartup+240;
        }
        void Update()
        {
            if(Time.realtimeSinceStartup>deadline) { Check(false,"review timed out");Finish(); }
        }
        void Check(bool value,string label)
        {
            checks++;failed|=!value;File.AppendAllText(Path.Combine(output,"vfx-verification.txt"),(value ? "PASS " : "FAIL ")+label+"\n");
        }
        void Finish()
        {
            if(recorder) recorder.Stop();RestoreSettings();
            File.AppendAllText(Path.Combine(output,"vfx-verification.txt"),"RESULT "+(failed ? "FAIL" : "PASS")+" / "+checks+" checks\n");Application.Quit(failed ? 1 : 0);enabled=false;
        }
        void RestoreSettings()
        {
            if(!restoreSettings) return;restoreSettings=false;
            if(reviewSession) reviewSession.SetReducedEffects(originalReduced);
        }
        void OnDestroy() { RestoreSettings(); }
        Color32[] Pixels(Texture input)
        {
            var rt=input as RenderTexture;if(!rt) { Check(false,"surface is a GPU render texture");return Array.Empty<Color32>(); }
            var previous=RenderTexture.active;RenderTexture.active=rt;
            var image=new Texture2D(rt.width,rt.height,TextureFormat.RGBA32,false);image.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);image.Apply();
            var result=image.GetPixels32();Destroy(image);RenderTexture.active=previous;return result;
        }
        IEnumerator Capture(string name)
        {
            // ScreenCapture keeps only one request for a rendered frame. Suspend the
            // recorder's Update, drain the previous request, then take the isolated still.
            bool resume=recorder && !recorder.Paused;
            if(resume) recorder.Paused=true;
            yield return new WaitForEndOfFrame();yield return null;
            yield return new WaitForEndOfFrame();ScreenCapture.CaptureScreenshot(Path.Combine(output,name+".png"));
            yield return new WaitForSeconds(.15f);
            if(resume && recorder) recorder.Paused=false;
        }
        IEnumerator Start()
        {
            Debug.developerConsoleVisible=false;
            while(!UnityEngine.Rendering.SplashScreen.isFinished) yield return null;
            Screen.SetResolution(1440,900,FullScreenMode.Windowed);
            var session=AstralSession.Instance;bool previousReduced=session.ReducedEffects;int attempts=session.Attempts;
            reviewSession=session;originalReduced=previousReduced;restoreSettings=true;
            session.Port=7868;session.RequestedSeed=71334;session.ForcedBiome=0;session.SetReducedEffects(false);session.StartSession(true);
            PlayerPrefs.SetInt("Astral.Attempts",attempts);
            while(!AstralPlayer.Local || !RunDirector.Instance || !RunDirector.Instance.IsSpawned) yield return null;
            var player=AstralPlayer.Local;player.enabled=false;RunDirector.Instance.enabled=false;
            foreach(var enemy in FindObjectsByType<AstralEnemy>(FindObjectsSortMode.None)) if(enemy.IsSpawned) enemy.NetworkObject.Despawn();
            var hud=session.GetComponent<AstralHUD>();if(hud) hud.enabled=false;
            var camera=Camera.main;camera.GetComponent<OrbitCamera>().enabled=false;
            Vector3 point=SectorWorld.Instance.SurfacePoint(player.transform.position+Vector3.forward*3);
            camera.transform.position=point+new Vector3(0,7,-9);camera.transform.LookAt(point+Vector3.up*.3f);
            Check(Resources.Load<Shader>("PlanetSurfaceVfx") && Resources.Load<Shader>("PlanetSurfaceVfx").isSupported,"alpha-locked planet shader is packaged and supported");
            foreach(string resource in new[]{"PlanetVfxV2/FacetedMatter","PlanetVfxV2/FacetedMatterDepth","PlanetVfxV2/FlowMatter","PlanetVfxV2/ImpactMatter"})
            {
                var shader=Resources.Load<Shader>(resource);Check(shader && shader.isSupported,resource+" is packaged and supported on the actual GPU");
            }
            Check(Resources.Load<TextAsset>("PlanetVfxV2/Shapes"),"authored matter meshes are packaged as the actual runtime resource");
            showAtlas=true;
            foreach(string id in ids)
            {
                var a=Pixels(PlanetSurfaceVfx.Get(id,false));yield return new WaitForSeconds(.45f);
                var b=Pixels(PlanetSurfaceVfx.Get(id,false));var c=Pixels(PlanetSurfaceVfx.Get(id,true));
                bool valid=a.Length>0 && b.Length==a.Length && c.Length==a.Length;
                Check(valid && a.Zip(b,(x,y)=>Mathf.Abs(x.a-y.a)).Max()==0 && a.Zip(c,(x,y)=>Mathf.Abs(x.a-y.a)).Max()==0,id+" preserves exact GPU alpha during motion and ReducedEffects");
                Check(valid && a[0].a==0 && a[a.Length-1].a==0,id+" keeps transparent corners");
                if(valid) Check(a.Zip(c,(x,y)=>Mathf.Abs(x.r-y.r)+Mathf.Abs(x.g-y.g)+Mathf.Abs(x.b-y.b)>2 ? 1 : 0).Sum()>8,id+" animates surface RGB");
                yield return new WaitForSeconds(.12f);var d=Pixels(PlanetSurfaceVfx.Get(id,true));
                Check(valid && c.SequenceEqual(d),id+" ReducedEffects surface is stationary");
            }
            yield return Capture("Atlas-alpha-locked");showAtlas=false;
            foreach(bool reduced in new[]{false,true})
            {
                session.SetReducedEffects(reduced);string suffix=reduced ? "reduced" : "full";
                recorder=VisualFrameRecorder.Begin(Path.Combine(output,"Sequences",suffix),15,()=>captureStage);
                captureStage="Mars / prepare";float prepareEnds=Time.time+1;
                var mars=MarsSpearEffect.Create(point,1.8f,1,7,1);
                yield return new WaitForSeconds(.5f);yield return Capture("Mars-prepare-"+suffix);
                while(Time.time<prepareEnds) yield return null;captureStage="Mars / action contact fade";
                mars.Resolve(true);yield return new WaitForSeconds(.12f);yield return Capture("Mars-erupt-"+suffix);yield return new WaitForSeconds(1.2f);
                foreach(var kind in new[]{AstralPlanetEffectKind.Moon,AstralPlanetEffectKind.Wave,AstralPlanetEffectKind.Cloud})
                {
                    bool wave=kind==AstralPlanetEffectKind.Wave;
                    // Neptune runs along the ground toward the aim; preview a 6 m lane.
                    float reach=6,duration=wave ? reach/AstralPlayer.NeptuneWaveSpeed+AstralPlayer.NeptuneWaveFade : kind==AstralPlanetEffectKind.Cloud ? 4 : 2;
                    captureStage=kind+" / onset action fade";
                    AstralPlanetEffect.Create(player,100+(int)kind,-1,kind,point,wave ? point+player.transform.forward*reach : Vector3.zero,
                        kind==AstralPlanetEffectKind.Moon ? 4 : wave ? AstralPlayer.NeptuneWaveHalfWidth : 2,duration,0);
                    yield return new WaitForSeconds(.12f);yield return Capture(kind+"-"+suffix);
                    yield return new WaitForSeconds(Mathf.Max(.15f,duration-.2f));
                    foreach(var e in player.GetComponentsInChildren<AstralPlanetEffect>()) Destroy(e.gameObject);yield return null;
                }
                captureStage="Venus Mercury / replicated owner states";player.VenusAuraActive.Value=true;player.MercuryMoveBonus.Value=.15f;yield return new WaitForSeconds(.15f);yield return Capture("Owner-states-"+suffix);
                yield return new WaitForSeconds(1);player.VenusAuraActive.Value=false;player.MercuryMoveBonus.Value=0;
                foreach(var id in new[]{PlanetVfxIdentity.Earth,PlanetVfxIdentity.Phobos,PlanetVfxIdentity.Pluto})
                {
                    captureStage=id+" / immediate contact decay";var tint=PlanetVfxStyle.Color(id);PlanetContactVfx.Play(point+Vector3.up*.3f,Vector3.up,tint,.6f,false,player.transform);
                    yield return Capture("Contact-"+id+"-"+suffix);yield return new WaitForSeconds(.4f);
                }
                yield return ReviewTrackedAbilities(player,point);
                yield return ReviewHammer(player,point);
                captureStage="fade / end";yield return new WaitForSeconds(.35f);recorder.Stop();yield return new WaitForSeconds(.25f);Destroy(recorder.gameObject);recorder=null;
            }
            // This shelf checks presentation; existing ProgressionVerification exercises real server ability triggers and peers.
            session.SetReducedEffects(previousReduced);Finish();
        }
        IEnumerator ReviewTrackedAbilities(AstralPlayer player,Vector3 point)
        {
            var go=Instantiate(reviewSession.EnemyPrefab,PlanetVfxStyle.Surface(point+Vector3.right*3),Quaternion.identity);
            var target=go.GetComponent<AstralEnemy>();target.RoleIndex=0;target.HomeZoneIndex=0;
            go.GetComponent<Unity.Netcode.NetworkObject>().Spawn();target.TrainingTarget.Value=true;target.Health.Value=1000;target.enabled=false;
            captureStage="Earth / launch homing contact fade";int token=902;
            Vector3 from=point+Vector3.left*2+Vector3.up*.8f,to=target.CombatCenter;
            AstralPlanetEffect.Create(player,token,-1,AstralPlanetEffectKind.Missile,from,to,.18f,8,target.NetworkObjectId);
            yield return new WaitForSeconds(Vector3.Distance(from,to)/18);
            foreach(var e in player.GetComponentsInChildren<AstralPlanetEffect>()) if(e.Token==token) e.Resolve(to,true);
            yield return new WaitForSeconds(.65f);
            captureStage="Phobos / sourced fear form fade";
            AstralPlanetEffect.Create(player,903,-1,AstralPlanetEffectKind.Fear,to,Vector3.zero,.5f,2,target.NetworkObjectId);
            yield return new WaitForSeconds(2.3f);target.NetworkObject.Despawn();
        }
        IEnumerator ReviewHammer(AstralPlayer player,Vector3 point)
        {
            var model=Instantiate(player.HammerSpec.Model,point+Vector3.up*1.3f,Quaternion.identity);
            model.transform.localScale=Vector3.one*.69f;
            var core=model.transform.Find("Core_Origin");if(!core) { Destroy(model);yield break; }
            var material=AstralWeaponVfx.Bind(core,player);float start=Time.time;
            captureStage="Hammer / actual model presentation charge";
            while(Time.time-start<player.HammerSpec.FullCharge)
            {
                material.SetCharge((Time.time-start)/player.HammerSpec.FullCharge,false,true);yield return null;
            }
            material.SetCharge(1,true,true);captureStage="Hammer / ready";yield return new WaitForSeconds(.45f);
            material.SetCharge(0,false,false);captureStage="Hammer / ground contact decay";
            AstralWeaponVfx.Impact(point,Vector3.up,point,player.HammerSpec.Reach,HammerContact.Ground,1);yield return new WaitForSeconds(.95f);
            captureStage="Hammer / actual model flight wake";start=Time.time;
            Vector3 initial=model.transform.position;
            while(Time.time-start<1.1f)
            {
                float t=(Time.time-start)/1.1f;model.transform.position=initial+Vector3.right*Mathf.Sin(t*Mathf.PI)*3;
                model.transform.rotation=Quaternion.Euler(0,t*720,0);
                material.Stroke(HammerTrail.Outbound,core.position,Vector3.up,1,0);yield return null;
            }
            captureStage="Hammer / airburst contact decay";Vector3 burst=point+Vector3.up*1.4f;
            AstralWeaponVfx.Impact(burst,Vector3.up,burst,3,HammerContact.Airburst,1);yield return new WaitForSeconds(.95f);
            captureStage="Hammer / spin trail";start=Time.time;
            while(Time.time-start<.9f)
            {
                model.transform.rotation=Quaternion.Euler(0,(Time.time-start)*435,0)*Quaternion.Euler(78,0,-7);
                material.Stroke(HammerTrail.Spin,core.position+model.transform.right*(HammerLightMotion.HammerFaceOffset*.69f),model.transform.up,2,0);yield return null;
            }
            yield return new WaitForSeconds(.25f);Destroy(model);
        }
        void OnGUI()
        {
            if(!showAtlas) return;
            float scale=Mathf.Min(Screen.width/1440f,Screen.height/900f);GUI.matrix=Matrix4x4.Scale(Vector3.one*scale);
            GUI.Box(new Rect(24,28,1392,215),"Planet VFX / actual GPU surface atlas");
            for(int i=0;i<ids.Length;i++)
            {
                var texture=PlanetSurfaceVfx.Get(ids[i],PlanetVfxStyle.Reduced);
                if(texture) GUI.DrawTexture(new Rect(38+i*153,62,135,135),texture,ScaleMode.ScaleToFit,true);
                GUI.Label(new Rect(42+i*153,204,145,24),ids[i]);
            }
        }
    }
}
#endif
