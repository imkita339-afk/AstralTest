using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Astral.Core;
using Unity.Netcode;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Astral.Editor
{
    internal static class OpenTacticsPlaytest
    {
        static void Check(bool value,string text)
        { if(!value) throw new Exception(text);Debug.Log("TACTICS PASS: "+text); }
        static IEnumerator WaitForServer(Func<bool> ready,string description)
        {
            double deadline=Time.realtimeSinceStartupAsDouble+15;int observedFrame=-1;
            while(true)
            {
                if(Time.realtimeSinceStartupAsDouble>deadline)
                {
                    var run=RunDirector.Instance;var player=AstralPlayer.Local;
                    throw new Exception(description+" timed out: frame="+Time.frameCount+" phase="+run.Phase.Value+
                        " activeMask="+run.ActiveEncounters.Value+" activeRoom="+run.ActiveRoom.Value+
                        " playerRoom="+SectorWorld.Instance.RoomAt(player.transform.position,3)+" pendingRewards="+player.PendingReward.Value);
                }
                if(observedFrame!=Time.frameCount)
                {
                    observedFrame=Time.frameCount;
                    if(ready()) yield break;
                }
                yield return null;
            }
        }
        static IEnumerator GameFrames(int count)
        {
            int start=Time.frameCount;double deadline=Time.realtimeSinceStartupAsDouble+15;
            while(Time.frameCount-start<count)
            {
                if(Time.realtimeSinceStartupAsDouble>deadline) throw new Exception("Game-frame wait timed out: expected="+count+" advanced="+(Time.frameCount-start));
                yield return null;
            }
        }
        public static IEnumerator Exercise()
        {
            var run=RunDirector.Instance;var player=AstralPlayer.Local;var session=AstralSession.Instance;
            run.Attacks.Clear();run.Phase.Value=RunPhase.Combat;
            player.TeleportOwnerClientRpc(new Vector3(-4,.1f,0));yield return null;
            var enemies=new List<AstralEnemy>();var original=new List<Vector3>();
            for(int i=0;i<3;i++)
            {
                var type=i==2 ? EnemyArchetype.InfectedBeetle : EnemyArchetype.FlyingStar;
                var spec=session.Catalog.Enemies.First(e=>e.Archetype==type);
                Vector3 p=i==2 ? new Vector3(0,.1f,-9) : new Vector3(i==0 ? -5 : 5,.1f,8);
                var go=Object.Instantiate(session.EnemyPrefab,p,Quaternion.identity);var e=go.GetComponent<AstralEnemy>();
                e.RoleIndex=Array.IndexOf(session.Catalog.Enemies,spec);go.GetComponent<NetworkObject>().Spawn();enemies.Add(e);original.Add(p);
            }
            var last=new Dictionary<ulong,double>();int starts=0,maxCommitted=0;bool predicted=false;float direction=1;
            var startTimes=new List<double>();float peakSpeed=0;bool crossfire=false;
            var previous=enemies.Select(e=>e.transform.position).ToArray();
            var playerController=player.GetComponent<CharacterController>();
            int observedFrame=-1,fullSpeedFrames=0;float peakTargetSpeed=0,lastTargetSpeed=0;
            double end=Time.realtimeSinceStartupAsDouble+8;
            while(Time.realtimeSinceStartupAsDouble<end)
            {
                // EditorApplication.update may run more than once per game frame. Observe and
                // drive exactly once, using the same full game-time interval as the AI sampler.
                if(observedFrame==Time.frameCount || Time.deltaTime<=0) { yield return null;continue; }
                observedFrame=Time.frameCount;
                float dt=Time.deltaTime;
                int committed=enemies.Count(e=>e.Attack.Value.Phase==EnemyAttackPhase.Windup || e.Attack.Value.Phase==EnemyAttackPhase.Executing);
                maxCommitted=Mathf.Max(maxCommitted,committed);
                for(int i=0;i<enemies.Count;i++)
                {
                    if(enemies[i].Attack.Value.Phase==EnemyAttackPhase.Recovery || enemies[i].Attack.Value.Phase==EnemyAttackPhase.Hunting)
                    {
                        Vector3 displacement=enemies[i].transform.position-previous[i];displacement.y=0;
                        float sample=displacement.magnitude/Mathf.Max(.001f,Time.deltaTime);
                        if(sample<12) peakSpeed=Mathf.Max(peakSpeed,sample);
                    }
                    previous[i]=enemies[i].transform.position;
                }
                crossfire|=Vector3.Angle(enemies[0].TacticalDestination-player.transform.position,enemies[1].TacticalDestination-player.transform.position)>65;
                foreach(var e in enemies)
                {
                    var attack=e.Attack.Value;
                    if(attack.Phase!=EnemyAttackPhase.Windup || attack.CemeteryShot>1 || last.TryGetValue(e.NetworkObjectId,out double at) && at==attack.At) continue;
                    starts++;last[e.NetworkObjectId]=attack.At;
                    startTimes.Add(attack.At-e.EffectiveWindup);
                    // Inspect the initial aim before advancing or reversing the target.
                    // Otherwise the assertion subtracts another frame of motion from the lead.
                    float signedLead;
                    if(e.Spec.Archetype==EnemyArchetype.FlyingStar)
                    {
                        Vector3 line=attack.Point-attack.Origin;
                        float t=Mathf.Abs(line.z)<.01f ? 0 : (player.transform.position.z-attack.Origin.z)/line.z;
                        float aimX=(attack.Origin+line*t).x;
                        signedLead=Mathf.Abs(line.z)<.01f ? 0 : (aimX-player.transform.position.x)*direction;
                    }
                    else signedLead=(attack.Point.x-player.transform.position.x)*direction;
                    if(signedLead>1) predicted=true;
                    Debug.Log("TACTICS AIM: "+e.Spec.Id+" frame="+Time.frameCount+" dt="+dt.ToString("0.000")+
                        " driverSpeed="+lastTargetSpeed.ToString("0.00")+" target="+player.transform.position+
                        " observedVelocity="+e.EstimatedTargetVelocity+" direction="+direction+
                        " aimLead="+e.Spec.AimLead+" windupMultiplier="+e.Spec.WindupMultiplier+" maxLead="+e.Spec.MaxLeadDistance+
                        " origin="+attack.Origin+" point="+attack.Point+" signedLead="+signedLead.ToString("0.00"));
                }
                // Small collision-aware moves consume ALL of dt: capping dt to .04 made a
                // nominal 6m/s target crawl at .72m/s when the batch editor ran at dt=.333.
                int substeps=Mathf.Max(1,Mathf.CeilToInt(dt/.04f));float step=dt/substeps,pathLength=0;
                for(int i=0;i<substeps;i++)
                {
                    if(player.transform.position.x>5) direction=-1;if(player.transform.position.x<-5) direction=1;
                    Vector3 before=player.transform.position;
                    playerController.Move(new Vector3(direction*6*step,-2.5f*step,0));
                    Vector3 displacement=player.transform.position-before;displacement.y=0;pathLength+=displacement.magnitude;
                }
                Physics.SyncTransforms();
                lastTargetSpeed=pathLength/dt;peakTargetSpeed=Mathf.Max(peakTargetSpeed,lastTargetSpeed);
                if(lastTargetSpeed>=5.5f && lastTargetSpeed<=6.5f) fullSpeedFrames++;
                yield return null;
            }
            Check(maxCommitted>=2 && maxCommitted<=run.Attacks.MaxPerTarget,"solo target faces overlapping attacks within the configured pressure budget");
            Check(starts>=6,"pack maintains pressure with successive attacks");
            startTimes.Sort();Check(startTimes.Zip(startTimes.Skip(1),(a,b)=>b-a).All(gap=>gap>=.26),"overlapping attackers still separate their windup starts");
            Check(peakSpeed>=3.5f,"waiting and recovering enemies reposition at combat speed ("+peakSpeed.ToString("0.0")+" m/s)");
            Check(crossfire,"ranged allies reserve separated sectors for crossfire");
            Check(fullSpeedFrames>=3 && peakTargetSpeed>=5.5f,"prediction stimulus moves at 6 m/s over full game-time intervals ("+peakTargetSpeed.ToString("0.0")+" m/s)");
            Check(predicted,"moving target produces a warning ahead of its current position");
            Check(enemies.Where((e,i)=>Vector3.Distance(e.transform.position,original[i])>.6f).Count()>=2,"waiting and recovering attackers maneuver instead of stacking");
            foreach(var e in enemies) e.TakeDamage(100000);
            yield return null;
            // All physical route samples must be walkable, including both sides of the loop.
            Check(SectorWorld.Instance.Layout.Rooms.Sum(r=>r.Neighbors.Count)>=SectorWorld.Instance.Layout.Rooms.Count*2,"runtime landscape contains a real route loop");
            int samples=0;
            foreach(var path in SectorWorld.Instance.LandscapePaths)
                foreach(var point in path)
                { if(!Physics.Raycast(point+Vector3.up*2,Vector3.down,3,~(1<<2))) throw new Exception("Missing curved path ground");samples++; }
            Check(samples>100,"all curved route samples have continuous physical ground");
            run.enabled=true;run.BeginRun(71334,0);
            yield return WaitForServer(()=>run.Phase.Value==RunPhase.Sanctuary,"Open run startup");
            var world=SectorWorld.Instance;var layout=world.Layout;
            // Room indices describe topology, not guaranteed encounter kinds. Pick a real
            // enterable combat site with another uncleared combat neighbor for the isolation trial.
            int firstSite=Enumerable.Range(0,layout.Rooms.Count).Where(i=>layout.Rooms[i].Kind==RoomKind.Combat &&
                layout.CanEnter(i,run.ClearedRooms.Value) && layout.Rooms[i].Neighbors.Any(n=>layout.Rooms[n].Kind==RoomKind.Combat && !run.IsCleared(n)))
                .DefaultIfEmpty(-1).First();
            Check(firstSite>=0,"layout supplies an enterable combat site and a second combat neighbor");
            int secondSite=layout.Rooms[firstSite].Neighbors.First(i=>layout.Rooms[i].Kind==RoomKind.Combat && !run.IsCleared(i));
            int firstMask=1<<firstSite;
            Vector3 firstPoint=world.SurfacePoint(world.Position(firstSite),.2f);
            player.TeleportOwnerClientRpc(firstPoint);
            yield return WaitForServer(()=>run.Phase.Value==RunPhase.Combat && run.ActiveRoom.Value==firstSite &&
                (run.ActiveEncounters.Value&firstMask)!=0 && Object.FindObjectsByType<AstralEnemy>(FindObjectsSortMode.None).Any(e=>e.IsSpawned && e.HomeZone.Value==firstSite),
                "Combat activation at site "+firstSite);
            var first=Object.FindObjectsByType<AstralEnemy>(FindObjectsSortMode.None).Where(e=>e.IsSpawned && e.HomeZone.Value==firstSite).ToArray();
            Check(first.Length>0 && run.ActiveEncounters.Value==firstMask,"open encounter activates near its landmark");
            Check(!run.IsVisited(secondSite),"second combat site has not been entered before the isolation trial");
            Vector3 secondPoint=world.SurfacePoint(world.Position(secondSite),.2f);
            player.TeleportOwnerClientRpc(secondPoint);
            // Visited is written by the real server Update before its active-encounter guard.
            // Wait for that observation, then keep the trial open for five actual game frames.
            yield return WaitForServer(()=>run.IsVisited(secondSite),"Server observes entry into second combat site "+secondSite);
            yield return GameFrames(5);
            Check(Vector3.Distance(player.transform.position,secondPoint)<.1f,"entering another encounter never regroups or teleports the player");
            var surviving=Object.FindObjectsByType<AstralEnemy>(FindObjectsSortMode.None).Where(e=>e.IsSpawned).ToArray();
            Check(first.All(e=>e && e.IsSpawned) && surviving.Length==first.Length && surviving.All(e=>e.HomeZone.Value==firstSite) &&
                !surviving.Any(e=>e.HomeZone.Value==secondSite),"another encounter cannot start while a sealed encounter is active");
            Check(run.ActiveEncounters.Value==firstMask && run.ActiveRoom.Value==firstSite && !run.IsCleared(firstSite) && !run.IsCleared(secondSite) &&
                run.Phase.Value==RunPhase.Combat,"sealed encounter retains combat state until its own enemies die");
            run.BeginRun(71334,0);run.enabled=false;run.Phase.Value=RunPhase.Combat;
        }
    }
}
