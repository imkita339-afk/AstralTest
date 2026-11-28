#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.IO;
using System.Linq;
using Astral.Core;
using Unity.Netcode;
using UnityEngine;

namespace Astral
{
    // Explicit command line opt-in. Files coordinate assertions; all game state travels over NGO.
    internal sealed partial class TowerNetworkVerification : MonoBehaviour
    {
        string output;bool client,drop;int checks;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Initialize()
        {
            var args=Environment.GetCommandLineArgs();int option=Array.IndexOf(args,"-astral-tower-review");
            if(option<0 || option+1>=args.Length) return;
            var v=new GameObject("Tower network verification").AddComponent<TowerNetworkVerification>();
            v.output=args[option+1];v.client=args.Contains("-astral-tower-client");v.drop=args.Contains("-astral-tower-drop");
        }
        string FileAt(string name) => Path.Combine(output,name);
        void Check(bool value,string message)
        {
            File.AppendAllText(FileAt(client ? "Client.txt" : "Host.txt"),(value ? "PASS " : "FAIL ")+message+"\n");
            if(!value) { Application.Quit(1);throw new Exception(message); }checks++;
        }
        IEnumerator Until(Func<bool> predicate,string label,Func<string> detail=null)
        {
            float deadline=Time.realtimeSinceStartup+45;
            while(!predicate()) { if(Time.realtimeSinceStartup>deadline) { Check(false,label+" timeout / "+detail?.Invoke());yield break; }yield return null; }
        }
        IEnumerator Capture(string name)
        {
            yield return new WaitForEndOfFrame();ScreenCapture.CaptureScreenshot(FileAt(name));yield return new WaitForSeconds(.4f);
        }
        IEnumerator Start()
        {
            Directory.CreateDirectory(output);
            while(!UnityEngine.Rendering.SplashScreen.isFinished) yield return null;
            Screen.SetResolution(1440,900,FullScreenMode.Windowed);
            var session=AstralSession.Instance;int attempts=session.Attempts,initialWins=session.Victories;
            session.Port=7839;session.Address="127.0.0.1:7839";session.RequestedSeed=71334;session.ForcedBiome=0;
            if(client) yield return Until(()=>File.Exists(FileAt("HostReady.txt")),"host readiness");
            session.StartSession(!client);PlayerPrefs.SetInt("Astral.Attempts",attempts);
            yield return Until(()=>AstralPlayer.Local && RunDirector.Instance.IsSpawned,"network startup");
            var player=AstralPlayer.Local;player.enabled=false;
            var run=RunDirector.Instance;Camera.main.GetComponent<OrbitCamera>().enabled=false;
            if(client)
            {
                for(int index=0;index<6;index++)
                {
                    int biome=index/2,local=index%2+1;
                    yield return Until(()=>File.Exists(FileAt("State-"+index+".txt")) && (int)run.Floor.Value.Biome==biome && run.Floor.Value.LocalFloor==local,"coherent floor "+index);
                    yield return Until(()=>FindObjectsByType<AstralEnemy>(FindObjectsSortMode.None).Count(e=>e.IsSpawned)==TowerRoute.Enemies((BiomeId)biome).Length,"enemy replication "+index);
                    var enemies=FindObjectsByType<AstralEnemy>(FindObjectsSortMode.None).Where(e=>e.IsSpawned).ToArray();
                    Check(run.Floor.Value.RunSeed==71334 && run.Seed.Value==run.Floor.Value.TopologySeed,"run seed and topology agree "+index);
                    Check(enemies.All(e=>e.Attack.Value.Phase==EnemyAttackPhase.Windup && e.Telegraph.Value),"late/current client receives locked attack geometry "+index);
                    Check(enemies.Select(e=>e.Spec.Archetype).OrderBy(e=>e).SequenceEqual(TowerRoute.Enemies((BiomeId)biome).OrderBy(e=>e)),"all biome archetypes replicate "+index);
                    Check(run.ClearedRooms.Value==1 && run.ActiveRoom.Value==1 && run.VisitedRooms.Value==3,"room progress replicates "+index);
                    Check(SectorWorld.Instance.Layout.Rooms[SectorWorld.Instance.Layout.End].Kind==RoomKind.Exit,"ordinary end remains separate from boss "+index);
                    Check(run.ActiveEncounters.Value==2 && SectorWorld.Instance.Layout.Rooms[1].Neighbors.All(n=>SectorWorld.Instance.IsExitSealed(1,n)),"late/current client sees every combat exit sealed "+index);
                    Check(!player.CanUseAdminPanel,"remote owner retains access restrictions "+index);
                    FrameCamera(SectorWorld.Instance.Position(1));yield return Capture("Client-"+biome+"-"+local+".png");
                    File.WriteAllText(FileAt("Ack-"+index+".txt"),"PASS");
                    if(drop)
                    {
                        yield return Until(()=>!session.Connected,"host disconnect while preparing");
                        yield return null;
                        Check(FindObjectsByType<AstralEnemy>(FindObjectsSortMode.None).All(e=>!e.IsSpawned),"host exit removes enemies and pending attacks");
                        Check(!string.IsNullOrEmpty(session.Status),"host exit returns a readable connection status");
                        File.WriteAllText(FileAt("ClientDone.txt"),checks+" checks");Application.Quit(0);yield break;
                    }
                    if(index==0) yield return GroupEntry(player,run);
                }
                var remoteSoul=RunDirector.Players.First(p=>p!=player).GetComponentInChildren<NebulaHeroVisual>();
                int beforeBurst=remoteSoul.DeathBursts;
                yield return Until(()=>File.Exists(FileAt("SoulReady.txt")) && remoteSoul.SoulVisible,"replicated soul after death");
                Check(remoteSoul.Owner.Health.Value==0 && remoteSoul.DeathBursts==beforeBurst+1,"remote player death bursts exactly once from replicated health");
                yield return Capture("Client-soul.png");File.WriteAllText(FileAt("SoulAck.txt"),"PASS");
                yield return Until(()=>File.Exists(FileAt("ReviveReady.txt")) && !remoteSoul.SoulVisible,"replicated revival");
                Check(remoteSoul.transform.Find("Nebula silhouette").gameObject.activeSelf,"remote revival restores the living body");
                File.WriteAllText(FileAt("ReviveAck.txt"),"PASS");
                yield return Until(()=>run.Phase.Value==RunPhase.SliceComplete,"slice completion replication");
                Check(session.Victories==initialWins,"slice completion preserves victory counter");
                File.WriteAllText(FileAt("ClientDone.txt"),checks+" checks");
                yield return Until(()=>!session.Connected || File.Exists(FileAt("HostDone.txt")),"host shutdown");
                yield return new WaitForSeconds(1);Application.Quit(0);yield break;
            }
            run.enabled=false;int wins=session.Victories;
            for(int biome=0;biome<3;biome++)
            {
                run.BeginRun(71334,biome);
                for(int local=1;local<=2;local++)
                {
                    var state=run.Floor.Value;int index=biome*2+local-1;
                    run.ActiveRoom.Value=1;run.ActiveEncounters.Value=2;run.VisitedRooms.Value=3;run.Phase.Value=RunPhase.Combat;
                    Vector3 center=SectorWorld.Instance.Position(1);
                    foreach(var p in RunDirector.Players) { p.enabled=false;p.TeleportOwnerClientRpc(center+new Vector3(0,.2f,-6)); }
                    var pool=session.Catalog.Biome((BiomeId)biome).Enemies;run.Remaining.Value=pool.Length;
                    for(int i=0;i<pool.Length;i++)
                    {
                        Vector3 point=SectorWorld.Instance.FindOpenPoint(1,center+new Vector3(-4+i*4,0,3),pool[i].BodySize*.5f+.15f);
                        var go=Instantiate(session.EnemyPrefab,point,Quaternion.identity);var e=go.GetComponent<AstralEnemy>();
                        e.RoleIndex=Array.IndexOf(session.Catalog.Enemies,pool[i]);go.GetComponent<NetworkObject>().Spawn();
                        Vector3 end=point+Vector3.back*6;
                        if(pool[i].Archetype==EnemyArchetype.StarSlime || pool[i].Archetype==EnemyArchetype.CleanerCrab) end=point;
                        e.Attack.Value=new EnemyAttackState{Phase=EnemyAttackPhase.Windup,Origin=point,Point=end,Direction=Vector3.back,At=session.Manager.ServerTime.Time+90};
                        e.Telegraph.Value=true;
                    }
                    FrameCamera(center);yield return Capture("Host-"+biome+"-"+local+".png");
                    File.WriteAllText(FileAt("State-"+index+".txt"),state.Revision.ToString());
                    if(index==0) File.WriteAllText(FileAt("HostReady.txt"),"ready for late join");
                    yield return Until(()=>File.Exists(FileAt("Ack-"+index+".txt")),"client acknowledgement "+index);
                    if(drop)
                    {
                        run.Phase.Value=RunPhase.Arrival;session.Manager.Shutdown();
                        yield return Until(()=>File.Exists(FileAt("ClientDone.txt")),"disconnect acknowledgement");
                        Check(true,"host shutdown during preparation ends the client session");
                        File.WriteAllText(FileAt("HostDone.txt"),checks+" checks");Application.Quit(0);yield break;
                    }
                    if(index==0) yield return GroupEntry(player,run);
                    foreach(var e in FindObjectsByType<AstralEnemy>(FindObjectsSortMode.None)) if(e.IsSpawned) e.NetworkObject.Despawn();
                    run.ClearedRooms.Value|=1<<SectorWorld.Instance.Layout.End;run.ActiveEncounters.Value=0;run.Phase.Value=RunPhase.Sanctuary;
                    foreach(var p in RunDirector.Players) p.TeleportOwnerClientRpc(SectorWorld.Instance.PortalPosition+Vector3.up*.2f);
                    yield return new WaitForSeconds(.4f);
                    Check(RunDirector.Players.Length==2,"two real network peers "+index);
                    var remote=RunDirector.Players.First(p=>p!=player);remote.Health.Value=0;
                    Check(!run.NextSector(remote),"downed initiator cannot transition "+index);remote.Recover(.5f);
                    Check(run.NextSector(player) && !run.NextSector(remote),"concurrent transition advances only once "+index);
                    Check(session.Victories==wins,"transition never records a boss victory "+index);
                    yield return new WaitForSeconds(.5f);
                }
            }
            var visual=player.GetComponentInChildren<NebulaHeroVisual>();int burst=visual.DeathBursts;
            player.Health.Value=0;yield return new WaitForSeconds(.9f);
            Check(visual.SoulVisible && visual.DeathBursts==burst+1,"host death ruptures into a persistent stellar soul");
            File.WriteAllText(FileAt("SoulReady.txt"),"PASS");yield return Capture("Host-soul.png");
            yield return Until(()=>File.Exists(FileAt("SoulAck.txt")),"client soul acknowledgement");
            yield return new WaitForSeconds(.3f);Check(visual.DeathBursts==burst+1,"remaining downed never repeats the death burst");
            player.Recover(.5f);File.WriteAllText(FileAt("ReviveReady.txt"),"PASS");
            yield return Until(()=>File.Exists(FileAt("ReviveAck.txt")),"client revive acknowledgement");
            Check(run.Phase.Value==RunPhase.SliceComplete,"last available portal reports slice completion");
            yield return Until(()=>File.Exists(FileAt("ClientDone.txt")),"client completion");
            session.Manager.Shutdown();File.WriteAllText(FileAt("HostDone.txt"),checks+" checks");
            yield return new WaitForSeconds(2);Application.Quit(0);
        }
        IEnumerator GroupEntry(AstralPlayer player,RunDirector run)
        {
            if(client)
            {
                yield return Until(()=>File.Exists(FileAt("GroupClosed.ready")) && run.ActiveEncounters.Value!=0,"actual group entry state");
                yield return Until(()=>SectorWorld.Instance.RoomAt(player.transform.position,1)==run.ActiveRoom.Value,"outside companion gathered inside",()=>"xyz="+player.transform.position.ToString("F3")+";room="+SectorWorld.Instance.RoomAt(player.transform.position,1)+";active="+run.ActiveRoom.Value+";mask="+run.ActiveEncounters.Value+";seed="+run.Floor.Value.TopologySeed+";server="+ProjectileSignal("GroupClosed.ready"));
                var world=SectorWorld.Instance;int site=run.ActiveRoom.Value;
                Check(world.Layout.Rooms[site].Neighbors.All(n=>world.IsExitSealed(site,n)),"actual group entry closes every client exit after gathering companion");
                Check(world.SealAnimations.Where(s=>s.LogicallyClosed).All(s=>s.CollisionEnabled),"client animation cannot defer actual closed collision");
                File.WriteAllText(FileAt("GroupClosedAck.ready"),"PASS");
                yield return Until(()=>File.Exists(FileAt("GroupOpened.ready")) && run.ActiveEncounters.Value==0,"actual group encounter clear");
                yield return Until(()=>world.SealAnimations.All(s=>!s.LogicallyClosed && !s.CollisionEnabled),"client clear releases exits");
                Check(run.IsCleared(site),"actual cleared group room replicates while the opening visual fades");
                File.WriteAllText(FileAt("GroupOpenedAck.ready"),"PASS");yield return CemeteryProjectileRoundtrip(player,run);yield break;
            }
            foreach(var enemy in FindObjectsByType<AstralEnemy>(FindObjectsSortMode.None)) if(enemy.IsSpawned) enemy.NetworkObject.Despawn();
            run.ActiveEncounters.Value=0;run.ClearedRooms.Value=1;run.AdminTraining.Value=false;run.Phase.Value=RunPhase.Sanctuary;
            var actualWorld=SectorWorld.Instance;
            int room=Enumerable.Range(1,actualWorld.Layout.Rooms.Count-1).First(i=>i!=actualWorld.Layout.End && actualWorld.Layout.Rooms[i].Kind!=RoomKind.Treasure);
            foreach(var member in RunDirector.Players)
            {
                member.AdminInvulnerable.Value=true;
                member.TeleportOwnerClientRpc(actualWorld.FindOpenPoint(0,actualWorld.Position(0),.55f)+Vector3.up*.1f);
            }
            yield return new WaitForSeconds(.35f);
            player.TeleportOwnerClientRpc(actualWorld.FindOpenPoint(room,actualWorld.Position(room),.55f)+Vector3.up*.1f);
            run.enabled=true;
            yield return Until(()=>run.ActiveEncounters.Value==(1<<room),"actual server starts encounter on room entry");run.enabled=false;
            yield return Until(()=>RunDirector.Players.All(p=>actualWorld.RoomAt(p.transform.position,1)==room),"server observes gathered network companion");
            Check(actualWorld.Layout.Rooms[room].Neighbors.All(n=>actualWorld.IsExitSealed(room,n)),"actual server entry gathers group before sealed combat");
            Check(actualWorld.SealAnimations.Where(s=>s.LogicallyClosed).All(s=>s.CollisionEnabled),"actual server collision follows logical closure through animation");
            File.WriteAllText(FileAt("GroupClosed.ready"),"room="+room+";seed="+run.Floor.Value.TopologySeed+";players="+string.Join("|",RunDirector.Players.Select(p=>p.OwnerClientId+":"+p.transform.position.ToString("F3")+":room="+actualWorld.RoomAt(p.transform.position,1))));
            yield return Until(()=>File.Exists(FileAt("GroupClosedAck.ready")),"client actual group closure acknowledgement");
            foreach(var enemy in FindObjectsByType<AstralEnemy>(FindObjectsSortMode.None)) if(enemy.IsSpawned) enemy.NetworkObject.Despawn();
            run.enabled=true;
            yield return Until(()=>run.IsCleared(room) && run.ActiveEncounters.Value==0,"actual server clears empty encounter");run.enabled=false;yield return null;
            Check(actualWorld.SealAnimations.All(s=>!s.LogicallyClosed && !s.CollisionEnabled),"actual clear opens collision independently of fading visual");
            File.WriteAllText(FileAt("GroupOpened.ready"),"PASS");
            yield return Until(()=>File.Exists(FileAt("GroupOpenedAck.ready")),"client actual group opening acknowledgement");
            yield return CemeteryProjectileRoundtrip(player,run);
        }
        void FrameCamera(Vector3 center)
        {
            Camera.main.transform.position=center+new Vector3(0,8,-9);Camera.main.transform.LookAt(center+Vector3.up);
        }
    }
}
#endif
