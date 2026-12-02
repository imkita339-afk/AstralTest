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
    // Development review of the Cibarius fight: a host walks into the end site of the second mycelium floor
    // through RunDirector's own entry, then plays all three phases by standing on reflectors and striking
    // the lowered bell, and watches the death. Run a Development player with -astral-cibarius-review <dir>.
    internal sealed class CibariusVerification : MonoBehaviour
    {
        string output;int checks,errors;string firstError;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Initialize()
        {
            var args=Environment.GetCommandLineArgs();int option=Array.IndexOf(args,"-astral-cibarius-review");
            if(option<0 || option+1>=args.Length) return;
            new GameObject("Cibarius verification").AddComponent<CibariusVerification>().output=args[option+1];
        }
        string FileAt(string name) => Path.Combine(output,name);
        void Check(bool value,string message)
        {
            File.AppendAllText(FileAt("Cibarius.txt"),(value ? "PASS " : "FAIL ")+message+"\n");
            if(!value) { Application.Quit(1);throw new Exception(message); }checks++;
        }
        IEnumerator Until(Func<bool> predicate,string label,float seconds=45,Func<string> detail=null)
        {
            float deadline=Time.realtimeSinceStartup+seconds;
            while(!predicate()) { if(Time.realtimeSinceStartup>deadline) { Check(false,label+" timeout / "+detail?.Invoke());yield break; }yield return null; }
        }
        IEnumerator Capture(string name)
        {
            yield return new WaitForEndOfFrame();ScreenCapture.CaptureScreenshot(FileAt(name));yield return new WaitForSeconds(.3f);
        }
        void OnLog(string text,string trace,LogType type)
        {
            if(type!=LogType.Error && type!=LogType.Exception && type!=LogType.Assert) return;
            errors++;firstError??=text+"\n"+trace;
        }

        AstralPlayer player;AstralEnemy boss;Vector3 center;
        void Stand(Vector3 point)
        {
            point=SectorWorld.Instance.SurfacePoint(point,.15f);
            player.TeleportOwnerClientRpc(point);
        }
        void Frame(float height=17,float back=17)
        {
            var cam=Camera.main;Vector3 view=boss ? -boss.transform.forward : Vector3.back;
            cam.transform.position=center+Vector3.up*height+view*back;cam.transform.LookAt(center+Vector3.up*2);
        }
        // Like the orbit camera behind a hero standing at `from`.
        void FrameLow(Vector3 from,float distance=7,float height=3.2f)
        {
            var cam=Camera.main;Vector3 d=from-center;d.y=0;d=d.sqrMagnitude>1e-3f ? d.normalized : Vector3.back;
            cam.transform.position=SectorWorld.Instance.SurfacePoint(from+d*distance)+Vector3.up*height;cam.transform.LookAt(center+Vector3.up*2.6f);
        }
        CibariusState S => boss.Cibarius.Value;
        double Now => boss.NetworkManager.ServerTime.Time;
        bool Visible(string mark)
        {
            var go=GameObject.Find(mark);
            return go && go.GetComponent<Renderer>() && go.GetComponent<Renderer>().enabled;
        }

        IEnumerator Start()
        {
            Directory.CreateDirectory(output);
            File.WriteAllText(FileAt("Cibarius.txt"),"");
            Application.logMessageReceived+=OnLog;
            while(!UnityEngine.Rendering.SplashScreen.isFinished) yield return null;
            Screen.SetResolution(1440,900,FullScreenMode.Windowed);
            var session=AstralSession.Instance;
            session.Port=7851;session.Address="127.0.0.1:7851";session.RequestedSeed=4242;session.ForcedBiome=(int)BiomeId.Mycelium;
            session.StartSession(true);
            yield return Until(()=>AstralPlayer.Local && RunDirector.Instance && RunDirector.Instance.IsSpawned,"network startup");
            player=AstralPlayer.Local;player.enabled=false;
            var run=RunDirector.Instance;Camera.main.GetComponent<OrbitCamera>().enabled=false;
            var world=SectorWorld.Instance;

            // Reach the second floor of a mycelium stage whose end site is mycelium.
            bool hosted=false;
            for(int attempt=0;attempt<8 && !hosted;attempt++)
            {
                run.BeginRun(4242+attempt,(int)BiomeId.Mycelium);
                yield return new WaitForSeconds(.5f);
                while(run.Floor.Value.LocalFloor<TowerRoute.FloorsPerStage)
                {
                    run.ClearedRooms.Value|=1<<world.Layout.End;run.ActiveEncounters.Value=0;run.Phase.Value=RunPhase.Sanctuary;
                    player.TeleportOwnerClientRpc(world.PortalPosition+Vector3.up*.2f);
                    yield return new WaitForSeconds(.4f);
                    int before=run.Floor.Value.LocalFloor;
                    Check(run.NextSector(player),"portal leads to the next floor");
                    yield return Until(()=>run.Floor.Value.LocalFloor!=before && world.Layout!=null,"next floor generated");
                    yield return new WaitForSeconds(.5f);
                }
                hosted=CibariusArena.Hosts(world,run.Floor.Value);
            }
            Check(hosted,"the second mycelium floor hosts Cibarius at its end site");
            Check(!CibariusArena.Hosts(world,new RunFloorState{LocalFloor=1}),"the first floor of a stage keeps its ordinary end");

            // Entry: RunDirector's own combat start for the end site.
            int end=world.Layout.End;
            center=world.SurfacePoint(world.Position(end));
            run.Phase.Value=RunPhase.Arrival;
            Stand(center+Vector3.back*13);
            yield return new WaitForSeconds(.4f);
            run.ActiveRoom.Value=end;
            if((run.ActiveEncounters.Value&(1<<end))==0) typeof(RunDirector).GetMethod("StartCombat",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(run,new object[]{player,RunDirector.Players});
            yield return Until(()=>(boss=FindObjectsByType<AstralEnemy>(FindObjectsSortMode.None).FirstOrDefault(e=>e.IsSpawned && e.IsCibarius))!=null,"Cibarius spawns");
            Check(FindObjectsByType<AstralEnemy>(FindObjectsSortMode.None).Count(e=>e.IsSpawned && e.HomeZone.Value==end)==1 && run.Remaining.Value==1,"he stands alone in his arena");
            Check(boss.Boss.Value && run.Phase.Value==RunPhase.Combat,"boss combat begins");
            yield return Until(()=>boss.GetComponent<CibariusVisual>() && boss.GetComponentInChildren<SkinnedMeshRenderer>(),"authored idol is presented");
            Check(boss.GetComponentInChildren<SkinnedMeshRenderer>().enabled && boss.GetComponentInChildren<SkinnedMeshRenderer>().sharedMesh.subMeshCount==5,"skinned body with five glow slots");
            for(int i=0;i<3;i++)
            {
                Vector3 r=CibariusArena.Reflector(boss.transform,i);
                Check(world.RoomAt(r,0)==end,"reflector "+i+" lies inside the arena");
            }
            yield return new WaitForSeconds(1.2f);
            Frame();yield return Capture("01-entry.png");
            FrameLow(center+Vector3.back*9);yield return Capture("01b-entry-low.png");
            float cap=boss.HealthCap.Value;
            Action refill=()=>{ if(player.Health.Value<player.MaxHealth) player.Health.Value=player.MaxHealth; };

            // ---- Phase 1 ----
            // He fights on foot until the first quarter is gone, then walks back to his mark for the ring puzzle.
            Check(S.Mode==CibariusMode.Roam,"he starts on foot");
            refill();boss.TakeWeaponDamage(cap,player);
            Check(Mathf.Abs(boss.Health.Value-cap*CibariusArena.Threshold(1))<1,"damage on foot stops at the first quarter");
            yield return Until(()=>S.Mode==CibariusMode.Gather || S.Mode==CibariusMode.Rest || S.Mode==CibariusMode.Ring,"he goes back to his mark",10);
            yield return Until(()=>S.Phase==1 && S.Mode==CibariusMode.Ring,"first ring",20);
            float ringHealth=boss.Health.Value;Check(boss.TakeWeaponDamage(500,player)==0 && boss.Health.Value==ringHealth,"the raised bell takes no damage");
            int missed=S.First;
            Stand(boss.transform.position+CibariusArena.Direction(boss.transform,missed)*6.5f);
            float health=player.Health.Value;
            yield return Until(()=>Now>S.StrikeFirst-.6,"wind-up");
            Frame();yield return Capture("02-windup.png");
            FrameLow(boss.transform.position+Vector3.Cross(Vector3.up,CibariusArena.Direction(boss.transform,missed))*7,4,2.4f);
            yield return Until(()=>Now>S.StrikeFirst-.05,"throw");yield return Capture("02b-strike-low.png");
            yield return Until(()=>S.Has(S.Missed,missed),"the missed wave settles");
            Check(player.Health.Value<=health-CibariusArena.WaveDamage+.01f,"the wave hits a hero in its sector");
            Check(S.Has(S.Lit,missed),"a missed wave leaves its support lit");
            yield return new WaitForSeconds(.8f);
            Check(CibariusArena.SporeLevel(S,missed,Now)>.5f && Visible("Spores "+missed),"spores settle where the wave was missed");
            Frame();yield return Capture("03-spores.png");
            refill();
            yield return PlayRings(1,refill);
            yield return Window(1,cap,refill);
            Check(Mathf.Abs(boss.Health.Value-cap*CibariusArena.Threshold(2))<1,"phase 1 damage stops at the second quarter");
            yield return Until(()=>S.Phase==2,"phase 2 begins");

            // ---- Phase 2 ----
            yield return PlayRings(2,refill);
            yield return Window(2,cap,refill);
            Check(Mathf.Abs(boss.Health.Value-cap*CibariusArena.Threshold(3))<1,"phase 2 damage stops at the third quarter");
            yield return Until(()=>S.Phase==3,"phase 3 begins");

            // ---- Phase 3 ----
            yield return PlayRings(3,refill);
            yield return Window(3,cap,refill);

            // ---- Death ----
            var at=boss.transform.position;
            yield return Until(()=>!boss || !boss.IsSpawned,"Cibarius dies");
            yield return null;
            var remains=GameObject.Find("Cibarius remains");
            Check(remains,"the idol's remains play out after despawn");
            Check(run.BossDropReady.Value && run.Remaining.Value==0,"boss reward and cleared site");
            center=at;
            yield return new WaitForSeconds(1.4f);FrameLow(at+Vector3.back*8,6,3);yield return Capture("09-death.png");
            yield return new WaitForSeconds(2.2f);FrameLow(at+Vector3.back*8,6,3);yield return Capture("10-collapse.png");
            yield return Until(()=>!GameObject.Find("Cibarius remains") && !GameObject.Find("Cibarius arena"),"remains and arena clean up",12);
            Check(errors==0,"no errors or exceptions in the log / "+firstError);
            File.AppendAllText(FileAt("Cibarius.txt"),"DONE "+checks+" checks\n");
            Application.logMessageReceived-=OnLog;
            session.Manager.Shutdown();
            yield return new WaitForSeconds(1);Application.Quit(0);
        }

        // Plays rings of a phase from the reflectors until the bell comes down.
        IEnumerator PlayRings(int phase,Action refill)
        {
            int serial=-1;bool shot=false;
            while(S.Mode!=CibariusMode.Sag && S.Mode!=CibariusMode.Window)
            {
                refill();
                var s=S;
                if(s.Phase!=phase) { Check(false,"phase changed outside a window");yield break; }
                if(s.Mode==CibariusMode.Ring)
                {
                    bool firstDone=s.Has((byte)(s.Returned|s.Missed),s.First);
                    int sector=!firstDone || s.Second==CibariusState.NoSector ? s.First : s.Second;
                    Vector3 reflector=CibariusArena.Reflector(boss.transform,sector);
                    if(Vector3.Distance(player.transform.position,reflector)>1) Stand(reflector);
                    if(s.Serial!=serial)
                    {
                        serial=s.Serial;
                        if(phase==2)
                        {
                            yield return new WaitForSeconds(.3f);
                            Check(Visible("Notch "+s.First+".0") && !Visible("Notch "+s.First+".1"),"one notch marks the first ring of the series");
                            Check(Visible("Notch "+s.Second+".0") && Visible("Notch "+s.Second+".1"),"two notches mark the second ring");
                            Check(s.StrikeSecond-s.StrikeFirst>=CibariusArena.SeriesInterval-.01,"series leaves a run between reflectors");
                            if(!shot) { Frame();yield return Capture("05-phase2-notches.png");shot=true; }
                        }
                    }
                    if(phase==3 && s.StrikeFirst>0 && Now>s.StrikeFirst+.5 && !shot)
                    {
                        for(int i=0;i<3;i++) if(i!=s.First) Check(CibariusArena.SporeLevel(s,i,Now)>0 && Visible("Spores "+i),"phase 3 bursts spores into sector "+i);
                        shot=true;
                    }
                    if(phase==3 && CibariusArena.PathClear(s,s.First,Now))
                    {
                        yield return new WaitForSeconds(.3f);
                        Check(Visible("Path "+s.First),"the returned wave clears a path to the trunk");
                        Frame();yield return Capture("07-phase3-path.png");
                        yield return Until(()=>S.Mode==CibariusMode.Sag || S.Mode==CibariusMode.Window,"phase 3 bell splits");
                        break;
                    }
                }
                yield return null;
            }
        }

        IEnumerator Window(int phase,float cap,Action refill)
        {
            yield return Until(()=>S.Mode==CibariusMode.Window,"window "+phase);
            refill();
            var s=S;
            Check(s.Phase==phase,"window belongs to phase "+phase);
            Check(phase!=3 || s.Cracked!=0,"phase 3 window lays the split bell on its side");
            var body=typeof(AstralEnemy).GetMethod("CibariusWeaponBody",BindingFlags.NonPublic|BindingFlags.Instance);
            var args=new object[]{null,null};body.Invoke(boss,args);
            Vector3 bell=(Vector3)args[0];
            Check(bell.y-SectorWorld.Instance.HeightAt(bell)<2,"the window bell is at melee height");
            Vector3 outward=bell-boss.transform.position;outward.y=0;outward.Normalize();
            Vector3 side=Vector3.Cross(Vector3.up,outward);
            Stand(bell+outward*.9f+side*1.5f);
            yield return new WaitForSeconds(.5f);
            Frame(11,13);yield return Capture(phase==1 ? "04-phase1-window.png" : phase==2 ? "06-phase2-window.png" : "08-phase3-cracked.png");
            var eye=SectorWorld.Instance.SurfacePoint(bell+outward*4.5f-side*2.5f)+Vector3.up*2.2f;
            Camera.main.transform.position=eye;Camera.main.transform.LookAt(bell+Vector3.up*.6f);yield return Capture(phase==1 ? "04b-phase1-window-low.png" : phase==2 ? "06b-phase2-window-low.png" : "08b-phase3-cracked-low.png");
            float before=boss.Health.Value;
            float dealt=boss.TakeWeaponDamage(cap,player);
            Check(dealt>0 && boss.Health.Value<before,"the lowered bell takes damage in phase "+phase);
            if(phase<3)
            {
                Check(boss.TakeWeaponDamage(cap,player)==0,"no damage past the phase threshold");
                yield return Until(()=>S.Mode==CibariusMode.Rise,"the bell rises after the threshold");
            }
        }
    }
}
#endif
