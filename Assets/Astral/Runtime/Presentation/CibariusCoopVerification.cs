#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.IO;
using System.Linq;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    // The fight of two, in two real game processes: start one Development player with -astral-cibarius-coop <dir> and
    // another with the same plus -astral-cibarius-peer. Each side plays its own hero (CibariusPilot); the host checks the
    // group's rules (a wave one hero cannot carry alone, a thread between heroes, a mushroom each, a hero who falls or
    // leaves), the peer that it sees the same fight.
    internal sealed class CibariusCoopVerification : MonoBehaviour
    {
        string output;bool peer;int checks,failed,errors;string firstError;float deadline;
        AstralSession session;AstralPlayer hero,mate;AstralEnemy boss;CibariusPilot pilot;string struck="";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Initialize()
        {
            var args=Environment.GetCommandLineArgs();int option=Array.IndexOf(args,"-astral-cibarius-coop");
            if(option<0 || option+1>=args.Length) return;
            var review=new GameObject("Cibarius co-op verification").AddComponent<CibariusCoopVerification>();review.output=args[option+1];review.peer=args.Contains("-astral-cibarius-peer");
        }
        void Log(string line) => File.AppendAllText(Path.Combine(output,peer ? "peer.txt" : "host.txt"),line+"\n");
        void Check(bool value,string message)
        {
            Log((value ? "PASS " : "FAIL ")+message);
            if(value) checks++;else failed++;
        }
        IEnumerator Until(Func<bool> ready,string label,float seconds=45)
        {
            float until=Time.realtimeSinceStartup+seconds;
            while(!ready()) { if(Time.realtimeSinceStartup>until) { Check(false,label+" timeout"+(boss && boss.IsSpawned ? " / "+S.Mode+" phase "+S.Phase+" hop "+S.Hop : ""));Application.Quit(1);throw new Exception(label); }yield return null; }
        }
        void Signal(string name,bool on=true) { string p=Path.Combine(output,name+".ready");if(on) File.WriteAllText(p,"1");else if(File.Exists(p)) File.Delete(p); }
        bool Signaled(string name) => File.Exists(Path.Combine(output,name+".ready"));
        IEnumerator Capture(string name) { yield return new WaitForEndOfFrame();ScreenCapture.CaptureScreenshot(Path.Combine(output,(peer ? "peer-" : "host-")+name+".png"));yield return null; }
        void OnLog(string text,string trace,LogType type) { if(type==LogType.Error || type==LogType.Exception || type==LogType.Assert) { errors++;firstError??=text+"\n"+trace; } }

        CibariusState S => boss.Cibarius.Value;
        double Now => boss.ServerNow;
        readonly float[] seen=new float[2],lost=new float[2];
        void Update()
        {
            if(deadline>0 && Time.realtimeSinceStartup>deadline) { deadline=0;Log("FAIL timed out");Application.Quit(1); }
            if(boss && Camera.main)
            {
                Vector3 c=SectorWorld.Instance.SurfacePoint(S.Phase>0 ? S.Home : boss.transform.position);
                Camera.main.transform.position=c+new Vector3(0,17,peer ? 17 : -17);Camera.main.transform.LookAt(c+Vector3.up*2);
            }
            if(peer) { if(pilot) pilot.Idle=Signaled("idle");return; }
            for(int i=0;i<2;i++)
            {
                var p=i==0 ? hero : mate;if(!p || !p.IsSpawned) continue;
                float h=p.Health.Value;if(h<seen[i]-.01f)
                {
                    lost[i]+=seen[i]-h;string by="";
                    if(boss) for(int k=0;k<CibariusMoves.Slots;k++) { var m=boss.CibariusActing.Value[k];if(m.On) by+=" "+m.Kind+(Now-m.At).ToString("+0.0;-0.0"); }
                    struck+=" ["+(i==0 ? "host " : "peer ")+(seen[i]-h).ToString("0")+by+"]";
                }
                if(h>0 && h<p.MaxHealth*.6f) p.Health.Value=h=p.MaxHealth;seen[i]=h;
            }
        }
        void Forget() { lost[0]=lost[1]=0;struck=""; }
        void Idle(bool on) { pilot.Idle=on;Signal("idle",on); }
        void Stand(AstralPlayer p,Vector3 at) => p.TeleportOwnerClientRpc(SectorWorld.Instance.SurfacePoint(at,.15f));
        void Clear() { foreach(var e in AstralEnemy.Snapshot) if(e && e!=boss && e.IsSpawned && e.Health.Value>0 && e.HomeZone.Value==boss.HomeZone.Value) e.TakeDamage(1e6f); }
        IEnumerator Calm() { yield return Until(()=>{ for(int i=0;i<CibariusMoves.Slots;i++) if(boss.CibariusActing.Value[i].On) return false;return true; },"his attacks end",20); }
        static float Flat(Vector3 a,Vector3 b) { a.y=b.y=0;return Vector3.Distance(a,b); }

        IEnumerator Start()
        {
            Directory.CreateDirectory(output);File.WriteAllText(Path.Combine(output,peer ? "peer.txt" : "host.txt"),"");
            Application.runInBackground=true;Application.logMessageReceived+=OnLog;deadline=Time.realtimeSinceStartup+420;
            while(!UnityEngine.Rendering.SplashScreen.isFinished) yield return null;
            Screen.SetResolution(1120,700,FullScreenMode.Windowed);
            QualitySettings.vSyncCount=0;Application.targetFrameRate=60;
            session=AstralSession.Instance;session.Port=7861;session.Address="127.0.0.1:7861";session.RequestedSeed=4242;session.ForcedBiome=(int)BiomeId.Mycelium;
            if(peer) yield return Until(()=>Signaled("host-listening"),"the host",90);
            session.StartSession(!peer);
            if(!peer) Signal("host-listening");
            yield return Until(()=>AstralPlayer.Local && RunDirector.Instance && RunDirector.Instance.IsSpawned && RunDirector.Instance.Phase.Value==RunPhase.Sanctuary,"network startup",70);
            hero=AstralPlayer.Local;hero.enabled=false;Camera.main.GetComponent<OrbitCamera>().enabled=false;
            if(peer) { yield return Peer();yield break; }
            yield return Until(()=>RunDirector.Players.Length==2 && Signaled("peer-ready"),"the peer joins",70);
            mate=RunDirector.Players.First(p=>p!=hero);
            var run=RunDirector.Instance;var world=SectorWorld.Instance;
            run.JumpToBossFloor(BiomeId.Mycelium);yield return new WaitForSeconds(3);
            int end=world.Layout.End;Vector3 door=world.InnerPoint(end,world.Position(end)+Vector3.back*10);
            Stand(hero,door);Stand(mate,door+Vector3.right*2);
            yield return Until(()=>(boss=AstralEnemy.Live.FirstOrDefault(e=>e && e.IsSpawned && e.IsCibarius))!=null,"Cibarius spawns");
            yield return Until(()=>S.Phase==1,"the fight begins");
            boss.ReviewCibariusHold(600);
            pilot=gameObject.AddComponent<CibariusPilot>();pilot.Hero=hero;pilot.Boss=boss;Idle(true);Signal("boss");
            yield return Until(()=>Signaled("peer-sees-boss"),"the peer sees him");
            Check(Mathf.Abs(boss.HealthCap.Value/(boss.Spec.Health*4)-(1+(run.Sector.Value-1)*.15f+.35f))<.01f,"his health grows with the group ("+boss.HealthCap.Value.ToString("0")+")");

            // ---- The thread ties the two together ----
            Vector3 at=boss.transform.position;Stand(hero,at+Vector3.back*6);Stand(mate,at+Vector3.back*6+Vector3.right*2);yield return new WaitForSeconds(.5f);
            Forget();boss.ReviewCibariusAct(CibariusAct.Bond);yield return null;
            var m=boss.CibariusActing.Value[0];
            Check(m.Hero(0)!=0 && m.Hero(1)!=0 && m.Hero(0)!=m.Hero(1),"the thread ties the heroes to each other");
            yield return new WaitForSeconds(1);yield return Capture("thread");Signal("thread");
            yield return Until(()=>Signaled("peer-thread"),"the peer sees the thread",3);
            yield return Calm();Check(lost[0]>0 && lost[1]>0,"staying together hurts them both");
            yield return Answer(CibariusAct.Bond,"running apart snaps the thread");

            // ---- A mushroom each ----
            at=S.Home;Stand(hero,at+Vector3.back*4);Stand(mate,at+Vector3.back*4+Vector3.right*2);yield return new WaitForSeconds(.4f);
            Idle(true);boss.ReviewCibariusAct(CibariusAct.Shade);yield return null;m=boss.CibariusActing.Value[0];
            Check(m.Count==2,"one mushroom for each hero");
            Stand(hero,CibariusActs.Shelter(m,0)+Vector3.right*.7f);Stand(mate,CibariusActs.Shelter(m,0)+Vector3.left*1.3f);yield return new WaitForSeconds(.6f);Forget();
            yield return new WaitForSeconds(.8f);yield return Capture("mushrooms");yield return Calm();
            Check(lost[0]<=0 && lost[1]>0,"a mushroom covers only the hero closest to its stalk");
            yield return Answer(CibariusAct.Shade,"under a mushroom each, both are dry");

            // ---- The relay of two ----
            Idle(true);boss.TakeWeaponDamage(boss.HealthCap.Value,hero);
            yield return Until(()=>S.Mode==CibariusMode.Ring,"first puzzle",25);Clear();
            Stand(mate,S.Home+CibariusArena.Gap(boss.CibariusAnchor,S.First,S.Second)*4);
            Stand(hero,CibariusArena.Reflector(boss.CibariusAnchor,S.First));
            yield return Until(()=>S.Hop==1,"the first reflector sends the wave on",6);
            int second=S.Second;Stand(hero,CibariusArena.Reflector(boss.CibariusAnchor,second));
            yield return new WaitForSeconds(.5f);Check((boss.CibariusArmed.Value&(8<<second))!=0 && (boss.CibariusArmed.Value&(1<<second))==0,"the reflector does not answer the hero who has just sent the wave");
            yield return Capture("burnt");
            yield return Until(()=>S.Has(S.Missed,second),"one hero cannot carry the wave alone in a group",6);
            // The mate falls while the wave is on its way: the one left may carry it after all.
            yield return Until(()=>S.Mode==CibariusMode.Ring && S.Missed==0 && S.Hop==0,"next series",8);
            Stand(mate,S.Home-CibariusArena.Direction(boss.CibariusAnchor,S.First)*1.2f);Stand(hero,CibariusArena.Reflector(boss.CibariusAnchor,S.First));
            yield return Until(()=>S.Hop==1,"the wave goes on again",6);
            double due=S.HopDue;mate.Health.Value=0;yield return new WaitForSeconds(.2f);
            Check(S.HopDue>due && S.Team==1,"when a hero falls, the wave waits for whoever is left");
            pilot.Idle=false;
            yield return Until(()=>S.Mode==CibariusMode.Sag,"the hero who is left carries it alone",10);
            mate.Recover(1);if(mate.Health.Value<=0) mate.Health.Value=mate.MaxHealth;
            yield return Until(()=>S.Mode==CibariusMode.Window,"window",5);boss.TakeWeaponDamage(boss.HealthCap.Value,hero);
            yield return Until(()=>S.Phase==2 && S.Mode==CibariusMode.Roam,"phase 2",12);

            // ---- Chains against two ----
            Idle(false);Forget();boss.ReviewCibariusHold(.5);yield return new WaitForSeconds(26);
            Log("note phase 2 against two: the heroes lost "+lost[0].ToString("0")+" and "+lost[1].ToString("0")+" in 26 s"+struck);
            Check(lost[0]<=70 && lost[1]<=90,"the chains leave a way out for both");
            boss.ReviewCibariusHold(600);yield return Calm();
            boss.TakeWeaponDamage(boss.HealthCap.Value,hero);
            yield return Until(()=>S.Mode==CibariusMode.Ring,"second puzzle",25);Clear();
            int tries=0,serial=-1;uint firstSender=0;bool passed=false;float until=Time.realtimeSinceStartup+80;
            while(S.Mode!=CibariusMode.Sag && Time.realtimeSinceStartup<until)
            {
                if(S.Serial!=serial) { serial=S.Serial;tries++;firstSender=0; }
                if(S.Hop==1) firstSender=S.Sender;else if(S.Hop==2 && firstSender!=0) passed|=S.Sender!=firstSender;
                yield return null;
            }
            Check(S.Mode==CibariusMode.Sag && passed,"two heroes hand the wave to each other round three reflectors (series tried: "+tries+")");
            Signal("relay");Check(tries<=4,"it does not take them many tries");
            yield return Until(()=>S.Mode==CibariusMode.Window,"window",5);boss.TakeWeaponDamage(boss.HealthCap.Value,hero);
            yield return Until(()=>S.Phase==3 && S.Mode==CibariusMode.Roam,"phase 3",12);

            // ---- The mate leaves ----
            boss.ReviewCibariusHold(600);boss.TakeWeaponDamage(boss.HealthCap.Value,hero);
            yield return Until(()=>S.Mode==CibariusMode.Ring,"third puzzle",25);Clear();Signal("leave");
            yield return Until(()=>RunDirector.Players.Length==1,"the mate leaves",20);
            yield return Until(()=>S.Mode==CibariusMode.Sag,"the last puzzle is solved by the one who stayed",80);
            Check(errors==0,"no errors in the log / "+firstError);
            Log("DONE "+checks+" checks, "+failed+" failed");session.Manager.Shutdown();yield return new WaitForSeconds(1);Application.Quit(failed>0 ? 1 : 0);
        }
        IEnumerator Answer(CibariusAct act,string message)
        {
            for(int attempt=0;attempt<3;attempt++)
            {
                Vector3 at=boss.transform.position;Idle(true);Stand(hero,at+Vector3.back*6);Stand(mate,at+Vector3.back*6+Vector3.right*2);yield return new WaitForSeconds(.5f);
                Idle(false);Forget();boss.ReviewCibariusAct(act);yield return null;yield return Calm();
                if(lost[0]+lost[1]<=0) break;
                Log("note "+act+" try "+(attempt+1)+" cost "+lost[0].ToString("0")+" and "+lost[1].ToString("0"));
            }
            Check(lost[0]+lost[1]<=0,message);
        }

        IEnumerator Peer()
        {
            Signal("peer-ready");
            yield return Until(()=>Signaled("boss") && (boss=AstralEnemy.Live.FirstOrDefault(e=>e && e.IsSpawned && e.IsCibarius))!=null,"the boss on the peer",90);
            pilot=gameObject.AddComponent<CibariusPilot>();pilot.Hero=hero;pilot.Boss=boss;pilot.Idle=true;
            yield return Until(()=>boss.GetComponent<CibariusVisual>() && boss.GetComponentInChildren<SkinnedMeshRenderer>(),"his body on the peer");Signal("peer-sees-boss");
            yield return Until(()=>Signaled("thread") || boss.GetComponent<CibariusVisual>().Floor.Shown(CibariusArenaVisual.Knot)>0,"the thread on the peer",60);
            Check(boss.GetComponent<CibariusVisual>().Floor.Shown(CibariusArenaVisual.Knot)>0,"the peer sees the thread");Signal("peer-thread");yield return Capture("thread");
            bool orb=false,hoop=false,stain=false;float shot=0;
            while(!Signaled("leave"))
            {
                var floor=boss ? boss.GetComponent<CibariusVisual>()?.Floor : null;
                if(floor!=null) { bool now=floor.Shown(CibariusArenaVisual.Orb)>0;if(now && !orb) { yield return new WaitForSeconds(.4f);yield return Capture("relay"); }orb|=now;hoop|=floor.Shown(CibariusArenaVisual.Hoop)>0;stain|=floor.Shown(CibariusArenaVisual.Bowl)>0; }
                if(Time.realtimeSinceStartup>shot) { shot=Time.realtimeSinceStartup+20;Log("note "+(boss ? S.Mode+" "+S.Phase : "no boss")+" health "+hero.Health.Value.ToString("0")); }
                yield return null;
            }
            Check(orb && hoop && stain,"the peer sees the wave, the rings and the reflectors");
            Check(errors==0,"no errors in the peer's log / "+firstError);
            Log("DONE "+checks+" checks, "+failed+" failed");session.Manager.Shutdown();yield return new WaitForSeconds(.5f);Application.Quit(failed>0 ? 1 : 0);
        }
    }
}
#endif
