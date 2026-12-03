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
            Screen.SetResolution(1440,900,FullScreenMode.Windowed);yield return new WaitForSeconds(.5f);
            string[] tabs={"items","hammer","sword","imprint","firearm"};
            for(int tab=0;tab<tabs.Length;tab++) { Set(hud,"adminTab",tab);yield return new WaitForSeconds(.2f);yield return Capture("Tab-"+tabs[tab]+".png"); }
            Set(hud,"adminTab",0);
            foreach(string query in new[]{"ma","spatium"}) { Set(hud,"adminSearch",query);yield return new WaitForSeconds(.3f);yield return Capture("Items-"+query+".png"); }
            Set(hud,"adminSearch","");
            yield return CaptureWorld(hud);
            hud.SetAdminOpen(true);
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
        // Close looks at every prop family and the pools of each biome, then the evolution tree.
        IEnumerator CaptureWorld(AstralHUD hud)
        {
            var session=AstralSession.Instance;
            hud.SetAdminOpen(false);
            var run=RunDirector.Instance;var world=SectorWorld.Instance;var player=AstralPlayer.Local;var camera=Camera.main;
            var orbit=camera.GetComponent<OrbitCamera>();
            player.AdminInvulnerable.Value=true;
            // A field with planets pressed to every edge: their halos must not be cut.
            player.Inventory.Clear();int n=0;float rim=FreeField.BaseHalfSize-.3f;
            foreach(string id in new[]{"venus","mars","pluto","neptune","magnes","earth","janssen","moon"})
            {
                float angle=n*Mathf.PI/4;var spec=session.Catalog.Star(id).Spec;
                player.Inventory.Add(new InventoryItem(900+n,spec,new Cell(-1,-1)){OnField=true,X=Mathf.Clamp(Mathf.Cos(angle)*1.4f,-1,1)*rim,Y=Mathf.Clamp(Mathf.Sin(angle)*1.4f,-1,1)*rim});n++;
            }
            typeof(AstralPlayer).GetMethod("PublishBoard",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(player,null);
            hud.SetBoardOpen(true);yield return new WaitForSeconds(3);yield return Capture("Field-edges.png");
            hud.SetBoardOpen(false);yield return new WaitForSeconds(1.5f);
            player.Inventory.Clear();typeof(AstralPlayer).GetMethod("PublishBoard",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(player,null);
            foreach(int biome in new[]{0,1,2})
            {
                run.BeginRun(71334,biome);
                float until=Time.realtimeSinceStartup+20;
                while(run.Phase.Value!=RunPhase.Sanctuary && Time.realtimeSinceStartup<until) yield return null;
                yield return new WaitForSeconds(1);
                foreach(Transform child in world.WorldGenerationRoot) if(child.name.StartsWith("Biome module ")) child.gameObject.SetActive(true);
                Physics.SyncTransforms();int lanes=0,blocked=0;
                foreach(var lane in world.LandscapePaths) for(int j=1;j<lane.Length;j++) { lanes++;if(!world.CanTraverse(lane[j-1],lane[j],.55f)) blocked++; }
                Debug.Log("LANES biome "+biome+": "+blocked+" blocked of "+lanes);
                if(!Check(blocked==0,"Every route between rooms stays open, biome "+biome)) yield break;
                orbit.enabled=false;hud.enabled=false;
                var seen=new System.Collections.Generic.HashSet<string>();
                foreach(var stamp in world.GetComponentsInChildren<WorldBiomePropStamp>())
                {
                    if(!seen.Add(stamp.name)) continue;
                    Vector3 c=stamp.transform.position+Vector3.up*1.2f;float size=Mathf.Clamp(stamp.ObstacleHalfSize.magnitude,1.5f,6);
                    float best=-1;Vector3 eye=c;
                    for(int k=0;k<12;k++)
                    {
                        Vector3 d=Quaternion.Euler(0,k*30,0)*Vector3.forward,e=world.SurfacePoint(c+d*size*2.1f,size*.9f+1);
                        float free=Physics.Linecast(e,c+d*size*1.1f) ? 0 : 1+Vector3.Dot(d,Vector3.back)*.2f;
                        if(free>best) { best=free;eye=e; }
                    }
                    for(int f=0;f<3;f++) { camera.transform.position=eye;camera.transform.LookAt(c);yield return null; }
                    yield return Capture("World-"+biome+"-"+stamp.name.Replace("Environment / ","")+".png");
                }
                int pool=0;
                foreach(var r in world.GetComponentsInChildren<MeshRenderer>())
                {
                    if(!r.name.StartsWith("Liquid pool") || pool>1) continue;
                    Vector3 c=r.bounds.center;float back=r.bounds.extents.z;
                    player.transform.position=c+Vector3.right*.8f;
                    for(int f=0;f<20;f++) { camera.transform.position=c+new Vector3(0,2.6f,-back-1.2f);camera.transform.LookAt(c);yield return null; }
                    yield return Capture("World-"+biome+"-pool"+pool+++".png");
                }
                orbit.enabled=true;hud.enabled=true;
            }
            foreach(var form in new[]{WeaponForm.Heavy,WeaponForm.Firearm})
            {
                player.Form.Value=form;player.Evolution.Value=1;player.PendingReward.Value=0;
                typeof(AstralHUD).GetMethod("EnsureEvolutionStyles",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(hud,null);
                var shown=new GameObject("tree").AddComponent<EvolutionPreview>();shown.Hud=hud;hud.enabled=false;
                yield return new WaitForSeconds(1);yield return Capture("Evolution-"+form+".png");
                Destroy(shown.gameObject);hud.enabled=true;yield return null;
            }
        }
        IEnumerator Capture(string filename)
        {
            yield return new WaitForEndOfFrame();var shot=ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(output,filename),shot.EncodeToPNG());Destroy(shot);yield return null;
        }
        // The modal only opens on a cleared floor; this draws the same method without playing one.
        sealed class EvolutionPreview : MonoBehaviour
        {
            public AstralHUD Hud;
            void OnGUI() => Hud.DrawEvolutionForReview();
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
