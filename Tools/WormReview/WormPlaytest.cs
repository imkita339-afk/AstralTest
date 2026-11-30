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
    // Copy into the isolated project's Assets/Astral/Editor and invoke WormPlaytest.Run.
    [InitializeOnLoad]
    public static class WormPlaytest
    {
        const string Key="Astral.WormReview";
        static readonly Stack<IEnumerator> steps=new Stack<IEnumerator>();
        static readonly List<string> report=new List<string>();
        static readonly string Output=Path.GetFullPath("..");
        static double deadline;
        static int frame;
        static AstralPlayer player;
        static SectorWorld world;
        static WormPlaytest() { EditorApplication.playModeStateChanged+=OnPlay; }
        public static void Run()
        {
            SessionState.SetBool(Key,true);
            EditorSceneManager.OpenScene(PrototypeSetup.ScenePath);
            EditorApplication.isPlaying=true;
        }
        static void OnPlay(PlayModeStateChange mode)
        {
            if(mode!=PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Key,false)) return;
            deadline=EditorApplication.timeSinceStartup+180;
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
            File.WriteAllLines(Path.Combine(Output,"report.txt"),report);
            SessionState.SetBool(Key,false);EditorApplication.update-=Tick;EditorApplication.Exit(ok ? 0 : 1);
        }
        static void Check(bool ok,string message)
        {
            report.Add((ok ? "OK " : "FAIL ")+message);
            if(!ok) throw new Exception(message);
        }
        static IEnumerator Exercise()
        {
            var session=AstralSession.Instance;
            session.ForcedBiome=(int)BiomeId.Mycelium;session.RequestedSeed=71334;
            session.GetComponent<UnityTransport>().SetConnectionData("127.0.0.1",17867,"127.0.0.1");
            Check(session.Manager.StartHost(),"started local host");
            while(!AstralPlayer.Local || !RunDirector.Instance.IsSpawned) yield return null;
            player=AstralPlayer.Local;world=SectorWorld.Instance;
            var run=RunDirector.Instance;run.enabled=false;player.enabled=false;
            foreach(var (drill,boss) in new[]{(false,false),(true,false),(true,true)})
            {
                if(boss) typeof(AstralSession).GetProperty("ReducedEffects").SetValue(session,true);
                if(drill) run.BeginRun(71334,(int)BiomeId.WasteChute);
                run.Phase.Value=RunPhase.Combat;
                yield return null;yield return null;Physics.SyncTransforms();
                var point=world.FindOpenPoint(0,world.Position(0),1.2f);
                player.TeleportOwnerClientRpc(world.SurfacePoint(point,.09f));player.Health.Value=1000;
                float clearance=boss ? 1.55f : 1.2f;
                var spawn=Enumerable.Range(0,16).Select(i=>world.SurfacePoint(point+Quaternion.AngleAxis(i*22.5f,Vector3.up)*Vector3.forward*(drill ? 8 : 15),.1f))
                    .First(p=>world.CanTraverse(p,point,clearance) && !Physics.Linecast(p+Vector3.up,point+Vector3.up,~(1<<2),QueryTriggerInteraction.Ignore));
                var kind=drill ? EnemyArchetype.DrillWorm : EnemyArchetype.InfectedWyrm;
                var worm=Object.Instantiate(session.EnemyPrefab,spawn,Quaternion.LookRotation(Vector3.back)).GetComponent<AstralEnemy>();
                worm.RoleIndex=Array.FindIndex(session.Catalog.Enemies,s=>s.Archetype==kind);
                worm.IsBoss=boss;worm.HomeZoneIndex=0;worm.NetworkObject.Spawn();
                report.Add(worm.Spec.Id+(boss ? " / boss, reduced effects, lost target" : ""));
                yield return Watch(worm,drill);
                CheckWall(worm,drill);
                if(!drill && !boss) yield return Die(worm);
                else worm.NetworkObject.Despawn();
            }
        }
        static IEnumerator Watch(AstralEnemy worm,bool drill)
        {
            var model=worm.transform.Find(worm.Spec.Archetype.ToString());
            var head=model.GetChild(0);
            // Both worms wear authored skinned bodies; their joints sit where their bones own the body.
            var skin=model.GetComponent<SkinnedMeshRenderer>();
            var kind=drill ? AuthoredWormRig.DrillWorm : AuthoredWormRig.MyceliumWyrm;
            var arcs=AuthoredWormRig.JointArcs(kind);
            Check(skin && skin.enabled && skin.sharedMesh && skin.bones.All(b=>b) && arcs.Count==model.childCount,
                "authored skinned body: "+(skin ? skin.sharedMesh.vertexCount+" vertices, "+skin.bones.Length+" bones" : "missing"));
            if(drill) Check(model.GetChild(0).Find("Bone/Spinner"),"drill spinner bone");
            float spacing=Enumerable.Range(1,arcs.Count-1).Max(i=>arcs[i]-arcs[i-1])*1.05f;
            bool boss=worm.Boss.Value;
            var trail=new List<Vector3>();
            var passes=new List<int>();var exposed=new HashSet<int>();var hidden=new HashSet<int>();
            var outline=worm.transform.Find("Authoritative danger outline").GetComponent<LineRenderer>();
            float maxGap=0,maxPathError=0,highest=0,lowest=100,span=0;
            int hits=0,followSamples=0;
            bool attacked=false,escaped=false,photographed=false;
            float oldHp=player.Health.Value;
            Vector3 locked=Vector3.zero,start=worm.transform.position;
            double until=Time.timeAsDouble+22;
            while(Time.timeAsDouble<until)
            {
                yield return null;
                var s=worm.Attack.Value;
                float clearance=worm.transform.position.y-world.HeightAt(worm.transform.position);
                highest=Mathf.Max(highest,clearance);lowest=Mathf.Min(lowest,clearance);
                span=Mathf.Max(span,Vector3.ProjectOnPlane(worm.transform.position-start,Vector3.up).magnitude);
                trail.Add(head.position);
                Vector3 previous=head.position;
                float desiredArc=0;
                for(int i=1;i<model.childCount;i++)
                {
                    Vector3 segment=model.GetChild(i).position;
                    maxGap=Mathf.Max(maxGap,Vector3.Distance(previous,segment));previous=segment;
                    desiredArc=arcs[i]*model.lossyScale.x;
                    float remaining=desiredArc;
                    for(int j=trail.Count-1;j>0;j--)
                    {
                        float length=Vector3.Distance(trail[j],trail[j-1]);
                        if(length>=remaining)
                        {
                            Vector3 expected=Vector3.Lerp(trail[j],trail[j-1],remaining/length);
                            maxPathError=Mathf.Max(maxPathError,Vector3.Distance(expected,segment));
                            followSamples++;break;
                        }
                        remaining-=length;
                    }
                }
                if(player.Health.Value<oldHp) hits++;
                oldHp=player.Health.Value;
                attacked|=s.Phase==EnemyAttackPhase.Executing;
                if(drill && s.DrillPass>0)
                {
                    if(!passes.Contains(s.DrillPass))
                    {
                        passes.Add(s.DrillPass);locked=s.Point;
                        Check(s.Phase==EnemyAttackPhase.Windup,"pass "+s.DrillPass+" starts with a windup");
                    }
                    if(s.Point!=locked) throw new Exception("warning moved after lock");
                    if(s.Phase==EnemyAttackPhase.Windup && !hidden.Contains(s.DrillPass) && worm.NetworkManager.ServerTime.Time>=s.At-AstralEnemy.AimLockLead &&
                        Enumerable.Range(0,model.childCount).All(i=>{var bone=model.GetChild(i).GetChild(0);
                            return bone.position.y+AuthoredWormRig.RegionRadius(kind,i)*model.lossyScale.x<world.HeightAt(bone.position);}))
                    {
                        hidden.Add(s.DrillPass);
                        Check(!outline.enabled,"no ground aim marker / pass "+s.DrillPass);
                        if(boss) Check(!worm.transform.Find("Attack execution").GetComponent<LineRenderer>().enabled,"reduced effects retains only surface outline / pass "+s.DrillPass);
                        Check(!worm.GetComponent<CharacterController>().enabled && worm.TakeDamage(1,player)==0,"buried head rejects hits / pass "+s.DrillPass);
                        worm.HammerReaction(.3f);
                        if(s.DrillPass==2 && !escaped)
                        {
                            if(!boss) Capture("02-warning",locked,new Vector3(5,4,-7));
                            player.TeleportOwnerClientRpc(boss ? world.Position(world.Layout.End) : world.FindOpenPoint(0,locked+Vector3.right*5,1));
                            escaped=true;
                        }
                    }
                    if(s.Phase==EnemyAttackPhase.Executing && clearance>.65f && exposed.Add(s.DrillPass))
                    {
                        Check(worm.GetComponent<CharacterController>().enabled && worm.TakeDamage(1,player)>0,"emerged head accepts damage / pass "+s.DrillPass);
                        worm.HammerReaction(.3f);
                        if(!boss && s.DrillPass==3) Capture("03-breach",locked+Vector3.up*.6f,new Vector3(5,3,-6));
                    }
                }
                if(!drill && !photographed && span>4 && clearance>.8f)
                {
                    Capture("01-glide",(head.position+previous)*.5f,new Vector3(6,3.8f,-3.7f));photographed=true;
                    Vector3 side=Vector3.Cross(Vector3.up,(head.position-previous).normalized);
                    Capture("01b-closeup",(head.position+previous)*.5f,side*3.4f+Vector3.up*1.3f);
                }
                if(attacked && s.Phase==EnemyAttackPhase.Recovery) break;
            }
            if(!attacked) report.Add("no strike: engaged="+worm.IsEngaged+", AI="+worm.Attack.Value.Phase+", root="+worm.transform.position+", target="+player.transform.position+", HP="+player.Health.Value+", radius="+worm.GetComponent<CharacterController>().radius);
            Check(attacked && worm.Attack.Value.Phase==EnemyAttackPhase.Recovery,"completed natural attack and entered recovery");
            Check(model.childCount==(drill ? 9 : 14) && followSamples>10 && maxPathError<.14f,
                (model.childCount-1)+" joints at their measured distance behind head, max error "+maxPathError.ToString("F3")+" m");
            Check(maxGap<model.lossyScale.x*spacing,"largest neighboring joint spacing "+maxGap.ToString("F3")+" m");
            if(drill)
            {
                Check(passes.SequenceEqual(new[]{1,2,3}) && hidden.Count==3 && exposed.Count==3,"three telegraphed, fully hidden and exposed passes");
                Check(hits==(boss ? 1 : 2),"one hit on each occupied mark, none after dodge; total "+hits);
                Check(worm.TakeDamage(1,player)>0,"vulnerable in recovery");
            }
            else Check(highest>.85f && span>5 && hits==1 && worm.GetComponent<CharacterController>().enabled,
                "flying attack, height "+highest.ToString("F2")+" m, travel "+span.ToString("F2")+" m, hits "+hits);
            report.Add("root clearance "+lowest.ToString("F2")+".."+highest.ToString("F2")+" m");
        }
        static IEnumerator Die(AstralEnemy worm)
        {
            var model=worm.transform.Find(worm.Spec.Archetype.ToString());
            Vector3 middle=model.GetChild(model.childCount/2).position;
            Vector3 side=Vector3.Cross(Vector3.up,(model.GetChild(0).position-middle).normalized);
            worm.TakeDamage(100000,player);
            double until=Time.timeAsDouble+.55;
            while(Time.timeAsDouble<until) yield return null;
            Check(worm.DeathPresented,"death presented");
            Capture("04-death",middle,side*4.5f+Vector3.up*2.2f);
            until=Time.timeAsDouble+1.6;
            while(Time.timeAsDouble<until) yield return null;
        }
        static void CheckWall(AstralEnemy worm,bool drill)
        {
            worm.CancelAttack();
            var start=world.SurfacePoint(worm.transform.position);
            var end=Enumerable.Range(0,12).Select(i=>start+Quaternion.AngleAxis(i*30,Vector3.up)*Vector3.forward*8)
                .First(p=>world.CanTraverse(start,p,worm.GetComponent<CharacterController>().radius+.12f));
            var wall=GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                wall.transform.position=world.SurfacePoint((start+end)*.5f,3);
                wall.transform.rotation=Quaternion.LookRotation(end-start);
                wall.transform.localScale=new Vector3(8,8,.5f);Physics.SyncTransforms();
                if(drill)
                {
                    player.TeleportOwnerClientRpc(world.SurfacePoint(end,.09f));
                    worm.SendMessage("ObserveTarget",player);
                    worm.SendMessage("Prepare",player);
                    Check(worm.Attack.Value.DrillPass==0,"solid wall prevents locking a far-side breach");
                    float radius=worm.GetComponent<CharacterController>().radius+.12f;
                    player.TeleportOwnerClientRpc(world.SurfacePoint(start+(end-start).normalized*(3.65f-radius),.09f));
                    worm.SendMessage("Prepare",player);
                    var arc=worm.Attack.Value;
                    Check(arc.DrillPass==1 && arc.Direction.magnitude>1 && world.CanTraverse(start,arc.Point-arc.Direction,radius)
                        && world.CanTraverse(arc.Point-arc.Direction,arc.Point+arc.Direction,radius),"breach turns alongside wall and both travel legs stay clear");
                }
                else
                {
                    worm.SendMessage("Move",end-start);
                    Check(Vector3.Dot(worm.transform.position-start,(end-start).normalized)<3.5f,"airborne controller stops before a solid wall");
                }
            }
            finally { Object.Destroy(wall); }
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
