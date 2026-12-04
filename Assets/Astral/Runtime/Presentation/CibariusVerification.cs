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
    // Development review of the Cibarius fight, alone: a host walks into the end site of the second mycelium floor through
    // RunDirector's own entry, meets each of the nine attacks twice (standing still, then answering it), solves the three
    // ring puzzles and fights the chains between them with CibariusPilot, a hero no faster than a player, and watches the
    // death. Run a Development player with -astral-cibarius-review <dir>. The fight of two: CibariusCoopVerification.
    internal sealed class CibariusVerification : MonoBehaviour
    {
        string output;int checks,failed,errors;string firstError;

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
            if(value) checks++;else failed++;
        }
        IEnumerator Until(Func<bool> predicate,string label,float seconds=45,Func<string> detail=null)
        {
            float deadline=Time.realtimeSinceStartup+seconds;
            while(!predicate()) { if(Time.realtimeSinceStartup>deadline) { Check(false,label+" timeout / "+detail?.Invoke());Application.Quit(1);throw new Exception(label); }yield return null; }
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
        bool Shown(int kind) => boss.GetComponent<CibariusVisual>().Floor.Shown(kind)>0;

        // What the hero lost since the last reset; he is healed so that a long review never ends in his death.
        CibariusPilot pilot;float lost,seenHealth;int hits;string struck="";
        void Update()
        {
            if(!player || !player.IsSpawned) return;
            float h=player.Health.Value;
            if(h<seenHealth-.01f)
            {
                lost+=seenHealth-h;hits++;string by="";
                if(boss) for(int i=0;i<CibariusMoves.Slots;i++) { var m=boss.CibariusActing.Value[i];if(m.On) by+=" "+m.Kind+(Now-m.At).ToString("+0.0;-0.0"); }
                struck+=" ["+(seenHealth-h).ToString("0")+by+(player.Motor.Grounded ? "" : " air")+"]";
            }
            if(h>0 && h<player.MaxHealth*.6f) player.Health.Value=h=player.MaxHealth;
            seenHealth=h;
        }
        void Forget() { lost=0;hits=0;struck=""; }
        void Clear() { foreach(var e in AstralEnemy.Snapshot) if(e && e!=boss && e.IsSpawned && e.Health.Value>0 && e.HomeZone.Value==boss.HomeZone.Value) e.TakeDamage(1e6f); }
        IEnumerator Calm() { yield return Until(()=>{ for(int i=0;i<CibariusMoves.Slots;i++) if(boss.CibariusActing.Value[i].On) return false;return true; },"his attacks end",20); }

        // One attack against a hero who stands still, then against one who answers it.
        IEnumerator Attack(CibariusAct act,int mark,string answer)
        {
            boss.ReviewCibariusHold(600);yield return Calm();
            pilot.Idle=true;
            Vector3 side=Quaternion.Euler(0,(int)act*40,0)*Vector3.back;
            Vector3 from=act==CibariusAct.Shade ? S.Home+side*3.6f : boss.transform.position+side*5.4f;Stand(from);
            yield return new WaitForSeconds(.35f);
            Forget();boss.ReviewCibariusAct(act);
            yield return null;var m=boss.CibariusActing.Value[0];for(int i=1;i<CibariusMoves.Slots;i++) if(boss.CibariusActing.Value[i].Kind==act) m=boss.CibariusActing.Value[i];
            Check(m.Kind==act,act+" begins");
            bool warned=false;yield return Until(()=>{ warned|=Shown(mark);return Now>=m.At+(act==CibariusAct.Mortar ? .9 : -.12); },act+" warning",8);
            Check(warned,act+" is marked on the floor before it lands");
            FrameLow(player.transform.position,6.5f,5.5f);yield return Capture("act-"+(int)act+"-"+act+"-a.png");
            yield return Until(()=>Now>=m.At+(act==CibariusAct.Mortar ? 1.3 : .12),act+" strike",5);FrameLow(player.transform.position,6.5f,5.5f);yield return Capture("act-"+(int)act+"-"+act+"-b.png");
            yield return Calm();
            Check(hits>0,act+" hurts a hero who ignores it ("+lost.ToString("0")+" damage)");
            float ignored=lost;
            // Under load a frame may come late: an answer gets three tries.
            for(int attempt=0;attempt<3;attempt++)
            {
                pilot.Idle=true;Vector3 at=boss.transform.position+side*5.4f;Stand(at);yield return new WaitForSeconds(.35f);
                pilot.Idle=false;Forget();boss.ReviewCibariusAct(act);yield return null;yield return Calm();
                if(hits==0) break;
                File.AppendAllText(FileAt("Cibarius.txt"),"note "+act+" try "+(attempt+1)+" cost "+lost.ToString("0")+"\n");
            }
            Check(hits==0,act+": "+answer);
        }

        // The chains of a phase against a hero who answers them.
        IEnumerator Fight(int phase,float seconds,float most)
        {
            boss.ReviewCibariusHold(.6);pilot.Idle=false;Forget();
            var met=new System.Collections.Generic.HashSet<CibariusAct>();int together=0;float until=Time.realtimeSinceStartup+seconds;
            while(Time.realtimeSinceStartup<until)
            {
                int on=0;for(int i=0;i<CibariusMoves.Slots;i++) { var m=boss.CibariusActing.Value[i];if(m.On) { met.Add(m.Kind);if(Now<CibariusActs.Busy(m)) on++; } }
                together=Mathf.Max(together,on);yield return null;
            }
            File.AppendAllText(FileAt("Cibarius.txt"),"note phase "+phase+": "+met.Count+" kinds of attack, "+together+" at once, "+hits+" hits for "+lost.ToString("0")+" in "+seconds+" s ("+pilot.Jumps+" jumps, "+pilot.Dashes+" dashes)"+struck+"\n");
            Check(met.Count>=3,"phase "+phase+" chains his attacks");
            Check(phase<2 || together>1,"phase "+phase+" overlaps attacks");
            Check(lost<=most,"phase "+phase+" chains leave a way out ("+lost.ToString("0")+" of at most "+most+" damage)");
            boss.ReviewCibariusHold(600);yield return Calm();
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
            pilot=gameObject.AddComponent<CibariusPilot>();pilot.Hero=player;pilot.Boss=boss;pilot.Idle=true;seenHealth=player.Health.Value;
            Check(CibariusRules.HopTime(1,1)>CibariusRules.HopRun(1)/CibariusRules.HeroRun && CibariusRules.Threads(1)==1 && CibariusRules.Shelters(1)==2,"the rules of a lone hero apply");
            yield return Until(()=>S.Phase==1 && S.Mode==CibariusMode.Roam,"he starts on foot");yield return new WaitForSeconds(5);

            // ---- The nine attacks ----
            yield return Attack(CibariusAct.Stomp,CibariusArenaVisual.Print,"stepping out of the circles is enough");
            yield return Attack(CibariusAct.Mortar,CibariusArenaVisual.Print,"a hero who keeps moving is not hit");
            yield return Attack(CibariusAct.Roots,CibariusArenaVisual.Roots,"a step aside is enough");
            yield return Attack(CibariusAct.Toll,CibariusArenaVisual.Ripple,"the ring is jumped");
            yield return Attack(CibariusAct.Swing,CibariusArenaVisual.Sweep,"under the cap or far away is safe");
            yield return Attack(CibariusAct.Gills,CibariusArenaVisual.Gills,"changing gills on the beat is safe");
            yield return Attack(CibariusAct.Shade,CibariusArenaVisual.Shelter,"a mushroom covers him");
            yield return Attack(CibariusAct.Bond,CibariusArenaVisual.Knot,"running snaps the thread");
            yield return Attack(CibariusAct.Leap,CibariusArenaVisual.Shadow,"leaving the shadow and a jump are enough");
            yield return Fight(1,20,25);

            // ---- Phase 1 ----
            // He fights on foot until the first quarter is gone, then walks back to his mark for the ring puzzle.
            boss.TakeWeaponDamage(cap,player);
            Check(Mathf.Abs(boss.Health.Value-cap*CibariusRules.Threshold(1))<1,"damage on foot stops at the first quarter");
            yield return Until(()=>S.Mode==CibariusMode.Gather || S.Mode==CibariusMode.Rest || S.Mode==CibariusMode.Ring,"he goes back to his mark",10);
            pilot.Idle=true;
            yield return Until(()=>S.Phase==1 && S.Mode==CibariusMode.Ring,"first ring",20);
            int called=AstralEnemy.Snapshot.Count(e=>e && e.IsSpawned && !e.IsCibarius && e.Health.Value>0 && e.HomeZone.Value==boss.HomeZone.Value);
            Check(called==CibariusRules.Summons(1,1),"he calls "+called+" creatures for a lone hero");Clear();
            float ringHealth=boss.Health.Value;Check(boss.TakeWeaponDamage(500,player)==0 && boss.Health.Value==ringHealth,"the raised bell takes no damage");
            int missed=S.First;
            Stand(boss.transform.position+CibariusArena.Direction(boss.transform,missed)*6.5f);Forget();
            yield return Until(()=>Now>S.StrikeFirst-.6,"wind-up");
            Frame();yield return Capture("02-windup.png");
            FrameLow(boss.transform.position+Vector3.Cross(Vector3.up,CibariusArena.Direction(boss.transform,missed))*7,4,2.4f);
            yield return Until(()=>Now>S.StrikeFirst-.05,"throw");yield return Capture("02b-strike-low.png");
            yield return Until(()=>S.Has(S.Missed,missed),"the missed wave settles");
            Check(hits>0,"the wave hits a hero who does not jump it");
            yield return new WaitForSeconds(.45f);
            Check(CibariusArena.SporeLevel(S,missed,Now)>.3f && Shown(CibariusArenaVisual.Mould),"spores settle where the wave was missed");
            Frame();yield return Capture("03-spores.png");
            yield return PlayRings(1);
            yield return Window(1,cap);

            // ---- Phase 2 ----
            yield return Until(()=>S.Phase==2 && S.Mode==CibariusMode.Roam,"phase 2 begins");
            yield return Fight(2,24,45);
            boss.TakeWeaponDamage(cap,player);
            Check(Mathf.Abs(boss.Health.Value-cap*CibariusRules.Threshold(2))<1,"damage on foot stops at the second quarter");
            // Two misses in a row: rage.
            pilot.Idle=true;yield return Until(()=>S.Mode==CibariusMode.Ring,"second puzzle",20);Clear();
            Stand(S.Home+Quaternion.AngleAxis(60,Vector3.up)*CibariusArena.Direction(boss.CibariusAnchor,S.First)*6);
            yield return Until(()=>S.Rage!=0,"two misses enrage him",20);
            Check(S.Mode==CibariusMode.Roam && boss.TakeWeaponDamage(50,player)==0,"enraged he walks off his mark, the puzzle still unsolved");
            yield return new WaitForSeconds(.6f);FrameLow(boss.transform.position+Vector3.back*6,5,3);yield return Capture("05-rage.png");
            yield return Until(()=>S.Mode==CibariusMode.Ring,"he calms down and tries the puzzle again",45);
            yield return PlayRings(2);
            yield return Window(2,cap);

            // ---- Phase 3 ----
            yield return Until(()=>S.Phase==3 && S.Mode==CibariusMode.Roam,"phase 3 begins");
            yield return Fight(3,28,60);
            boss.TakeWeaponDamage(cap,player);
            yield return Until(()=>S.Mode==CibariusMode.Ring,"third puzzle",20);Clear();
            yield return PlayRings(3);
            yield return Window(3,cap);

            // ---- Phase 4 ----
            yield return Until(()=>S.Phase==4 && S.Mode==CibariusMode.Roam,"the last quarter begins");
            yield return Fight(4,30,75);
            boss.TakeWeaponDamage(cap*2,player);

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
            File.AppendAllText(FileAt("Cibarius.txt"),"DONE "+checks+" checks, "+failed+" failed\n");
            Application.logMessageReceived-=OnLog;
            session.Manager.Shutdown();
            yield return new WaitForSeconds(1);Application.Quit(failed>0 ? 1 : 0);
        }

        // The relay, run by a hero at a hero's speed, until the bell comes down.
        IEnumerator PlayRings(int phase)
        {
            pilot.Idle=false;int serial=-1,tries=0,sent=0;byte hop=0;bool shot=false,third=false;float until=Time.realtimeSinceStartup+90;
            while(S.Mode!=CibariusMode.Sag && S.Mode!=CibariusMode.Window)
            {
                if(Time.realtimeSinceStartup>until) { Check(false,"puzzle "+phase+" is solvable alone / "+pilot.Why);Application.Quit(1);throw new Exception("puzzle"); }
                var s=S;
                if(s.Mode==CibariusMode.Ring)
                {
                    if(s.Serial!=serial) { serial=s.Serial;tries++;hop=0; }
                    if(s.Hop!=hop) { hop=s.Hop;if(hop!=0) sent=Mathf.Max(sent,hop==CibariusState.Homeward ? CibariusRules.Hops(phase)+1 : hop); }
                    if(hop==1 && !shot && Now>s.HopFrom+.5) { shot=true;Check(Shown(CibariusArenaVisual.Orb),"the wave runs along the rim");Frame();yield return Capture("0"+(phase*2)+"-relay"+phase+".png"); }
                    if(phase==3 && !third && Now>s.StrikeFirst+1) { third=true;for(int i=0;i<3;i++) if(i!=s.First) Check(CibariusArena.SporeLevel(s,i,Now)>0,"the last puzzle fills sector "+i+" with spores"); }
                }
                yield return null;
            }
            Check(sent==CibariusRules.Hops(phase)+1,"puzzle "+phase+": the wave is handed round "+sent+" reflectors (series tried: "+tries+")");
            Check(tries<=4,"puzzle "+phase+" is solvable alone, at a hero's own speed");
            if(phase==3) Check(CibariusArena.PathClear(S,S.WindowSector,Now),"the wave coming home clears a path to the trunk");
        }

        IEnumerator Window(int phase,float cap)
        {
            yield return Until(()=>S.Mode==CibariusMode.Window,"window "+phase);
            pilot.Idle=true;Clear();
            var s=S;
            Check(s.Phase==phase,"window belongs to phase "+phase);
            Check(phase!=3 || s.Cracked!=0,"phase 3 window lays the split bell on its side");
            Vector3 bell=boss.CibariusLowBell(s);
            Check(bell.y-SectorWorld.Instance.HeightAt(bell)<2,"the window bell is at melee height");
            Vector3 outward=bell-boss.transform.position;outward.y=0;outward.Normalize();
            Vector3 side=Vector3.Cross(Vector3.up,outward);
            Stand(bell+outward*.9f+side*1.5f);
            yield return new WaitForSeconds(.5f);
            Frame(11,13);yield return Capture("w"+phase+"-window.png");
            Camera.main.transform.position=SectorWorld.Instance.SurfacePoint(bell+outward*4.5f-side*2.5f)+Vector3.up*2.2f;Camera.main.transform.LookAt(bell+Vector3.up*.6f);yield return Capture("w"+phase+"-window-low.png");
            if(phase>1) yield return Until(()=>Shown(CibariusArenaVisual.Ripple) || S.Mode!=CibariusMode.Window,"the lowered bell hums",5);
            Check(S.Mode==CibariusMode.Window,"there is time to beat the bell");
            float before=boss.Health.Value,dealt=boss.TakeWeaponDamage(cap,player);
            Check(dealt>0 && boss.Health.Value<before,"the lowered bell takes damage in phase "+phase);
            Check(Mathf.Abs(boss.Health.Value-cap*CibariusRules.WindowFloor(phase))<1 && boss.TakeWeaponDamage(cap,player)==0,"the bell gives up half a quarter at most");
            yield return Until(()=>S.Mode==CibariusMode.Rise,"the bell rises after the threshold");
        }
    }
}
#endif
