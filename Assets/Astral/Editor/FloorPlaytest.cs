using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Astral.Core;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace Astral.Editor
{
    // Run in a separate editor: -batchmode -executeMethod Astral.Editor.FloorPlaytest.Run
    // Exercises real network objects, controllers, colliders and room progression.
    [InitializeOnLoad]
    public static class FloorPlaytest
    {
        const string Key="Astral.FloorPlaytest";
        const string DamageKey="Astral.CombatDamagePlaytest";
        const string EndlessKey="Astral.EndlessPlaytest";
        static readonly Stack<IEnumerator> steps=new Stack<IEnumerator>();
        static double deadline;
        static bool running,damageOnly;
        static AstralPlayer Player => AstralPlayer.Local;
        static RunDirector Director => RunDirector.Instance;
        static SectorWorld World => SectorWorld.Instance;
        static FloorPlaytest() { EditorApplication.playModeStateChanged+=OnPlay; }
        public static void Run()
        {
            SessionState.SetBool(DamageKey,false);
            SessionState.SetBool(Key,true);
            PrototypeSetup.Setup();
            EditorSceneManager.OpenScene(PrototypeSetup.ScenePath);
            EditorApplication.isPlaying=true;
        }
        public static void RunDamage()
        {
            SessionState.SetBool(DamageKey,true);
            SessionState.SetBool(Key,true);
            EditorSceneManager.OpenScene(PrototypeSetup.ScenePath);
            EditorApplication.isPlaying=true;
        }
        public static void RunEndless()
        {
            SessionState.SetBool(DamageKey,false);
            SessionState.SetBool(EndlessKey,true);
            SessionState.SetBool(Key,true);
            EditorSceneManager.OpenScene(PrototypeSetup.ScenePath);
            EditorApplication.isPlaying=true;
        }
        public static void BuildAndRun()
        {
            PrototypeSetup.BuildWindows();Run();
        }
        static void OnPlay(PlayModeStateChange state)
        {
            if(state!=PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Key,false)) return;
            damageOnly=SessionState.GetBool(DamageKey,false);
            deadline=EditorApplication.timeSinceStartup+600; running=true;
            steps.Push(SessionState.GetBool(EndlessKey,false) ? ExerciseEndless() : Exercise()); EditorApplication.update+=Tick;
        }
        static void Tick()
        {
            if(!running) return;
            try
            {
                if(EditorApplication.timeSinceStartup>deadline) throw new Exception("Floor playtest timed out");
                if(!damageOnly && Player && Player.IsSpawned) { Player.Health.Value=Player.MaxHealth; Player.enabled=false; }
                if(steps.Count>0)
                {
                    var step=steps.Peek();
                    if(!step.MoveNext()) steps.Pop();
                    else if(step.Current is IEnumerator child) steps.Push(child);
                }
                else Finish(0);
            }
            catch(Exception error) { Debug.LogException(error); Finish(1); }
        }
        static void Finish(int code)
        {
            running=false; SessionState.SetBool(Key,false); EditorApplication.update-=Tick;
            SessionState.SetBool(DamageKey,false);
            SessionState.SetBool(EndlessKey,false);
            Debug.Log("ASTRAL FLOOR PLAYTEST "+(code==0 ? "PASSED" : "FAILED"));
            EditorApplication.Exit(code);
        }
        static void Check(bool condition,string message)
        {
            if(!condition) throw new Exception(message);
            Debug.Log("FLOOR PASS: "+message);
        }
        static IEnumerator Until(Func<bool> ready)
        {
            double until=EditorApplication.timeSinceStartup+15;
            while(!ready()) { if(EditorApplication.timeSinceStartup>until) throw new Exception("Room state did not settle"); yield return null; }
        }
        static IEnumerator Frames(int count=4)
        {
            int target=Time.frameCount+count;
            while(Time.frameCount<target) yield return null;
        }
        static AstralEnemy[] Enemies => Object.FindObjectsByType<AstralEnemy>(FindObjectsSortMode.None).Where(e=>e.IsSpawned).ToArray();
        static IEnumerator ExerciseEndless()
        {
            yield return Until(()=>AstralSession.Instance && AstralSession.Instance.GetComponent<AstralMenu>());
            var session=AstralSession.Instance;
            bool hadAttempts=PlayerPrefs.HasKey("Astral.Attempts");
            int attempts=session.Attempts,victories=session.Victories;
            try
            {
                MenuButton(session,"Start").onClick.Invoke();
                yield return Until(()=>Player && Director.IsSpawned && Director.Phase.Value==RunPhase.Sanctuary);
                Check(Director.Floor.Value.Mode==RunMode.Standard,"ordinary menu launch selects the standard mode");
                int standardFloors=(session.Catalog.Run.FollowingStages.Length+1)*TowerRoute.FloorsPerStage;
                for(int floor=1;floor<=standardFloors;floor++) yield return ClearFloorAndUseExit();
                Check(Director.Phase.Value==RunPhase.SliceComplete && Director.Sector.Value==standardFloors && session.Victories==victories,
                    "ordinary expedition still ends at its last portal without awarding a victory");

                yield return ReturnToMainMenu(session);
                session=AstralSession.Instance;
                session.RequestedSeed=71334;session.ForcedBiome=(int)BiomeId.Mycelium;
                MenuButton(session,"StartEndless").onClick.Invoke();
                yield return Until(()=>Player && Director.IsSpawned && Director.Phase.Value==RunPhase.Sanctuary);
                var catalog=session.Catalog;
                var route=catalog.Biomes.Where(b=>b).Select(b=>b.Id).Distinct().ToArray();
                var expected=BiomeId.Mycelium;
                int revision=Director.Floor.Value.Revision;
                var encountered=new HashSet<BiomeId>();
                var stages=catalog.Run.FollowingStages;
                int stepsToLoop=(stages.Length+route.Length)*TowerRoute.FloorsPerStage;
                for(int completed=0;completed<=stepsToLoop;completed++)
                {
                    var floor=Director.Floor.Value;
                    int stage=completed/TowerRoute.FloorsPerStage;
                    Check(floor.Mode==RunMode.Endless && floor.RunSeed==71334 && floor.Stage==stage && floor.Biome==expected &&
                        floor.LocalFloor==completed%TowerRoute.FloorsPerStage+1 && floor.Revision==revision+completed &&
                        Director.Sector.Value==completed+1 && World.WorldFloorState.Equals(floor) && World.RoomAt(Player.transform.position)==0,
                        $"endless floor {completed+1} generated in {floor.Biome}, local floor {floor.LocalFloor}");
                    encountered.Add(floor.Biome);
                    if(completed==stepsToLoop) break;
                    yield return ClearFloorAndUseExit();
                    if(floor.LocalFloor==TowerRoute.FloorsPerStage)
                        expected=stage<stages.Length ? stages[stage].Biome.Id : route[(Array.IndexOf(route,expected)+1)%route.Length];
                }
                Check(encountered.SetEquals(route) && Director.Sector.Value>standardFloors && session.Victories==victories,
                    "endless run visits every catalog biome and loops past the ordinary finale");

                yield return ReturnToMainMenu(session);
                session=AstralSession.Instance;
                MenuButton(session,"Coop").onClick.Invoke();
                MenuButton(session,"HostEndless").onClick.Invoke();
                yield return Until(()=>Player && Director.IsSpawned && Director.Phase.Value==RunPhase.Sanctuary);
                Check(session.Manager.IsHost && Director.Floor.Value.Mode==RunMode.Endless && Director.Sector.Value==1,
                    "co-op menu also hosts a fresh endless run");
                session.Manager.Shutdown();
                yield return Until(()=>!session.Manager.ShutdownInProgress);
            }
            finally
            {
                if(hadAttempts) PlayerPrefs.SetInt("Astral.Attempts",attempts);else PlayerPrefs.DeleteKey("Astral.Attempts");
            }
        }
        static Button MenuButton(AstralSession session,string name) =>
            session.GetComponent<AstralMenu>().GetComponentsInChildren<Button>().Single(b=>b.name==name);
        static IEnumerator ReturnToMainMenu(AstralSession session)
        {
            session.Leave();
            yield return Until(()=>AstralSession.Instance && AstralSession.Instance!=session && AstralSession.Instance.GetComponent<AstralMenu>());
        }
        static IEnumerator ClearFloorAndUseExit()
        {
            yield return Until(()=>Director.Phase.Value==RunPhase.Sanctuary);
            Player.TeleportOwnerClientRpc(World.PortalPosition);yield return Until(()=>Director.Phase.Value==RunPhase.Combat);
            var pool=AstralSession.Instance.Catalog.Biome(World.RoomBiome(World.Layout.End)).Enemies;
            Check(Director.ActiveRoom.Value==World.Layout.End && Enemies.Length>0 && Enemies.All(e=>pool.Contains(e.Spec) || e.Spec.Archetype==EnemyArchetype.Cibarius || e.Spec.Archetype>=EnemyArchetype.Karax),
                "final encounter spawns the current biome's enemies (or the stage boss)");
            foreach(var enemy in Enemies)
            {
                // The boss only takes damage while walking or stunned: open his last window first.
                if(enemy.Spec.Archetype==EnemyArchetype.Cibarius)
                    enemy.Cibarius.Value=new CibariusState{Phase=4,Mode=CibariusMode.Window,ModeAt=Unity.Netcode.NetworkManager.Singleton.ServerTime.Time,
                        Home=enemy.transform.position,HomeYaw=enemy.transform.eulerAngles.y,First=CibariusState.NoSector,Second=CibariusState.NoSector,PathSector=CibariusState.NoSector};
                if(enemy.Spec.Archetype==EnemyArchetype.Karax)
                {
                    var k=enemy.Karax.Value;double now=Unity.Netcode.NetworkManager.Singleton.ServerTime.Time;
                    k.Phase=4;k.Mode=KaraxMode.Exposed;k.ModeAt=now;k.ExposedUntil=now+30;enemy.Karax.Value=k;
                }
                // The anomalies fall together, with the charge that breaks their bond.
                if(enemy.IsAnomaly)
                {
                    if(!enemy.LeadsAnomalies) continue;
                    var s=enemy.Anomaly.Value;s.Phase=4;s.Mode=AnomalyMode.Finale;s.ModeAt=s.Until=Unity.Netcode.NetworkManager.Singleton.ServerTime.Time;enemy.Anomaly.Value=s;
                    continue;
                }
                enemy.TakeDamage(100000);
            }
            yield return Until(()=>Director.Phase.Value==RunPhase.Sanctuary);
            Check(Director.FloorCleared && Director.RewardsPending && !Director.NextSector(Player),"exit waits for the floor reward");
            Player.TeleportOwnerClientRpc(Director.BossDropPosition.Value);yield return Frames();
            Player.SendMessage("TryClaimBossReward");yield return Until(()=>Player.PendingReward.Value==1);
            yield return ClaimRewards();
            int revision=Director.Floor.Value.Revision,items=Player.Inventory.Count;
            Player.TeleportOwnerClientRpc(World.PortalPosition);yield return Frames();
            Player.Interact();
            yield return Until(()=>Director.Floor.Value.Revision!=revision || Director.Phase.Value==RunPhase.SliceComplete);
            Check(!Director.NextSector(Player) && Player.Inventory.Count==items,"exit consumes one transition and keeps earned items");
            if(Director.Phase.Value!=RunPhase.SliceComplete)
            {
                yield return Until(()=>Director.Phase.Value==RunPhase.Sanctuary);
                Check(!Director.FloorCleared && !Director.RewardsPending && Director.VisitedRooms.Value==1 && Enemies.Length==0,
                    "next floor resets encounters and rewards");
            }
        }
        static IEnumerator Exercise()
        {
            yield return Frames();
            ushort port=7797;
            if(damageOnly) Check(SessionEndpoint.TryFindHostPort(7941,out port),"damage playtest has a free local port");
            AstralSession.Instance.GetComponent<UnityTransport>().SetConnectionData("127.0.0.1",port,"127.0.0.1");
            Check(AstralSession.Instance.Manager.StartHost(),"isolated local host started");
            yield return Until(()=>Player && Director.IsSpawned);
            if(damageOnly) { yield return CombatDamagePlaytest.Exercise();yield break; }
            if(!Environment.GetCommandLineArgs().Contains("-astral-skip-attack-checks")) yield return TowerAttackPlaytest.Exercise();
            int victories=AstralSession.Instance.Victories;
            for(int biome=0;biome<3;biome++)
            {
                Director.BeginRun(71334,biome);
                yield return Until(()=>Director.Phase.Value==RunPhase.Sanctuary);
                Check(Director.Floor.Value.Biome==(BiomeId)biome,"forced start biome "+biome);
                int initialSeed=Director.Seed.Value;
                for(int local=1;local<=2;local++)
                {
                    BiomeReliefVerification.Verify();
                    BoundaryPolishVerification.Verify();
                    ReferenceEnvironmentVerification.Verify(biome,local);
                    CaptureLandscape(biome,local);
                    Check(Enemies.Length==0 && Director.ClearedRooms.Value==1 && !Director.FloorCleared,"start is safe and exit unavailable");
                    Check(!Director.NextSector(Player),"cannot leave before clearing final encounter");
                    Check(Director.Floor.Value.LocalFloor==local && Director.Floor.Value.Biome==(BiomeId)biome,"local floor preserves its biome");
                    while(true)
                    {
                        int next=Enumerable.Range(1,World.Layout.Rooms.Count-1).Where(i=>i!=World.Layout.End && World.Layout.CanEnter(i,Director.ClearedRooms.Value)).DefaultIfEmpty(-1).First();
                        if(next<0) break;
                        yield return EnterAndClear(next);
                    }
                    Check(Enumerable.Range(0,World.Layout.Rooms.Count).Count(Director.IsCleared)==World.Layout.Rooms.Count-1,"all optional branches clear before the end");
                    int stars=Player.Inventory.Count;
                    yield return EnterAndClear(World.Layout.Treasure);
                    Check(Player.Inventory.Count==stars && Player.PendingReward.Value==0,"treasure cannot duplicate rewards");
                    yield return EnterAndClear(World.Layout.End);
                    Check(Director.FloorCleared,"ordinary final encounter opens exit");
                    if(local==1) Player.ChooseForm(WeaponForm.Heavy);else Player.ChooseHammerBranch(HammerBranch.ChargedThrow);
                    yield return Frames();
                    Check(Player.Evolution.Value>=local,"evolution still follows floor completion");
                    yield return WalkTo(World.Layout.Rooms[World.Layout.End].Neighbors[0]);
                    Check(!Director.NextSector(Player),"remote transition is rejected");
                    Player.TeleportOwnerClientRpc(World.PortalPosition+Vector3.up*.3f);yield return Frames();
                    Check(Director.NextSector(Player),"valid nearby player advances exactly once");
                    Check(!Director.NextSector(Player),"simultaneous repeated transition is rejected");
                    if(local==1)
                    {
                        yield return Until(()=>Director.Phase.Value==RunPhase.Sanctuary);
                        Check(Director.Sector.Value==2 && Director.Seed.Value!=initialSeed && Director.ClearedRooms.Value==1 && Director.VisitedRooms.Value==1 && !Director.FloorCleared && Enemies.Length==0,"second floor resets world and encounter state");
                        Check(World.RoomAt(Player.transform.position)==0,"lift puts party at safe start");
                    }
                    else Check(Director.Phase.Value==RunPhase.SliceComplete && AstralSession.Instance.Victories==victories,"portal completes slice without victory or unlocks");
                }
                // The next isolated run retains inventory, but starts progression from zero for the check.
                Player.Evolution.Value=0;
            }
            AstralSession.Instance.Manager.Shutdown();
            yield return Until(()=>!AstralSession.Instance.Manager.ShutdownInProgress);
        }
        static void CaptureLandscape(int biome,int local)
        {
            var points=Enumerable.Range(0,World.Layout.Rooms.Count).Select(World.Position).ToArray();
            float minX=points.Min(p=>p.x)-24,maxX=points.Max(p=>p.x)+24,minZ=points.Min(p=>p.z)-24,maxZ=points.Max(p=>p.z)+24;
            var go=new GameObject("Landscape review camera");var camera=go.AddComponent<Camera>();camera.enabled=false;
            camera.orthographic=true;camera.aspect=4f/3;camera.orthographicSize=Mathf.Max(maxZ-minZ,(maxX-minX)/camera.aspect)*.5f;
            camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=AstralSession.Instance.Catalog.Biome((BiomeId)biome).Fog;camera.farClipPlane=200;
            go.transform.position=new Vector3((minX+maxX)*.5f,110,(minZ+maxZ)*.5f);go.transform.rotation=Quaternion.Euler(90,0,0);
            var target=new RenderTexture(1600,1200,24);camera.targetTexture=target;camera.Render();
            var previous=RenderTexture.active;RenderTexture.active=target;var image=new Texture2D(1600,1200,TextureFormat.RGB24,false);
            image.ReadPixels(new Rect(0,0,1600,1200),0,0);image.Apply();RenderTexture.active=previous;
            string folder="Docs/Previews/ReferenceEnvironment";System.IO.Directory.CreateDirectory(folder);
            System.IO.File.WriteAllBytes(folder+"/Biome-"+biome+"-Floor-"+local+".png",image.EncodeToPNG());
            camera.orthographic=false;camera.fieldOfView=62;
            Vector3 focus=World.Position(1);go.transform.position=World.SurfacePoint(focus+new Vector3(7,0,-8),8);go.transform.LookAt(focus+Vector3.up);
            camera.Render();RenderTexture.active=target;image.ReadPixels(new Rect(0,0,1600,1200),0,0);image.Apply();RenderTexture.active=previous;
            System.IO.File.WriteAllBytes(folder+"/Oblique-"+biome+"-"+local+".png",image.EncodeToPNG());
            camera.targetTexture=null;target.Release();Object.Destroy(target);Object.Destroy(image);Object.Destroy(go);
        }
        static IEnumerator EnterAndClear(int target)
        {
            yield return WalkTo(target);
            yield return Frames();
            if(Director.Phase.Value==RunPhase.Combat && Director.ActiveRoom.Value!=target)
            {
                int encountered=Director.ActiveRoom.Value;
                yield return EnterAndClear(encountered);yield return EnterAndClear(target);yield break;
            }
            if(Director.IsCleared(target))
            {
                if(World.Layout.Rooms[target].Kind==RoomKind.Treasure)
                {
                    Check(Player.PendingReward.Value==0 && Player.TreasureStars.Count>=2 && Player.TreasureStars.Count<=3,"treasure contains personal world pickups");
                    for(int slot=0;slot<Player.TreasureStars.Count;slot++)
                    {
                        var star=Player.TreasureStars[slot];
                        if(star.Collected) continue;
                        int before=Player.Inventory.Count;
                        Player.TeleportOwnerClientRpc(World.SurfacePoint(star.Position,.1f));yield return Frames();
                        Player.Interact();yield return Until(()=>Player.TreasureStars[slot].Collected);
                        Player.CollectTreasureStarServerRpc(star.FloorRevision,slot);yield return Frames();
                        Check(Player.Inventory.Count==before+1 && !Player.Inventory.Last().OnField,"picked star enters storage once");
                    }
                }
                Check(Enemies.Length==0,"safe or cleared room does not spawn a wave");
                yield break;
            }
            yield return Until(()=>Director.Phase.Value==RunPhase.Combat);
            Check(Director.ActiveRoom.Value==target && Enemies.Length==Director.Remaining.Value,"only the entered room spawns enemies");
            bool boss=target==World.Layout.End;
            bool end=target==World.Layout.End;
            Check(Enemies.All(e=>AstralSession.Instance.Catalog.Biome(Director.Floor.Value.Biome).Enemies.Contains(e.Spec)),"encounter contains only current biome archetypes");
            Check(Enemies.Count(e=>e.Boss.Value)==(boss ? 1 : 0),"guardian appears only in the boss room");
            Vector3 entered=Player.transform.position;
            yield return Frames();
            Check(Vector3.Distance(entered,Player.transform.position)<.1f,"open combat never teleports the entrant");
            foreach(int neighbor in World.Layout.Rooms[target].Neighbors)
            {
                Check(World.IsExitSealed(target,neighbor),"every active encounter exit is sealed");
                Vector3 gate=World.ExitSealPosition(target,neighbor),direction=gate-World.Position(target);direction.y=0;direction.Normalize();
                Check(Physics.Linecast(gate+Vector3.up-direction*2,gate+Vector3.up+direction*2,~(1<<2)),"combat seal blocks actual physics queries");
                Player.TeleportOwnerClientRpc(World.SurfacePoint(gate-direction*1.8f,.15f));yield return Frames(2);
                Player.GetComponent<CharacterController>().Move(direction*4.5f);Physics.SyncTransforms();
                Check(Vector3.Dot(Player.transform.position-gate,direction)<.4f,"character controller cannot cross the closed exit");
            }
            Player.TeleportOwnerClientRpc(entered);yield return Frames(2);
            foreach(var enemy in Enemies) enemy.TakeDamage(100000);
            yield return Until(()=>Director.Phase.Value==RunPhase.Sanctuary);
            Check(Director.IsCleared(target) && Enemies.Length==0,"room clears after its last enemy");
            yield return Frames(2);
            Check(World.Layout.Rooms[target].Neighbors.All(n=>!World.IsExitSealed(target,n)),"all exits reopen after the last enemy dies");
            if(end)
            {
                Check(Director.BossDropReady.Value && !Player.BossRewardClaimed.Value && !Director.NextSector(Player),"boss reward cube must be claimed before advancing");
                Player.TeleportOwnerClientRpc(Director.BossDropPosition.Value);yield return Frames();
                Player.SendMessage("TryClaimBossReward");yield return Frames();
                Check(Player.PendingReward.Value==1 && Player.RewardIndices.Length==5 && Player.RewardKind.Value==ItemKind.Planet,"boss cube offers exactly one of five planets");
                yield return ClaimRewards();
            }
        }
        static IEnumerator ClaimRewards()
        {
            while(Player.PendingReward.Value>0)
            {
                Player.TakeReward(Player.RewardIndices[0]); yield return Frames();
            }
            yield return Frames();
        }
        static IEnumerator WalkTo(int target)
        {
            var controller=Player.GetComponent<CharacterController>();
            int waypoint=World.NearestRoom(Player.transform.position);
            Vector3 previous=Player.transform.position;double movedAt=EditorApplication.timeSinceStartup;
            while(true)
            {
                // The encounter takes over as soon as the player is safely inside its doorway.
                if(Director.Phase.Value==RunPhase.Combat && Director.ActiveEncounters.Value!=0) yield break;
                if(Director.Phase.Value==RunPhase.Sanctuary && Player.PendingReward.Value>0) { yield return ClaimRewards(); }
                Vector3 destination=World.Position(waypoint);
                Vector3 delta=destination-Player.transform.position; delta.y=0;
                if(delta.magnitude<.5f)
                {
                    if(waypoint==target) yield break;
                    waypoint=World.Layout.NextOnPath(waypoint,target);
                    continue;
                }
                Vector3 routed=World.Route(Player.transform.position,destination,.45f)-Player.transform.position;routed.y=0;
                controller.Move(Vector3.ClampMagnitude(routed,.35f)+Vector3.down*.1f);
                if(Vector3.Distance(previous,Player.transform.position)>.12f) { previous=Player.transform.position;movedAt=EditorApplication.timeSinceStartup; }
                if(EditorApplication.timeSinceStartup-movedAt>4) throw new Exception("Traversal stalled: target="+target+" waypoint="+waypoint+" from="+Player.transform.position+" destination="+destination+" routed="+routed+" active="+Director.ActiveEncounters.Value);
                Physics.SyncTransforms();
                yield return null;
            }
        }
    }
}

