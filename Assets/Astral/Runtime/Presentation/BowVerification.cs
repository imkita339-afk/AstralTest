#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using Astral.Core;
using Unity.Netcode;
using UnityEngine;

namespace Astral
{
    // -astral-bow-review <dir>: fires every bow and gun special at training targets, checks the rules and captures
    // the pictures; then looks at the walls and the surf of every biome.
    internal sealed class BowVerification : MonoBehaviour
    {
        const BindingFlags Any=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
        string output;int checks,failed;
        AstralPlayer player;OrbitCamera orbit;Vector3 origin,forward;
        readonly System.Collections.Generic.List<AstralEnemy> targets=new System.Collections.Generic.List<AstralEnemy>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Initialize()
        {
            var args=Environment.GetCommandLineArgs();int option=Array.IndexOf(args,"-astral-bow-review");
            if(option<0 || option+1>=args.Length) return;
            new GameObject("Bow verification").AddComponent<BowVerification>().output=args[option+1];
        }
        IEnumerator Start()
        {
            Directory.CreateDirectory(output);
            while(!UnityEngine.Rendering.SplashScreen.isFinished) yield return null;
            Screen.SetResolution(1440,900,FullScreenMode.Windowed);
            var session=AstralSession.Instance;int attempts=session.Attempts;
            session.StartSession(true);PlayerPrefs.SetInt("Astral.Attempts",attempts);
            float deadline=Time.realtimeSinceStartup+25;
            while(!AstralPlayer.Local || RunDirector.Instance.Phase.Value!=RunPhase.Sanctuary)
            { if(Time.realtimeSinceStartup>deadline) { Check(false,"Host startup");Finish();yield break; } yield return null; }
            player=AstralPlayer.Local;player.AdminInvulnerable.Value=true;
            orbit=Camera.main.GetComponent<OrbitCamera>();
            var hud=session.GetComponent<AstralHUD>();
            yield return new WaitForSeconds(2);yield return Shot("00-weapon-choice");
            var args=Environment.GetCommandLineArgs();
            if(Array.IndexOf(args,"-walls-only")<0) yield return Weapons(hud);
            if(Array.IndexOf(args,"-weapons-only")<0) yield return Walls(hud);
            Finish();
        }

        // ---------------------------------------------------------------- weapons
        void Call(string method,params object[] values) => typeof(AstralPlayer).GetMethod(method,Any).Invoke(player,values);
        void Put(object target,string name,object value) => target.GetType().GetField(name,Any).SetValue(target,value);
        Vector3 Eye => player.transform.position+Vector3.up*1.15f;
        Vector3 AimAt(AstralEnemy enemy) => (enemy.CombatCenter-Eye).normalized;
        float Health => targets.Where(t=>t).Sum(t=>t.Health.Value);
        void Ready() { player.Flow.Value=player.MaxFlow;player.SpecialReadyAt.Value=0;player.GunAmmo.Value=player.Gun.Magazine;player.GunReloadEnds.Value=0;Put(player,"gunServerNext",0f); }
        void Go(Vector3 point) => player.TeleportOwnerClientRpc(point+Vector3.up*.1f);
        void Stand()
        {
            Go(origin);
            Put(orbit,"yaw",Quaternion.LookRotation(forward).eulerAngles.y);
        }
        void Dummies(AstralSession session)
        {
            foreach(var t in targets) if(t && t.IsSpawned) t.NetworkObject.Despawn();
            targets.Clear();
            Vector3 side=Vector3.Cross(Vector3.up,forward);
            foreach(var at in new[]{forward*8,forward*9+side*2.2f,forward*9-side*2.2f,forward*12+side*.8f})
            {
                var go=Instantiate(session.EnemyPrefab,SectorWorld.Instance.SurfacePoint(origin+at,.1f),Quaternion.LookRotation(-forward));
                var enemy=go.GetComponent<AstralEnemy>();enemy.RoleIndex=0;go.GetComponent<NetworkObject>().Spawn();
                enemy.TrainingTarget.Value=true;enemy.HealthCap.Value=5000;enemy.Health.Value=5000;targets.Add(enemy);
            }
        }
        IEnumerator Loose(string name,float draw=1,float wait=.12f)
        {
            Call("BowDrawServerRpc",true);yield return new WaitForSeconds(.85f*draw+.05f);
            Call("BowReleaseServerRpc",AimAt(targets[0]),draw,12345u);
            yield return new WaitForSeconds(wait);
            if(name!=null) yield return Shot(name);
        }
        IEnumerator Weapons(AstralHUD hud)
        {
            var session=AstralSession.Instance;
            // A fixed floor with a hill in front of the start: the same pictures and checks every run.
            RunDirector.Instance.BeginRun(16);yield return new WaitForSeconds(3);
            origin=SectorWorld.Instance.Position(0);
            // The direction with the most free ground and no crest in the line of fire.
            float best=-1;
            for(int k=0;k<16;k++)
            {
                Vector3 d=Quaternion.Euler(0,k*22.5f,0)*Vector3.forward;float reach=0;
                while(reach<16 && !Physics.CheckCapsule(SectorWorld.Instance.SurfacePoint(origin+d*(reach+1),1.2f),SectorWorld.Instance.SurfacePoint(origin+d*(reach+1),2),.7f,~(1<<2),QueryTriggerInteraction.Ignore)) reach++;
                Vector3 eye=SectorWorld.Instance.SurfacePoint(origin,1.1f);
                foreach(float turn in new[]{0f,14,-14}) if(Physics.Linecast(eye,SectorWorld.Instance.SurfacePoint(origin+Quaternion.Euler(0,turn,0)*d*9,.4f),~(1<<2),QueryTriggerInteraction.Ignore)) reach-=20;
                if(reach>best) { best=reach;forward=d; }
            }
            player.TryAdminEquipBow(BowStage.Star,out _);yield return new WaitForSeconds(.5f);
            hud.SetAdminOpen(true);Put(hud,"adminTab",4);yield return new WaitForSeconds(1);yield return Shot("01-admin-tree");hud.SetAdminOpen(false);
            Stand();Dummies(session);yield return new WaitForSeconds(1.5f);

            foreach(BowStage stage in Enum.GetValues(typeof(BowStage)))
            {
                player.TryAdminEquipBow(stage,out _);yield return new WaitForSeconds(.4f);Stand();Ready();yield return new WaitForSeconds(1.2f);yield return Shot("bow-"+stage+"-carry");
                Call("BowDrawServerRpc",true);yield return new WaitForSeconds(.85f);yield return Shot("bow-"+stage+"-drawn");
                orbit.enabled=false;Camera.main.transform.position=player.transform.position+forward*2.6f+Vector3.Cross(Vector3.up,forward)*2.4f+Vector3.up*1.9f;Camera.main.transform.LookAt(player.transform.position+Vector3.up*1.2f);yield return null;yield return Shot("bow-"+stage+"-front");orbit.enabled=true;Call("BowDrawServerRpc",false);
                yield return new WaitForSeconds(.3f);
                float before=Health;int ammo=player.GunAmmo.Value;
                yield return Loose("bow-"+stage+"-shot",1,.07f);yield return new WaitForSeconds(.7f);
                Check(Health<before,stage+": a full draw hits ("+(before-Health).ToString("0.#")+")");
                bool triple=stage is BowStage.Volley or BowStage.Well or BowStage.Chase;
                Check(player.GunAmmo.Value==ammo-(triple ? 3 : 1),stage+": ordinary arrows spent");
                if(BowRules.Tier(stage)==3) Check(BowRules.Parent(stage)==(triple ? BowStage.Volley : BowStage.Hail),stage+": evolution parent");
            }
            // A weak draw is weaker.
            player.TryAdminEquipBow(BowStage.Star,out _);yield return new WaitForSeconds(.3f);Ready();
            float a=Health;yield return Loose(null);yield return new WaitForSeconds(.6f);float full=a-Health;a=Health;
            yield return Loose(null,.15f);yield return new WaitForSeconds(1);float weak=a-Health;
            Check(weak<full*.7f,"A weak draw deals less: "+weak.ToString("0.#")+" of "+full.ToString("0.#"));

            // Beacon: arrows turn toward its carrier.
            player.TryAdminEquipBow(BowStage.Volley,out _);yield return new WaitForSeconds(.3f);Ready();
            Call("BowBeaconServerRpc",AimAt(targets[1]));yield return new WaitForSeconds(.12f);yield return Shot("special-beacon-fly");yield return new WaitForSeconds(.5f);
            Check(player.TryMarkedEnemy(WeaponMarkKind.Beacon,out var marked),"The beacon sticks to an enemy");
            float carrier=marked ? marked.Health.Value : 0;
            Call("BowDrawServerRpc",true);yield return new WaitForSeconds(.85f);
            Call("BowReleaseServerRpc",Quaternion.AngleAxis(marked==targets[2] ? 16 : -16,Vector3.up)*AimAt(targets[0]),1f,77u);
            yield return new WaitForSeconds(.08f);yield return Shot("special-beacon-homing");yield return new WaitForSeconds(.8f);
            Check(marked && marked.Health.Value<carrier,"Arrows shot past the target curve into the beacon");

            foreach(var stage in new[]{BowStage.Hail,BowStage.Barrier,BowStage.Glade})
            {
                player.TryAdminEquipBow(stage,out _);yield return new WaitForSeconds(.3f);Ready();Stand();
                Put(player,"bowPlacing",false);float before=Health;
                Call("BowZoneServerRpc",targets[0].transform.position-(stage==BowStage.Glade ? forward*4 : Vector3.zero),forward);
                yield return new WaitForSeconds(.3f);yield return Shot("special-"+stage+"-1");yield return new WaitForSeconds(.15f);yield return Shot("special-"+stage+"-2");
                yield return new WaitForSeconds(.5f);yield return Shot("special-"+stage+"-3");yield return new WaitForSeconds(stage==BowStage.Glade ? 4.5f : 1.5f);
                Check(Health<before,stage+": the hail hits ("+(before-Health).ToString("0.#")+")");
            }

            player.TryAdminEquipBow(BowStage.Well,out _);yield return new WaitForSeconds(.3f);Ready();Stand();yield return new WaitForSeconds(.3f);
            float ground=player.transform.position.y,hp=Health;
            Call("BowLeapServerRpc");yield return new WaitForSeconds(.35f);yield return Shot("special-Well-leap");
            float peak=player.transform.position.y-ground;
            for(int i=0;i<3;i++) { Call("WellFireServerRpc",AimAt(targets[i]));if(i==1) { yield return new WaitForSeconds(.03f);yield return Shot("special-Well-rays"); } yield return new WaitForSeconds(.3f);peak=Mathf.Max(peak,player.transform.position.y-ground); }
            Check(peak>2.2f,"The leap lifts the hero: "+peak.ToString("0.0")+" m");
            Check(Health<hp && player.WellShots.Value==0,"Three triple rays: "+(hp-Health).ToString("0.#"));
            yield return new WaitForSeconds(1.5f);

            player.TryAdminEquipBow(BowStage.Chase,out _);yield return new WaitForSeconds(.3f);Ready();Stand();yield return new WaitForSeconds(.3f);
            yield return ChaseShots(session);

            // ---- guns
            player.TryAdminEquipFirearm(2,FirearmTuning.None,out _);yield return new WaitForSeconds(.4f);Ready();Stand();
            Call("GunFireServerRpc",AimAt(targets[0]),0f,9u,20f,true);yield return new WaitForSeconds(.08f);yield return Shot("gun-Carbine-comet");yield return new WaitForSeconds(.5f);
            Check(player.TryMarkedEnemy(WeaponMarkKind.Comet,out _),"The comet leaves a mark");yield return Shot("gun-Carbine-mark");
            float neighbour=targets.Skip(1).Sum(t=>t.Health.Value);Put(player,"gunServerNext",0f);
            Call("GunFireServerRpc",AimAt(targets[0]),0f,10u,20f,false);yield return new WaitForSeconds(.22f);yield return Shot("gun-Carbine-blast");yield return new WaitForSeconds(.5f);
            Check(!player.TryMarkedEnemy(WeaponMarkKind.Comet,out _) && targets.Skip(1).Sum(t=>t.Health.Value)<neighbour,"The next hit blows the mark up and hits neighbours");

            player.TryAdminEquipFirearm(3,FirearmTuning.Maneuver,out _);yield return new WaitForSeconds(.4f);Ready();Stand();yield return new WaitForSeconds(.2f);
            Call("WeaponDashServer",forward);Go(origin+Vector3.Cross(Vector3.up,forward)*2.2f);yield return new WaitForSeconds(.25f);yield return Shot("gun-Squall-echo");
            int rounds=player.GunAmmo.Value;hp=Health;
            Call("GunFireServerRpc",AimAt(targets[0]),0f,11u,(targets[0].CombatCenter-Eye).magnitude,false);yield return new WaitForSeconds(.1f);yield return Shot("gun-Squall-crossfire");yield return new WaitForSeconds(.8f);
            Check(player.GunAmmo.Value==rounds-6,"Crossfire spends two bursts ("+(rounds-player.GunAmmo.Value)+")");Check(Health<hp,"Crossfire hits ("+(hp-Health).ToString("0.#")+")");

            player.TryAdminEquipFirearm(3,FirearmTuning.Close,out _);yield return new WaitForSeconds(.4f);Ready();Go(origin+forward*4);yield return new WaitForSeconds(.3f);
            hp=Health;targets[0].TrainingTarget.Value=false;targets[0].HealthCap.Value=5000;targets[0].Health.Value=5000;Vector3 stood=targets[0].transform.position;
            Call("GunRepelServerRpc",AimAt(targets[0]));yield return new WaitForSeconds(.08f);yield return Shot("gun-Buckshot-repel");yield return new WaitForSeconds(.3f);
            Check((targets[0].transform.position-stood).magnitude>1.5f,"Отбой pushes a light enemy: "+(targets[0].transform.position-stood).magnitude.ToString("0.0")+" m");
            player.TryAdminEquipFirearm(3,FirearmTuning.Brace,out _);yield return new WaitForSeconds(.4f);Ready();hp=Health;
            Call("GunFireServerRpc",AimAt(targets[1]),0f,12u,20f,false);yield return new WaitForSeconds(.1f);yield return Shot("gun-Singularity");yield return new WaitForSeconds(.3f);
            Check(Health<hp,"Сингулярность hits");
            foreach(var t in targets) if(t && t.IsSpawned) t.NetworkObject.Despawn();
            targets.Clear();

            // The tree a player sees between floors.
            foreach(var step in new[]{0,1,2})
            {
                if(step==0) player.TryAdminEquipBow(BowStage.Star,out _);else if(step==1) player.TryAdminEquipBow(BowStage.Volley,out _);else player.TryAdminEquipFirearm(2,FirearmTuning.None,out _);
                player.PendingReward.Value=0;typeof(AstralHUD).GetMethod("EnsureEvolutionStyles",Any).Invoke(hud,null);
                var shown=new GameObject("tree").AddComponent<EvolutionPreview>();shown.Hud=hud;hud.enabled=false;
                yield return new WaitForSeconds(1.2f);yield return Shot("tree-"+step);Destroy(shown.gameObject);hud.enabled=true;yield return null;
            }
        }
        sealed class EvolutionPreview : MonoBehaviour { public AstralHUD Hud;void OnGUI() => Hud.DrawEvolutionForReview(); }

        // ---------------------------------------------------------------- walls
        IEnumerator ChaseShots(AstralSession session)
        {
            Dummies(session);
            while(targets.Count<7)
            {
                var go=Instantiate(session.EnemyPrefab,origin,Quaternion.identity);
                var enemy=go.GetComponent<AstralEnemy>();enemy.RoleIndex=0;go.GetComponent<NetworkObject>().Spawn();
                enemy.TrainingTarget.Value=true;enemy.HealthCap.Value=5000;enemy.Health.Value=5000;targets.Add(enemy);
            }
            var serial=typeof(AstralPlayer).GetField("gunRoundSerial",Any);
            int Shots() => (int)serial.GetValue(player);
            Vector3 line=(forward+Vector3.up*.35f).normalized,side=Vector3.Cross(Vector3.up,forward);
            int before=Shots();Call("WeaponDashServer",-forward);
            Check(Shots()==before,"A dash before a marker hit fires nothing");
            foreach(int bodies in new[]{1,2,4,7})
            {
                Ready();
                for(int i=0;i<targets.Count;i++)
                    targets[i].transform.position+=Eye+line*(5+i*2.6f)+(i<bodies ? Vector3.zero : side*8)-targets[i].CombatCenter;
                Physics.SyncTransforms();
                Call("BowChaseServerRpc",line);yield return new WaitForSeconds(.8f);
                int count=Mathf.Min(bodies,6);
                Check(player.ChaseMarks.Count==count && Enumerable.Range(0,count).Select(i=>player.ChaseMarks[i].Target).Distinct().Count()==count,"Marker crossed "+bodies+" enemies and marked "+count);
                if(bodies==7) yield return Shot("special-Chase-mark");
                // Separate the marked bodies so the six independent impacts can be counted without interception.
                for(int i=0;i<count;i++)
                    targets[i].transform.position+=Eye+Quaternion.AngleAxis((i-(count-1)*.5f)*16,Vector3.up)*forward*9+Vector3.up*2-targets[i].CombatCenter;
                Physics.SyncTransforms();
                var health=targets.Select(e=>e.Health.Value).ToArray();
                before=Shots();Put(player,"serverNextDash",0f);Call("DashServerRpc",-forward,-forward);
                Check(Shots()==before+6 && player.ChaseMarks.Count==0,"One backwards dash spends all marks on exactly six arrows");
                Call("WeaponDashServer",forward);Check(Shots()==before+6,"Spent marks cannot launch a second volley");
                if(bodies==7) { yield return new WaitForSeconds(.17f);yield return Shot("special-Chase-flight"); }
                yield return new WaitForSeconds(1.45f);
                for(int i=0;i<count;i++)
                {
                    int share=6/count+(i<6%count ? 1 : 0);
                    Check(Mathf.Abs(health[i]-targets[i].Health.Value-player.Gun.Shot.Evaluate(player.Stats)*share)<.1f,"Ballistic share of "+share+" arrows for target "+i+" of "+count);
                }
                Check((float)typeof(AstralPlayer).GetField("serverNextDash",Any).GetValue(player)<Time.time,"A hit on the assigned target returns the dash");
            }
            Ready();
            targets[0].transform.position+=Eye+line*8-targets[0].CombatCenter;
            var wall=GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.transform.SetPositionAndRotation(Eye+line*3,Quaternion.LookRotation(line));
            wall.transform.localScale=new Vector3(3,3,.4f);Physics.SyncTransforms();
            Call("BowChaseServerRpc",line);yield return new WaitForSeconds(.65f);before=Shots();Call("WeaponDashServer",forward);
            Check(player.ChaseMarks.Count==0 && Shots()==before,"A wall intercepts the marker and a miss leaves the dash empty");
            Destroy(wall);yield return null;Ready();
            Call("BowChaseServerRpc",line);yield return new WaitForSeconds(.75f);
            Check(player.ChaseMarks.Count>0,"A clear shot arms the dash");
            yield return new WaitForSeconds(BowRules.ChaseTime);before=Shots();Call("WeaponDashServer",forward);
            Check(player.ChaseMarks.Count==0 && Shots()==before,"Expired marks cannot launch arrows");
            Dummies(session);
        }

        IEnumerator Walls(AstralHUD hud)
        {
            var run=RunDirector.Instance;var world=SectorWorld.Instance;var camera=Camera.main;
            foreach(int biome in new[]{0,1,2})
            {
                run.BeginRun(71334,biome);float until=Time.realtimeSinceStartup+25;yield return null;
                while(run.Phase.Value!=RunPhase.Sanctuary && Time.realtimeSinceStartup<until) yield return null;
                yield return new WaitForSeconds(1.5f);
                orbit.enabled=false;hud.enabled=false;
                var edges=world.LandscapeEdges.ToArray();
                // Open wall, then the place where two biomes meet.
                int plain=edges.Length/5;float most=1;int seam=-1;
                for(int i=0;i<edges.Length;i++)
                {
                    float share=Mathf.Max(world.ZoneShare(edges[i].a,0),Mathf.Max(world.ZoneShare(edges[i].a,1),world.ZoneShare(edges[i].a,2)));
                    if(share<most && Inward(world,edges[i],out _)) { most=share;seam=i; }
                }
                int shot=0;
                foreach(int index in new[]{plain,seam})
                {
                    if(index<0 || !Inward(world,edges[index],out var inward)) continue;
                    Vector3 foot=edges[index].a,along=Vector3.Cross(Vector3.up,inward);
                    string name="wall-"+biome+(index==seam ? "-seam" : "");
                    Go(world.SurfacePoint(foot+inward*7+along*3,.3f));
                    foreach(var view in new[]{(inward*9+Vector3.up*3.2f,Vector3.up*3.4f),(inward*3.2f+along*5+Vector3.up*2.2f,-along*3+Vector3.up*.6f)})
                    {
                        for(int f=0;f<4;f++)
                        {
                            float w=0;while(w<(f==0 ? .4f : 1.9f)) { camera.transform.position=world.SurfacePoint(foot+view.Item1,view.Item1.y);camera.transform.LookAt(foot+view.Item2);w+=Time.deltaTime;yield return null; }
                            yield return Shot(name+"-"+shot+"-"+f);
                            if(f==0 && index==seam && shot%2==0) break;
                        }
                        shot++;
                    }
                }
                int sync=QualitySettings.vSyncCount;QualitySettings.vSyncCount=0;Application.targetFrameRate=-1;
                float began=Time.realtimeSinceStartup;int frames=0;
                while(Time.realtimeSinceStartup-began<2) { frames++;yield return null; }
                Debug.Log("WALL COST biome "+biome+": "+(2000f/frames).ToString("0.00")+" ms");QualitySettings.vSyncCount=sync;
                orbit.enabled=true;hud.enabled=true;
            }
        }
        static bool Inward(SectorWorld world,(Vector3 a,Vector3 b) edge,out Vector3 inward)
        {
            inward=Vector3.Cross(Vector3.up,(edge.b-edge.a).normalized);inward.y=0;inward.Normalize();
            if(!world.OnLandscape(edge.a+inward*4)) inward=-inward;
            return world.OnLandscape(edge.a+inward*4) && world.OnLandscape(edge.a+inward*9);
        }

        // ----------------------------------------------------------------
        IEnumerator Shot(string name)
        {
            ScreenCapture.CaptureScreenshot(Path.Combine(output,name+".png"));
            yield return new WaitForEndOfFrame();
        }
        void Check(bool condition,string text)
        {
            checks++;if(!condition) failed++;
            string line=(condition ? "PASS " : "FAIL ")+text;Debug.Log("BOW "+line);File.AppendAllText(Path.Combine(output,"verification.txt"),line+"\n");
        }
        void Finish() { File.AppendAllText(Path.Combine(output,"verification.txt"),checks+" checks, "+failed+" failed\n");Application.Quit(failed); }
    }
}
#endif
