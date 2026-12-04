#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.IO;
using System.Linq;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    // Development review of Cibarius's animation: frame sequences of the walk, each of the nine attacks, the relay, the
    // window and the death from close cameras, and how far his planted feet slide. Run a Development player with
    // -astral-cibarius-anim <dir> [only the sequences whose name contains this].
    internal sealed class CibariusAnimationReview : MonoBehaviour
    {
        string output,only="";
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Initialize()
        {
            var args=Environment.GetCommandLineArgs();int option=Array.IndexOf(args,"-astral-cibarius-anim");
            if(option<0 || option+1>=args.Length) return;
            var review=new GameObject("Cibarius animation review").AddComponent<CibariusAnimationReview>();review.output=args[option+1];
            if(option+2<args.Length && !args[option+2].StartsWith("-")) review.only=args[option+2];
        }
        void Log(string line) => File.AppendAllText(Path.Combine(output,"review.txt"),line+"\n");
        AstralPlayer player;AstralEnemy boss;
        CibariusState S => boss.Cibarius.Value;
        double Now => boss.ServerNow;
        bool Wanted(string name) => only=="" || name.Contains(only);
        void Stand(Vector3 p) => player.TeleportOwnerClientRpc(SectorWorld.Instance.SurfacePoint(p,.15f));
        IEnumerator Until(Func<bool> p,float seconds=30) { float until=Time.realtimeSinceStartup+seconds;while(!p() && Time.realtimeSinceStartup<until) yield return null; }
        // The camera keeps its place relative to his spot, not his turning body.
        Vector3 offset;float up;Vector3 at;bool framing;float slide;readonly Vector3[] feet=new Vector3[3];readonly bool[] planted=new bool[3];
        void Frame(Vector3 from,float high) { offset=from;up=high;framing=true;if(boss) at=boss.transform.position; }
        void Update() { if(player && player.IsSpawned && player.Health.Value>0) player.Health.Value=player.MaxHealth; }
        void LateUpdate()
        {
            if(!framing || !boss || !Camera.main) return;
            at=Vector3.Lerp(at,boss.transform.position,1-Mathf.Exp(-Time.deltaTime*6));var cam=Camera.main;
            Vector3 eye=at+offset;eye.y=Mathf.Max(eye.y,SectorWorld.Instance.HeightAt(eye)+1);cam.transform.position=eye;cam.transform.LookAt(at+Vector3.up*up);
            Uncover(eye,at+Vector3.up*up);
            var visual=boss.GetComponent<CibariusVisual>();if(!visual || visual.Gait==null) return;
            for(int i=0;i<3;i++)
            {
                Vector3 f=visual.Gait.Foot[i];bool down=visual.Gait.Planted[i];
                if(down && planted[i]) { Vector3 d=f-feet[i];d.y=0;slide=Mathf.Max(slide,d.magnitude); }
                feet[i]=f;planted[i]=down;
            }
        }
        // Scenery in the way of the camera is left out of the film.
        float nextLook;
        void Uncover(Vector3 eye,Vector3 to)
        {
            if(Time.time<nextLook) return;
            nextLook=Time.time+.4f;
            foreach(var r in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                // The arena's plants are one mesh per material.
                if(r.name=="Batched decorations") { r.enabled=false;continue; }
                float size=r.bounds.size.magnitude;if(!r.enabled || size<2.5f || size>34 || r.gameObject.layer==2 || r.transform.IsChildOf(boss.transform) || r.transform.IsChildOf(player.transform)) continue;
                var b=r.bounds;b.Expand(1);if(b.Contains(eye) || b.IntersectRay(new Ray(eye,to-eye),out float far) && far<(to-eye).magnitude-2) r.enabled=false;
            }
        }
        IEnumerator Sequence(string name,int frames,float interval)
        {
            slide=0;
            for(int i=0;i<frames;i++)
            {
                yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(Path.Combine(output,name+"-"+i.ToString("00")+".png"));
                float until=Time.realtimeSinceStartup+interval;while(Time.realtimeSinceStartup<until) yield return null;
            }
            Log(name+": a planted foot moved "+slide.ToString("0.000")+" m in a frame at most");
        }
        IEnumerator Calm() { yield return Until(()=>{ for(int i=0;i<CibariusMoves.Slots;i++) if(boss.CibariusActing.Value[i].On) return false;return true; },15); }
        IEnumerator Attack(CibariusAct act,int phase,Vector3 from,float high,int frames,float interval,float wait=0)
        {
            string name=((int)act+1).ToString("00")+"-"+act;if(!Wanted(name)) yield break;
            boss.ReviewCibariusHold(600);yield return Calm();
            var s=S;s.Phase=(byte)phase;s.Rage=0;boss.Cibarius.Value=s;
            Stand(boss.transform.position+Vector3.back*6);yield return new WaitForSeconds(.5f);
            Frame(from,high);boss.ReviewCibariusAct(act);
            yield return new WaitForSeconds(wait);
            yield return Sequence(name,frames,interval);
        }

        IEnumerator Start()
        {
            Directory.CreateDirectory(output);File.WriteAllText(Path.Combine(output,"review.txt"),"");
            while(!UnityEngine.Rendering.SplashScreen.isFinished) yield return null;
            Screen.SetResolution(960,600,FullScreenMode.Windowed);
            var session=AstralSession.Instance;
            session.Port=7857;session.Address="127.0.0.1:7857";session.RequestedSeed=4242;session.ForcedBiome=(int)BiomeId.Mycelium;
            session.StartSession(true);
            yield return Until(()=>AstralPlayer.Local && RunDirector.Instance && RunDirector.Instance.IsSpawned,60);
            player=AstralPlayer.Local;player.enabled=false;
            var run=RunDirector.Instance;Camera.main.GetComponent<OrbitCamera>().enabled=false;var world=SectorWorld.Instance;
            yield return new WaitForSeconds(1);
            run.JumpToBossFloor(BiomeId.Mycelium);
            yield return new WaitForSeconds(1.5f);
            int end=world.Layout.End;Stand(world.InnerPoint(end,world.Position(end)+Vector3.back*10));
            yield return Until(()=>(boss=AstralEnemy.Live.FirstOrDefault(e=>e && e.IsSpawned && e.IsCibarius))!=null);
            yield return Until(()=>S.Phase==1);
            boss.ReviewCibariusHold(600);yield return new WaitForSeconds(1);

            if(Wanted("00-walk"))
            {
                Vector3 home=boss.transform.position;
                for(int side=0;side<2;side++)
                {
                    Stand(home+Vector3.back*9);yield return new WaitForSeconds(.2f);Frame(side==0 ? new Vector3(12,3.5f,-2) : new Vector3(1,3,-13),3);
                    yield return Sequence(side==0 ? "00-walk-side" : "00-walk-front",10,.16f);
                    Stand(home+Vector3.forward*9);yield return new WaitForSeconds(2.5f);
                }
                var s=S;s.Rage=1;s.RageUntil=Now+60;boss.Cibarius.Value=s;
                Stand(home+Vector3.back*10);yield return new WaitForSeconds(.4f);Frame(new Vector3(12,3.5f,-3),3);yield return Sequence("00-walk-rage",10,.12f);
                s=S;s.Rage=0;boss.Cibarius.Value=s;
            }
            yield return Attack(CibariusAct.Stomp,3,new Vector3(11,4,-5),3,14,.16f);
            yield return Attack(CibariusAct.Mortar,2,new Vector3(10,4,-10),4.2f,14,.17f);
            yield return Attack(CibariusAct.Roots,2,new Vector3(10,5,-9),2.4f,12,.16f);
            yield return Attack(CibariusAct.Toll,2,new Vector3(9,4,-9),3,14,.15f);
            yield return Attack(CibariusAct.Swing,3,new Vector3(11,9,-12),2,18,.17f,.3f);
            yield return Attack(CibariusAct.Gills,2,new Vector3(9,10,-13),2.4f,14,.2f,.5f);
            yield return Attack(CibariusAct.Shade,2,new Vector3(10,6,-13),3,14,.3f,.4f);
            yield return Attack(CibariusAct.Bond,2,new Vector3(10,4,-10),3,12,.24f,.3f);
            yield return Attack(CibariusAct.Leap,2,new Vector3(13,5,-13),4.5f,18,.17f,.1f);
            yield return Calm();
            if(Wanted("11-ring"))
            {
                var s=S;s.Phase=1;boss.Cibarius.Value=s;boss.TakeWeaponDamage(boss.HealthCap.Value,player);
                yield return Until(()=>S.Mode==CibariusMode.Ring);
                foreach(var e in AstralEnemy.Snapshot) if(e && e!=boss && e.IsSpawned && e.HomeZone.Value==boss.HomeZone.Value) e.TakeDamage(1e6f);
                var pilot=gameObject.AddComponent<CibariusPilot>();pilot.Hero=player;pilot.Boss=boss;
                Frame(new Vector3(11,6,-14),2.5f);yield return Sequence("11-ring",20,.22f);
                yield return Until(()=>S.Mode==CibariusMode.Sag,60);
                pilot.Idle=true;Vector3 bell=boss.CibariusLowBell(S)-boss.transform.position;bell.y=0;Frame(bell.normalized*10+Vector3.Cross(Vector3.up,bell.normalized)*5+Vector3.up*3.5f,2.6f);
                yield return Sequence("12-window",12,.18f);
                yield return Until(()=>S.Mode==CibariusMode.Rise,20);yield return Sequence("13-rise",8,.2f);
                Destroy(pilot);
            }
            if(Wanted("14-death"))
            {
                yield return Until(()=>S.Mode==CibariusMode.Roam,10);boss.ReviewCibariusHold(600);
                var s=S;s.Phase=4;boss.Cibarius.Value=s;yield return new WaitForSeconds(1);
                Vector3 spot=boss.transform.position;Frame(new Vector3(9,4.5f,-11),3);yield return null;
                boss.TakeDamage(1e7f);yield return Sequence("14-death",26,.36f);
            }
            Log("DONE");session.Manager.Shutdown();yield return new WaitForSeconds(1);Application.Quit(0);
        }
    }
}
#endif
