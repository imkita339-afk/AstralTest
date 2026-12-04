#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.IO;
using System.Linq;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    // Development review of Karax's and his minions' animation: frame sequences of the walk, every
    // strike, the roar, the swing, the dash and brake, the open shell taking hits, and each minion walking and
    // attacking, from close cameras. Run a Development player with -astral-karax-anim <dir>.
    internal sealed class KaraxAnimationReview : MonoBehaviour
    {
        string output;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Initialize()
        {
            var args=Environment.GetCommandLineArgs();int option=Array.IndexOf(args,"-astral-karax-anim");
            if(option<0 || option+1>=args.Length) return;
            new GameObject("Karax animation review").AddComponent<KaraxAnimationReview>().output=args[option+1];
        }
        void Log(string line) => File.AppendAllText(Path.Combine(output,"review.txt"),line+"\n");
        AstralPlayer player;AstralEnemy boss;Vector3 center;
        KaraxState S => boss.Karax.Value;
        double Now => boss.NetworkManager.ServerTime.Time;
        void Refill() { if(player && player.Health.Value>0 && player.Health.Value<player.MaxHealth) player.Health.Value=player.MaxHealth; }
        void Stand(Vector3 p) { player.TeleportOwnerClientRpc(SectorWorld.Instance.SurfacePoint(p,.15f)); }
        IEnumerator Hold(float seconds) { float until=Time.realtimeSinceStartup+seconds;while(Time.realtimeSinceStartup<until) { Refill();yield return null; } }
        IEnumerator Until(Func<bool> p,float seconds=30) { float until=Time.realtimeSinceStartup+seconds;while(!p() && Time.realtimeSinceStartup<until) { Refill();yield return null; } }
        // A camera that keeps framing a moving subject from a fixed offset in its own frame.
        Transform follow;Vector3 offset;float lookUp;
        void Frame(Transform subject,Vector3 localOffset,float up)
        {
            follow=subject;offset=localOffset;lookUp=up;
        }
        void LateUpdate()
        {
            if(!follow) return;
            var cam=Camera.main;if(!cam) return;
            Vector3 at=follow.position+Vector3.up*lookUp;
            cam.transform.position=at+follow.rotation*offset;cam.transform.LookAt(at);
        }
        IEnumerator Sequence(string name,int frames,float interval,Action each=null)
        {
            for(int i=0;i<frames;i++)
            {
                each?.Invoke();
                yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(Path.Combine(output,name+"-"+i.ToString("00")+".png"));
                float until=Time.realtimeSinceStartup+interval;
                while(Time.realtimeSinceStartup<until) { Refill();yield return null; }
            }
        }

        IEnumerator Start()
        {
            Directory.CreateDirectory(output);
            File.WriteAllText(Path.Combine(output,"review.txt"),"");
            while(!UnityEngine.Rendering.SplashScreen.isFinished) yield return null;
            Screen.SetResolution(960,600,FullScreenMode.Windowed);
            var session=AstralSession.Instance;
            session.Port=7855;session.Address="127.0.0.1:7855";session.RequestedSeed=5151;session.ForcedBiome=(int)BiomeId.StarCemetery;
            session.StartSession(true);
            yield return Until(()=>AstralPlayer.Local && RunDirector.Instance && RunDirector.Instance.IsSpawned,60);
            player=AstralPlayer.Local;player.enabled=false;
            var run=RunDirector.Instance;Camera.main.GetComponent<OrbitCamera>().enabled=false;
            var world=SectorWorld.Instance;
            yield return new WaitForSeconds(1);
            run.JumpToBossFloor(BiomeId.StarCemetery);
            yield return new WaitForSeconds(1.5f);
            int end=world.Layout.End;center=world.SurfacePoint(world.Position(end));
            Stand(world.InnerPoint(end,center+Vector3.back*12));
            yield return Until(()=>(boss=AstralEnemy.Live.FirstOrDefault(e=>e && e.IsSpawned && e.IsKarax))!=null);
            yield return Until(()=>S.Phase==1);
            yield return Hold(1);
            // Keep the hero out of the way, near the centre.
            Stand(center);
            // Walk, seen from the side he walks toward and from the front.
            Frame(boss.transform,new Vector3(0,4,12),1.8f);
            yield return Sequence("01-walk-front",8,.18f);
            Frame(boss.transform,new Vector3(13,3.5f,2),1.6f);
            yield return Sequence("02-walk-side",8,.18f);
            // Every strike: from the gathering to the recovery.
            boss.ReviewQuiet(true);
            foreach(var (act,frames,step) in new[]{(KaraxAct.Wave,14,.15f),(KaraxAct.Snap,10,.12f),(KaraxAct.Ring,13,.13f),(KaraxAct.Comet,12,.2f),(KaraxAct.Planet,16,.17f),(KaraxAct.Well,18,.2f),(KaraxAct.Eclipse,18,.25f),(KaraxAct.Hand,12,.3f)})
            {
                Vector3 inward=(S.Center-boss.transform.position).normalized;
                Stand(act==KaraxAct.Snap ? boss.transform.position+inward*4 : boss.transform.position+inward*12);yield return Hold(1.2f);
                boss.ReviewStrike(act);
                Frame(boss.transform,new Vector3(-9,4,11),2.2f);
                yield return Sequence("03-"+act.ToString().ToLower(),frames,step);
                boss.ReviewQuiet(true);yield return Hold(.4f);
            }
            {
                var lit=S;lit.Song.Lit=1;lit.Revealed=1;boss.Karax.Value=lit;boss.ReviewStrike(KaraxAct.Devour);yield return Hold(1);
                yield return Sequence("03-devour",10,.2f);boss.ReviewQuiet(true);lit=S;lit.Song.Lit=0;boss.Karax.Value=lit;
            }
            // Window: light the melody.
            while(S.Song.Lit<S.Song.Count && S.Mode==KaraxMode.Gather)
            {
                int planet=S.Song.Next(),lit=S.Song.Lit;
                player.KaraxLoad.Value=new KaraxCarry{Rune=S.Song.Rune(planet),Count=5,Activator=true}.Pack();
                Stand(KaraxArena.Projection(S,planet,Now));yield return Hold(.25f);Stand(KaraxArena.Projection(S,planet,Now));yield return Hold(.1f);
                boss.KaraxDeposit(player,planet);
                yield return Until(()=>S.Song.Lit>lit || S.Mode!=KaraxMode.Gather,4);
            }
            Frame(boss.transform,new Vector3(0,3,13),2.4f);
            yield return Until(()=>S.Mode==KaraxMode.Rally,5);
            yield return Sequence("05-rally",8,.2f);
            // The hero stands in front so the swing aims at him.
            Stand(boss.transform.position+boss.transform.forward*9);
            yield return Until(()=>S.Mode==KaraxMode.Swing,5);
            Frame(boss.transform,new Vector3(-11,3.5f,6),2f);
            yield return Sequence("06-swing",8,.18f);
            Stand(player.transform.position+boss.transform.right*8);
            yield return Until(()=>S.Mode==KaraxMode.Dash,5);
            yield return Sequence("07-dash-brake",10,.1f);
            yield return Until(()=>S.Mode==KaraxMode.Exposed,5);
            Frame(boss.transform,new Vector3(-9,3,6),1.4f);
            int hits=0;
            yield return Sequence("08-exposed-hits",10,.22f,()=>{ if(hits++%2==0) boss.TakeWeaponDamage(5,player,boss.transform.position-boss.transform.right*5); });
            yield return Until(()=>S.Mode==KaraxMode.Recover,8);
            yield return Sequence("09-recover",6,.18f);
            Log("karax sequences done");

            // Minions: let a fresh one of each kind come at the hero, away from Karax.
            Vector3 spot=world.SurfacePoint(S.Center+(S.Center-boss.transform.position).normalized*4);
            foreach(var kind in new[]{EnemyArchetype.KaraxHound,EnemyArchetype.KaraxShield,EnemyArchetype.KaraxCrystalbearer})
            {
                foreach(var e in AstralEnemy.Live.ToArray()) if(e && e.IsSpawned && e.IsKaraxSummon) e.karaxDismissed=true;
                foreach(var e in AstralEnemy.Live.ToArray()) if(e && e.IsSpawned && e.IsKaraxSummon) e.TakeDamage(1e6f);
                yield return Hold(.3f);
                Stand(spot);
                var minion=AstralEnemy.SpawnKaraxSummon(kind,world.SurfacePoint(spot+Vector3.right*9),Quaternion.LookRotation(Vector3.left),end);
                yield return Hold(1.6f);
                string tag=kind==EnemyArchetype.KaraxHound ? "hound" : kind==EnemyArchetype.KaraxShield ? "shield" : "crystal";
                Frame(minion.transform,new Vector3(3.2f,1.6f,2.2f),.5f);
                yield return Sequence("10-"+tag+"-walk",8,.1f,()=>Stand(spot+Vector3.left*3));
                Stand(minion.transform.position+minion.transform.forward*2.6f);
                yield return Until(()=>!minion || minion.Attack.Value.Phase==EnemyAttackPhase.Windup,8);
                if(!minion) continue;
                yield return Sequence("11-"+tag+"-attack",10,.12f);
                int n=0;
                yield return Sequence("12-"+tag+"-hit",4,.12f,()=>{ if(n++==0 && minion) minion.TakeWeaponDamage(1,player,minion.transform.position+minion.transform.right*3); });
            }
            Log("DONE");
            session.Manager.Shutdown();
            Application.Quit(0);
        }
    }
}
#endif
