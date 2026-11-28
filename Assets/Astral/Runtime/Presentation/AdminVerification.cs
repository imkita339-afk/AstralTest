#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    internal sealed class AdminVerification : MonoBehaviour
    {
        string output;int checks;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Initialize()
        {
            var args=Environment.GetCommandLineArgs();int option=Array.IndexOf(args,"-astral-admin-review");
            if(option<0 || option+1>=args.Length) return;
            var test=new GameObject("Admin verification").AddComponent<AdminVerification>();test.output=args[option+1];
        }
        IEnumerator Start()
        {
            Directory.CreateDirectory(output);
            while(!UnityEngine.Rendering.SplashScreen.isFinished) yield return null;
            var session=AstralSession.Instance;int attempts=session.Attempts;
            session.StartSession(true);PlayerPrefs.SetInt("Astral.Attempts",attempts);
            float deadline=Time.realtimeSinceStartup+20;
            while(!AstralPlayer.Local || RunDirector.Instance.Phase.Value!=RunPhase.Sanctuary)
            {
                if(Time.realtimeSinceStartup>deadline) { Check(false,"Host startup timeout");yield break; }yield return null;
            }
            var player=AstralPlayer.Local;player.enabled=false;
            var hud=session.GetComponent<AstralHUD>();
            if(!Check(player.CanUseAdminPanel,"Local host has admin access")) yield break;
            hud.SetAdminOpen(true);
            if(!Check(AstralHUD.CapturesInput,"Admin panel captures combat input immediately")) yield break;
            if(!Check(hud.AdminCatalogIndices().Length==session.Catalog.Stars.Count(s=>s),"Admin catalog contains all actual items")) yield break;
            Set(hud,"adminSearch","aNcHoR");
            int index=Array.FindIndex(session.Catalog.Stars,s=>s && s.Spec.Id=="anchor");
            if(!Check(hud.AdminCatalogIndices().Contains(index),"Search matches actual ID ignoring case")) yield break;
            Set(hud,"adminSearch","нет-такого-предмета");
            if(!Check(hud.AdminCatalogIndices().Length==0,"Empty search result is supported")) yield break;
            Set(hud,"adminSearch","");
            foreach(var size in new[]{new Vector2Int(1280,720),new Vector2Int(1920,1080)})
            {
                Screen.SetResolution(size.x,size.y,FullScreenMode.Windowed);yield return new WaitForSeconds(.5f);
                yield return Capture("Admin-"+size.x+"x"+size.y+".png");
            }
            int reward=player.PendingReward.Value;int before=player.Inventory.Count;
            if(!Check(!player.TryAdminGiveStar(-1,1,-1,out _) && !player.TryAdminGiveStar(index,0,-1,out _),"Invalid grants leave inventory unchanged")) yield break;
            if(!Check(player.TryAdminGiveStar(index,40,-1,out _) && player.Inventory.Count==before+40,"Storage grants exceed the old 16-item limit")) yield break;
            if(!Check(player.Inventory.Skip(before).All(i=>!i.OnField),"New items enter inactive storage")) yield break;
            if(!Check(player.PendingReward.Value==reward,"Admin grants do not consume reward choices")) yield break;
            if(!Check(player.Inventory.Select(i=>i.InstanceId).Distinct().Count()==player.Inventory.Count,"Typed inventory retains unique stable IDs")) yield break;
            var unspawned=Instantiate(session.PlayerPrefab).GetComponent<AstralPlayer>();
            if(!Check(!unspawned.CanUseAdminPanel && !unspawned.TryAdminGiveStar(index,1,-1,out _),"Unspawned player cannot use admin mutation")) yield break;
            Destroy(unspawned.gameObject);
            Set(hud,"selected",0);Set(hud,"adminMessage","Хранилище не ограничено количеством.");
            yield return Capture("Admin-storage.png");
            Set(hud,"adminSearch","нет-такого-предмета");yield return Capture("Admin-empty-search.png");
            hud.SetBoardOpen(true);
            if(!Check(AstralHUD.CapturesInput,"Tab transition to inventory retains UI input capture")) yield break;
            hud.SetBoardOpen(false);
            if(!Check(!AstralHUD.CapturesInput,"Closing panel and inventory restores combat input")) yield break;
            File.WriteAllText(Path.Combine(output,"verification.txt"),checks+" admin integration checks passed.\n");
            Debug.Log("ASTRAL ADMIN VERIFICATION PASSED: "+checks);Application.Quit(0);
        }
        IEnumerator Capture(string filename)
        {
            yield return new WaitForEndOfFrame();var shot=ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(output,filename),shot.EncodeToPNG());Destroy(shot);yield return null;
        }
        static void Set(object target,string name,object value) => target.GetType().GetField(name,BindingFlags.Instance|BindingFlags.NonPublic).SetValue(target,value);
        bool Check(bool condition,string text)
        {
            if(condition) { checks++;Debug.Log("ADMIN PASS: "+text);return true; }
            File.WriteAllText(Path.Combine(output,"verification.txt"),"FAILED: "+text);Debug.LogError("ADMIN FAIL: "+text);Application.Quit(1);return false;
        }
    }
}
#endif
