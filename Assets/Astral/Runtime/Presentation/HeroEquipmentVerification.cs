#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    // Standalone visual regression through the host's normal equipment and combat entry points.
    internal sealed class HeroEquipmentVerification : MonoBehaviour
    {
        string output;
        AstralPlayer player;
        Transform hero,body,left,right;
        SkinnedMeshRenderer[] gloves;
        int checks;
        bool observer,paired;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Initialize()
        {
            var args=Environment.GetCommandLineArgs();
            int i=Array.IndexOf(args,"-astral-grip-review");
            bool observe=Array.IndexOf(args,"-astral-grip-observe")>=0;
            if(observe) i=Array.IndexOf(args,"-astral-grip-observe");
            if(i<0 || i+1>=args.Length) return;
            var review=new GameObject("Hero equipment verification").AddComponent<HeroEquipmentVerification>();
            review.output=args[i+1];review.observer=observe;review.paired=Array.IndexOf(args,"-astral-grip-pair")>=0;
        }

        IEnumerator Start()
        {
            Directory.CreateDirectory(output);
            string prefix=observer ? "peer-" : "";
            var run=observer ? Observe() : Review();
            while(true)
            {
                bool more;
                try { more=run.MoveNext(); }
                catch(Exception e) { Debug.LogException(e);File.WriteAllText(Path.Combine(output,prefix+"failure.txt"),e.ToString());Application.Quit(1);yield break; }
                if(!more) break;
                yield return run.Current;
            }
            File.WriteAllText(Path.Combine(output,prefix+"passed.txt"),checks+" checks passed");Application.Quit();
        }

        void Check(bool ok,string message)
        {
            if(!ok) throw new Exception(message);
            checks++;Debug.Log("EQUIPMENT PASS: "+message);
        }

        IEnumerator Review()
        {
            while(!UnityEngine.Rendering.SplashScreen.isFinished) yield return null;
            var session=AstralSession.Instance;int attempts=session.Attempts;
            if(paired)
            {
                session.Port=7827;session.StartSession(true);File.WriteAllText(Path.Combine(output,"peer-port.txt"),session.Port.ToString());
            }
            else session.StartSolo();
            PlayerPrefs.SetInt("Astral.Attempts",attempts);
            float deadline=Time.realtimeSinceStartup+30;
            while(!AstralPlayer.Local || !RunDirector.Instance || RunDirector.Instance.Phase.Value!=RunPhase.Sanctuary || paired && RunDirector.Players.Count()<2)
            { if(Time.realtimeSinceStartup>deadline) throw new Exception("Host did not start");yield return null; }
            player=AstralPlayer.Local;
            if(player.CanChooseWeaponAtStart) player.ChooseStartingWeapon(WeaponForm.Sword);
            yield return new WaitForSeconds(.4f);
            player.Form.Value=WeaponForm.Core;
            hero=player.GetComponentInChildren<NebulaHeroVisual>().transform;body=hero.Find("Nebula silhouette");
            left=body.Find("Floating hand 0");right=body.Find("Floating hand 1");
            gloves=new[]{left.Find("Hand0").GetComponent<SkinnedMeshRenderer>(),right.Find("Hand1").GetComponent<SkinnedMeshRenderer>()};
            yield return new WaitForSeconds(.4f);
            foreach(var glove in gloves) VerifyMesh(glove);
            var first=gloves.Select(g=>Enumerable.Range(0,10).Select(g.GetBlendShapeWeight).ToArray()).ToArray();
            yield return new WaitForSeconds(.84f);
            for(int i=0;i<2;i++)
                Check(Enumerable.Range(0,10).Any(k=>Mathf.Abs(gloves[i].GetBlendShapeWeight(k)-first[i][k])>3),"Loose fingers move on hand "+i);
            Photo("free-fingers",right.position,new Vector3(.35f,-.2f,1),.26f);

            var robe=body.Find("Robe");
            for(int tier=1;tier<=3;tier++)
            {
                player.TryAdminEquipSword(tier,out _);yield return new WaitForSeconds(.24f);
                var rig=body.Find("Equipped one-handed blade");var blade=rig.Find(tier==1 ? "Sword" : tier==2 ? "Katana" : "ShadowKatana");
                var sheath=rig.Find("Scabbard");
                Check(blade.gameObject.activeInHierarchy && Near(right.position,blade.position) && Fitted(right,blade.up),"Sword grip at tier "+tier);
                Check(sheath.gameObject.activeInHierarchy==(tier>=2),"Correct sheath visibility at tier "+tier);
                if(tier==1) continue;
                Vector3 socket=robe.InverseTransformPoint(sheath.position);
                Quaternion rotation=Quaternion.Inverse(robe.rotation)*sheath.rotation;
                if(tier==2) Photo("katana-hip",sheath.position+sheath.up*.15f,new Vector3(-1,.35f,.48f),.51f);
                player.transform.Rotate(0,67,0);player.Flow.Value=100;
                float until=Time.time+player.Blade.KatanaChargeTime+.23f;bool pressed=true;
                while(Time.time<until)
                {
                    player.HandleSwordButtons(false,true,pressed,false,player.transform.forward);pressed=false;
                    yield return null;
                }
                Check(player.Sword.Value.Action==SwordAction.Charge && Near(blade.TransformPoint(Vector3.up*SwordMotion.EdgeStart),sheath.position) &&
                    Vector3.Dot(blade.up,sheath.up)>.999f,"Katana seats in its moving sheath at tier "+tier);
                Check(Near(robe.TransformPoint(socket),sheath.position) && Quaternion.Angle(robe.rotation*rotation,sheath.rotation)<.1f &&
                    Near(left.position,sheath.TransformPoint(Vector3.up*.085f)),"Sheath follows the robe and supporting glove at tier "+tier);
                if(tier==2) Photo("katana-sheathed",body.position,new Vector3(-.84f,.36f,.93f),1.12f);
                player.HandleSwordButtons(false,false,false,true,player.transform.forward);
                yield return new WaitForSeconds(.7f);
            }
            foreach(FirearmTuning tuning in Enum.GetValues(typeof(FirearmTuning)))
            {
                player.TryAdminEquipFirearm(tuning==FirearmTuning.None ? 2 : 3,tuning,out _);
                yield return new WaitForSeconds(.26f);
                var gun=body.Find("Equipped firearm");var mesh=gun.Find(player.GunModel.ToString()).GetComponent<Renderer>();
                Check(mesh.gameObject.activeInHierarchy && Near(right.position,gun.position) && Fitted(right,gun.up) && Fitted(left,gun.forward) &&
                    mesh.bounds.Contains(left.position),"Both gloves hold "+player.GunModel);
                float before=Weight(gloves[1],"Index");
                hero.GetComponent<NebulaHeroVisual>().FirearmRecoil(1.45f);
                yield return new WaitForSeconds(.065f);
                Check(Weight(gloves[1],"Index")>before+.04f && Near(right.position,gun.position),"Trigger finger and grip during recoil on "+player.GunModel);
                if(tuning==FirearmTuning.Brace) Photo("firearm",gun.position+gun.forward*.17f,new Vector3(.48f,.30f,.94f),.69f);
            }
            foreach(BowStage stage in Enum.GetValues(typeof(BowStage)))
            {
                player.TryAdminEquipBow(stage,out _);player.GunAmmo.Value=5;yield return new WaitForSeconds(.25f);
                var bow=body.Find("Equipped bow");var limbs=bow.Find(stage.ToString()).GetComponent<Renderer>();
                Check(limbs.gameObject.activeInHierarchy && limbs.bounds.min.y>=player.transform.position.y+.025f && Fitted(right,bow.up),"Carried bow clears the floor: "+stage);
                player.BowDrawn.Value=true;yield return new WaitForSeconds(.9f);
                var arrow=bow.Find("Star arrow");Vector3 nock=arrow.TransformPoint(Vector3.back*StarArrow.Length);
                Check(arrow.GetComponent<Renderer>().enabled && Near(nock,left.position) && Near(nock,bow.Find("Bow string").GetComponent<LineRenderer>().GetPosition(4)) &&
                    Weight(gloves[0],"Index")>Weight(gloves[0],"Little")+.25f,"Glove, string and arrow meet at full draw: "+stage);
                var aim=Camera.main.transform.forward;aim.y=Mathf.Clamp(aim.y,-.6f,.75f);
                Check(Vector3.Dot(arrow.forward,aim.normalized)>.997f && bow.InverseTransformPoint(arrow.position).z>.16f &&
                    Near(arrow.position,hero.GetComponent<NebulaHeroVisual>().FirearmMuzzle(player.transform.position+Vector3.up)),
                    "Drawn arrow points along the aim and supplies its visible launch point: "+stage);
                if(stage==BowStage.Star) Photo("bow-drawn",body.position+hero.forward*.18f,new Vector3(-.75f,.28f,.9f),1.04f);
            }
            foreach(var entry in new[]{(HammerBranch.Universal,HammerMastery.None),(HammerBranch.Axe,HammerMastery.None),
                (HammerBranch.Axe,HammerMastery.Spin),(HammerBranch.ChargedThrow,HammerMastery.None),
                (HammerBranch.ChargedThrow,HammerMastery.Ricochet),(HammerBranch.ChargedThrow,HammerMastery.Airburst)})
            {
                if(entry.Item2==HammerMastery.None) player.TryAdminEquipHammer(entry.Item1,out _);
                else player.TryAdminEquipHammerMastery(entry.Item2,out _);
                yield return new WaitForSeconds(.24f);
                var hammer=body.GetComponentInChildren<GravihammerVisual>();var held=hammer.HeldModel;
                Check(hammer.Holding && Near(right.position,hammer.MainHand) && Fitted(right,held.up) &&
                    (!hammer.HasSupportGrip || Near(left.position,hammer.OtherHand) && Fitted(left,held.up)),"Grips follow the haft: "+held.name);
                if(entry==(HammerBranch.Axe,HammerMastery.None)) Photo("axe",body.position+hero.forward*.24f,new Vector3(.68f,.27f,.92f),1.15f);
            }
            player.TryAdminEquipHammer(HammerBranch.ChargedThrow,out _);player.TryAdminHammerResources(out _);
            Check(player.TryBeginHammer(true,player.transform.forward),"Throw charge starts");
            yield return new WaitForSeconds(player.HammerSpec.FullCharge+.08f);
            Check(player.TryReleaseHammer(true,player.transform.forward),"Throw releases");
            var throwing=body.GetComponentInChildren<GravihammerVisual>();bool opened=false;
            float end=Time.time+2.7f;
            while(Time.time<end)
            {
                if(!throwing.Holding && Weight(gloves[1],"Middle")<.28f) opened=true;
                if(opened && throwing.Holding && Weight(gloves[1],"Middle")>.7f) break;
                yield return null;
            }
            Check(opened && throwing.Holding && Weight(gloves[1],"Middle")>.7f,"Fingers open on release and close on the returning weapon");
            foreach(var entry in new[]{ImprintKind.Familiar,ImprintKind.Guardian,ImprintKind.ViseWarden,ImprintKind.Bastion,ImprintKind.Hunter,ImprintKind.Packleader})
            {
                player.TryAdminEquipImprint(entry,out _);yield return new WaitForSeconds(.25f);
                var rig=body.Find("Equipped imprint press");var press=rig.Cast<Transform>().Single(m=>m.gameObject.activeInHierarchy && !m.GetComponent<LineRenderer>());
                Check(Near(right.position,press.position) && Fitted(right,press.right),"Glove follows press handle: "+press.name);
                if(entry==ImprintKind.Familiar) Photo("imprint",press.position,new Vector3(.75f,.24f,.82f),.67f);
            }
            var hp=player.Health.Value;player.Health.Value=0;yield return new WaitForSeconds(.34f);
            Check(!body.gameObject.activeInHierarchy && !hero.GetComponentsInChildren<Renderer>().Any(r=>r.transform.IsChildOf(body)),"No held equipment remains on the dead hero");
            player.Health.Value=hp;yield return new WaitForSeconds(.18f);
            Check(body.gameObject.activeInHierarchy && body.Find("Equipped imprint press").gameObject.activeInHierarchy &&
                !body.Find("Equipped bow").gameObject.activeInHierarchy && !body.Find("Equipped firearm").gameObject.activeInHierarchy &&
                !body.Find("Equipped one-handed blade").gameObject.activeInHierarchy && !throwing.HeldModel,"Revive restores only the equipped model");
            if(paired)
            {
                deadline=Time.realtimeSinceStartup+12;
                while(!File.Exists(Path.Combine(output,"peer-passed.txt")))
                { if(Time.realtimeSinceStartup>deadline || File.Exists(Path.Combine(output,"peer-failure.txt"))) throw new Exception("See observer report");yield return null; }
            }
        }

        IEnumerator Observe()
        {
            string port=Path.Combine(output,"peer-port.txt");float deadline=Time.realtimeSinceStartup+75;
            while(!UnityEngine.Rendering.SplashScreen.isFinished || !File.Exists(port))
            { if(Time.realtimeSinceStartup>deadline) throw new Exception("No test host");yield return null; }
            var session=AstralSession.Instance;session.Address="127.0.0.1:"+File.ReadAllText(port);session.StartSession(false);
            while(!AstralPlayer.Local || !(player=RunDirector.Players.FirstOrDefault(p=>p.IsOwnedByServer)))
            { if(Time.realtimeSinceStartup>deadline) throw new Exception("No remote player");yield return null; }
            var seen=new HashSet<string>();
            body=player.GetComponentInChildren<NebulaHeroVisual>().transform.Find("Nebula silhouette");
            left=body.Find("Floating hand 0");right=body.Find("Floating hand 1");
            var hand=right.Find("Hand1").GetComponent<SkinnedMeshRenderer>();
            while(seen.Count<7)
            {
                yield return new WaitForEndOfFrame();
                if(Time.realtimeSinceStartup>deadline) throw new Exception("Remote equipment seen: "+string.Join(", ",seen));
                var sword=body.Find("Equipped one-handed blade");
                if(player.HasKatana && sword && sword.gameObject.activeInHierarchy && player.Sword.Value.Action==SwordAction.Charge)
                {
                    var blade=sword.Find(player.HasShadow ? "ShadowKatana" : "Katana");var sheath=sword.Find("Scabbard");
                    if(Near(blade.TransformPoint(Vector3.up*SwordMotion.EdgeStart),sheath.position) && Near(left.position,sheath.TransformPoint(Vector3.up*.085f))) seen.Add("Mounted katana and bracing fingers");
                }
                var gun=body.Find("Equipped firearm");
                if(gun && gun.gameObject.activeInHierarchy && Fitted(right,gun.up) && Weight(hand,"Middle")>Weight(hand,"Index")+.4f) seen.Add("Trigger grip");
                var bow=body.Find("Equipped bow");
                if(bow && bow.gameObject.activeInHierarchy)
                {
                    var arrow=bow.Find("Star arrow");
                    if(arrow.GetComponent<Renderer>().enabled && Near(left.position,arrow.TransformPoint(Vector3.back*StarArrow.Length))) seen.Add("String grip");
                }
                var hammer=body.GetComponentInChildren<GravihammerVisual>();
                if(hammer && hammer.Holding && Near(right.position,hammer.MainHand) && Fitted(right,hammer.HeldModel.up)) seen.Add("Hammer grip");
                var press=body.Find("Equipped imprint press");
                if(press && press.gameObject.activeInHierarchy && Near(right.position,press.Cast<Transform>().First(t=>t.gameObject.activeSelf).position)) seen.Add("Press grip");
                if(!body.gameObject.activeInHierarchy) seen.Add("Hidden equipment on death");
                else if(seen.Contains("Hidden equipment on death")) seen.Add("Restored equipment on revival");
            }
            foreach(var state in seen) Check(true,"Second client: "+state);
        }

        static bool Near(Vector3 a,Vector3 b) => Vector3.Distance(a,b)<.012f;
        static bool Fitted(Transform hand,Vector3 thumbward) => Vector3.Dot(hand.forward,thumbward)>.995f;
        static float Weight(SkinnedMeshRenderer glove,string finger) =>
            .005f*glove.GetBlendShapeWeight(glove.sharedMesh.GetBlendShapeIndex(finger+"Half"))+
            .01f*glove.GetBlendShapeWeight(glove.sharedMesh.GetBlendShapeIndex(finger+"Curl"));

        void VerifyMesh(SkinnedMeshRenderer glove)
        {
            Check(glove && glove.sharedMesh.blendShapeCount==10,"Five articulated digits on "+glove.name);
            var saved=Enumerable.Range(0,10).Select(glove.GetBlendShapeWeight).ToArray();
            var mesh=new Mesh();for(int k=0;k<10;k++) glove.SetBlendShapeWeight(k,0);
            glove.BakeMesh(mesh);var rest=mesh.vertices;int side=glove.name=="Hand0" ? -1 : 1;
            foreach(var digit in new[]{"Thumb","Index","Middle","Ring","Little"})
            {
                int k=glove.sharedMesh.GetBlendShapeIndex(digit+"Curl");glove.SetBlendShapeWeight(k,100);glove.BakeMesh(mesh);
                var bent=mesh.vertices;float extent=0,cuff=0;int fixedVertices=0;
                for(int v=0;v<rest.Length;v++)
                {
                    float travel=Vector3.Distance(rest[v],bent[v]);extent=Mathf.Max(extent,travel);
                    if(side*rest[v].x<-.055f) cuff=Mathf.Max(cuff,travel);
                    if(travel<.001f) fixedVertices++;
                }
                Check(extent>.025f && cuff<.001f && fixedVertices>rest.Length*.55f,glove.name+" "+digit+" bends independently with a fixed cuff");
                glove.SetBlendShapeWeight(k,0);
            }
            for(int k=0;k<10;k++) glove.SetBlendShapeWeight(k,saved[k]);Destroy(mesh);
        }

        void Photo(string name,Vector3 center,Vector3 view,float size)
        {
            const int layer=30;var renderers=body.GetComponentsInChildren<Renderer>();
            var layers=renderers.Select(r=>r.gameObject.layer).ToArray();
            var camera=new GameObject("Equipment review camera").AddComponent<Camera>();
            var key=new GameObject("Equipment review light").AddComponent<Light>();
            var target=RenderTexture.GetTemporary(640,640,24,RenderTextureFormat.ARGB32);
            var previous=RenderTexture.active;var image=new Texture2D(640,640,TextureFormat.RGB24,false);
            try
            {
                foreach(var r in renderers) r.gameObject.layer=layer;
                key.type=LightType.Directional;key.intensity=1.6f;key.cullingMask=1<<layer;
                key.transform.rotation=hero.rotation*Quaternion.LookRotation(new Vector3(.45f,-.65f,-.8f));
                camera.enabled=false;camera.cullingMask=1<<layer;camera.clearFlags=CameraClearFlags.SolidColor;
                camera.backgroundColor=new Color(.20f,.24f,.29f);camera.orthographic=true;camera.orthographicSize=size;
                camera.transform.position=center+hero.rotation*view.normalized*5;camera.transform.LookAt(center);
                camera.targetTexture=target;camera.Render();RenderTexture.active=target;
                image.ReadPixels(new Rect(0,0,640,640),0,0);image.Apply();File.WriteAllBytes(Path.Combine(output,name+".png"),image.EncodeToPNG());
            }
            finally
            {
                for(int i=0;i<layers.Length;i++) renderers[i].gameObject.layer=layers[i];
                RenderTexture.active=previous;camera.targetTexture=null;RenderTexture.ReleaseTemporary(target);
                Destroy(image);Destroy(camera.gameObject);Destroy(key.gameObject);
            }
        }
    }
}
#endif
