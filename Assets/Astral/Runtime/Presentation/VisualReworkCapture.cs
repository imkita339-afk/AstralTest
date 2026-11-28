#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Astral.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace Astral
{
    // Opt-in visual evidence only. This never runs in a normal game or edits assets.
    // Native asset galleries, actual placed props and real enemy AI are labelled separately.
    sealed partial class VisualReworkCapture : MonoBehaviour
    {
        readonly Stack<IEnumerator> work=new Stack<IEnumerator>();
        readonly List<Light> worldLights=new List<Light>();
        readonly List<bool> worldLightEnabled=new List<bool>();
        string output,mode,title="Visual rework / loading";
        bool running,neutral,oldFog,oldReduced;
        int checks,runtimeErrors;
        string firstRuntimeError;
        double deadline;
        AstralSession session;
        AstralPlayer player;
        RunDirector run;
        Camera view;
        AstralPostProcessing post;
        bool oldPost;
        AmbientMode oldAmbientMode;
        Color oldAmbient,oldBackground;
        CameraClearFlags oldClear;
        GameObject studio;
        Material floorMaterial;
        Transform floor;
        Vector3 StudioPoint => new Vector3(6000,200,6000);
        static readonly string[] EnemyIds={"flying-star","energy-cube","star-slime"};
        static readonly EnemyArchetype[] EnemyKinds={EnemyArchetype.FlyingStar,EnemyArchetype.EnergyCube,EnemyArchetype.StarSlime};
        static readonly string[][] PropIds={
            new[]{"Sarcophagus","StellarRemnant","CrystalCluster","RockCluster","Beacon","TowerPillar","TowerArcade"},
            new[]{"GiantMushroom","MushroomCluster","MyceliumRock"},
            new[]{"BrokenDuct","WasteTank","ScrapHeap"}};

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Initialize()
        {
            var args=Environment.GetCommandLineArgs();int at=Array.IndexOf(args,"-astral-visual-rework-review");
            if(at<0 || at+1>=args.Length) return;
            var review=new GameObject("Explicit visual rework evidence").AddComponent<VisualReworkCapture>();
            Application.logMessageReceived+=review.ObserveRuntimeLog;
            review.output=args[at+1];review.mode="all";
            int option=Array.IndexOf(args,"-astral-visual-rework-mode");
            if(option>=0 && option+1<args.Length) review.mode=args[option+1];
            Directory.CreateDirectory(review.output);review.deadline=Time.realtimeSinceStartupAsDouble+600;
            review.work.Push(review.Exercise());review.running=true;
        }
        void Update()
        {
            if(!running) return;
            try
            {
                if(Time.realtimeSinceStartupAsDouble>deadline) throw new Exception("Visual evidence deadline");
                TickCaptureGameplay();
                if(work.Count==0) { Finish(0);return; }
                var current=work.Peek();
                if(!current.MoveNext()) work.Pop();else if(current.Current is IEnumerator nested) work.Push(nested);
            }
            catch(Exception e) { File.AppendAllText(FileAt("verification.txt"),"FAIL "+e+"\n");Debug.LogException(e);Finish(1); }
        }
        string FileAt(string name) => Path.Combine(output,name);
        void Check(bool value,string message)
        {
            if(!value) throw new Exception(message);
            checks++;File.AppendAllText(FileAt("verification.txt"),"PASS "+message+"\n");
        }
        void Finish(int code)
        {
            if(code==0 && runtimeErrors>0)
            {
                File.AppendAllText(FileAt("verification.txt"),"FAIL runtime Error/Exception count "+runtimeErrors+": "+firstRuntimeError+"\n");code=1;
            }
            running=false;RestoreWorldLighting();
            if(session) session.SetReducedEffects(oldReduced);
            File.AppendAllText(FileAt("verification.txt"),"RESULT "+code+" / checks "+checks+"\n");Application.Quit(code);
        }
        void ObserveRuntimeLog(string message,string stack,LogType type)
        {
            if(!running || (type!=LogType.Error && type!=LogType.Exception && type!=LogType.Assert)) return;
            runtimeErrors++;if(firstRuntimeError==null) firstRuntimeError=message.Replace('\n',' ');
        }
        static IEnumerator Wait(float seconds)
        { double end=Time.realtimeSinceStartupAsDouble+seconds;while(Time.realtimeSinceStartupAsDouble<end) yield return null; }
        static IEnumerator Until(Func<bool> ready,float seconds=25)
        {
            double end=Time.realtimeSinceStartupAsDouble+seconds;
            while(!ready()) { if(Time.realtimeSinceStartupAsDouble>end) throw new Exception("Visual review condition timed out");yield return null; }
        }
        static void Position(GameObject go,Vector3 point)
        { var cc=go.GetComponent<CharacterController>();if(cc) cc.enabled=false;go.transform.position=point;if(cc) cc.enabled=true;Physics.SyncTransforms(); }
        IEnumerator Still(string name)
        {
            title=name;yield return Wait(.16f);ScreenCapture.CaptureScreenshot(FileAt(name+".png"));yield return Wait(.2f);
        }
        IEnumerator Sequence(string name,float seconds,Func<string> state=null,Func<bool> finished=null)
        {
            title=name;string folder=FileAt(name);Directory.CreateDirectory(folder);
            Screen.SetResolution(960,600,FullScreenMode.Windowed);yield return Wait(.3f);
            var rows=new List<string>{"frame,seconds,state"};double began=Time.realtimeSinceStartupAsDouble,next=began;int frame=0;
            while(Time.realtimeSinceStartupAsDouble-began<seconds && !(frame>=12 && (finished?.Invoke()??false)))
            {
                double now=Time.realtimeSinceStartupAsDouble;
                if(now>=next)
                {
                    ScreenCapture.CaptureScreenshot(Path.Combine(folder,"frame-"+frame.ToString("D4")+".png"));
                    rows.Add(frame+","+(now-began).ToString("0.000000",CultureInfo.InvariantCulture)+","+(state?.Invoke()??"presentation"));
                    frame++;next=now+1.0/15;
                }
                yield return null;
            }
            File.WriteAllLines(Path.Combine(folder,"frames.csv"),rows);
            Check(frame>=12,"actual rendered frames captured: "+name+" / "+frame);
            Screen.SetResolution(1440,900,FullScreenMode.Windowed);yield return Wait(.3f);
        }
        IEnumerator Exercise()
        {
            while(!UnityEngine.Rendering.SplashScreen.isFinished) yield return null;
            Debug.developerConsoleVisible=false;
            // A real size transition initializes a hidden DX12 backbuffer before capture.
            Screen.SetResolution(1438,898,FullScreenMode.Windowed);yield return Wait(.3f);
            Screen.SetResolution(1440,900,FullScreenMode.Windowed);yield return Wait(.3f);
            session=AstralSession.Instance;oldReduced=session.ReducedEffects;int attempts=session.Attempts;
            session.Port=7879;session.RequestedSeed=71334;session.ForcedBiome=0;session.SetReducedEffects(false);session.StartSession(true);
            PlayerPrefs.SetInt("Astral.Attempts",attempts);
            yield return Until(()=>AstralPlayer.Local && RunDirector.Instance && RunDirector.Instance.IsSpawned);
            player=AstralPlayer.Local;run=RunDirector.Instance;
            yield return Until(()=>run.Phase.Value==RunPhase.Sanctuary);
            player.enabled=false;run.enabled=false;run.AdminTraining.Value=true;player.AdminInvulnerable.Value=true;
            var hud=session.GetComponent<AstralHUD>();yield return Wait(.3f);hud.enabled=false;
            view=Camera.main;view.GetComponent<OrbitCamera>().enabled=false;post=view.GetComponent<AstralPostProcessing>();
            ClearEnemies();
            if(mode=="all" || mode=="models") yield return Galleries();
            if(mode=="all" || mode=="world") yield return PlacedProps();
            if(mode=="all" || mode=="enemy-motion") yield return EnemyMotion();
            if(mode=="all" || mode=="vfx") yield return PlanetMotion();
            if(mode=="all" || mode=="vfx") yield return MarsOpacityChecks();
            if(mode=="all" || mode=="weapon-motion") yield return WeaponMotion();
            if(mode=="hammer-polish") yield return HammerPolish();
            if(mode=="world-polish") yield return WorldPolish();
            if(mode=="enemy-polish" || mode=="enemy-polish-render") yield return EnemyPolish();
            Check(player.MaxHealth==120 && player.MaxFlow==60 && player.Inventory.Count==0,"presentation review preserves starting stats and empty inventory");
        }
        void ClearEnemies()
        { foreach(var enemy in FindObjectsByType<AstralEnemy>(FindObjectsSortMode.None)) if(enemy.IsSpawned) enemy.NetworkObject.Despawn(); }
        static Bounds GeometryBounds(GameObject root)
        {
            var renderers=root.GetComponentsInChildren<MeshRenderer>().Where(r=>r.enabled && r.gameObject.activeInHierarchy).ToArray();
            if(renderers.Length==0) throw new Exception("Model has no visible mesh: "+root.name);
            var bounds=renderers[0].bounds;foreach(var renderer in renderers.Skip(1)) bounds.Encapsulate(renderer.bounds);return bounds;
        }
        void NeutralLighting()
        {
            if(neutral) return;neutral=true;
            oldFog=RenderSettings.fog;oldAmbientMode=RenderSettings.ambientMode;oldAmbient=RenderSettings.ambientLight;
            oldClear=view.clearFlags;oldBackground=view.backgroundColor;oldPost=post && post.enabled;
            foreach(var light in FindObjectsByType<Light>(FindObjectsSortMode.None)) { worldLights.Add(light);worldLightEnabled.Add(light.enabled);light.enabled=false; }
            RenderSettings.fog=false;RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=new Color(.42f,.43f,.45f);
            view.clearFlags=CameraClearFlags.SolidColor;view.backgroundColor=new Color(.075f,.085f,.105f);if(post) post.enabled=false;
            studio=new GameObject("Review-only neutral studio");
            var plane=GameObject.CreatePrimitive(PrimitiveType.Cube);Destroy(plane.GetComponent<Collider>());plane.transform.SetParent(studio.transform,false);
            floor=plane.transform;floor.position=StudioPoint-Vector3.up*.06f;floor.localScale=new Vector3(32,.1f,32);
            floorMaterial=new Material(Shader.Find("Standard")){color=new Color(.2f,.215f,.235f)};floorMaterial.SetFloat("_Glossiness",.12f);plane.GetComponent<Renderer>().sharedMaterial=floorMaterial;
            StudioLight("Neutral soft key",new Vector3(42,-32,0),1.05f,true);
            StudioLight("Neutral fill",new Vector3(24,135,0),.42f,false);
        }
        void StudioLight(string name,Vector3 rotation,float intensity,bool shadows)
        {
            var lamp=new GameObject(name).AddComponent<Light>();lamp.transform.SetParent(studio.transform,false);
            lamp.type=LightType.Directional;lamp.color=Color.white;lamp.intensity=intensity;lamp.transform.rotation=Quaternion.Euler(rotation);
            lamp.shadows=shadows ? LightShadows.Soft : LightShadows.None;lamp.shadowStrength=.55f;
        }
        void RestoreWorldLighting()
        {
            if(!neutral) return;neutral=false;
            for(int i=0;i<worldLights.Count;i++) if(worldLights[i]) worldLights[i].enabled=worldLightEnabled[i];
            worldLights.Clear();worldLightEnabled.Clear();RenderSettings.fog=oldFog;RenderSettings.ambientMode=oldAmbientMode;RenderSettings.ambientLight=oldAmbient;
            if(view) { view.clearFlags=oldClear;view.backgroundColor=oldBackground;view.orthographic=false;view.fieldOfView=65; }
            if(post) post.enabled=oldPost;if(studio) Destroy(studio);if(floorMaterial) Destroy(floorMaterial);
        }
        void FrameModel(Bounds bounds,float yaw,bool orthographic)
        {
            float horizontal=Mathf.Max(bounds.size.x,bounds.size.z),vertical=bounds.size.y;
            view.orthographic=orthographic;view.fieldOfView=65;
            float extent=Mathf.Max(vertical,horizontal/view.aspect)*.63f;
            view.orthographicSize=Mathf.Max(.35f,extent);
            float distance=Mathf.Max(1,Mathf.Max(vertical,horizontal/view.aspect)/(.9f*Mathf.Tan(32.5f*Mathf.Deg2Rad)));
            Quaternion angle=Quaternion.Euler(orthographic ? 0 : 22,yaw,0);
            view.transform.SetPositionAndRotation(bounds.center+angle*Vector3.back*distance,angle);
            floor.position=new Vector3(StudioPoint.x,bounds.min.y-.06f,StudioPoint.z);
            float size=Mathf.Max(12,horizontal*4);floor.localScale=new Vector3(size,.1f,size);
        }
        IEnumerator Gallery(string id,GameObject prefab,float scale,float frontYaw=0)
        {
            Check(prefab,"model packaged: "+id);var model=Instantiate(prefab,StudioPoint,Quaternion.identity);model.transform.localScale*=scale;
            try
            {
                var renderers=model.GetComponentsInChildren<MeshRenderer>();
                var emissionKeywords=renderers.Select(r=>r.sharedMaterials.Select(m=>m && m.IsKeywordEnabled("_EMISSION")).ToArray()).ToArray();
                Check(renderers.All(r=>r.sharedMaterials.All(m=>m && m.shader && m.shader.isSupported)),"materials supported: "+id);
                Check(model.GetComponentsInChildren<Collider>().Length==0,"visual prefab has no extra colliders: "+id);
                var bounds=GeometryBounds(model);
                Check(bounds.size.sqrMagnitude>.01f && float.IsFinite(bounds.size.sqrMagnitude),"finite solid mesh bounds: "+id);
                File.AppendAllText(FileAt("model-bounds.tsv"),id+"\t"+bounds.size+"\t"+renderers.Length+" renderers\n");
                foreach(var pose in new[]{("front",0f,true),("side",90f,true),("back",180f,true),("three-quarter",32f,false)})
                { FrameModel(bounds,frontYaw+pose.Item2,pose.Item3);yield return Still("Models-"+id+"-neutral-"+pose.Item1); }
                // No texture/material asset is changed: an instance block suppresses emission.
                var block=new MaterialPropertyBlock();block.SetColor("_EmissionColor",Color.black);
                foreach(var renderer in renderers) renderer.SetPropertyBlock(block);
                FrameModel(bounds,frontYaw+32,false);yield return Still("Models-"+id+"-neutral-emission-off");
                Check(renderers.Select((r,index)=>r.sharedMaterials.Select(m=>m && m.IsKeywordEnabled("_EMISSION")).SequenceEqual(emissionKeywords[index])).All(same=>same),"emission-off instance leaves shared material keywords unchanged: "+id);
            }
            finally { Destroy(model); }
            yield return null;
        }
        IEnumerator Galleries()
        {
            NeutralLighting();
            for(int i=0;i<EnemyIds.Length;i++)
            {
                var spec=session.Catalog.Enemies.First(e=>e.Archetype==EnemyKinds[i]);
                yield return Gallery(EnemyIds[i],Resources.Load<GameObject>("CemeteryEnemies/"+EnemyIds[i]),spec.BodySize,180);
            }
            foreach(string id in PropIds.SelectMany(ids=>ids))
            { var entry=session.Catalog.Environment.Find(id);Check(entry!=null,"environment family exists: "+id);yield return Gallery(id,entry.Model,1); }
            RestoreWorldLighting();
        }
        void GameCamera(Vector3 heroPoint,float yaw=0,float pitch=22)
        {
            view.orthographic=false;view.fieldOfView=65;var rotation=Quaternion.Euler(pitch,yaw,0);
            view.transform.SetPositionAndRotation(heroPoint+Vector3.up*1.25f+rotation*new Vector3(.55f,.25f,-6),rotation);
        }
        IEnumerator PlacedProps()
        {
            RestoreWorldLighting();
            for(int biome=0;biome<3;biome++)
            {
                run.BeginRun(71334,biome);run.enabled=false;yield return Wait(.4f);ClearEnemies();run.Phase.Value=RunPhase.Combat;run.AdminTraining.Value=true;
                Vector3 point=SectorWorld.Instance.SurfacePoint(SectorWorld.Instance.Position(0),.05f);Position(player.gameObject,point);GameCamera(point);
                yield return Still("World-"+biome+"-player-camera");
                var all=SectorWorld.Instance.GetComponentsInChildren<Transform>().Where(t=>t.name.StartsWith("Environment / ",StringComparison.Ordinal)).ToArray();
                foreach(string id in PropIds[biome])
                {
                    var placed=all.FirstOrDefault(t=>t.name=="Environment / "+id);Check(placed,"actual placed environment family: "+id);
                    var expected=session.Catalog.Environment.Find(id);var collider=placed.GetComponent<BoxCollider>();
                    if(collider) Check((collider.size-expected.ColliderSize).sqrMagnitude<.000001f,"placed collider follows preserved footprint: "+id);
                    int site=SectorWorld.Instance.NearestRoom(placed.position);
                    float yaw=placed.eulerAngles.y;Vector3 approach=Quaternion.Euler(0,yaw,0)*Vector3.back*4;
                    bool backdrop=id=="TowerPillar" || id=="TowerArcade";
                    point=backdrop ? SectorWorld.Instance.Position(site) : SectorWorld.Instance.FindOpenPoint(site,placed.position+approach,.6f);
                    point=SectorWorld.Instance.SurfacePoint(point,.05f);Position(player.gameObject,point);
                    Vector3 toward=placed.position-point;toward.y=0;
                    if(toward.sqrMagnitude>.01f) yaw=Quaternion.LookRotation(toward).eulerAngles.y;
                    // Tower architecture is a distant backdrop. Stay on the playable floor rather than teleporting outside it.
                    GameCamera(point,yaw,backdrop ? -12 : 22);
                    yield return Still("World-"+id+(backdrop ? "-backdrop-from-playable-site" : "-player-camera"));
                }
            }
        }
        IEnumerator EnemyMotion()
        {
            RestoreWorldLighting();run.BeginRun(71334,0);run.enabled=false;yield return Wait(.4f);ClearEnemies();
            run.Phase.Value=RunPhase.Combat;run.AdminTraining.Value=true;player.AdminInvulnerable.Value=true;
            Vector3 point=SectorWorld.Instance.SurfacePoint(SectorWorld.Instance.Position(0),.05f);
            for(int i=0;i<EnemyKinds.Length;i++)
            {
                Position(player.gameObject,point);player.Recover(1);GameCamera(point,22);
                int role=Array.FindIndex(session.Catalog.Enemies,e=>e.Archetype==EnemyKinds[i]);Check(role>=0,"enemy archetype exists: "+EnemyIds[i]);
                var spec=session.Catalog.Enemies[role];float distance=spec.Archetype==EnemyArchetype.StarSlime ? 2.5f : 4.5f;
                Vector3 spawn=SectorWorld.Instance.FindOpenPoint(0,point+Vector3.forward*distance,spec.BodySize*.5f+.1f);
                var go=Instantiate(session.EnemyPrefab,spawn,Quaternion.Euler(0,180,0));var enemy=go.GetComponent<AstralEnemy>();enemy.RoleIndex=role;enemy.HomeZoneIndex=0;
                enemy.NetworkObject.Spawn();enemy.Health.Value=1000;
                if(mode.StartsWith("enemy-polish",StringComparison.Ordinal))
                {
                    var actual=enemy.GetComponent<CemeteryEnemyVisual>();
                    Check(actual && (EnemyKinds[i]==EnemyArchetype.FlyingStar ? actual.Star : EnemyKinds[i]==EnemyArchetype.EnergyCube ? (UnityEngine.Object)actual.Cube : actual.Slime),"actual authored enemy presentation component; fallback is rejected: "+EnemyIds[i]);
                }
                var phases=new HashSet<EnemyAttackPhase>();
                bool cube=EnemyKinds[i]==EnemyArchetype.EnergyCube,slime=EnemyKinds[i]==EnemyArchetype.StarSlime;
                bool struck=false,split=false,merged=false;double began=Time.realtimeSinceStartupAsDouble;
                driveHammer=cube || slime;captureWalk=Vector3.zero;session.SetReducedEffects(false);
                yield return Sequence("Enemy-motion-"+EnemyIds[i],cube ? 20 : slime ? 18 : 7,()=>{
                    phases.Add(enemy.Attack.Value.Phase);var actual=enemy.GetComponent<CemeteryEnemyVisual>();
                    if(cube)
                    {
                        Vector3 away=player.transform.position-enemy.transform.position;away.y=0;
                        var retreat=SectorWorld.Instance.Route(player.transform.position,player.transform.position+away.normalized*4,.55f);
                        captureWalk=actual.Cube.CompletedRolls>=2 || away.magnitude>6 ? Vector3.zero : (retreat-player.transform.position).normalized;
                    }
                    if(slime)
                    {
                        if(!struck) {struck=player.TryBeginHammer(false,Vector3.forward);Check(struck,"recorded split starts with an accepted ordinary weapon swing");}
                        split|=enemy.HasDistributedBody;merged|=split && !enemy.HasDistributedBody;
                        session.SetReducedEffects(Time.realtimeSinceStartupAsDouble-began>3 && Time.realtimeSinceStartupAsDouble-began<6);
                    }
                    return enemy.Attack.Value.Phase+"-swarm-"+enemy.SlimeSwarm.Value.Phase+"-cube-turns-"+(actual.Cube ? actual.Cube.CompletedRolls : 0)+"-reduced-"+session.ReducedEffects;
                },()=>cube ? enemy.GetComponent<CemeteryEnemyVisual>().Cube.CompletedRolls>=2 && phases.Contains(EnemyAttackPhase.Recovery) && enemy.GetComponent<CemeteryEnemyVisual>().Cube.Closure>.97f : slime && merged && Time.realtimeSinceStartupAsDouble-began>13);
                driveHammer=false;captureWalk=Vector3.zero;session.SetReducedEffects(false);
                if(slime) Check(split && merged,"ordinary-camera actual damage records split and natural fusion");
                else Check(phases.Contains(EnemyAttackPhase.Windup) && phases.Contains(EnemyAttackPhase.Recovery),"actual AI enters windup and recovery: "+EnemyIds[i]);
                if(cube) Check(enemy.GetComponent<CemeteryEnemyVisual>().Cube.CompletedRolls>=2,"ordinary-camera chase rolls across two supporting edges");
                if(EnemyKinds[i]==EnemyArchetype.FlyingStar)
                { session.SetReducedEffects(true);yield return Sequence("Enemy-motion-flying-star-reduced",3);session.SetReducedEffects(false); }
                yield return Still("Enemy-"+EnemyIds[i]+"-actual-game");if(enemy && enemy.IsSpawned) enemy.NetworkObject.Despawn();yield return Wait(.2f);
            }
        }
        void OnGUI()
        {
            string camera=mode=="hammer-polish" ? polishHammerNormal ? " / normal player camera" : " / real attack; close-up rig camera" : mode=="world-polish" ? " / actual generated world; review camera" : neutral ? " / neutral lighting; native model" : " / actual game camera";
            GUI.Label(new Rect(16,12,Mathf.Max(600,Screen.width-32),32),title+camera);
        }
        void OnDestroy()
        { Application.logMessageReceived-=ObserveRuntimeLog;RestoreWorldLighting();if(session) session.SetReducedEffects(oldReduced); }
    }
}
#endif
