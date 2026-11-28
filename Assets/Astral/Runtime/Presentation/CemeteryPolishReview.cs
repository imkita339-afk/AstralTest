#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace Astral
{
    // Passive evidence collector. Does not start/stop sessions, alter AI, camera, health or
    // game speed. Integrator can attach it to BOTH real host/client launched for the shared review.
    public sealed class CemeteryPolishReview : MonoBehaviour
    {
        string output;StreamWriter csv,swarmCsv;float nextSample,nextFrame;int frame;bool capture;
        float until;
        static readonly CultureInfo Invariant=CultureInfo.InvariantCulture;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Initialize()
        {
            string[] args=Environment.GetCommandLineArgs();int at=Array.IndexOf(args,"-astral-enemy-polish-review");
            if(at<0 || at+1>=args.Length) return;
            var probe=new GameObject("Opt-in cemetery gameplay evidence").AddComponent<CemeteryPolishReview>();
            probe.output=args[at+1];probe.capture=Array.IndexOf(args,"-astral-enemy-polish-frames")>=0;
            probe.until=Time.realtimeSinceStartup+180;Directory.CreateDirectory(probe.output);
            if(probe.capture) Directory.CreateDirectory(Path.Combine(probe.output,"frames"));
            probe.csv=new StreamWriter(Path.Combine(probe.output,"enemy-state.csv"),false,Encoding.UTF8);
            probe.swarmCsv=new StreamWriter(Path.Combine(probe.output,"enemy-continuation-state.csv"),false,Encoding.UTF8);
            probe.swarmCsv.WriteLine("frame,time,serverTime,server,netid,health,bodyPhase,bodySequence,bodyAt,bodyEndsAt,bodySampleAt,centralController,clot0phase,clot0sequence,clot0x,clot0y,clot0z,clot0at,clot0duration,clot0targetX,clot0targetY,clot0targetZ,clot1phase,clot1sequence,clot1x,clot1y,clot1z,clot1at,clot1duration,clot1targetX,clot1targetY,clot1targetZ,clot2phase,clot2sequence,clot2x,clot2y,clot2z,clot2at,clot2duration,clot2targetX,clot2targetY,clot2targetZ,cubeQuarterTurns,cubePlateCount,starParticles");
            probe.csv.WriteLine("frame,time,server,netid,archetype,x,y,z,clearance,phase,phaseAt,flightX,flightY,flightZ,laserSeq,laserActive,shotX,shotY,shotZ,shotAt,sampleAt,shotHit,shotPlayerHit,victim,visualX,visualY,visualZ,slimeVertices,slimeTriangles,slimeLOD,meshBuilds,buildMs,activeSlimes,buildsThisFrame,cubeCells,cubeClosure");
            string info="Observer only; actual running gameplay, no synthetic pose override.\nColorSpace="+QualitySettings.activeColorSpace+"\nGPU="+SystemInfo.graphicsDeviceName+"\nAPI="+SystemInfo.graphicsDeviceType+"\nUnity="+Application.unityVersion+"\n";
            foreach(string name in CemeteryPolishPresence.Names)
            {
                var mat=Resources.Load<Material>("CemeteryPolish/"+name);
                info+=name+"="+(mat && mat.shader ? mat.shader.name+" supported="+mat.shader.isSupported : "MISSING")+"\n";
            }
            File.WriteAllText(Path.Combine(probe.output,"environment.txt"),info);
        }
        static string F(float x) => x.ToString("R",Invariant);
        static string D(double x) => x.ToString("R",Invariant);
        static string V(Vector3 v) => F(v.x)+","+F(v.y)+","+F(v.z);
        static string Clot(SlimeClotState c) => c.Phase+","+c.Sequence+","+V(c.Position)+","+D(c.At)+","+F(c.Duration)+","+V(c.Point);
        void LateUpdate()
        {
            if(csv==null) return;
            if(Time.realtimeSinceStartup>until) {csv.Flush();csv.Close();csv=null;swarmCsv.Flush();swarmCsv.Close();swarmCsv=null;enabled=false;return;}
            if(Time.unscaledTime<nextSample) return;nextSample=Time.unscaledTime+.1f;
            foreach(var enemy in FindObjectsByType<AstralEnemy>(FindObjectsSortMode.None))
            {
                if(!enemy.IsSpawned || enemy.Spec.Archetype<Core.EnemyArchetype.FlyingStar || enemy.Spec.Archetype>Core.EnemyArchetype.StarSlime) continue;
                var visual=enemy.GetComponent<CemeteryEnemyVisual>();var slime=visual ? visual.Slime : null;var cube=visual ? visual.Cube : null;
                var laser=enemy.GetComponentInChildren<CemeteryLaserVisual>();var shot=enemy.CemeteryLaser.Value;var attack=enemy.Attack.Value;
                var swarm=enemy.SlimeSwarm.Value;
                swarmCsv.WriteLine(Time.frameCount+","+F(Time.unscaledTime)+","+D(enemy.NetworkManager.ServerTime.Time)+","+enemy.IsServer+","+enemy.NetworkObjectId+","+F(enemy.Health.Value)+","+swarm.Phase+","+swarm.Sequence+","+D(swarm.At)+","+D(swarm.EndsAt)+","+D(swarm.SampleAt)+","+enemy.GetComponent<CharacterController>().enabled+","+Clot(swarm.A)+","+Clot(swarm.B)+","+Clot(swarm.C)+","+(cube ? cube.CompletedRolls : 0)+","+(cube ? cube.SegmentCount : 0)+","+(visual && visual.Star ? visual.Star.ParticleCount : 0));
                float clearance=SectorWorld.Instance ? enemy.transform.position.y-SectorWorld.Instance.HeightAt(enemy.transform.position) : 0;
                csv.WriteLine(Time.frameCount+","+F(Time.unscaledTime)+","+enemy.IsServer+","+enemy.NetworkObjectId+","+enemy.Spec.Id+","+V(enemy.transform.position)+","+F(clearance)+","+attack.Phase+","+D(attack.At)+","+V(enemy.FlightDestination)+","+shot.Sequence+","+shot.Active+","+V(shot.Position)+","+D(shot.FiredAt)+","+D(shot.SampleAt)+","+shot.Hit+","+shot.HitPlayer+","+shot.Victim+","+V(laser && laser.Visible ? laser.HeadPosition : Vector3.zero)+","+(slime ? slime.SurfaceVertices : 0)+","+(slime ? slime.SurfaceTriangles : 0)+","+(slime ? slime.Quality : -1)+","+(slime ? slime.MeshBuilds : 0)+","+F(slime ? slime.LastBuildMilliseconds : 0)+","+CohesiveSlimeVisual.ActiveCount+","+CohesiveSlimeVisual.BuildsThisFrame+","+(cube ? cube.SegmentCount : 0)+","+F(cube ? cube.Closure : 0));
            }
            csv.Flush();
            swarmCsv.Flush();
            if(capture && Time.unscaledTime>=nextFrame) {nextFrame=Time.unscaledTime+.1f;ScreenCapture.CaptureScreenshot(Path.Combine(output,"frames","frame-"+(frame++).ToString("D5")+".png"));}
        }
        void OnDestroy() {if(csv!=null) {csv.Flush();csv.Close();csv=null;}if(swarmCsv!=null) {swarmCsv.Flush();swarmCsv.Close();swarmCsv=null;}}
    }
}
#endif
