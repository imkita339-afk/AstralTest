#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Astral
{
    // -astral-damage-review <folder>: damage numbers, enemy health bars, the run damage report
    // and the motor's lunge suspension, exercised in a real host session.
    internal sealed class DamageReportVerification : MonoBehaviour
    {
        string output;int checks;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Initialize()
        {
            var args=Environment.GetCommandLineArgs();int option=Array.IndexOf(args,"-astral-damage-review");
            if(option<0 || option+1>=args.Length) return;
            var test=new GameObject("Damage report verification").AddComponent<DamageReportVerification>();test.output=args[option+1];
        }
        IEnumerator Start()
        {
            Directory.CreateDirectory(output);
            while(!UnityEngine.Rendering.SplashScreen.isFinished) yield return null;
            var session=AstralSession.Instance;int attempts=session.Attempts;
            session.StartSession(true);PlayerPrefs.SetInt("Astral.Attempts",attempts);
            float deadline=Time.realtimeSinceStartup+25;
            while(!AstralPlayer.Local || RunDirector.Instance.Phase.Value!=RunPhase.Sanctuary)
            {
                if(Time.realtimeSinceStartup>deadline) { Check(false,"Host startup timeout");yield break; }yield return null;
            }
            var player=AstralPlayer.Local;

            // Lunge: a suspended motor keeps no stored fall speed for the frame after the thrust.
            player.enabled=false;
            var motor=player.Motor;
            player.transform.position+=Vector3.up*4;Physics.SyncTransforms();motor.ResetMotion();
            for(int i=0;i<40;i++) motor.Tick(new MotorInput{Suspended=true},7,1.4f,2.6f,23,1.1f,1f/60);
            float hold=player.transform.position.y;
            motor.Tick(default,7,1.4f,2.6f,23,1.1f,1f/60);
            float released=motor.Velocity.y;
            Check(released>-2f && hold-player.transform.position.y<.05f,"After a suspended lunge the hero starts falling from rest (vy "+released.ToString("0.00")+")");
            motor.ResetMotion();for(int i=0;i<40;i++) motor.Tick(default,7,1.4f,2.6f,23,1.1f,1f/60);
            player.enabled=true;
            player.ChooseStartingWeapon(Core.WeaponForm.Sword);yield return new WaitForSeconds(.5f);

            if(!Check(player.TryAdminHammerTargets(true,out var message),"Admin spawns three enemies: "+message)) yield break;
            player.TryAdminHammerInvulnerability(out _);
            yield return new WaitForSeconds(EnemySpawnVfx.Duration+.4f);
            var enemies=AstralEnemy.Live.Where(e=>e && e.IsSpawned).ToArray();
            if(!Check(enemies.Length==3 && enemies.All(e=>e.HealthCap.Value>0 && Mathf.Approximately(e.HealthCap.Value,e.Health.Value)),"Enemies publish their spawn health")) yield break;

            // Weapon recoil on moving, turning enemies: the model must come back to its rest pose.
            foreach(var e in enemies)
            {
                var model=e.ImpactModel();
                if(!Check(model,"Enemy "+e.Spec.DisplayName+" has a visible impact body")) yield break;
                yield return null;
                Vector3 restPosition=model.localPosition;Quaternion restRotation=model.localRotation;
                Vector3 home=e.transform.position;Quaternion facing=e.transform.rotation;
                for(int frame=0;frame<45;frame++)
                {
                    if(frame%4==0) e.ShowWeaponRecoil(-1,player.transform.position,e.transform.position-player.transform.position,true,0);
                    // Sway and turn in place every frame: the case where the old world-space undo failed.
                    float sway=Mathf.Sin(frame*.7f)*.3f;
                    e.transform.SetPositionAndRotation(home+facing*Vector3.right*sway,facing*Quaternion.Euler(0,sway*40,0));
                    Physics.SyncTransforms();
                    if(frame==6 && e==enemies[0]) yield return Capture("Combat-flinch.png");
                    else yield return null;
                }
                e.transform.SetPositionAndRotation(home,facing);Physics.SyncTransforms();
                yield return new WaitForSeconds(.5f);
                if(!model) continue;
                // Attack anticipation squashes the body vertically, so judge the hit offset on the ground plane.
                Vector3 offset=model.localPosition-restPosition;
                float drift=new Vector2(offset.x,offset.z).magnitude,turn=Quaternion.Angle(model.localRotation,restRotation);
                Check(drift<.01f && turn<1,"Hit recoil leaves "+e.Spec.DisplayName+" on its hitbox (drift "+drift.ToString("0.000")+" m, "+turn.ToString("0.0")+"°)");
            }

            var sword=player.WeaponDamage(DamageMove.Slash);sword.Form=Core.WeaponForm.Sword;sword.Tier=1;
            var katana=sword;katana.Tier=2;katana.Move=DamageMove.Thrust;
            var mars=DamageSource.ForItem("mars");var earth=DamageSource.ForItem("earth");var pluto=DamageSource.ForItem("pluto");
            Check(mars.Item>=0 && earth.Item>=0 && pluto.Item>=0,"Item sources resolve to catalog planets");
            float start=Time.time;
            for(int wave=0;wave<14;wave++)
            {
                foreach(var e in enemies.Where(e=>e && e.IsSpawned && e.Health.Value>e.HealthCap.Value*.35f))
                {
                    float cap=e.HealthCap.Value;
                    var move=sword;move.Move=wave%3==0 ? DamageMove.Thrust : DamageMove.Slash;
                    e.TakeDamage(cap*(wave<7 ? .03f : .015f),player,wave<7 ? move : katana);
                    if(wave%2==0) e.TakeDamage(cap*.02f,player,wave%4==0 ? mars : earth);
                    if(wave%5==1) e.TakeDamage(cap*.01f,player,pluto);
                }
                if(wave==4) { yield return new WaitForSeconds(.22f);yield return Capture("Combat-numbers.png"); }
                yield return new WaitForSeconds(.9f);
            }
            var victim=enemies.First(e=>e && e.IsSpawned);
            victim.TakeDamage(victim.Health.Value*.6f,player,katana);
            yield return new WaitForSeconds(.5f);
            yield return Capture("Combat-bars-trail.png");
            Check(DamageFeed.Bars.Count>0,"Health bars track visible enemies");

            // A boss bar and a near-kill bar side by side.
            var other=enemies.LastOrDefault(e=>e && e.IsSpawned && e!=victim);
            if(other)
            {
                other.Boss.Value=true;yield return new WaitForSeconds(.3f);
                other.TakeDamage(other.Health.Value-other.HealthCap.Value*.45f,player,katana);
            }
            victim.TakeDamage(victim.Health.Value-victim.HealthCap.Value*.15f,player,katana);
            yield return new WaitForSeconds(.25f);
            yield return Capture("Combat-bars-low-boss.png");

            // Settings → Game hides bars and numbers; the run log keeps counting.
            AstralHUD.ShowEnemyHealth=AstralHUD.ShowDamageNumbers=false;
            float hiddenBefore=RunDamageLog.Total;
            if(other) other.TakeDamage(other.HealthCap.Value*.05f,player,katana);
            yield return new WaitForSeconds(.2f);
            yield return Capture("Combat-hidden.png");
            Check(RunDamageLog.Total>hiddenBefore,"Damage is recorded while numbers and bars are hidden");
            AstralHUD.ShowEnemyHealth=AstralHUD.ShowDamageNumbers=true;

            var menu=FindFirstObjectByType<AstralMenu>();
            if(Check(menu,"Menu is present"))
            {
                const System.Reflection.BindingFlags Hidden=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
                menu.Show("Pause");yield return new WaitForSecondsRealtime(.4f);
                typeof(AstralMenu).GetMethod("OpenSettings",Hidden).Invoke(menu,null);yield return new WaitForSecondsRealtime(.4f);
                typeof(AstralMenu).GetMethod("ChangeCategory",Hidden).Invoke(menu,new object[]{"Game",false});yield return new WaitForSecondsRealtime(.4f);
                yield return Capture("Settings-game.png");
                Check(menu.GetComponentsInChildren<UnityEngine.UI.Toggle>().Length>=2,"Game settings show the HP bar and damage number switches");
                menu.Escape();yield return new WaitForSecondsRealtime(.3f);menu.Escape();yield return new WaitForSecondsRealtime(.4f);
            }

            victim.TakeDamage(victim.Health.Value+10,player,katana);
            yield return new WaitForSeconds(.18f);
            yield return Capture("Combat-kill.png");

            float logged=RunDamageLog.Total;
            Check(logged>0 && RunDamageLog.Kills==1,"Run log counts the local hero's damage and kill (kills "+RunDamageLog.Kills+", alive "+AstralEnemy.Live.Count(e=>e && e.IsSpawned)+")");
            Check(RunDamageLog.Weapons.Count==2 && RunDamageLog.Items.Count==3,"Weapon upgrades and items are separated ("+RunDamageLog.Weapons.Count+"/"+RunDamageLog.Items.Count+")");
            Check(RunDamageLog.Weapons[0].Moves.Count==2,"Moves within an upgrade are kept apart");
            float sum=RunDamageLog.Weapons.Sum(l=>l.Total)+RunDamageLog.Items.Sum(l=>l.Total)+RunDamageLog.Other;
            Check(Mathf.Abs(sum-logged)<.01f*logged,"Breakdown adds up to the total");
            Check(Mathf.Abs(RunDamageLog.PerSecond.Sum()-logged)<.01f*logged,"Timeline adds up to the total ("+(Time.time-start).ToString("0")+" s)");

            RunDirector.Instance.Phase.Value=RunPhase.Lost;
            yield return new WaitForSeconds(.6f);
            yield return Capture("End-report.png");
            Check(RunDamageLog.Ended>=0,"The report stops at the end of the run");
            File.WriteAllText(Path.Combine(output,"verification.txt"),checks+" damage report checks passed.\n");
            Debug.Log("ASTRAL DAMAGE VERIFICATION PASSED: "+checks);Application.Quit(0);
        }
        IEnumerator Capture(string filename)
        {
            yield return new WaitForEndOfFrame();var shot=ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(output,filename),shot.EncodeToPNG());Destroy(shot);yield return null;
        }
        bool Check(bool condition,string text)
        {
            File.AppendAllText(Path.Combine(output,"log.txt"),(condition ? "PASS " : "FAIL ")+text+"\n");
            if(condition) { checks++;Debug.Log("DAMAGE PASS: "+text);return true; }
            File.WriteAllText(Path.Combine(output,"verification.txt"),"FAILED: "+text);Debug.LogError("DAMAGE FAIL: "+text);Application.Quit(1);return false;
        }
    }
}
#endif
