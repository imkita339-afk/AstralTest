using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Astral.Core;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Astral.Editor
{
    // Copy into the isolated project's Assets/Astral/Editor and invoke CreaturePlaytest.Run.
    // Spawns the three authored creatures (Mycelium Wyrm, Infected Beetle, Drill Worm), photographs
    // each moving, then bleeding from hits, its stains, its death burst and the pools it leaves.
    [InitializeOnLoad]
    public static class CreaturePlaytest
    {
        const string Key="Astral.CreatureReview";
        static readonly Stack<IEnumerator> steps=new Stack<IEnumerator>();
        static readonly List<string> report=new List<string>();
        static readonly string Output=Path.GetFullPath("..");
        static double deadline;
        static int frame;
        static AstralPlayer player;
        static SectorWorld world;
        static CreaturePlaytest() { EditorApplication.playModeStateChanged+=OnPlay; }
        public static void Run()
        {
            SessionState.SetBool(Key,true);
            // The same content pass a build runs: new enemies join the catalog and their biomes.
            PrototypeSetup.Setup();
            EditorSceneManager.OpenScene(PrototypeSetup.ScenePath);
            EditorApplication.isPlaying=true;
        }
        static void OnPlay(PlayModeStateChange mode)
        {
            if(mode!=PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Key,false)) return;
            deadline=EditorApplication.timeSinceStartup+300;
            steps.Push(Exercise());EditorApplication.update+=Tick;
        }
        static void Tick()
        {
            try
            {
                if(EditorApplication.timeSinceStartup>deadline) throw new TimeoutException();
                if(frame==Time.frameCount) return;
                frame=Time.frameCount;
                if(steps.Count==0) { Finish(true);return; }
                var step=steps.Peek();
                if(!step.MoveNext()) steps.Pop();
                else if(step.Current is IEnumerator child) steps.Push(child);
            }
            catch(Exception e) { report.Add(e.ToString());Debug.LogException(e);Finish(false); }
        }
        static void Finish(bool ok)
        {
            report.Add(ok ? "PASS" : "FAIL");
            File.WriteAllLines(Path.Combine(Output,"creature-report.txt"),report);
            SessionState.SetBool(Key,false);EditorApplication.update-=Tick;EditorApplication.Exit(ok ? 0 : 1);
        }
        static void Check(bool ok,string message)
        {
            report.Add((ok ? "OK " : "FAIL ")+message);
            if(!ok) throw new Exception(message);
        }
        static IEnumerator Wait(float seconds)
        {
            double until=Time.timeAsDouble+seconds;
            while(Time.timeAsDouble<until) yield return null;
        }
        // Stains whose centre lies within radius of a ground point (the stain mesh is in world space, four corners per stain).
        static int StainsNear(Vector3 point,float radius)
        {
            var stains=GameObject.Find("Blood stains");
            var mesh=stains ? stains.GetComponent<MeshFilter>().sharedMesh : null;
            if(!mesh) return 0;
            var v=mesh.vertices;int count=0;
            for(int i=0;i+3<v.Length;i+=4)
            {
                Vector3 c=(v[i]+v[i+1]+v[i+2]+v[i+3])*.25f;c.y=point.y;
                if(Vector3.Distance(c,point)<radius) count++;
            }
            return count;
        }
        static int StainVertices()
        {
            var stains=GameObject.Find("Blood stains");
            var mesh=stains ? stains.GetComponent<MeshFilter>().sharedMesh : null;
            return mesh ? mesh.vertexCount : 0;
        }
        static IEnumerator Exercise()
        {
            var session=AstralSession.Instance;
            session.ForcedBiome=(int)BiomeId.Mycelium;session.RequestedSeed=71334;
            session.GetComponent<UnityTransport>().SetConnectionData("127.0.0.1",17868,"127.0.0.1");
            Check(session.Manager.StartHost(),"started local host");
            while(!AstralPlayer.Local || !RunDirector.Instance.IsSpawned) yield return null;
            player=AstralPlayer.Local;
            var run=RunDirector.Instance;run.enabled=false;player.enabled=false;
            var current=BiomeId.Mycelium;
            foreach(var (kind,biome) in new[]{(EnemyArchetype.InfectedWyrm,BiomeId.Mycelium),(EnemyArchetype.InfectedBeetle,BiomeId.Mycelium),
                (EnemyArchetype.MushroomEye,BiomeId.Mycelium),(EnemyArchetype.DrillWorm,BiomeId.WasteChute),(EnemyArchetype.CoilRobot,BiomeId.WasteChute)})
            {
                if(biome!=current) { run.BeginRun(71334,(int)biome);current=biome; }
                run.Phase.Value=RunPhase.Combat;
                yield return null;yield return null;Physics.SyncTransforms();
                world=SectorWorld.Instance;
                var point=world.FindOpenPoint(0,world.Position(0),1.2f);
                player.TeleportOwnerClientRpc(world.SurfacePoint(point,.09f));player.Health.Value=1000;
                var spawn=Enumerable.Range(0,16).Select(i=>world.SurfacePoint(point+Quaternion.AngleAxis(i*22.5f,Vector3.up)*Vector3.forward*8,.1f))
                    .First(p=>world.CanTraverse(p,point,1.3f) && !Physics.Linecast(p+Vector3.up,point+Vector3.up,~(1<<2),QueryTriggerInteraction.Ignore));
                var facing=Vector3.ProjectOnPlane(point-spawn,Vector3.up);
                var enemy=Object.Instantiate(session.EnemyPrefab,spawn,Quaternion.LookRotation(facing)).GetComponent<AstralEnemy>();
                enemy.RoleIndex=Array.FindIndex(session.Catalog.Enemies,s=>s.Archetype==kind);
                Check(enemy.RoleIndex>=0 && session.Catalog.Biome(biome).Enemies.Any(e=>e.Archetype==kind),kind+" is in the catalog and the "+biome+" roster");
                enemy.IsBoss=false;enemy.HomeZoneIndex=0;enemy.NetworkObject.Spawn();
                string id=enemy.Spec.Id;
                report.Add(id);
                // The drill worm would burrow at once: hold it on the surface. The others hunt first.
                if(kind==EnemyArchetype.DrillWorm) enemy.TrainingTarget.Value=true;
                yield return Wait(3.4f);
                var model=enemy.transform.Find(kind.ToString());
                var skin=model ? model.GetComponentInChildren<SkinnedMeshRenderer>() : null;
                Check(skin && skin.enabled && skin.sharedMesh && skin.sharedMaterial && skin.bones.All(b=>b),
                    "authored skinned body: "+(skin ? skin.sharedMesh.vertexCount+" vertices, "+skin.bones.Length+" bones, "+skin.sharedMaterial.name : "missing"));
                Vector3 Side() { var toward=Vector3.ProjectOnPlane(player.transform.position-enemy.transform.position,Vector3.up).normalized;return Vector3.Cross(Vector3.up,toward); }
                bool walker=kind==EnemyArchetype.InfectedBeetle || kind==EnemyArchetype.MushroomEye || kind==EnemyArchetype.CoilRobot;
                float reach=enemy.Spec.BodySize*(walker ? 2.6f : 4.2f);
                Capture(id+"-1-moving",enemy.CombatCenter,Side()*reach+Vector3.up*reach*.45f);
                if(kind==EnemyArchetype.MushroomEye || kind==EnemyArchetype.CoilRobot)
                {
                    // Let the real attack run: windup, then the flying bomb or the ground ring.
                    double until=Time.timeAsDouble+14;
                    while(Time.timeAsDouble<until && enemy.Attack.Value.Phase!=EnemyAttackPhase.Windup) yield return null;
                    Check(enemy.Attack.Value.Phase==EnemyAttackPhase.Windup,"attack windup started");
                    yield return Wait(enemy.Spec.Windup*enemy.Spec.WindupMultiplier*.7f);
                    Vector3 wide=Side()*reach*1.6f+Vector3.up*reach*.9f;
                    Capture(id+"-1c-windup",enemy.CombatCenter,wide);
                    until=Time.timeAsDouble+4;
                    while(Time.timeAsDouble<until && enemy.Attack.Value.Phase==EnemyAttackPhase.Windup) yield return null;
                    yield return kind==EnemyArchetype.MushroomEye ? Wait(enemy.Spec.TravelTime*.45f) : Wait(.06f);
                    Vector3 middle=enemy.CombatCenter;
                    if(kind==EnemyArchetype.MushroomEye)
                    {
                        var args=new object[]{Vector3.zero};
                        bool flying=(bool)typeof(AstralEnemy).GetMethod("LobInFlight",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Public).Invoke(enemy,args);
                        Check(flying,"spore bomb in flight at "+args[0]);
                        middle=(Vector3)args[0];
                    }
                    Capture(id+"-1d-strike",middle,Side()*reach*2.4f+Vector3.up*reach*.6f);
                    report.Add("strike phase "+enemy.Attack.Value.Phase);
                    yield return Wait(1.2f);
                }
                enemy.TrainingTarget.Value=true;
                yield return Wait(.3f);
                Vector3 center=enemy.CombatCenter,side=Side(),ground=world.SurfacePoint(enemy.transform.position);
                Capture(id+"-1b-closeup",center,side*reach*.6f+Vector3.up*reach*.2f);
                if(walker)
                {
                    yield return Wait(.8f);   // let a burrowed mushroom rise
                    Vector3 toward=Vector3.ProjectOnPlane(player.transform.position-enemy.transform.position,Vector3.up).normalized;
                    Capture(id+"-1e-front",enemy.CombatCenter,toward*reach*.7f+side*reach*.25f+Vector3.up*reach*.15f);
                }
                float chunk=enemy.Health.Value*.15f;
                enemy.TakeDamage(chunk,player);
                yield return Wait(.08f);
                Capture(id+"-2-hit",center,side*reach*.75f+Vector3.up*reach*.25f);
                yield return Wait(.25f);enemy.TakeDamage(chunk,player);
                yield return Wait(.3f);enemy.TakeDamage(chunk*1.5f,player);
                yield return Wait(1.3f);
                Check(StainVertices()>0,"blood stains on the ground: "+StainVertices()/4);
                Capture(id+"-3-stains",ground,Vector3.up*reach*1.1f+side*reach*.5f);
                int before=StainsNear(ground,reach*1.2f);
                enemy.TakeDamage(1e6f,player);
                yield return Wait(.45f);
                Check(enemy==null || enemy.DeathPresented,"death presented");
                Capture(id+"-4-death",center,side*reach+Vector3.up*reach*.45f);
                yield return Wait(1.8f);
                int after=StainsNear(ground,reach*1.2f);
                Check(after>before,"death left pools near the body: "+before+" -> "+after+" stains");
                Capture(id+"-5-pools",ground,Vector3.up*reach*1.1f+side*reach*.6f);
                if(enemy && enemy.IsSpawned) enemy.NetworkObject.Despawn();
                yield return Wait(.2f);
            }
        }
        static void Capture(string name,Vector3 center,Vector3 offset)
        {
            var camera=Camera.main;
            Vector3 saved=camera.transform.position;Quaternion rotation=camera.transform.rotation;
            var oldTarget=camera.targetTexture;var active=RenderTexture.active;
            var rt=RenderTexture.GetTemporary(880,520,24);
            var frame=new Texture2D(880,520,TextureFormat.RGB24,false);
            try
            {
                camera.transform.position=center+offset;camera.transform.LookAt(center);
                camera.targetTexture=rt;camera.Render();RenderTexture.active=rt;
                frame.ReadPixels(new Rect(0,0,880,520),0,0);frame.Apply();
                File.WriteAllBytes(Path.Combine(Output,name+".png"),frame.EncodeToPNG());
            }
            finally
            {
                camera.transform.SetPositionAndRotation(saved,rotation);camera.targetTexture=oldTarget;RenderTexture.active=active;
                RenderTexture.ReleaseTemporary(rt);Object.Destroy(frame);
            }
        }
    }
}
