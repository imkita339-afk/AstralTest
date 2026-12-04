#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.IO;
using System.Linq;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    // Development review of the three anomalies against two heroes, in two real processes: what they ask of a pair, and
    // that a hero who falls or leaves never makes the fight impossible for the other. Run two Development players with
    // -astral-anomaly-review <dir> -astral-anomaly-pair host, and the same with peer.
    internal sealed class AnomalyPairVerification : MonoBehaviour
    {
        string output;bool peer;int checks,errors;string firstError;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Initialize()
        {
            var args=Environment.GetCommandLineArgs();int option=Array.IndexOf(args,"-astral-anomaly-review"),pair=Array.IndexOf(args,"-astral-anomaly-pair");
            if(option<0 || pair<0 || pair+1>=args.Length) return;
            var v=new GameObject("Anomaly pair verification").AddComponent<AnomalyPairVerification>();v.output=args[option+1];v.peer=args[pair+1]=="peer";
        }
        string FileAt(string name) => Path.Combine(output,name);
        void Log(string line) => File.AppendAllText(FileAt(peer ? "Peer.txt" : "Pair.txt"),line+"\n");
        void Check(bool value,string message)
        {
            Log((value ? "PASS " : "FAIL ")+message);
            if(!value) { Application.Quit(1);throw new Exception(message); }checks++;
        }
        void Signal(string name) => File.WriteAllText(FileAt(name+".ready"),"ready");
        bool Signaled(string name) => File.Exists(FileAt(name+".ready"));
        IEnumerator Until(Func<bool> predicate,string label,float seconds=60)
        {
            float deadline=Time.realtimeSinceStartup+seconds;
            while(!predicate())
            {
                Refill();
                if(Time.realtimeSinceStartup>deadline) { Check(false,label+" timeout / "+(lead ? S.Mode+" phase "+S.Phase+" lit "+S.Lit+" volleys "+S.Volleys : "none"));yield break; }
                yield return null;
            }
        }
        IEnumerator Hold(float seconds) { float until=Time.realtimeSinceStartup+seconds;while(Time.realtimeSinceStartup<until) { Refill();yield return null; } }
        IEnumerator Capture(string name)
        {
            // The camera has only just come here: let the bodies be drawn.
            for(int i=0;i<12;i++) yield return null;
            yield return new WaitForEndOfFrame();ScreenCapture.CaptureScreenshot(FileAt(name));yield return null;yield return null;
        }
        void OnLog(string text,string trace,LogType type)
        {
            if(type!=LogType.Error && type!=LogType.Exception && type!=LogType.Assert) return;
            errors++;firstError??=text+"\n"+trace;
        }

        AstralPlayer one,two;AstralEnemy lead,maw;int hurtOne,hurtTwo;
        AnomalyState S => lead.Anomaly.Value;
        double Now => lead.ServerNow;
        void Refill() { if(!peer) foreach(var p in new[]{one,two}) if(p && p.IsSpawned && p.Health.Value>0 && p.Health.Value<p.MaxHealth) p.Health.Value=p.MaxHealth; }
        static void Stand(AstralPlayer p,Vector3 point) { if(p) p.TeleportOwnerClientRpc(SectorWorld.Instance.SurfacePoint(point,.15f)); }
        static Vector3 Flat(Vector3 v) { v.y=0;return v; }
        void Overview()
        {
            var cam=Camera.main.transform;cam.position=SectorWorld.Instance.SurfacePoint(S.Center-S.Axis*(S.Radius*.95f))+Vector3.up*17;cam.LookAt(S.Center+S.Axis*2);
        }
        Vector3 Mid(int i) => (S.A(i)+S.B(i))*.5f;
        // Where the Watcher's line to a hero runs through a seam, a little to one side of its middle.
        Vector3 Through(int i,float aside) { Vector3 d=Flat(Mid(i)-lead.transform.position).normalized;return Mid(i)+d*1.8f+Vector3.Cross(Vector3.up,d)*aside; }
        // A volley: both heroes take their places as soon as the eyes follow them.
        IEnumerator Volley(Func<(Vector3,Vector3)> places,string capture=null)
        {
            yield return Until(()=>S.AimAt>0 || S.Mode!=AnomalyMode.Ignite,"the eyes follow the heroes",30);
            if(S.Mode!=AnomalyMode.Ignite) yield break;
            var (a,b)=places();Stand(one,a);Stand(two,b);
            if(capture!=null) { yield return Hold(1);Overview();yield return Capture(capture); }
            yield return Until(()=>S.AimAt<=0 || S.Mode!=AnomalyMode.Ignite,"the lines are loosed",8);
            yield return Hold(.3f);
            Vector3 away=S.Center+S.Side*(S.Radius-3);Stand(one,away);Stand(two,away+S.Axis*3);
            yield return Until(()=>S.Lines==0,"the lines land",5);yield return Hold(.25f);
        }
        IEnumerator Free()
        {
            yield return Until(()=>!S.Busy && S.Mode==AnomalyMode.Skirmish,"between attacks",60);
        }

        IEnumerator Start()
        {
            Directory.CreateDirectory(output);File.WriteAllText(FileAt(peer ? "Peer.txt" : "Pair.txt"),"");
            Application.logMessageReceived+=OnLog;Application.runInBackground=true;
            while(!UnityEngine.Rendering.SplashScreen.isFinished) yield return null;
            Screen.SetResolution(1440,900,FullScreenMode.Windowed);
            var session=AstralSession.Instance;
            session.Port=7863;session.Address="127.0.0.1:7863";session.RequestedSeed=6161;session.ForcedBiome=(int)BiomeId.WasteChute;
            if(peer) yield return Until(()=>Signaled("host"),"the host",90);
            session.StartSession(!peer);
            if(!peer) Signal("host");
            yield return Until(()=>AstralPlayer.Local && RunDirector.Instance && RunDirector.Instance.IsSpawned,"network startup");
            one=AstralPlayer.Local;one.enabled=false;Camera.main.GetComponent<OrbitCamera>().enabled=false;
            if(peer) { yield return Peer();yield break; }
            yield return Until(()=>RunDirector.Players.Length==2,"the second hero",90);
            two=RunDirector.Players.First(p=>p!=one);
            var run=RunDirector.Instance;var world=SectorWorld.Instance;
            yield return Hold(2);
            run.JumpToBossFloor(BiomeId.WasteChute);
            yield return new WaitForSeconds(1);
            yield return Until(()=>world.Layout!=null && run.Floor.Value.LocalFloor==TowerRoute.FloorsPerStage,"boss floor");
            yield return Hold(3);   // the second hero's floor is built too
            int end=world.Layout.End;
            foreach(var p in new[]{one,two}) Stand(p,world.InnerPoint(end,world.ApproachPoint(end)));
            yield return Until(()=>(lead=AstralEnemy.AnomalyLead)!=null && S.Phase==1,"the fight starts");
            maw=AstralEnemy.AnomalyOf(AnomalyKind.Maw);
            float expected=lead.Spec.Health*4*(1+(run.Sector.Value-1)*.15f+.35f);
            Check(Mathf.Abs(lead.HealthCap.Value-expected)<.5f,"two heroes meet bars a third longer, once ("+lead.HealthCap.Value+")");
            yield return Until(()=>S.Mode==AnomalyMode.Skirmish,"single attacks",12);
            one.Health.OnValueChanged+=(a,b)=>{ if(b<a-.01f) hurtOne++; };
            two.Health.OnValueChanged+=(a,b)=>{ if(b<a-.01f) hurtTwo++; };

            // II: opposite orders, the thread between the two, two lines through one seam, the ring between them.
            lead.ReviewPhase(2);yield return Free();Overview();
            Vector3 left=S.Center-S.Side*7,right=S.Center+S.Side*7;
            lead.ReviewAct(AnomalyAct.Still);yield return null;
            Check(S.WatcherAct.Other==one.NetworkObjectId || S.WatcherAct.Other==two.NetworkObjectId,"one of the two is ordered to run, the other to stand still");
            Signal("orders");
            var runner=S.WatcherAct.Other==one.NetworkObjectId ? one : two;
            Stand(one,left);Stand(two,right);yield return Hold(.3f);hurtOne=hurtTwo=0;
            Vector3 home=runner==one ? left : right;
            while(S.WatcherAct.Kind==AnomalyAct.Still)
            {
                if(Now>S.WatcherAct.At-.5) Stand(runner,home+S.Axis*(float)(Now-S.WatcherAct.At)*8);
                yield return null;
            }
            yield return Hold(.2f);
            Check(hurtOne==0 && hurtTwo==0,"each obeys their own order, nobody is struck ("+hurtOne+", "+hurtTwo+")");
            for(int pass=0;pass<2;pass++)
            {
                yield return Free();Stand(one,left);Stand(two,right);yield return Hold(.3f);yield return Free();hurtOne=hurtTwo=0;
                lead.ReviewAct(AnomalyAct.Bond);yield return null;
                Check(S.MawAct.Other!=0 && S.MawAct.Prey!=S.MawAct.Other,"the star thread ties the two heroes");
                yield return Hold(1.2f);if(pass==0) { Overview();yield return Capture("p1-bond.png"); }
                bool safe=pass==1;
                yield return Until(()=>Now>S.MawAct.At-.9 || !S.MawAct.On,"the thread tightens",6);
                if(safe) { Stand(one,S.Center+S.Axis*5);Stand(two,S.Center+S.Axis*5+S.Side*1.5f); }
                yield return Until(()=>!S.MawAct.On,"the thread lets go",6);yield return Hold(.2f);
                Check(safe ? hurtOne==0 && hurtTwo==0 : hurtOne>0 && hurtTwo>0,safe ? "they run to each other and it lets go ("+hurtOne+", "+hurtTwo+")" : "apart, it bursts on both");
            }
            yield return Until(()=>S.Mode==AnomalyMode.Ignite,"a seam is drawn",90);
            Check(S.Volleys==AnomalyRules.Volleys(2,true),"fewer volleys for two");
            yield return Until(()=>S.AimAt>0,"the eyes follow",20);
            Check(S.Aim!=0 && S.Aim2!=0 && S.Aim!=S.Aim2,"Intuetur aims at both at once");
            Signal("aim");
            yield return Volley(()=>(Through(0,0),lead.transform.position-Flat(Mid(0)-lead.transform.position).normalized*3),"p2-aim.png");
            Check(S.Lit==0,"one line of two leaves the seam dark");
            yield return Volley(()=>(Through(0,-.8f),Through(0,.8f)),"p3-both.png");
            Check(S.Lit==1,"both lines together set it alight");
            yield return Until(()=>S.Mode==AnomalyMode.Mark,"the mark",20);
            Check(S.Hero!=0 && S.Hero2!=0 && S.Hero!=S.Hero2,"two heroes hold the ring");
            yield return Until(()=>Now>S.LockAt-1.5,"the ring closes",12);
            float side=Vector3.Dot(maw.transform.position-Mid(0),S.Axis)>0 ? -1 : 1;Vector3 behind=Mid(0)+S.Axis*side*3.4f;
            Stand(one,behind+S.Side*3);Stand(two,behind-S.Side*3);yield return Hold(1);Overview();yield return Capture("p4-ring.png");
            yield return Until(()=>S.Mode==AnomalyMode.Charge,"the eyes go out",8);
            Check(Flat(S.Mark-behind).magnitude<1.2f,"the double stands midway between them ("+Flat(S.Mark-behind).magnitude.ToString("0.0")+" m off)");
            Stand(one,behind+S.Side*6);Stand(two,behind-S.Side*6);
            yield return Until(()=>S.Mode!=AnomalyMode.Charge,"the charge ends",10);
            Check(S.Mode==AnomalyMode.Open,"the ring the two led behind the seam opens all three");
            yield return Hold(2);Overview();yield return Capture("p5-open.png");

            // III: a seam each, and one alone does not burn for long.
            lead.ReviewPhase(3);Stand(one,left);Stand(two,right);
            yield return Until(()=>S.Mode==AnomalyMode.Ignite && S.Seams==2,"two seams are drawn",90);
            if(S.Lit==0)
            {
                yield return Volley(()=>{ Vector3 off=lead.transform.position-Flat(Mid(0)+Mid(1)-lead.transform.position*2).normalized*3;return (Through(0,0),off); });
                Log("lit "+S.Lit+" goes dark in "+(S.CoolAt-Now).ToString("0.0"));
            }
            if(S.Lit!=0 && S.Dark)
            {
                Check(S.CoolAt>0,"a seam that burns alone is counted down");
                float until=Time.realtimeSinceStartup+AnomalyRules.Cool(3,true)+4;Vector3 away=S.Center+S.Side*(S.Radius-3);
                while(S.Lit!=0 && S.Mode==AnomalyMode.Ignite && Time.realtimeSinceStartup<until)
                {
                    Vector3 off=lead.transform.position-Flat(Mid(0)+Mid(1)-lead.transform.position*2).normalized*3;
                    Stand(one,off);Stand(two,off);yield return Hold(.25f);
                }
                Check(S.Lit==0 || S.Mode!=AnomalyMode.Ignite,"and goes dark again");
            }

            // One of them falls: the other is asked for what a single hero can do.
            lead.ReviewPhase(2);
            two.Health.Value=0;yield return Hold(.3f);
            yield return Free();Stand(one,left);
            lead.ReviewAct(AnomalyAct.Bond);yield return null;
            Check(S.MawAct.Other==0,"a hero left alone is tied to a star");
            yield return Until(()=>S.Mode==AnomalyMode.Ignite,"a seam for one",90);
            Check(S.Volleys==AnomalyRules.Volleys(2,false),"a lone hero gets the longer row of volleys");
            yield return Until(()=>S.AimAt>0,"the eyes follow one",20);
            Check(S.Aim2==0,"Intuetur aims at the one who stands");
            Stand(one,Through(0,0));yield return Until(()=>S.AimAt<=0,"the line is loosed",8);
            yield return Until(()=>S.Lines==0,"the line lands",5);yield return Hold(.25f);
            Check(S.Lit==1,"a single line is enough for a lone hero");
            // The other comes back and then leaves the game in the middle of the mark.
            two.Recover(1);yield return Hold(.5f);
            yield return Until(()=>S.Mode==AnomalyMode.Mark,"the mark",20);
            Signal("leave");
            yield return Until(()=>RunDirector.Players.Length==1,"the second hero leaves",20);two=null;
            yield return Until(()=>S.Mode==AnomalyMode.Charge,"the charge comes all the same",12);
            yield return Hold(.2f);Check(S.Hero==one.NetworkObjectId && S.Hero2==0,"the ring stays with the hero who is left");
            Stand(one,S.Center+S.Side*(S.Radius-3));
            yield return Until(()=>S.Mode==AnomalyMode.Skirmish || S.Mode==AnomalyMode.Open,"the fight goes on",30);
            Check(errors==0,"no errors or exceptions in the log / "+firstError);
            Log("DONE "+checks+" checks");
            session.Manager.Shutdown();Application.Quit(0);
        }

        // The second player's own screen.
        IEnumerator Peer()
        {
            yield return Until(()=>(lead=AstralEnemy.AnomalyLead)!=null && S.Phase>0,"the fight on the second screen",180);
            yield return Until(()=>Signaled("orders"),"the orders",120);
            yield return Until(()=>S.WatcherAct.Kind==AnomalyAct.Still && S.WatcherAct.Other!=0,"the look",5);
            Log("my order: "+AnomalyActs.Order(S.WatcherAct,one.NetworkObjectId));
            yield return new WaitForSeconds(.9f);Overview();yield return Capture("q1-orders.png");
            yield return Until(()=>Signaled("aim"),"the double aim",240);
            yield return Until(()=>S.Aim!=0 && S.Aim2!=0,"both aims on the second screen",3);Check(S.Aim!=S.Aim2,"the second player sees both aims");
            yield return new WaitForSeconds(.5f);Overview();yield return Capture("q2-aim.png");
            yield return Until(()=>S.Twin!=0 && S.Lines==2,"two lines on the second screen",20);
            yield return new WaitForSeconds(.3f);yield return Capture("q3-lines.png");
            yield return Until(()=>Signaled("leave"),"the order to leave",600);
            Check(errors==0,"no errors or exceptions in the log / "+firstError);
            Log("DONE "+checks+" checks");
            AstralSession.Instance.Manager.Shutdown();yield return new WaitForSeconds(.5f);Application.Quit(0);
        }
    }
}
#endif
