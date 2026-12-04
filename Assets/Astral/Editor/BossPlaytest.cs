using System;
using System.Collections;
using System.Linq;
using Astral.Core;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Astral.Editor
{
    // Run in a separate editor: -batchmode -executeMethod Astral.Editor.BossPlaytest.Run
    // Cibarius's floor, a short fight on foot (special attacks, music, HUD), then his death bloom to the end.
    [InitializeOnLoad]
    public static class BossPlaytest
    {
        const string Key="Astral.BossPlaytest";
        static readonly System.Collections.Generic.Stack<IEnumerator> steps=new System.Collections.Generic.Stack<IEnumerator>();
        static double deadline;
        static int errors;
        static BossPlaytest() { EditorApplication.playModeStateChanged+=OnPlay; }
        public static void Run()
        {
            SessionState.SetBool(Key,true);
            EditorSceneManager.OpenScene(PrototypeSetup.ScenePath);
            EditorApplication.isPlaying=true;
        }
        static void OnPlay(PlayModeStateChange state)
        {
            if(state!=PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Key,false)) return;
            deadline=EditorApplication.timeSinceStartup+240;steps.Clear();steps.Push(Exercise());
            // The editor's own search index may fail on a fresh Library; that says nothing about the game.
            Application.logMessageReceived+=(message,trace,type)=>{ if((type==LogType.Exception || type==LogType.Error) && !trace.Contains("UnityEditor.Search.")) errors++; };
            EditorApplication.update+=Tick;
        }
        static void Tick()
        {
            try
            {
                if(EditorApplication.timeSinceStartup>deadline) throw new Exception("Boss playtest timed out");
                if(steps.Count==0) { Finish(errors==0 ? 0 : 1);return; }
                var top=steps.Peek();
                if(!top.MoveNext()) steps.Pop();
                else if(top.Current is IEnumerator child) steps.Push(child);
            }
            catch(Exception error) { Debug.LogException(error);Finish(1); }
        }
        static void Finish(int code)
        {
            EditorApplication.update-=Tick;SessionState.SetBool(Key,false);
            Debug.Log("ASTRAL BOSS PLAYTEST "+(code==0 ? "PASSED" : "FAILED")+" (errors logged: "+errors+")");
            EditorApplication.Exit(code);
        }
        static void Check(bool condition,string message) { if(!condition) throw new Exception(message);Debug.Log("BOSS PASS: "+message); }
        static IEnumerator Wait(float seconds) { double until=EditorApplication.timeSinceStartup+seconds;while(EditorApplication.timeSinceStartup<until) yield return null; }
        static IEnumerator Until(Func<bool> ready,float seconds=20)
        {
            double until=EditorApplication.timeSinceStartup+seconds;
            while(!ready()) { if(EditorApplication.timeSinceStartup>until) throw new Exception("State did not settle");yield return null; }
        }
        static IEnumerator Exercise()
        {
            yield return Wait(.5f);
            var session=AstralSession.Instance;
            session.GetComponent<UnityTransport>().SetConnectionData("127.0.0.1",7811,"127.0.0.1");
            Check(session.Manager.StartHost(),"host started");
            yield return Until(()=>AstralPlayer.Local && RunDirector.Instance && RunDirector.Instance.IsSpawned);
            var run=RunDirector.Instance;var player=AstralPlayer.Local;var world=SectorWorld.Instance;
            run.JumpToBossFloor(BiomeId.Mycelium);
            yield return Wait(1.5f);
            Check(CibariusArena.Hosts(world,run.Floor.Value),"the jump lands on Cibarius's floor");
            // Walk in through the door.
            int end=world.Layout.End;
            player.TeleportOwnerClientRpc(world.InnerPoint(end,world.Position(end)+Vector3.back*10));
            AstralEnemy boss=null;
            yield return Until(()=>(boss=Object.FindObjectsByType<AstralEnemy>(FindObjectsSortMode.None).FirstOrDefault(e=>e && e.IsSpawned && e.Spec.Archetype==EnemyArchetype.Cibarius))!=null,25);
            Check(boss,"Cibarius spawns when the hero walks in");
            // Keep the hero alive and fight on foot for a while: walking, limbs and special attacks.
            double fightUntil=EditorApplication.timeSinceStartup+22;
            bool special=false,walked=false;Vector3 start=boss.transform.position;
            while(EditorApplication.timeSinceStartup<fightUntil)
            {
                player.Health.Value=player.MaxHealth;
                for(int i=0;i<CibariusMoves.Slots;i++) { var act=boss.CibariusActing.Value[i].Kind;special|=act!=CibariusAct.None && act!=CibariusAct.Stomp; }walked|=Vector3.Distance(boss.transform.position,start)>1;
                // Stay at middle range so the mortar and the roots come out too.
                Vector3 away=player.transform.position-boss.transform.position;away.y=0;
                if(away.magnitude<7 || away.magnitude>12) player.TeleportOwnerClientRpc(world.SurfacePoint(boss.transform.position+(away.sqrMagnitude>.1f ? away.normalized : Vector3.back)*9.5f,.2f));
                yield return null;
            }
            Check(walked,"he walks after the hero");
            Check(special,"he uses a special attack");
            Check(Resources.FindObjectsOfTypeAll<AudioSource>().Any(a=>a && a.gameObject.name=="Cibarius music" && a.isPlaying),"his theme is playing");
            // Open his last window and finish him; then watch the whole death.
            boss.Cibarius.Value=new CibariusState{Phase=4,Mode=CibariusMode.Window,ModeAt=Unity.Netcode.NetworkManager.Singleton.ServerTime.Time,
                Home=boss.transform.position,HomeYaw=boss.transform.eulerAngles.y,First=CibariusState.NoSector,Second=CibariusState.NoSector,PathSector=CibariusState.NoSector};
            boss.TakeDamage(1e7f);
            yield return Until(()=>!boss || !boss.IsSpawned,5);
            Check(GameObject.Find("Cibarius remains"),"his remains play the death");
            yield return Wait(4);
            Check(GameObject.Find("Death mycelium"),"the mycelium runs out of him");
            yield return Wait(7);
            Check(!GameObject.Find("Cibarius remains"),"the remains crumble away");
            player.Health.Value=player.MaxHealth;
        }
    }
}
