using System;
using System.IO;
using System.Linq;
using Astral.Core;
using UnityEditor;
using UnityEngine;

namespace Astral.Editor
{
    public static class HeroCharacterVerification
    {
        static void Check(bool condition,string message) { if(!condition) throw new Exception(message);Debug.Log("HERO PASS: "+message); }
        public static void RunAndBuild()
        {
            PrototypeSetup.Setup();MovementVerification.Run();RenderAndCheck();PrototypeSetup.BuildWindows();
        }
        public static void BuildFieldReview()
        {
            MovementVerification.Run();RenderAndCheck();
            var report=BuildPipeline.BuildPlayer(new[]{PrototypeSetup.ScenePath},"Builds/Hero/Astral.exe",
                BuildTarget.StandaloneWindows64,BuildOptions.Development);
            if(report.summary.result!=UnityEditor.Build.Reporting.BuildResult.Succeeded)
                throw new Exception("Hero review player build failed: "+report.summary.result);
        }
        [MenuItem("Astral/Verify character and render animation sheet")]
        public static void RenderAndCheck()
        {
            var motion=new HeroMotionState(7);int closures=0;bool hadHands=false,hadGaze=false,hadBalance=false;float previous=1;
            for(int i=0;i<6000;i++)
            {
                motion.Tick(i/60f,1f/60,0,false);
                if(previous>.5f && motion.Blink<=.5f) closures++;previous=motion.Blink;
                hadHands|=motion.Hands>.05f;hadGaze|=Mathf.Abs(motion.Gaze)>.05f;hadBalance|=Mathf.Abs(motion.Balance)>.05f;
            }
            Check(closures>12 && closures<45,"Blink schedule produces natural, spaced closures");
            Check(hadHands && hadGaze && hadBalance,"Idle scheduling visits hands, curious looks and balance gestures");
            motion.Tick(101,1f/60,7,true);Check(motion.Hands==0 && motion.Gaze==0 && motion.Balance==0,"Actions and movement immediately interrupt idle gestures");
            motion.Tick(102,1f/60,0,false);motion.Tick(102.2f,1f/60,0,false);
            Check(motion.Balance>.5f,"The feet settle and the body catches its balance after a stop");
            var catalog=AssetDatabase.LoadAssetAtPath<GameCatalog>(PrototypeSetup.CatalogPath);
            var star=catalog.Star("lumen_1").Spec;
            var packed=Enumerable.Range(0,36).Select(id=>new InventoryItem(id,star,new Cell(-1,-1))
            { OnField=true,X=(id%6-2.5f)*star.Radius*2,Y=(id/6-2.5f)*star.Radius*2 }).ToArray();
            var packedBuild=FreeField.Evaluate(packed);
            var emptyBuild=FreeField.Evaluate(Array.Empty<InventoryItem>());
            // 36 Lux +1 discs (radius .16) cover about half of the base field.
            Check(emptyBuild.Fill==0 && packedBuild.Fill>.5f && packedBuild.Links.Count>0 && packedBuild[AttributeKind.Lux]>0,"Both field fixtures use physical discs, connections and catalog star power");
            const int size=420;var sheet=new Texture2D(size*4,size*2,TextureFormat.RGB24,false);
            bool eyesOutside=true;var previousTarget=RenderTexture.active;
            using(var rig=new HeroPortraitRig(catalog.HeroAppearance,size))
            {
                var frame=new Texture2D(size,size,TextureFormat.RGB24,false);
                for(int view=0;view<2;view++) for(int pose=0;pose<4;pose++)
                {
                    rig.Visual.PreviewSpeed=pose==0 ? 0 : pose==1 ? 9.8f : pose==2 ? 4 : 23;
                    rig.Visual.PreviewAirborne=pose>=2;rig.Visual.PreviewAction=pose==3;
                    float time=.74f+pose*.16f, yaw=view==0 ? -18 : 123;
                    rig.Visual.PreviewAccent=HeroBuildAccent.From(emptyBuild);
                    rig.Render(time,yaw);
                    // Hold both motion history and shading phase still across the field change.
                    rig.Render(time,yaw);
                    var empty=ReadFrame();
                    rig.Visual.PreviewAccent=HeroBuildAccent.From(packedBuild);
                    rig.Render(time,yaw);
                    var filled=ReadFrame();
                    int maxChannelDifference=0;
                    for(int i=0;i<empty.Length;i++)
                    {
                        int red=Math.Abs(empty[i].r-filled[i].r),green=Math.Abs(empty[i].g-filled[i].g),blue=Math.Abs(empty[i].b-filled[i].b);
                        maxChannelDifference=Math.Max(maxChannelDifference,Math.Max(red,Math.Max(green,blue)));
                    }
                    // Successive MSAA resolves can round a channel to either adjacent 8-bit value.
                    Check(maxChannelDifference<=1,$"Empty and {packedBuild.Fill:P1} field at view {view}, pose {pose}: maximum channel difference {maxChannelDifference}/255");
                    var bodyRoot=rig.Visual.transform.Find("Nebula silhouette/Nebula head");var body=bodyRoot.Find("Living core");
                    for(int i=0;i<2;i++)
                    {
                        var eye=bodyRoot.Find("White eye "+i);var p=eye.localPosition-body.localPosition;var axes=body.localScale*.5f;
                        float surface=axes.z*Mathf.Sqrt(Mathf.Max(0,1-p.x*p.x/(axes.x*axes.x)-p.y*p.y/(axes.y*axes.y)));
                        eyesOutside&=p.z-surface>.05f;
                    }
                    sheet.SetPixels32(pose*size,(1-view)*size,size,size,filled);
                }
                UnityEngine.Object.DestroyImmediate(frame);
                Color32[] ReadFrame()
                {
                    RenderTexture.active=rig.Texture;frame.ReadPixels(new Rect(0,0,size,size),0,0);frame.Apply();
                    RenderTexture.active=previousTarget;
                    return frame.GetPixels32();
                }
            }
            RenderTexture.active=previousTarget;sheet.Apply();Directory.CreateDirectory("Docs/Previews");
            File.WriteAllBytes("Docs/Previews/HeroCharacter.png",sheet.EncodeToPNG());UnityEngine.Object.DestroyImmediate(sheet);
            Check(eyesOutside,"Eyes remain outside the deformed head at rest, while running, jumping and dashing");
            VerifyDeath(catalog);
        }
        static void VerifyDeath(GameCatalog catalog)
        {
            const int size=360;var sheet=new Texture2D(size*5,size,TextureFormat.RGB24,false);
            var previous=RenderTexture.active;
            using(var rig=new HeroPortraitRig(catalog.HeroAppearance,size))
            {
                var frame=new Texture2D(size,size,TextureFormat.RGB24,false);
                rig.Render(1);rig.Visual.PreviewDead=true;
                float[] times={2,2.09f,2.24f,2.8f,4};
                for(int i=0;i<times.Length;i++)
                {
                    rig.Render(times[i]);
                    RenderTexture.active=rig.Texture;frame.ReadPixels(new Rect(0,0,size,size),0,0);frame.Apply();sheet.SetPixels(i*size,0,size,size,frame.GetPixels());
                    RenderTexture.active=previous;
                }
                Check(rig.Visual.SoulVisible && rig.Visual.DeathBursts==1 && !rig.Visual.transform.Find("Nebula silhouette").gameObject.activeSelf,"Death bursts once, leaves a smaller soul and hides the living body");
                rig.Visual.PreviewDead=false;rig.Render(5);
                Check(!rig.Visual.SoulVisible && rig.Visual.transform.Find("Nebula silhouette").gameObject.activeSelf,"Reviving restores the living hero and removes the soul");
                rig.Visual.PreviewDead=true;rig.Render(6);rig.Render(6.3f);
                Check(rig.Visual.DeathBursts==2,"A later death can burst again without repeating while downed");
                UnityEngine.Object.DestroyImmediate(frame);
            }
            RenderTexture.active=previous;sheet.Apply();File.WriteAllBytes("Docs/Previews/HeroDeath.png",sheet.EncodeToPNG());UnityEngine.Object.DestroyImmediate(sheet);
        }
    }
}
