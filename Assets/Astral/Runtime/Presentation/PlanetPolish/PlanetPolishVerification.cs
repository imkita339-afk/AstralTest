#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    // Explicit development-player scenario. Uses the real planet graph, server tick,
    // physics, RPCs and terrain. No component is created during an ordinary game.
    [DefaultExecutionOrder(1500)]
    internal sealed class PlanetPolishVerification : MonoBehaviour
    {
        const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
        const BindingFlags Fields=BindingFlags.Instance|BindingFlags.Public;
        readonly Stack<IEnumerator> work=new Stack<IEnumerator>();
        string output,role,runId,stage="setup";
        bool running,peer,paired,drive,restore,originalReduced,finishing;
        double deadline;
        int checks,peerFlights,peerMoonFrames,finishCode;
        PlanetReviewMailbox mailbox;
        AstralSession session;
        AstralPlayer player;
        RunDirector run;
        AstralEnemy target,moving;
        Vector3 moveVelocity,origin;
        VisualFrameRecorder recorder;
        StreamWriter trace;
        bool rose,fell;
        float peak,maxHostPoseError;

        [Serializable] sealed class Stage
        {
            public string Run,Name;
            public bool Reduced;
            public Vector3 Camera;
            public Quaternion Rotation;
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Initialize()
        {
            var args=Environment.GetCommandLineArgs();int at=Array.IndexOf(args,"-astral-planets-polish-review");
            if(at<0 || at+1>=args.Length) return;
            var review=new GameObject("Planets polish / real authority review").AddComponent<PlanetPolishVerification>();
            review.output=args[at+1];review.peer=args.Contains("-astral-planets-polish-peer");review.paired=args.Contains("-astral-planets-polish-paired");
            review.role=review.peer ? "peer" : "host";Directory.CreateDirectory(review.output);
            review.mailbox=new PlanetReviewMailbox(review.output);
            review.deadline=Time.realtimeSinceStartupAsDouble+300;review.work.Push(review.Exercise());review.running=true;
        }
        void Update()
        {
            if(!running) return;
            try
            {
                mailbox.Pump(Time.realtimeSinceStartupAsDouble);
                if(finishing) { if(!mailbox.HasPendingWrites) QuitResult(finishCode);return; }
                if(Time.realtimeSinceStartupAsDouble>deadline) throw new Exception("Planet polish review timeout");
                if(work.Count==0) { Finish(0);return; }
                var job=work.Peek();if(!job.MoveNext()) work.Pop();else if(job.Current is IEnumerator nested) work.Push(nested);
                if(drive && player)
                {
                    if(moving && moving.IsSpawned)
                        Position(moving.gameObject,SectorWorld.Instance.SurfacePoint(moving.transform.position+moveVelocity*Time.deltaTime,.02f));
                    Call(player,"TickPlanets");
                }
            }
            catch(Exception e)
            {
                File.AppendAllText(Path.Combine(output,role+".txt"),"FAIL "+e+"\n");Debug.LogException(e);
                if(finishing) QuitResult(1);else Finish(1);
            }
        }
        void LateUpdate()
        {
            if(!running || finishing || trace==null || !player) return;
            var effects=player.GetComponentsInChildren<AstralPlanetEffect>().Where(e=>e.IsEarthFlight).ToArray();
            if(peer && player.GetComponentInChildren<MoonSurfaceLight>()) peerMoonFrames++;
            var missiles=peer ? null : Missiles;
            bool wrote=false;
            if(missiles!=null) foreach(object missile in missiles)
            {
                int token=Field<int>(missile,"Token");var p=Field<Vector3>(missile,"Position");var v=Field<Vector3>(missile,"Velocity");
                var effect=effects.FirstOrDefault(e=>e.Token==token);
                rose|=v.y>1;fell|=v.y< -1;peak=Mathf.Max(peak,p.y-origin.y);
                if(effect) maxHostPoseError=Mathf.Max(maxHostPoseError,Vector3.Distance(p,effect.RenderedPosition));
                Row(token,p,v,effect);wrote=true;
            }
            if(peer) foreach(var effect in effects)
            {
                if(effect.RenderedVelocity.y>1) rose=true;if(effect.RenderedVelocity.y< -1) fell=true;
                peerFlights++;Row(effect.Token,null,null,effect);wrote=true;
            }
            if(!wrote) Row(-1,null,null,null);
        }
        void Row(int token,Vector3? position,Vector3? velocity,AstralPlanetEffect effect)
        {
            var moon=player.GetComponentInChildren<MoonSurfaceLight>();
            var cells=new List<string>{F(session.Manager.ServerTime.Time),Time.frameCount.ToString(),stage.Replace(',',' '),token.ToString()};
            Add(cells,position);Add(cells,velocity);Add(cells,effect ? effect.RenderedPosition : (Vector3?)null);Add(cells,effect ? effect.RenderedVelocity : (Vector3?)null);
            Add(cells,target && target.IsSpawned ? (target.HasDistributedBody ? target.ClosestDamageCenter(player.transform.position) : target.CombatCenter) : (Vector3?)null);cells.Add(target && target.IsSpawned ? F(target.Health.Value) : "");
            Add(cells,moon ? moon.Spot.transform.position : (Vector3?)null);cells.Add(moon ? F(moon.Spot.intensity) : "");trace.WriteLine(string.Join(",",cells));
        }
        static string F(double value) => value.ToString("0.000000",CultureInfo.InvariantCulture);
        static void Add(List<string> cells,Vector3? value)
        { if(value.HasValue) { cells.Add(F(value.Value.x));cells.Add(F(value.Value.y));cells.Add(F(value.Value.z)); } else cells.AddRange(new[]{"","",""}); }
        static T Field<T>(object obj,string name) => (T)obj.GetType().GetField(name,Fields).GetValue(obj);
        static object Call(object obj,string method,params object[] args) => obj.GetType().GetMethod(method,Hidden).Invoke(obj,args);
        static void Set(object obj,string field,object value) => obj.GetType().GetField(field,Hidden).SetValue(obj,value);
        IList Missiles => (IList)typeof(AstralPlayer).GetField("earthMissiles",Hidden).GetValue(player);
        void Check(bool value,string label)
        { if(!value) throw new Exception(label);checks++;File.AppendAllText(Path.Combine(output,role+".txt"),"PASS "+label+"\n"); }
        static IEnumerator Wait(float seconds)
        { float until=Time.time+seconds;while(Time.time<until) yield return null; }
        static IEnumerator Until(Func<bool> ready,float seconds=25)
        { double until=Time.realtimeSinceStartupAsDouble+seconds;while(!ready()) { if(Time.realtimeSinceStartupAsDouble>until) throw new Exception("Condition timed out");yield return null; } }
        static void Position(GameObject go,Vector3 point)
        { var cc=go.GetComponent<CharacterController>();bool enabled=cc && cc.enabled;if(enabled) cc.enabled=false;go.transform.position=point;if(enabled) cc.enabled=true;Physics.SyncTransforms(); }
        void Finish(int code)
        {
            finishing=true;finishCode=code;drive=false;if(recorder) recorder.Stop();trace?.Dispose();trace=null;Restore();
            try
            {
                if(!string.IsNullOrEmpty(runId))
                {
                    if(code!=0) Publish(role+"-failed.txt",runId);
                    else if(!peer) Publish("complete.txt",runId);
                }
            }
            catch(Exception e)
            { File.AppendAllText(Path.Combine(output,role+".txt"),"FAIL mailbox finalization: "+e+"\n");Debug.LogException(e);QuitResult(1); }
        }
        void QuitResult(int code)
        { running=false;File.AppendAllText(Path.Combine(output,role+".txt"),"RESULT "+code+" / "+checks+" checks\n");Application.Quit(code); }
        void Publish(string name,string text) => mailbox.Publish(name,text,Time.realtimeSinceStartupAsDouble);
        bool HasSignal(string name)
        {
            string other=peer ? "host" : "peer";
            if(mailbox.TryRead(other+"-failed.txt",Time.realtimeSinceStartupAsDouble,out string failure) && failure==runId)
                throw new InvalidOperationException("Other planet review process aborted; inspect "+other+".txt before interpreting ability checks.");
            return mailbox.TryRead(name,Time.realtimeSinceStartupAsDouble,out string value) && value==runId;
        }
        void Restore()
        { if(!restore) return;restore=false;if(session) session.SetReducedEffects(originalReduced); }
        void OnDestroy() { if(recorder) recorder.Stop();trace?.Dispose();trace=null;Restore(); }
        void SetStage(string name)
        {
            stage=name;var camera=Camera.main;
            Publish("stage.json",JsonUtility.ToJson(new Stage{Run=runId,Name=stage,Reduced=session.ReducedEffects,Camera=camera.transform.position,Rotation=camera.transform.rotation}));
        }
        void Fixture(string planet)
        {
            moving=null;player.ResetPlanetEffects();player.Inventory.Clear();
            if(planet!=null)
            {
                player.Inventory.Add(new InventoryItem(1,session.Catalog.Star(planet).Spec,new Cell(-1,-1)){OnField=true,X=0,Y=0});
                string[] stars=planet=="earth" ? new[]{"anchor","lumen","pulse","shell"} : planet=="mars" ? new[]{"anchor","anchor","pulse"} : new[]{"lumen","pulse"};
                var directions=new[]{Vector2.right,Vector2.left,Vector2.up,Vector2.down};
                for(int i=0;i<stars.Length;i++)
                {
                    var star=new InventoryItem(i+2,session.Catalog.Star(stars[i]).Spec,new Cell(-1,-1)){OnField=true};
                    var point=directions[i]*(player.Inventory[0].Radius+star.Radius);
                    star.X=point.x;star.Y=point.y;player.Inventory.Add(star);
                }
            }
            Set(player,"nextItemId",100);Call(player,"PublishBoard");Call(player,"TickPlanets");
            if(planet!=null) Check(player.Build.ActivePlanets.Contains(1),planet+" fixture is activated by the actual touching-star graph");
        }
        void Ready()
        {
            // Skip only the initial waiting cycle in this explicit fixture. Launch, trajectory,
            // damage and subsequent cooldown run exclusively through the shipped TickPlanets.
            var cycles=(IDictionary)typeof(AstralPlayer).GetField("planetCycles",Hidden).GetValue(player);
            foreach(object cycle in cycles.Values) cycle.GetType().GetField("ReadyAt").SetValue(cycle,Time.time);
            Call(player,"TickPlanets");
        }
        AstralEnemy Target(Vector3 point)
        {
            RemoveTargets();var go=Instantiate(session.EnemyPrefab,SectorWorld.Instance.SurfacePoint(point,.02f),Quaternion.identity);
            target=go.GetComponent<AstralEnemy>();target.RoleIndex=0;target.HomeZoneIndex=0;target.NetworkObject.Spawn();target.TrainingTarget.Value=true;target.Health.Value=1000;target.enabled=false;return target;
        }
        void RemoveTargets()
        { moving=null;foreach(var enemy in FindObjectsByType<AstralEnemy>(FindObjectsSortMode.None)) if(enemy.IsSpawned) enemy.NetworkObject.Despawn();target=null; }
        void FrameCamera()
        {
            var camera=Camera.main;camera.transform.position=origin+new Vector3(0,7,-7);
            camera.transform.LookAt(origin+Vector3.forward*3+Vector3.up*1.8f);
        }
        IEnumerator Exercise()
        {
            Debug.developerConsoleVisible=false;while(!UnityEngine.Rendering.SplashScreen.isFinished) yield return null;
            Screen.SetResolution(1440,900,FullScreenMode.Windowed);yield return Wait(.25f);
            session=AstralSession.Instance;originalReduced=session.ReducedEffects;restore=true;int attempts=session.Attempts;
            session.Port=7876;session.RequestedSeed=71334;session.ForcedBiome=0;session.SetReducedEffects(false);
            if(peer)
            {
                string payload=null;yield return Until(()=>mailbox.TryRead("endpoint.txt",Time.realtimeSinceStartupAsDouble,out payload));
                var endpoint=payload.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries);
                if(endpoint.Length!=2 || !Guid.TryParseExact(endpoint[0],"N",out _)) throw new InvalidDataException("Incomplete or malformed review endpoint payload.");
                runId=endpoint[0];session.Address=endpoint[1];
            }
            else runId=Guid.NewGuid().ToString("N");
            session.StartSession(!peer);PlayerPrefs.SetInt("Astral.Attempts",attempts);
            yield return Until(()=>AstralPlayer.Local && RunDirector.Instance && RunDirector.Instance.IsSpawned);
            if(!peer) Publish("endpoint.txt",runId+"\n127.0.0.1:"+session.Port);
            foreach(var p in RunDirector.Players) p.enabled=false;
            run=RunDirector.Instance;run.enabled=false;player=AstralPlayer.Local;
            var hud=session.GetComponent<AstralHUD>();if(hud) hud.enabled=false;
            var orbit=Camera.main.GetComponent<OrbitCamera>();if(orbit) orbit.enabled=false;
            trace=new StreamWriter(Path.Combine(output,role+"-state.csv"));
            trace.WriteLine("server_seconds,frame,stage,token,server_x,server_y,server_z,server_vx,server_vy,server_vz,visual_x,visual_y,visual_z,visual_vx,visual_vy,visual_vz,target_x,target_y,target_z,target_hp,light_x,light_y,light_z,light_intensity");
            if(peer) { yield return Peer();yield break; }
            if(paired) yield return Until(()=>HasSignal("peer-ready.txt") && RunDirector.Players.Length==2,40);
            foreach(var p in RunDirector.Players) p.enabled=false;
            run.Phase.Value=RunPhase.Sanctuary;RemoveTargets();drive=true;
            origin=SectorWorld.Instance.SurfacePoint(SectorWorld.Instance.Position(0),.1f);Position(player.gameObject,origin);FrameCamera();
            foreach(bool reduced in new[]{false,true})
            {
                session.SetReducedEffects(reduced);string suffix=reduced ? "reduced" : "full";
                recorder=VisualFrameRecorder.Begin(Path.Combine(output,"host-sequence-"+suffix),20,()=>stage);
                yield return Earth(suffix);yield return Moon(suffix);yield return DistributedBodies(suffix);
                SetStage("end / "+suffix);yield return Wait(.35f);recorder.Stop();yield return Wait(.25f);Destroy(recorder.gameObject);recorder=null;
            }
            yield return ReceiverProbes();Fixture(null);RemoveTargets();
            SetStage("complete");
            if(paired)
            {
                Publish("complete.txt",runId);
                yield return Until(()=>HasSignal("peer-done.txt"));
            }
        }
        IEnumerator Earth(string suffix)
        {
            Position(player.gameObject,origin);FrameCamera();Target(origin+Vector3.forward*7);Fixture("earth");
            rose=fell=false;peak=maxHostPoseError=0;float hp=target.Health.Value;
            SetStage("Earth / stationary prepare / "+suffix);yield return Wait(.25f);Ready();
            Check(Missiles.Count==1,"Earth is launched by the real server cycle");
            float damage=(player.Stats[AttributeKind.Gravis]+player.Stats[AttributeKind.Lux]+player.Stats[AttributeKind.Reson]+player.Stats[AttributeKind.Totum])/2.3f;
            SetStage("Earth / stationary ascent-apex-descent / "+suffix);yield return Until(()=>Missiles.Count==0,1.8f);
            Check(rose && fell && peak>3.4f,"server missile truly rises, passes its apex and descends");
            Check(Mathf.Abs(hp-target.Health.Value-damage)<.02f,"Earth applies exactly one unchanged Radiant damage event at swept contact");
            Check(maxHostPoseError<.02f,"host visible missile coincides with authoritative position every sampled frame");
            hp=target.Health.Value;SetStage("Earth / stationary contact-fade / "+suffix);yield return Wait(.4f);
            Check(Mathf.Approximately(hp,target.Health.Value),"resolved Earth missile cannot hit again");

            Fixture("earth");Position(target.gameObject,SectorWorld.Instance.SurfacePoint(origin+Vector3.forward*7,.02f));
            hp=target.Health.Value;moving=target;moveVelocity=new Vector3(1.6f,0,.5f);SetStage("Earth / moving target / "+suffix);Ready();
            yield return Until(()=>Missiles.Count==0,1.8f);moving=null;
            Check(target.Health.Value<hp,"descending server flight actually intersects a moving target");yield return Wait(.4f);

            Position(target.gameObject,SectorWorld.Instance.SurfacePoint(origin+Vector3.forward*7,.02f));Fixture("earth");hp=target.Health.Value;
            SetStage("Earth / overhead obstacle / "+suffix);Ready();var missile=Missiles[0];
            var state=PlanetFlightMath.State(Field<Vector3>(missile,"Position"),Field<Vector3>(missile,"Velocity"));
            var blocked=EarthBallistics.Step(state,Field<float>(missile,"Gravity"),.25f);
            var obstacle=GameObject.CreatePrimitive(PrimitiveType.Cube);obstacle.name="Review / real ballistic obstacle";
            obstacle.transform.position=PlanetFlightMath.U(blocked.Position);obstacle.transform.localScale=new Vector3(2,.5f,1.2f);Physics.SyncTransforms();
            Check(!Physics.Linecast(player.transform.position+Vector3.up,target.CombatCenter,~(1<<2),QueryTriggerInteraction.Ignore),"overhead obstacle leaves the old direct target line unobstructed");
            yield return Until(()=>Missiles.Count==0,1.5f);Check(target.Health.Value==hp,"real swept arc is blocked by geometry above the direct target line");
            yield return Wait(.35f);Destroy(obstacle);yield return null;

            Fixture("earth");SetStage("Earth / dead target cancellation / "+suffix);Ready();yield return Wait(.18f);
            target.TakeDamage(2000);yield return Until(()=>Missiles.Count==0,.5f);
            Check(!target || !target.IsSpawned,"dead target cancels flight without a delayed second hit");yield return Wait(.3f);
            Target(origin+Vector3.forward*7);Fixture("earth");hp=target.Health.Value;Ready();yield return Wait(.16f);
            player.Inventory.RemoveAll(item=>item.InstanceId==1);Call(player,"PublishBoard");yield return Wait(1);
            Check(Missiles.Count==0 && target.Health.Value==hp && !player.GetComponentsInChildren<AstralPlanetEffect>().Any(e=>e.IsEarthFlight),"removing Earth cancels server flight and its client visual");

            Fixture("earth");Ready();yield return Wait(.16f);int revision=run.Floor.Value.Revision;
            var floor=run.Floor.Value;floor.Revision++;run.Floor.Value=floor;yield return Wait(.15f);
            Check(Missiles.Count==0 && target.Health.Value==hp && !player.GetComponentsInChildren<AstralPlanetEffect>().Any(e=>e.IsEarthFlight),"floor revision cancels the airborne server missile and its visual");
            Check(run.Floor.Value.Revision==revision+1,"floor test used a real replicated revision");
            Fixture(null);RemoveTargets();yield return Wait(.25f);
        }
        IEnumerator Moon(string suffix)
        {
            Position(player.gameObject,origin);FrameCamera();Target(origin+Vector3.forward*4);Fixture("moon");
            SetStage("Moon / real activation / "+suffix);Ready();yield return Wait(.12f);
            var light=player.GetComponentInChildren<MoonSurfaceLight>();
            Check(light && light.Spot && light.Spot.type==LightType.Spot && light.Spot.renderMode==LightRenderMode.ForcePixel,"Moon creates a real per-pixel Spot light");
            Check(light.Radius==4 && light.Duration==2 && light.Spot.cookie && light.Spot.color==Color.white,"Moon preserves radius/duration and uses a soft white cookie");
            Check(Mathf.Abs(target.MoveSpeedFactor-.85f)<.001f,"Moon keeps its actual sourced fifteen-percent slow");
            Vector3 activated=light.ActivationPoint,source=light.Spot.transform.position;
            SetStage("Moon / player leaves fixed light / "+suffix);
            var particles=light.GetComponentInChildren<ParticleSystem>();
            var before=new ParticleSystem.Particle[particles.main.maxParticles];int beforeCount=particles.GetParticles(before);
            var tracked=new Dictionary<uint,ParticleSystem.Particle>();
            for(int i=0;i<beforeCount;i++)
            {
                var p=before[i];
                // Exclude births awaiting their first surface-conforming LateUpdate.
                if(p.startLifetime-p.remainingLifetime>=.10f && p.GetCurrentColor(particles).a>0) tracked[p.randomSeed]=p;
            }
            float sampleAt=Time.time;bool sampled=false,motionValid=false;
            float until=Time.time+1.35f;while(Time.time<until)
            {
                Position(player.gameObject,player.transform.position+Vector3.right*2.5f*Time.deltaTime);yield return null;
                CheckFixed(light,activated,source);
                if(!sampled && Time.time-sampleAt>=.22f)
                { motionValid=MeasureMoonMotes(particles,tracked,suffix);sampled=true; }
            }
            Check(Vector3.Distance(player.transform.position,origin)>3,"hero actually moved while Moon stayed anchored");
            Check(sampled && motionValid,"visible Moon particles rise slowly and remain white (same-seed measured world displacement)");
            SetStage("Moon / fade and mechanical expiry / "+suffix);yield return Wait(.65f);
            Check(!player.GetComponentInChildren<MoonSurfaceLight>() && Mathf.Abs(target.MoveSpeedFactor-1)<.001f,"Moon light and sourced slow end on the preserved two-second lifecycle");
            Fixture(null);RemoveTargets();Position(player.gameObject,origin);yield return Wait(.2f);
        }
        bool MeasureMoonMotes(ParticleSystem particles,Dictionary<uint,ParticleSystem.Particle> before,string suffix)
        {
            if(!particles) return false;
            var after=new ParticleSystem.Particle[particles.main.maxParticles];int count=particles.GetParticles(after);
            bool white=true,slow=true;int visible=0,matched=0;bool reduced=session.ReducedEffects;
            float minimum=reduced ? .08f : .18f,maximum=reduced ? .12f : .30f;
            string path=Path.Combine(output,"moon-particle-motion.csv");
            if(!File.Exists(path)) File.WriteAllText(path,"mode,seed,start_x,start_y,start_z,end_x,end_y,end_z,simulation_seconds,measured_vy,base_vy,total_vy,r,g,b,a\n");
            var rows=new List<string>();
            for(int i=0;i<count;i++)
            {
                var p=after[i];var color=p.GetCurrentColor(particles);if(color.a==0) continue;
                visible++;white&=color.r>=250 && color.r==color.g && color.g==color.b;
                if(!before.TryGetValue(p.randomSeed,out var first)) continue;
                // Lifetime advances in simulation time. Pair identical particles,
                // not slots (which the native ParticleSystem may reorder).
                float dt=first.remainingLifetime-p.remainingLifetime;
                float vy=dt>0 ? (p.position.y-first.position.y)/dt : float.NaN;
                matched++;slow&=dt>0 && vy>=minimum-.015f && vy<=maximum+.015f;
                var cells=new List<string>{suffix,p.randomSeed.ToString()};Add(cells,first.position);Add(cells,p.position);
                cells.AddRange(new[]{F(dt),F(vy),F(p.velocity.y),F(p.totalVelocity.y),color.r.ToString(),color.g.ToString(),color.b.ToString(),color.a.ToString()});
                rows.Add(string.Join(",",cells));
            }
            File.AppendAllLines(path,rows);
            File.AppendAllText(Path.Combine(output,role+".txt"),"MEASURE Moon "+suffix+": visible="+visible+", matched="+matched+", white="+white+", slow="+slow+"; world positions in moon-particle-motion.csv\n");
            return visible>0 && matched>0 && white && slow;
        }
        static void CheckFixed(MoonSurfaceLight light,Vector3 point,Vector3 source)
        {
            if(!light || Vector3.Distance(light.ActivationPoint,point)>.001f || Vector3.Distance(light.Spot.transform.position,source)>.001f)
                throw new Exception("Moon moved with the hero");
        }
        static object BodyCall(string method,params object[] args)
            => typeof(AstralPlayer).GetMethod(method,BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,args);
        void ArrangeClots(Vector3 anchor,bool overlapping)
        {
            var swarm=target.SlimeSwarm.Value;swarm.Phase=SlimeBodyPhase.Dispersed;
            var offsets=overlapping ? new[]{new Vector3(-.7f,0,.5f),new Vector3(.7f,0,.5f),new Vector3(0,0,-.7f)} : new[]{Vector3.right*2.5f,Vector3.left*2.5f,Vector3.forward*2.5f};
            for(int i=0;i<AstralEnemy.SlimeClotCount;i++)
            {
                var clot=swarm.Clot(i);clot.Position=SectorWorld.Instance.SurfacePoint(anchor+offsets[i]);
                clot.Origin=clot.Point=clot.Position;clot.Phase=SlimeClotPhase.Resting;swarm.Set(i,clot);
            }
            swarm.SampleAt=session.Manager.ServerTime.Time;target.SlimeSwarm.Value=swarm;Physics.SyncTransforms();
        }
        IEnumerator MarsPulse()
        {
            Call(player,"QueueMars");var casts=(IList)typeof(AstralPlayer).GetField("pendingMars",Hidden).GetValue(player);
            Check(casts.Count==1,"Mars fixture queues the original delayed cast on the actual floor");
            yield return Until(()=>{ Call(player,"TickMars");return casts.Count==0; },session.Catalog.Star("mars").Spec.Planet.Delay+1);
        }
        IEnumerator DistributedBodies(string suffix)
        {
            // Actual nonlethal damage creates the swarm and child colliders. Then
            // a labelled frozen body layout isolates planet hit regions from AI.
            Fixture(null);RemoveTargets();Position(player.gameObject,origin);FrameCamera();
            int role=Array.FindIndex(session.Catalog.Enemies,e=>e && e.Archetype==EnemyArchetype.StarSlime);
            Check(role>=0,"catalog supplies the real slime archetype");Vector3 anchor=SectorWorld.Instance.SurfacePoint(origin+Vector3.forward*6);
            var go=Instantiate(session.EnemyPrefab,anchor,Quaternion.identity);target=go.GetComponent<AstralEnemy>();target.RoleIndex=role;target.HomeZoneIndex=0;
            target.NetworkObject.Spawn();target.TrainingTarget.Value=false;target.Health.Value=1000;target.TakeDamage(1);target.TrainingTarget.Value=true;
            Check(target.HasDistributedBody,"nonlethal real damage activates distributed slime bodies");ArrangeClots(anchor,false);yield return Wait(.2f);
            SetStage("Split slime / frozen real hurt regions / "+suffix);
            var empty=(AstralEnemy[])Call(player,"PlanetEnemiesInArea",anchor,.2f);
            Check(!empty.Contains(target),"planet area excludes the empty logical slime center");
            Vector3 body=target.DamageCenter(0);
            Check(((AstralEnemy[])Call(player,"PlanetEnemiesInArea",SectorWorld.Instance.SurfacePoint(body),.2f)).Contains(target),"planet area includes an actual clot");
            Check(!Physics.OverlapSphere(target.CombatCenter,.15f,1<<2,QueryTriggerInteraction.Ignore).Any(c=>c.GetComponentInParent<AstralEnemy>()==target),"empty center has no slime physics body");

            Fixture("moon");Ready();yield return Wait(.15f);var moon=player.GetComponentInChildren<MoonSurfaceLight>();
            Check(moon && Enumerable.Range(0,AstralEnemy.SlimeClotCount).Any(i=>Vector3.Distance(SectorWorld.Instance.SurfacePoint(target.DamageCenter(i)),moon.ActivationPoint)<.02f),"Moon activates at a visible real clot instead of the empty root");
            yield return Wait(2);Fixture("mars");Position(player.gameObject,SectorWorld.Instance.SurfacePoint(anchor,.1f));
            float hp=target.Health.Value;SetStage("Split slime / Mars empty-center miss / "+suffix);yield return MarsPulse();
            Check(target.Health.Value==hp,"Mars cannot damage a split slime through its empty center");
            ArrangeClots(anchor,true);hp=target.Health.Value;var spec=session.Catalog.Star("mars").Spec.Planet;
            float marsDamage=spec.Damage*(1+player.Stats[AttributeKind.Gravis]*StarProgression.DamagePerPoint);
            SetStage("Split slime / Mars overlapping bodies one hit / "+suffix);yield return MarsPulse();
            Check(Mathf.Abs(hp-target.Health.Value-marsDamage)<.02f,"Mars strikes one logical enemy once even when all three bodies overlap the area");

            ArrangeClots(anchor,false);Position(player.gameObject,origin);Fixture("earth");Ready();Check(Missiles.Count==1,"Earth selects a real split target");var missile=Missiles[0];
            Vector3 aimed=Field<Vector3>(missile,"PreviousTarget");
            Check(Enumerable.Range(0,AstralEnemy.SlimeClotCount).Any(i=>Vector3.Distance(aimed,target.DamageCenter(i))<.001f),"Earth launch aim is a real clot center");
            int previousBody=Field<int>(missile,"TargetBody");missile.GetType().GetField("TargetBody").SetValue(missile,(previousBody+1)%AstralEnemy.SlimeClotCount);
            missile.GetType().GetField("PreviousTarget").SetValue(missile,target.DamageCenter((previousBody+1)%AstralEnemy.SlimeClotCount));
            object[] prepare={missile,Vector3.zero};var nextAim=(Vector3)BodyCall("PrepareEarthBodies",prepare);
            Check(Vector3.Distance(nextAim,(Vector3)prepare[1])<.001f,"aim identity switch resets its velocity history instead of bridging two clots");
            Vector3 hole=target.CombatCenter;object[] sweep={missile,hole-Vector3.right*.1f,hole+Vector3.right*.1f,0f,1f,0f,Vector3.zero};
            Check(!(bool)BodyCall("TryEarthDistributedContact",sweep),"Earth CCD ignores the empty space between stationary clots");
            var previous=Field<Vector3[]>(missile,"PreviousBodies");var current=Field<Vector3[]>(missile,"CurrentBodies");
            previous[0]=hole+Vector3.left*2;current[0]=hole+Vector3.right*2;
            Check((bool)BodyCall("TryEarthDistributedContact",sweep),"relative CCD still catches one same-identity clot crossing between samples");
            // Discard the controlled history fixture before the real flight.
            Fixture("earth");hp=target.Health.Value;SetStage("Split slime / actual Earth ascent descent contact / "+suffix);Ready();
            yield return Until(()=>Missiles.Count==0,1.8f);
            float earthDamage=(player.Stats[AttributeKind.Gravis]+player.Stats[AttributeKind.Lux]+player.Stats[AttributeKind.Reson]+player.Stats[AttributeKind.Totum])/2.3f;
            Check(Mathf.Abs(hp-target.Health.Value-earthDamage)<.02f,"actual ballistic Earth deals one unchanged hit to the real split body");
            yield return Wait(.4f);Fixture(null);RemoveTargets();Position(player.gameObject,origin);
        }
        IEnumerator Peer()
        {
            yield return Until(()=>RunDirector.Players.Any(p=>!p.IsOwner));player=RunDirector.Players.First(p=>!p.IsOwner);
            Publish("peer-ready.txt",runId);
            recorder=VisualFrameRecorder.Begin(Path.Combine(output,"peer-sequence"),20,()=>stage);string previous=null;
            while(!HasSignal("complete.txt"))
            {
                if(mailbox.TryRead("stage.json",Time.realtimeSinceStartupAsDouble,out string json))
                {
                    if(json!=previous)
                    {
                        var state=JsonUtility.FromJson<Stage>(json);if(state.Run==runId)
                        {
                            previous=json;stage=state.Name;session.SetReducedEffects(state.Reduced);Camera.main.transform.SetPositionAndRotation(state.Camera,state.Rotation);
                        }
                    }
                }
                target=FindObjectsByType<AstralEnemy>(FindObjectsSortMode.None).FirstOrDefault(e=>e.IsSpawned && e.TrainingTarget.Value);
                yield return null;
            }
            Check(peerFlights>10 && rose && fell,"NGO peer reconstructs real Earth ascent and descent from server states");
            Check(peerMoonFrames>10,"NGO peer receives the fixed Moon light and its finite lifecycle");
            Check(!player.GetComponentsInChildren<AstralPlanetEffect>().Any(e=>e.IsEarthFlight),"NGO peer receives the final cancellation/resolve");
            recorder.Stop();yield return Wait(.25f);Destroy(recorder.gameObject);recorder=null;
            Publish("peer-done.txt",runId);
        }
        IEnumerator ReceiverProbes()
        {
            // Held presentation age isolates a receiver test from the separate real ability
            // sequence. It still lights the actual generated terrain and shipped shader.
            drive=false;Fixture(null);RemoveTargets();session.SetReducedEffects(true);
            for(int biome=0;biome<3;biome++)
            {
                var floor=run.Floor.Value;floor.Biome=(BiomeId)biome;floor.Revision++;run.Floor.Value=floor;yield return Wait(.3f);
                Vector3 point=SectorWorld.Instance.SurfacePoint(SectorWorld.Instance.Position(0)+Vector3.forward*4);
                var receiver=SectorWorld.Instance.GetComponentsInChildren<MeshRenderer>().First(r=>r.name=="Open biome terrain");
                Check(receiver.sharedMaterial.shader.name=="Astral/Layered Biome Terrain" && receiver.sharedMaterial.shader.isSupported,"biome "+biome+" probe uses the real supported terrain receiver");
                var light=MoonSurfaceLight.Create(transform,point,4,2,1);light.SetAge(.6f);
                foreach(var renderer in light.GetComponentsInChildren<ParticleSystemRenderer>()) renderer.enabled=false;
                Position(player.gameObject,point+Vector3.left*9+Vector3.up*.1f);
                var camera=Camera.main;camera.transform.position=point+Vector3.up*13;camera.transform.rotation=Quaternion.LookRotation(Vector3.down,Vector3.forward);
                SetStage("Moon / actual biome receiver "+biome);yield return Wait(.15f);
                // Isolate the real landscape renderer so foreground props cannot substitute
                // their own lit pixels for proof that the terrain accepts the native spot.
                int originalLayer=receiver.gameObject.layer,originalMask=camera.cullingMask;
                receiver.gameObject.layer=31;camera.cullingMask=1<<31;
                var previous=camera.targetTexture;var rt=new RenderTexture(640,480,24,RenderTextureFormat.ARGB32);rt.Create();camera.targetTexture=rt;
                light.Spot.enabled=false;camera.Render();var dark=Read(rt);light.Spot.enabled=true;camera.Render();var lit=Read(rt);
                File.WriteAllBytes(Path.Combine(output,"Moon-terrain-"+biome+"-off.png"),dark.EncodeToPNG());File.WriteAllBytes(Path.Combine(output,"Moon-terrain-"+biome+"-on.png"),lit.EncodeToPNG());
                var a=dark.GetPixels32();var b=lit.GetPixels32();
                float core=RegionDelta(a,b,camera,point,0,1.6f),edge=RegionDelta(a,b,camera,point,3,3.8f),outside=RegionDelta(a,b,camera,point,4.6f,5.5f);
                File.AppendAllText(Path.Combine(output,"moon-receiver.csv"),biome+","+F(core)+","+F(edge)+","+F(outside)+"\n");
                Check(core>.8f,"biome "+biome+" actual terrain pixels receive visible Moon light");
                Check(edge>outside+.03f && edge<core && outside<Mathf.Max(.5f,core*.12f),"biome "+biome+" native spot has a soft circular edge and unlit exterior");
                camera.targetTexture=previous;camera.cullingMask=originalMask;receiver.gameObject.layer=originalLayer;
                rt.Release();Destroy(rt);Destroy(dark);Destroy(lit);Destroy(light.gameObject);yield return null;
            }
        }
        static Texture2D Read(RenderTexture rt)
        {
            var previous=RenderTexture.active;RenderTexture.active=rt;var image=new Texture2D(rt.width,rt.height,TextureFormat.RGBA32,false);
            image.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);image.Apply();RenderTexture.active=previous;return image;
        }
        static float RegionDelta(Color32[] dark,Color32[] lit,Camera camera,Vector3 center,float minimum,float maximum)
        {
            // Sample the projected real surface, not an assumed screen-space disc.
            float sum=0;int count=0;int width=camera.targetTexture.width,height=camera.targetTexture.height;
            for(int a=0;a<48;a++) for(int r=0;r<4;r++)
            {
                float angle=a*Mathf.PI*2/48,radius=Mathf.Lerp(minimum,maximum,(r+.5f)/4);
                Vector3 surface=SectorWorld.Instance.SurfacePoint(center+new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle))*radius,.01f);
                Vector3 uv=camera.WorldToViewportPoint(surface);if(uv.x<=0 || uv.x>=1 || uv.y<=0 || uv.y>=1) continue;
                int index=Mathf.Clamp((int)(uv.y*height),0,height-1)*width+Mathf.Clamp((int)(uv.x*width),0,width-1);
                sum+=(lit[index].r-dark[index].r)*.2126f+(lit[index].g-dark[index].g)*.7152f+(lit[index].b-dark[index].b)*.0722f;count++;
            }
            return count==0 ? 0 : sum/count;
        }
    }
}
#endif
