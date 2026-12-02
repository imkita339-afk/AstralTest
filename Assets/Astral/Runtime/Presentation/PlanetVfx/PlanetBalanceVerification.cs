#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Astral.Core;
using Unity.Netcode;
using UnityEngine;

namespace Astral
{
    // Explicit Windows-player smoke test. Moves real network actors and records actual in-game frames.
    [DefaultExecutionOrder(10000)]
    internal sealed class PlanetBalanceVerification : MonoBehaviour
    {
        const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
        readonly Stack<IEnumerator> steps=new Stack<IEnumerator>();
        readonly List<AstralEnemy> enemies=new List<AstralEnemy>();
        string output,mode;
        bool running,paired;
        int checks;
        float deadline;
        AstralSession session;
        RunDirector run;
        AstralPlayer hero;
        Vector3 home;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            var args=Environment.GetCommandLineArgs();
            int at=Array.IndexOf(args,"-astral-planet-balance-review");
            if(at<0 || at+1>=args.Length) return;
            var test=new GameObject("Planet balance review").AddComponent<PlanetBalanceVerification>();
            test.paired=args.Contains("-astral-planet-balance-paired");
            test.mode=args.Contains("-astral-planet-balance-peer") ? "peer" : "host";
            test.output=args[at+1];
            Directory.CreateDirectory(test.output);
            test.deadline=Time.realtimeSinceStartup+150;
            test.steps.Push(test.Exercise());
            test.running=true;
        }

        void Update()
        {
            if(!running) return;
            try
            {
                if(Time.realtimeSinceStartup>deadline) throw new Exception("Planet-balance verification timed out.");
                if(steps.Count==0) { Finish(0);return; }
                var step=steps.Peek();
                if(!step.MoveNext()) steps.Pop();
                else if(step.Current is IEnumerator nested) steps.Push(nested);
            }
            catch(Exception e)
            {
                Log("FAIL "+e);
                Debug.LogException(e);
                Finish(1);
            }
        }

        void Finish(int code)
        {
            Log("RESULT "+code+" / checks "+checks);
            running=false;
            Application.Quit(code);
        }

        void Log(string text) => File.AppendAllText(Path.Combine(output,mode+".txt"),text+Environment.NewLine);
        void Check(bool condition,string label)
        {
            if(!condition) throw new Exception(label);
            checks++;
            Log("PASS "+label);
        }

        static IEnumerator Wait(float time) { float until=Time.time+time;while(Time.time<until) yield return null; }
        static IEnumerator Until(Func<bool> ready,float timeout=35,string waitingFor=null)
        {
            float until=Time.realtimeSinceStartup+timeout;
            while(!ready())
            {
                if(Time.realtimeSinceStartup>=until) throw new Exception("Timed out waiting for "+(waitingFor ?? "the scenario")+".");
                yield return null;
            }
        }

        void Signal(string signal) => File.WriteAllText(Path.Combine(output,signal+".ready"),"ready");
        bool Signaled(string signal) => File.Exists(Path.Combine(output,signal+".ready"));
        void Call(string method,params object[] values) => typeof(AstralPlayer).GetMethod(method,Hidden).Invoke(hero,values);
        void Publish() => Call("PublishBoard");
        static void Move(GameObject actor,Vector3 position)
        {
            var cc=actor.GetComponent<CharacterController>();bool enabled=cc && cc.enabled;
            if(enabled) cc.enabled=false;
            actor.transform.position=position;
            if(enabled) cc.enabled=true;
            Physics.SyncTransforms();
        }

        Camera reviewCamera;
        RenderTexture reviewFrame;
        string captureName;

        void FrameCamera()
        {
            var cam=Camera.main;
            if(!cam) return;
            var orbit=cam.GetComponent<OrbitCamera>();if(orbit) orbit.enabled=false;
            Vector3 subject=home+new Vector3(0,.8f,2);
            cam.transform.position=subject+new Vector3(5.5f,4.4f,-7.2f);
            cam.transform.rotation=Quaternion.LookRotation(subject-cam.transform.position);
            cam.fieldOfView=51;
            if(SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            reviewCamera=cam;
            reviewFrame=new RenderTexture(1440,900,24,RenderTextureFormat.Default);
            cam.targetTexture=reviewFrame;
        }

        IEnumerator Capture(string name)
        {
            if(!reviewCamera || !reviewFrame) yield break;
            captureName=name;
            while(captureName!=null) yield return null;
        }

        void LateUpdate()
        {
            if(captureName==null || !reviewCamera || !reviewFrame) return;
            try
            {
                var image=ReadReviewFrame();
                File.WriteAllBytes(Path.Combine(output,captureName+".png"),image.EncodeToPNG());
                PlanetBattleVfx.SetVisibleForReview(reviewCamera,false);
                var clean=ReadReviewFrame();
                PlanetBattleVfx.SetVisibleForReview(reviewCamera,true);
                var pixels=image.GetRawTextureData<Color32>();
                var reference=clean.GetRawTextureData<Color32>();
                int changed=0;
                for(int i=0;i<pixels.Length;i++)
                    if(Math.Abs(pixels[i].r-reference[i].r)+Math.Abs(pixels[i].g-reference[i].g)+Math.Abs(pixels[i].b-reference[i].b)>36) changed++;
                Destroy(clean);
                Destroy(image);
                Check(changed>120,captureName+" renders in the scene ("+changed+" visible pixels)");
            }
            catch(Exception e)
            {
                Log("FAIL "+e);
                Debug.LogException(e);
                Finish(1);
            }
            captureName=null;
        }

        Texture2D ReadReviewFrame()
        {
            reviewCamera.Render();
            var previous=RenderTexture.active;
            RenderTexture.active=reviewFrame;
            var image=new Texture2D(reviewFrame.width,reviewFrame.height,TextureFormat.RGBA32,false);
            image.ReadPixels(new Rect(0,0,reviewFrame.width,reviewFrame.height),0,0,false);
            RenderTexture.active=previous;
            return image;
        }

        void OnDestroy()
        {
            if(reviewCamera) reviewCamera.targetTexture=null;
            if(reviewFrame) Destroy(reviewFrame);
        }

        InventoryItem Item(string id,int instance,Vector2 point)
        {
            var asset=session.Catalog.Star(id);
            if(!asset) throw new Exception("Missing catalog item "+id);
            return new InventoryItem(instance,asset.Spec,new Cell(-1,-1)){OnField=true,X=point.x,Y=point.y};
        }

        List<InventoryItem> Recipe(string id,params string[] stars)
        {
            var pieces=new List<InventoryItem>{Item(id,10,Vector2.zero)};
            for(int i=0;i<stars.Length;i++)
            {
                float angle=i*2*Mathf.PI/stars.Length+Mathf.PI/4;
                var star=Item(stars[i],i+20,Vector2.zero);
                float distance=pieces[0].Radius+star.Radius;
                star.X=Mathf.Cos(angle)*distance;star.Y=Mathf.Sin(angle)*distance;
                pieces.Add(star);
            }
            return pieces;
        }

        void Equip(IEnumerable<InventoryItem> items,bool reset=true)
        {
            if(reset) hero.ResetPlanetEffects();
            hero.Inventory.Clear();hero.Inventory.AddRange(items);Publish();
        }

        AstralEnemy Target(float x,float z,bool boss=false)
        {
            var point=SectorWorld.Instance.SurfacePoint(home+new Vector3(x,0,z),.02f);
            var go=Instantiate(session.EnemyPrefab,point,Quaternion.identity);
            var enemy=go.GetComponent<AstralEnemy>();
            enemy.RoleIndex=0;enemy.HomeZoneIndex=0;
            go.GetComponent<NetworkObject>().Spawn();
            enemy.TrainingTarget.Value=true;enemy.Boss.Value=boss;enemy.Health.Value=900;enemy.enabled=false;
            enemies.Add(enemy);
            return enemy;
        }

        void RemoveTargets()
        {
            foreach(var enemy in enemies) if(enemy && enemy.IsSpawned) enemy.NetworkObject.Despawn();
            enemies.Clear();
        }

        void Hit(bool special,float spent,params AstralEnemy[] targets)
        {
            var use=hero.BeginPlanetAttack(special,Vector3.forward,spent);
            if(use==null) throw new Exception("No authoritative planet attack context.");
            foreach(var target in targets)
                target.TakeWeaponDamage(.12f,hero,special ? DamageMove.Special : DamageMove.Hit,
                    planetAttack:use,planetContact:target.CombatCenter);
        }

        float Damage(string item)
        {
            CombatDamage.TryPlanet(session.Catalog.Star(item).Spec,out var formula);
            return formula.Evaluate(hero.Stats);
        }

        IEnumerator Exercise()
        {
            Application.runInBackground=true;
            QualitySettings.vSyncCount=0;
            Application.targetFrameRate=60;
            while(!Application.isBatchMode && !UnityEngine.Rendering.SplashScreen.isFinished) yield return null;
            session=AstralSession.Instance;
            session.Port=7904;session.Address="127.0.0.1:7904";session.RequestedSeed=71334;session.ForcedBiome=0;
            bool peer=mode=="peer";
            if(peer) yield return Until(()=>Signaled("host-listening"),70,"the host");
            int attempts=session.Attempts;
            session.StartSession(!peer);
            PlayerPrefs.SetInt("Astral.Attempts",attempts);
            if(!peer) Signal("host-listening");
            yield return Until(()=>AstralPlayer.Local && RunDirector.Instance && RunDirector.Instance.Phase.Value==RunPhase.Sanctuary);
            run=RunDirector.Instance;hero=AstralPlayer.Local;
            if(peer) { Signal("peer-spawned");yield return Peer();yield break; }
            if(paired) yield return Until(()=>RunDirector.Players.Length==2 && Signaled("peer-spawned"),35,"the peer spawn");
            run.enabled=false;
            run.AdminTraining.Value=true;
            run.Phase.Value=RunPhase.Combat;
            home=SectorWorld.Instance.SurfacePoint(SectorWorld.Instance.Position(0),.02f);
            Move(hero.gameObject,home);FrameCamera();
            CheckCatalog();
            CheckLinks();

            var near=Target(0,2.4f);var far=Target(0,4.1f);
            Equip(Recipe("ferrum","anchor","lumen"));
            if(paired) yield return Until(()=>Signaled("peer-equipped"),20,"the peer inventory");
            yield return Wait(.18f);
            Hit(false,0,near);Hit(false,0,near);
            yield return Wait(.1f);
            float before=near.Health.Value,second=far.Health.Value,wanted=Damage("ferrum")*2;
            Hit(true,0,near);
            yield return Wait(.16f);
            Check(Mathf.Abs(before-near.Health.Value-(wanted+.12f))<.035f && Mathf.Abs(second-far.Health.Value-wanted)<.035f,
                "Ferrum uses the actual weapon contact and strikes through two targets with both attribute scales");
            if(reviewFrame) Check(PlanetBattleVfx.HasCue(hero,PlanetKind.Ferrum),"Ferrum creates a live scene cue");
            yield return Capture("Ferrum");
            if(paired) yield return Until(()=>Signaled("peer-pass"),25,"the peer VFX");

            Equip(Recipe("vitrum","anchor"));before=far.Health.Value;
            Hit(false,0,near,far);yield return Wait(.12f);
            Check(Mathf.Abs(before-far.Health.Value-.12f-Damage("vitrum"))<.035f,"Vitrum identifies the second distinct target of one weapon use");
            yield return Capture("Vitrum");

            Equip(Recipe("accretio","lumen","lumen","anchor"));
            Hit(true,35,near);yield return Wait(.53f);
            yield return Capture("Accretio-preparation");
            before=near.Health.Value;
            yield return Wait(.83f);
            Check(Mathf.Abs(before-near.Health.Value-Damage("accretio"))<.035f,"Accretio spends the charge and deals one delayed collapse hit");

            Equip(Recipe("neptune","lumen"));
            for(int i=0;i<9;i++) Hit(false,0,near,far);
            yield return Wait(.13f);
            Check(hero.NeptuneReadiness.Value==2,"Neptune counts one use per attack across multiple targets");
            before=near.Health.Value;Hit(false,0,near,far);yield return Wait(.36f);
            Check(hero.NeptuneReadiness.Value==0 && before-near.Health.Value>Damage("neptune")-.1f,"Tenth successful use releases a damaging Neptune wave");

            Equip(Recipe("mars","anchor","anchor","pulse"));
            Move(hero.gameObject,home);Move(near.gameObject,SectorWorld.Instance.SurfacePoint(home+Vector3.forward*1.65f,.02f));
            Call("QueueMars");
            Move(hero.gameObject,SectorWorld.Instance.SurfacePoint(home+Vector3.forward*3.1f,.02f));
            before=near.Health.Value;yield return Wait(1.37f);
            Check(Mathf.Abs(before-near.Health.Value-Damage("mars"))<.04f,"Mars start and destination share one target hit per dash");
            Move(hero.gameObject,home);

            Equip(Recipe("nucleus","shell","shell","shell","shell","shell"));
            Check(hero.Build.ActivePlanets.Contains(10),"Nucleus activates with five direct Totum contacts");
            hero.ReceiveDamage(2000);
            Check(Mathf.Abs(hero.Health.Value-hero.MaxHealth*.5f)<.01f && hero.Inventory.Single(item=>item.InstanceId==10).Spec.Rarity==1,
                "Lethal hit spends Nucleus, publishes an R1 replacement and heals to half of the new maximum");
            yield return Wait(.35f);
            yield return Capture("Nucleus");

            RemoveTargets();
            var pieces=Recipe("methuselah","shell","shell","shell","lumen","lumen");
            Vector2 link=new Vector2(pieces[1].X,pieces[1].Y).normalized*.79f;
            pieces.Add(Item("anchor_2",31,link));
            Equip(pieces);
            Target(0,4,true);
            yield return Wait(.18f);
            var floor=run.Floor.Value;floor.Revision++;run.Floor.Value=floor;
            Check(hero.MergeStarsForFloor()==1 && hero.Inventory.Single(item=>item.InstanceId==31).Spec.Power==4,
                "Methuselah carries a stable indirect star through the floor transition and alone grants rank IV");
            RemoveTargets();
        }

        IEnumerator Peer()
        {
            AstralPlayer remote=null;
            yield return Until(()=> (remote=RunDirector.Players.FirstOrDefault(player=>player!=hero)) &&
                remote.Inventory.Any(item=>item.Spec.Id=="ferrum" && remote.Build.ActivePlanets.Contains(item.InstanceId)),60,"Ferrum on the other player");
            Check(remote.Inventory.Any(item=>item.Spec.Id=="ferrum"),"Peer resolves the new catalog item and its activation from network inventory");
            Signal("peer-equipped");
            yield return Until(()=>PlanetBattleVfx.HasCue(remote,PlanetKind.Ferrum),18,"the Ferrum cue from the host");
            Check(PlanetBattleVfx.HasCue(remote,PlanetKind.Ferrum),"Peer receives the battle VFX packet through Netcode");
            Signal("peer-pass");
        }

        void CheckCatalog()
        {
            string[] ids={"anchor","lumen","pulse","shell"};
            Check(session.Catalog.Stars.Count(asset=>asset.Spec.Kind==ItemKind.Planet)==43 &&
                session.Catalog.Stars.Count(asset=>asset.Spec.Kind==ItemKind.Star && asset.Spec.Power==4)==4,"Catalog contains 43 planets and four IV rank star assets");
            foreach(var asset in session.Catalog.Stars.Where(asset=>asset.Spec.Kind==ItemKind.Planet))
            {
                var spec=asset.Spec.Planet;var stars=new List<string>();
                int[] need={spec.GravisRequired,spec.LuxRequired,spec.ResonRequired,spec.TotumRequired};
                for(int i=0;i<ids.Length;i++) for(int n=0;n<need[i];n++) stars.Add(ids[i]);
                while(stars.Count<asset.Spec.Rarity) stars.Add(ids[spec.DistinctAttributes ? stars.Count : 0]);
                var graph=FreeField.Evaluate(Recipe(asset.Spec.Id,stars.ToArray()));
                Check(spec.TotalRequired==asset.Spec.Rarity && graph.ActivePlanets.Contains(10) &&
                    graph.PlanetRecipes[10].Length==asset.Spec.Rarity,"Exact direct recipe enables "+asset.Spec.Id);
            }
            var spatial=Recipe("spatium","shell","shell","anchor","pulse","lumen");
            Check(Mathf.Abs(FreeField.HalfSize(spatial)-Mathf.Sqrt(FreeField.BaseArea+.25f))<.001f,"Spatium expands only with five powered contacts");
            spatial[1].Detached=true;
            Check(Mathf.Abs(FreeField.HalfSize(spatial)-FreeField.BaseHalfSize)<.0001f,"Breaking one Spatium contact shrinks the area");
        }

        void CheckLinks()
        {
            var board=new List<InventoryItem>{
                Item("gemini",1,Vector2.zero),Item("umbra",2,new Vector2(.75f,0)),Item("velum",3,new Vector2(-.81f,0)),
                Item("anchor",4,new Vector2(.43f,0)),Item("lumen",5,new Vector2(-.43f,0)),
                Item("anchor",6,new Vector2(0,-.43f)),Item("pulse",7,new Vector2(0,.43f)),Item("shell",8,new Vector2(-.81f,.38f))
            };
            var graph=FreeField.Evaluate(board);
            Check(graph.GeminiPairs.TryGetValue(1,out var pair) && pair.First==2 && pair.Second==3 &&
                graph.StarContributions[4].RetainedFraction==1 && graph.StarContributions[5].RetainedFraction==1,
                "Gemini uses the two separate neighbors and restores only the two shared contributions");
            var pons=Recipe("pons","lumen","lumen");
            Check(!FreeField.Evaluate(pons).ActivePlanets.Contains(10),"Pons rejects two stars of the same attribute");
        }
    }
}
#endif
