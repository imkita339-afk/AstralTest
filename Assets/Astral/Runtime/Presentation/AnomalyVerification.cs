#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.IO;
using System.Linq;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    // Development review of the three anomalies: a host walks into the end site of the second waste chute floor through
    // RunDirector's own entry and plays all four phases: the entrance, single attacks, a seam, the double, the charge,
    // the common window, a miss that keeps the seam, two seams with two charges, two seams with one, the balance of the
    // bars and the end of all three. Run a Development player with -astral-anomaly-review <dir>. With -astral-anomaly-acts
    // only their own attacks are played; AnomalyPairVerification plays the fight of two.
    internal sealed class AnomalyVerification : MonoBehaviour
    {
        string output;int checks,errors;string firstError;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Initialize()
        {
            var args=Environment.GetCommandLineArgs();int option=Array.IndexOf(args,"-astral-anomaly-review");
            if(option<0 || option+1>=args.Length || args.Contains("-astral-anomaly-pair")) return;
            new GameObject("Anomaly verification").AddComponent<AnomalyVerification>().output=args[option+1];
        }
        string FileAt(string name) => Path.Combine(output,name);
        void Log(string line) => File.AppendAllText(FileAt("Anomalies.txt"),line+"\n");
        void Check(bool value,string message)
        {
            Log((value ? "PASS " : "FAIL ")+message);
            if(!value) { Application.Quit(1);throw new Exception(message); }checks++;
        }
        IEnumerator Until(Func<bool> predicate,string label,float seconds=45)
        {
            float deadline=Time.realtimeSinceStartup+seconds;
            while(!predicate())
            {
                Refill();
                if(Time.realtimeSinceStartup>deadline) { Check(false,label+" timeout / "+(lead ? S.Mode+" phase "+S.Phase+" torn "+S.Torn+" floors "+S.Floors : "none"));yield break; }
                yield return null;
            }
        }
        IEnumerator Hold(float seconds) { float until=Time.realtimeSinceStartup+seconds;while(Time.realtimeSinceStartup<until) { Refill();yield return null; } }
        IEnumerator Capture(string name) { yield return new WaitForEndOfFrame();ScreenCapture.CaptureScreenshot(FileAt(name));yield return null;yield return null; }
        void OnLog(string text,string trace,LogType type)
        {
            if(type!=LogType.Error && type!=LogType.Exception && type!=LogType.Assert) return;
            errors++;firstError??=text+"\n"+trace;
        }

        AstralPlayer player;AstralEnemy bent,lead,maw;
        AnomalyState S => lead.Anomaly.Value;
        double Now => lead.NetworkManager.ServerTime.Time;
        void Refill() { if(player && player.Health.Value>0 && player.Health.Value<player.MaxHealth) player.Health.Value=player.MaxHealth; }
        void Face(Vector3 way) { way.y=0;if(way.sqrMagnitude>.01f) player.transform.rotation=Quaternion.LookRotation(way); }
        void Stand(Vector3 point) { player.TeleportOwnerClientRpc(SectorWorld.Instance.SurfacePoint(point,.15f)); }
        static Vector3 Flat(Vector3 v) { v.y=0;return v; }
        void Look(Vector3 from,float height,Vector3 at,float lift=1.6f)
        {
            var cam=Camera.main.transform;cam.position=SectorWorld.Instance.SurfacePoint(from)+Vector3.up*height;cam.LookAt(at+Vector3.up*lift);
        }
        void Overview() => Look(S.Center-S.Axis*(S.Radius*.95f),17,S.Center+S.Axis*2,0);
        void Portrait(AstralEnemy e,float distance,float height,float lift,float turn=25)
        {
            Vector3 d=Quaternion.AngleAxis(turn,Vector3.up)*e.transform.forward;Look(e.transform.position+d*distance,height,e.transform.position,lift);
        }
        // Where a hero should stand so that the Maw crosses every whole seam of the lane it is heading for.
        Vector3 Behind()
        {
            int i=-1;for(int k=0;k<S.Seams;k++) if(S.Whole(k)) { i=k;break; }
            if(i<0) return player.transform.position;
            Vector3 mid=(S.A(i)+S.B(i))*.5f,last=mid;
            float side=Vector3.Dot(maw.transform.position-mid,S.Axis)>0 ? -1 : 1;
            for(int k=0;k<S.Seams;k++)
            {
                Vector3 m=(S.A(k)+S.B(k))*.5f;
                if(S.Whole(k) && Mathf.Abs(Vector3.Dot(m-mid,S.Side))<1 && Vector3.Dot(m-last,S.Axis)*side>0) last=m;
            }
            return last+S.Axis*side*3.4f;
        }
        // Stands so that the Watcher's line runs through a dark seam (or, light=false, well away from it).
        IEnumerator Light(bool light=true,string capture=null)
        {
            yield return Until(()=>S.Mode==AnomalyMode.Ignite,"lighting the seam",90);
            float deadline=Time.realtimeSinceStartup+60;
            while(S.Mode==AnomalyMode.Ignite)
            {
                if(Time.realtimeSinceStartup>deadline) { Check(false,"the Watcher keeps aiming");yield break; }
                if(S.AimAt>0 && S.Dark)
                {
                    int i=0;while(i<S.Seams && (!S.Whole(i) || S.IsLit(i))) i++;
                    Vector3 mid=(S.A(i)+S.B(i))*.5f,d=Flat(mid-lead.transform.position).normalized;
                    Stand(light ? mid+d*1.8f : lead.transform.position-d*3);
                    if(capture!=null) { yield return Hold(.9f);Overview();yield return Capture(capture+"-aim.png"); }
                    yield return Until(()=>S.AimAt<=0 || S.Mode!=AnomalyMode.Ignite,"the line is loosed",8);
                    yield return Hold(.3f);
                    if(light) Stand(mid+d*1.8f+Vector3.Cross(Vector3.up,d)*3);
                    if(capture!=null && light) { yield return Until(()=>S.Lit!=0 || S.Lines==0,"the line lands",4);yield return Hold(.15f);Look(mid-S.Axis*8+S.Side*3,4.5f,mid,.6f);yield return Capture(capture+"-lit.png");capture=null; }
                }
                Refill();yield return null;
            }
        }
        // The common window: which attacks they answer with.
        IEnumerator Fight(float seconds,string capture)
        {
            float until=Time.realtimeSinceStartup+seconds;int seen=0,pairs=0;
            while(Time.realtimeSinceStartup<until && S.Mode==AnomalyMode.Open)
            {
                int now=(S.Lines>0 ? 1 : 0)|(S.Lunge!=0 ? 2 : 0)|(S.Bite!=0 ? 4 : 0)|(S.Slashes>0 ? 8 : 0)|(S.BentAct.On ? 16 : 0)|(S.WatcherAct.On ? 32 : 0)|(S.MawAct.On ? 64 : 0);
                int fresh=now&~seen;seen|=now;
                if((now&(now-1))!=0) pairs++;
                if(fresh!=0) { yield return Hold(.45f);Overview();yield return Capture(capture+"-"+now+".png"); }
                Refill();yield return null;
            }
            attacks=seen;paired=pairs>0;
        }
        int attacks;bool paired;
        // Each of their own attacks, once as it should be answered and once not.
        int hurt;
        Vector3 InCage(float ahead,float aside=0)
        {
            var m=S.BentAct;Vector3 f=AnomalyActs.Ahead(m.Turn+m.Side*90);return m.From+f*ahead+Vector3.Cross(Vector3.up,f)*aside;
        }
        IEnumerator Act(AnomalyAct act,string name,bool safe,Action<AnomalyMove,double> dodge,float shot=-.12f,float shot2=.3f)
        {
            yield return Until(()=>!S.Busy && S.Mode==AnomalyMode.Skirmish,"between attacks",25);
            Vector3 stand=S.Center+S.Axis*(act==AnomalyAct.Breath ? -1 : 1)*3;Stand(stand);yield return Hold(.15f);
            yield return Until(()=>!S.Busy && S.Mode==AnomalyMode.Skirmish,"a free moment",25);
            lead.ReviewAct(act);int before=hurt;bool one=false,two=false;
            int who=AnomalyRules.Owner(act);
            AnomalyMove Move() => who==0 ? S.BentAct : who==1 ? S.WatcherAct : S.MawAct;
            yield return null;
            while(Move().Kind==act)
            {
                var m=Move();dodge?.Invoke(m,Now);Refill();
                if(!safe && !one && Now>m.At+shot) { one=true;Frame(act,m);yield return Capture("a-"+name+"-1.png"); }
                else if(!safe && !two && Now>m.At+shot2) { two=true;Frame(act,m);yield return Capture("a-"+name+"-2.png"); }
                else yield return null;
            }
            int hits=hurt-before;
            Check(safe ? hits==0 : hits>0,name+(safe ? ": answered, nobody is hurt ("+hits+")" : ": ignored, it strikes ("+hits+")"));
        }
        void Frame(AnomalyAct act,AnomalyMove m)
        {
            if(act>=AnomalyAct.Halves)
            {
                if(act==AnomalyAct.Halves || act==AnomalyAct.Eclipse || act==AnomalyAct.Bond) { Overview();return; }
                Vector3 mid=act==AnomalyAct.Dial ? m.From : act==AnomalyAct.Away ? (lead.transform.position+player.transform.position)*.5f : player.transform.position;
                Look(mid-S.Axis*14+S.Side*3,act==AnomalyAct.Dial ? 9 : 7,mid,.8f);return;
            }
            Vector3 at=act<=AnomalyAct.Storm && act!=AnomalyAct.Cage ? (bent.transform.position+player.transform.position)*.5f : act==AnomalyAct.Cage ? m.From : act==AnomalyAct.Copies ? S.Center : act<=AnomalyAct.Run ? (lead.transform.position+player.transform.position)*.5f : m.From;
            float far=act==AnomalyAct.Copies ? 21 : act==AnomalyAct.Pull || act==AnomalyAct.Breath ? 15 : 12;
            Look(at-S.Axis*far+S.Side*4,far*.55f,at,.8f);
        }
        IEnumerator Acts()
        {
            player.Health.OnValueChanged+=Hurt;
            yield return Act(AnomalyAct.Wave,"wave",false,null,-.1f,.3f);
            yield return Act(AnomalyAct.Wave,"wave",true,(m,now)=>{ for(int k=0;k<3;k++) if(m.Yaw[k]!=AnomalyActs.Unset && now<AnomalyActs.WaveAt(m,k) && now>AnomalyActs.WaveAt(m,k)-.1) { Vector3 d=AnomalyActs.Ahead(m.Yaw[k]);Stand(m.From+d*6+Vector3.Cross(Vector3.up,d)*(k%2==0 ? 3 : -3)); } });
            yield return Act(AnomalyAct.Cage,"cage",false,null,-.1f,1.1f);
            yield return Act(AnomalyAct.Cage,"cage",true,(m,now)=>{ if(now>m.At+.3 && now<m.At+.6) Stand(InCage(AnomalyActs.CageWide+3)); });
            yield return Act(AnomalyAct.Storm,"storm",false,(m,now)=>{ if(now<m.At-.5) Stand(m.From+S.Axis*4); },-.1f,.7f);
            yield return Act(AnomalyAct.Storm,"storm",true,(m,now)=>{ if(now<m.At) Stand(m.From+(S.Center-m.From).normalized*(AnomalyActs.StormRadius+2.5f)); });
            yield return Act(AnomalyAct.Still,"still",false,(m,now)=>{ if(now>m.At) Stand(S.Center+S.Axis*(3+(float)(now-m.At)*6)); },-.5f,.12f);
            yield return Act(AnomalyAct.Still,"still",true,null);
            yield return Act(AnomalyAct.Run,"run",false,null,-.5f,.12f);
            yield return Act(AnomalyAct.Run,"run",true,(m,now)=>{ if(now>m.At-.2) Stand(S.Center+S.Axis*(3+(float)(now-m.At)*7)); });
            yield return Act(AnomalyAct.Copies,"copies",false,null,-.1f,.1f);
            yield return Act(AnomalyAct.Copies,"copies",true,(m,now)=>{ for(int k=0;k<3;k++) if(m.Yaw[k]!=AnomalyActs.Unset && now<AnomalyActs.CopyAt(m,k) && now>AnomalyActs.CopyAt(m,k)-.2) { Vector3 a=AnomalyActs.Copy(S,m,k),d=AnomalyActs.Ahead(m.Yaw[k]);Stand(a+d*9+Vector3.Cross(Vector3.up,d)*2.5f); } });
            Vector3 pulled=Vector3.zero;
            yield return Act(AnomalyAct.Pull,"pull",false,(m,now)=>{ if(now<m.At) { pulled=AnomalyActs.Pull(m,m.From+S.Axis*8,now);Stand(m.From+S.Axis*3); } },-.4f,.12f);
            Check(Vector3.Dot(pulled,S.Axis)<-4 && pulled.magnitude<7,"the pull is weaker than a hero's run ("+pulled.magnitude.ToString("0.0")+")");
            yield return Act(AnomalyAct.Pull,"pull",true,(m,now)=>{ if(now<m.At) Stand(m.From+(S.Center-m.From).normalized*7); });
            float under=1;
            yield return Act(AnomalyAct.Dive,"dive",false,(m,now)=>{ if(AnomalyActs.Under(m,now)>=1) under=maw.TakeWeaponDamage(1,player); },-.3f,.3f);
            Check(under==0,"nothing reaches Vorat under the floor");
            yield return Act(AnomalyAct.Dive,"dive",true,(m,now)=>{ if(now>m.At-.4) Stand(m.From+(S.Center+S.Axis*5-m.From).normalized*(AnomalyActs.WaveRun+3)); });
            yield return Act(AnomalyAct.Breath,"breath",false,(m,now)=>{ if(now<m.At) Stand(m.From+AnomalyActs.Ahead(m.Turn)*7); },-.1f,.6f);
            yield return Act(AnomalyAct.Breath,"breath",true,(m,now)=>{ Stand(m.From-AnomalyActs.Ahead(m.Turn)*4); });
            yield return NewActs();
            player.Health.OnValueChanged-=Hurt;
        }
        IEnumerator NewActs()
        {
            Vector3 Beside(AnomalyMove m,int side,float far) => m.From+AnomalyActs.Ahead(m.Turn)*side*far;
            yield return Act(AnomalyAct.Halves,"halves",false,(m,now)=>{ if(now<m.At) Stand(Beside(m,m.Side,2)); },-.15f,.16f);
            yield return Act(AnomalyAct.Halves,"halves",true,(m,now)=>Stand(Beside(m,now<m.At+.2 ? -m.Side : m.Side,2)));
            // A hop is enough: the hand is low.
            yield return Act(AnomalyAct.Dial,"dial",false,(m,now)=>{ if(now<m.At) Stand(m.From+(S.Center-m.From).normalized*6); },-.25f,1.1f);
            yield return Act(AnomalyAct.Dial,"dial",true,(m,now)=>
            {
                Vector3 o=Flat(player.transform.position-m.From);bool close=false;
                for(int k=0;k<2;k++) close|=Vector3.Angle(o,AnomalyActs.Ahead(AnomalyActs.DialYaw(m,now)+k*180))<24;
                Vector3 spot=SectorWorld.Instance.SurfacePoint(m.From+(S.Center-m.From+S.Axis*.1f).normalized*6);
                player.TeleportOwnerClientRpc(spot+Vector3.up*(close ? 1.2f : .1f));
            });
            yield return Act(AnomalyAct.Away,"away",false,(m,now)=>Face(lead.transform.position-player.transform.position),-.5f,.14f);
            yield return Act(AnomalyAct.Away,"away",true,(m,now)=>Face(player.transform.position-lead.transform.position));
            Vector3 Shadow(AnomalyMove m)
            {
                Vector3 best=m.From;float room=-1;
                for(int i=0;i<2;i++)
                {
                    Vector3 from=AnomalyActs.Shade(m,i),d=AnomalyActs.ShadeWay(m,i);float far=Vector3.Distance(from,AnomalyArena.Along(S,from,d));
                    if(far>room) { room=far;best=from+d*Mathf.Min(2.4f,far*.6f); }
                }
                return best;
            }
            yield return Act(AnomalyAct.Eclipse,"eclipse",false,(m,now)=>{ if(now<m.At) Stand(m.From+(S.Center-m.From+S.Axis*.1f).normalized*2); },-.25f,.14f);
            yield return Act(AnomalyAct.Eclipse,"eclipse",true,(m,now)=>{ if(now<m.At+.3) Stand(Shadow(m)); });
            yield return Act(AnomalyAct.Shower,"shower",false,null,.55f,1.2f);
            yield return Act(AnomalyAct.Shower,"shower",true,(m,now)=>{ float a=(float)(now-m.At)*55;Stand(S.Center+AnomalyActs.Ahead(a)*Mathf.Min(8,S.Radius-3)); });
            yield return Act(AnomalyAct.Bond,"bond",false,null,-.7f,.12f);
            yield return Act(AnomalyAct.Bond,"bond",true,(m,now)=>{ if(now<m.At+.1 && now>m.At-.5) Stand(m.From); });
            Check(S.MawAct.Other==0 && S.WatcherAct.Other==0,"a lone hero is tied to a star and gets one order");
        }
        // How many of their own attacks run at once, over the skirmish of a phase.
        IEnumerator Chains(int phase,string capture)
        {
            int most=0,kinds=0;float until=Time.realtimeSinceStartup+30;
            while(Time.realtimeSinceStartup<until && S.Mode==AnomalyMode.Skirmish)
            {
                int n=(S.BentAct.On ? 1 : 0)+(S.WatcherAct.On ? 1 : 0)+(S.MawAct.On ? 1 : 0);
                if(S.BentAct.On && S.WatcherAct.On) Check(AnomalyRules.Together(S.BentAct.Kind,S.WatcherAct.Kind),"Delin's "+S.BentAct.Kind+" goes with Intuetur's "+S.WatcherAct.Kind);
                if(S.BentAct.On && S.MawAct.On) Check(AnomalyRules.Together(S.BentAct.Kind,S.MawAct.Kind),"Delin's "+S.BentAct.Kind+" goes with Vorat's "+S.MawAct.Kind);
                if(S.WatcherAct.On && S.MawAct.On) Check(AnomalyRules.Together(S.WatcherAct.Kind,S.MawAct.Kind),"Intuetur's "+S.WatcherAct.Kind+" goes with Vorat's "+S.MawAct.Kind);
                if(n>most) { most=n;if(n>1) { yield return Hold(.3f);Overview();yield return Capture(capture+"-chain"+n+".png"); } }
                kinds=Mathf.Max(kinds,n);
                float wait=Time.realtimeSinceStartup+.2f;while(Time.realtimeSinceStartup<wait) { Refill();yield return null; }
            }
            Check(most>=2,"phase "+phase+": their own attacks overlap (up to "+most+")");
        }
        void Hurt(float a,float b) { if(b<a-.01f) hurt++; }
        IEnumerator Bait(bool right=true)
        {
            yield return Until(()=>S.Mode==AnomalyMode.Mark,"the mark",90);
            yield return Until(()=>Now>S.LockAt-1.4,"the ring closes",12);
            Stand(right ? Behind() : S.Center+S.Side*(S.Radius-3)+S.Axis*0);
            yield return Until(()=>S.Mode==AnomalyMode.Charge,"the eyes go out",8);
            Vector3 off=Vector3.Cross(Vector3.up,Flat(S.To-S.From).normalized)*(AnomalyArena.ChargeHalf+2.2f);
            if(Vector3.Dot(S.Mark+off-S.Center,S.Center-S.Mark)<0 && (S.Mark+off-S.Center).magnitude>S.Radius-1) off=-off;
            yield return Hold(.25f);Stand(S.Mark+off);
            returned=false;
            if(!AnomalyRules.Returns(S.Phase)) yield break;
            float until=Time.realtimeSinceStartup+6;
            while(S.Mode==AnomalyMode.Charge && S.Turned==0 && Time.realtimeSinceStartup<until) { Refill();yield return null; }
            if(S.Mode!=AnomalyMode.Charge) yield break;   // the last charge does not come back
            returned=true;
            if(!shownReturn) { shownReturn=true;yield return Hold(.5f);Overview();yield return Capture("17b-return.png"); }
            Vector3 way=Flat(S.To-S.From).normalized,side=Vector3.Cross(Vector3.up,way)*4;Vector3 spot=S.From+way*6;
            Stand((spot+side-S.Center).magnitude<(spot-side-S.Center).magnitude ? spot+side : spot-side);
        }
        bool returned,shownReturn;
        void Cut(AstralEnemy e,float percent) { e.Health.Value=e.HealthCap.Value*percent; }
        void CutAll(float percent) { Cut(bent,percent);Cut(lead,percent);Cut(maw,percent); }

        IEnumerator Start()
        {
            Directory.CreateDirectory(output);
            File.WriteAllText(FileAt("Anomalies.txt"),"");
            Application.logMessageReceived+=OnLog;
            while(!UnityEngine.Rendering.SplashScreen.isFinished) yield return null;
            Screen.SetResolution(1440,900,FullScreenMode.Windowed);
            var session=AstralSession.Instance;
            session.Port=7859;session.Address="127.0.0.1:7859";session.RequestedSeed=6161;session.ForcedBiome=(int)BiomeId.WasteChute;
            session.StartSession(true);
            yield return Until(()=>AstralPlayer.Local && RunDirector.Instance && RunDirector.Instance.IsSpawned,"network startup");
            player=AstralPlayer.Local;player.enabled=false;
            var run=RunDirector.Instance;Camera.main.GetComponent<OrbitCamera>().enabled=false;
            var world=SectorWorld.Instance;
            yield return new WaitForSeconds(1);
            run.JumpToBossFloor(BiomeId.WasteChute);
            yield return new WaitForSeconds(1);
            yield return Until(()=>world.Layout!=null && run.Floor.Value.LocalFloor==TowerRoute.FloorsPerStage,"boss floor");
            Check(AnomalyArena.Hosts(world,run.Floor.Value),"the second waste chute floor hosts the anomalies at its end site");
            Check(!AnomalyArena.Hosts(world,new RunFloorState{LocalFloor=1}) && !KaraxArena.Hosts(world,run.Floor.Value) && !CibariusArena.Hosts(world,run.Floor.Value),"other floors keep their own ends");
            int end=world.Layout.End;Vector3 center=world.SurfacePoint(world.Position(end));
            Stand(world.InnerPoint(end,world.ApproachPoint(end)));
            yield return Until(()=>(lead=AstralEnemy.AnomalyLead)!=null,"the anomalies spawn");
            bent=AstralEnemy.AnomalyOf(AnomalyKind.Bent);maw=AstralEnemy.AnomalyOf(AnomalyKind.Maw);
            Check(bent && maw && bent.Boss.Value && lead.Boss.Value && maw.Boss.Value,"all three come at once");
            yield return Until(()=>S.Phase==1,"the fight starts");
            Log("radius "+S.Radius.ToString("0.0")+" gap "+S.Gap.ToString("0.0")+" health "+lead.HealthCap.Value);
            Check(new[]{bent,lead,maw}.All(e=>e.GetComponentInChildren<SkinnedMeshRenderer>()),"authored bodies are presented");
            Check(lead.TakeWeaponDamage(50,player)==0,"nobody is hurt during the entrance");
            yield return Hold(1.4f);Overview();yield return Capture("01-entrance.png");
            yield return Hold(1.6f);Look(S.Center-S.Axis*13,3.2f,S.Center,2.4f);yield return Capture("02-trio.png");
            yield return Until(()=>S.Mode==AnomalyMode.Skirmish,"single attacks",10);
            Portrait(bent,8.5f,3.2f,3);yield return Capture("03-bent.png");
            Portrait(lead,8,3,3);yield return Capture("04-watcher.png");
            Portrait(maw,8,3,1.8f,50);yield return Capture("05-maw.png");
            float cap=lead.HealthCap.Value;
            float covered=bent.TakeWeaponDamage(10,player);
            Check(covered>0 && covered<5,"a covered anomaly takes a small share ("+covered.ToString("0.0")+" of 10)");
            yield return Acts();
            if(Environment.GetCommandLineArgs().Contains("-astral-anomaly-acts"))
            { Check(errors==0,"no errors or exceptions in the log / "+firstError);Log("DONE "+checks+" checks");Application.Quit(0);yield break; }
            yield return Until(()=>S.Lines>0,"the Watcher's line",60);
            yield return Hold(.5f);Look(S.LineFrom+S.LineDir*14+S.Side*3,5,S.LineFrom,1.5f);yield return Capture("06-line.png");
            yield return Until(()=>S.Lunge!=0,"the Maw's lunge",60);
            yield return Hold(.55f);Look(S.LungeTo+Flat(S.LungeTo-S.LungeFrom).normalized*5+S.Side*2,5,S.LungeFrom,1.2f);yield return Capture("07-lunge.png");

            // I: the seam, the double, the charge, the window.
            yield return Until(()=>S.Mode==AnomalyMode.Carve && S.SlamAt>0,"the Bent cuts",60);
            Portrait(bent,7,4,3.4f,35);yield return Hold(.8f);yield return Capture("08-finger.png");
            yield return Until(()=>S.Shown!=0,"the seam opens",5);
            Look(S.HandPoint-S.Axis*2,3.4f,bent.transform.position,3.6f);yield return Hold(.5f);yield return Capture("09-drawing.png");
            yield return Hold(.1f);Look((S.A0+S.B0)*.5f-S.Axis*11,5,(S.A0+S.B0)*.5f,1.6f);yield return Capture("09b-seam.png");
            yield return Until(()=>S.Mode==AnomalyMode.Ignite,"the seam waits for a line",5);
            Check(S.Dark && S.Lit==0,"the seam is dark until a line runs through it");
            yield return Light(true,"09");
            Check(S.Lit==1,"the Watcher's line sets the seam alight");
            yield return Until(()=>S.Mode==AnomalyMode.Mark,"the mark");
            yield return Hold(1.6f);Overview();yield return Capture("10-mark.png");
            yield return Until(()=>S.Mode==AnomalyMode.Charge,"the double stands",6);
            Check(S.Hand!=0 && (AnomalyArena.Bare(S)&3)==3,"the shadow leaves the Bent, the Watcher holds the double");
            yield return Hold(.55f);Look(S.Mark+Flat(S.Mark-S.From).normalized*7+S.Side*3.5f,3.4f,S.Mark,1.4f);yield return Capture("11-double.png");
            float full=bent.TakeWeaponDamage(10,player);
            Check(full>8,"the Bent's bare flank takes the whole hit ("+full.ToString("0.0")+" of 10)");
            yield return Hold(.15f);Overview();yield return Capture("12-strip.png");
            yield return Until(()=>S.Torn!=0,"the Maw tears the seam",6);
            Look(S.To+Flat(S.To-S.From).normalized*5+S.Side*4,4,S.From,1.5f);yield return Capture("13-rush.png");
            yield return Until(()=>S.Mode==AnomalyMode.Open,"all three open",6);
            Check(AnomalyArena.Bare(S)==7,"the common window bares everyone");
            yield return Hold(.6f);Overview();yield return Capture("14-open.png");
            Portrait(bent,7,2.4f,1.8f);yield return Capture("14b-bent-open.png");Portrait(maw,6.5f,2.2f,1,35);yield return Capture("14c-maw-open.png");Portrait(lead,7,2.4f,2.4f);yield return Capture("14d-watcher-open.png");
            Stand(S.Center);yield return Fight(5,"14e-fight");
            int kinds=0;for(int k=attacks;k!=0;k&=k-1) kinds++;
            Check(kinds>=2,"they fight back in the common window ("+kinds+" kinds of attacks"+(paired ? ", some at once)" : ")"));
            // The bars: the mark of the phase, the link, its release.
            lead.TakeDamage(1e5f,player);
            Check(Mathf.Abs(lead.Health.Value-cap*.75f)<.5f,"a bar stops at 75%");
            yield return Hold(.2f);
            Check(S.Linked!=0 && (S.GuardMask&2)!=0 && (S.OpenMask&2)==0,"a spread over 15 points guards the most wounded");
            Overview();yield return Hold(.5f);yield return Capture("15-link.png");
            Cut(bent,.8f);Cut(maw,.82f);yield return Hold(.2f);
            Check(S.Linked==0,"the guard returns at a spread of 10 points");
            Check(S.Hero2==0 && S.Aim2==0 && S.Twin==0,"a lone hero is never paired with anyone");
            bent.TakeDamage(1e5f,player);maw.TakeDamage(1e5f,player);
            yield return Hold(.1f);Check(S.Floors==7,"all three stand on the mark");
            yield return Until(()=>S.Phase==2 && S.Mode==AnomalyMode.Skirmish,"phase 2 begins after the window",30);

            // II: a dark seam is not torn and stays; alight, it is. Their own attacks run into one another.
            yield return Chains(2,"16a");
            yield return Light(false);
            Check(S.Dark && S.Mode==AnomalyMode.Mark,"the lines run out and the Maw comes anyway");
            yield return Bait();
            Vector3 seam=S.A0;
            yield return Until(()=>S.Mode==AnomalyMode.Rest || S.Mode==AnomalyMode.Open,"the charge ends",8);
            Check(S.Mode==AnomalyMode.Rest && S.Torn==0,"the Maw runs through a dark seam and leaves it whole");
            yield return Hold(.8f);Look(maw.transform.position+S.Side*8,4,maw.transform.position,1);yield return Capture("16-rest.png");
            float throat=maw.TakeWeaponDamage(10,player,maw.transform.position+maw.transform.forward*2);
            Check(throat>8,"the resting Maw shows its throat");
            yield return Light();
            yield return Bait();
            Check(S.A0==seam,"the same seam is tried again");
            yield return Until(()=>S.Mode==AnomalyMode.Open || S.Mode==AnomalyMode.Rest,"the second charge ends",8);
            Check(S.Mode==AnomalyMode.Open,"a double behind a burning seam opens all three");
            CutAll(.5f);
            yield return Until(()=>S.Phase==3 && S.Mode==AnomalyMode.Skirmish,"phase 3 begins",20);

            // III: two seams, two charges; the bars have to stay closer and the wounded mends.
            Cut(bent,.5f);Cut(lead,.5f);Cut(maw,.38f);yield return Hold(1.6f);
            Check(S.Linked!=0 && maw.Health.Value>maw.HealthCap.Value*.383f,"the third phase links at 12 points and closes the wounds of the guarded");
            CutAll(.5f);yield return Hold(.2f);
            yield return Until(()=>S.Mode==AnomalyMode.Ignite,"two seams are cut",90);
            Check(S.Seams==2 && S.Shown==3,"phase 3 cuts two seams");
            Overview();yield return Capture("17-two-seams.png");
            yield return Light();
            Check(S.Lit==3,"both seams are set alight");
            yield return Bait();
            yield return Until(()=>S.Mode!=AnomalyMode.Charge,"the first charge ends",8);
            Check(S.Torn!=0,"the first charge tears a seam");
            Check(returned,"the Maw turned round and ran back");
            if(S.Mode==AnomalyMode.Rest)
            {
                yield return Bait();
                yield return Until(()=>S.Mode!=AnomalyMode.Charge,"the second charge ends",8);
            }
            Check(S.Mode==AnomalyMode.Open,"two charges tear both seams");
            CutAll(.25f);
            yield return Until(()=>S.Phase==4 && S.Mode==AnomalyMode.Skirmish,"phase 4 begins",20);

            // IV: both seams in one charge; on 5% it ends all three.
            yield return Hold(2.5f);Overview();yield return Capture("18-dim.png");
            yield return Chains(4,"18b");
            yield return Light();
            yield return Bait();
            Check(S.Seams==2,"phase 4 cuts two seams in one lane");
            yield return Hold(.4f);Overview();yield return Capture("19-both.png");
            yield return Until(()=>S.Mode!=AnomalyMode.Charge,"the charge through both ends",8);
            Check(S.Mode==AnomalyMode.Open,"one charge tears both");
            Stand(S.Center);yield return Fight(7,"19b-fight");
            Check(paired,"in the last phase they strike together");
            foreach(var e in new[]{bent,lead,maw}) e.TakeDamage(1e6f,player);
            Check(new[]{bent,lead,maw}.All(e=>Mathf.Abs(e.Health.Value-cap*.05f)<.5f),"the last mark is 5%");
            yield return Light();
            yield return Bait();
            yield return Until(()=>S.Mode!=AnomalyMode.Charge,"the last charge ends",8);
            Check(S.Mode==AnomalyMode.Finale,"the last charge breaks the bond");
            Vector3 c=S.Center,axis=S.Axis;float radius=S.Radius;
            Overview();yield return Capture("20-finale.png");
            yield return Until(()=>!lead || !lead.IsSpawned,"they fall",6);
            Check(!bent.IsSpawned && !maw.IsSpawned,"all three fall in one moment");
            Check(run.BossDropReady.Value,"boss reward appears");
            Look(c-axis*(radius*.95f),17,c+axis*2,0);
            yield return new WaitForSeconds(1.7f);yield return Capture("21-death.png");
            yield return new WaitForSeconds(2f);yield return Capture("22-dissolve.png");
            yield return Until(()=>!GameObject.Find("Anomaly remains 0") && !GameObject.Find("Anomaly arena"),"remains and arena clean up",12);
            yield return Until(()=>run.Remaining.Value==0,"the site is cleared",5);
            Check(errors==0,"no errors or exceptions in the log / "+firstError);
            Log("DONE "+checks+" checks");
            Application.logMessageReceived-=OnLog;
            session.Manager.Shutdown();
            Application.Quit(0);
        }
    }
}
#endif
