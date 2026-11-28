#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.IO;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    sealed partial class VisualReworkCapture
    {
        bool polishHammerCamera,polishHammerNormal;
        float polishHammerYaw;
        void HammerPolishCamera()
        {
            if(polishHammerNormal) { GameCamera(player.transform.position,0,22);return; }
            var rotation=Quaternion.Euler(14,polishHammerYaw,0);view.orthographic=false;view.fieldOfView=55;
            view.transform.SetPositionAndRotation(player.transform.position+Vector3.up*1.08f+rotation*new Vector3(.1f,.2f,-4.4f),rotation);
        }
        IEnumerator HammerPolishPair(HammerBranch branch,float yaw,bool reduced,bool normal,bool record)
        {
            ClearEnemies();polishHammerYaw=yaw;polishHammerNormal=normal;session.SetReducedEffects(reduced);
            Check(player.TryAdminEquipHammer(branch,out _),"polish captures real ordinary branch "+branch);
            player.Recover(1);yield return Wait(player.HammerSpec.ComboWindow+.1f);
            var target=EvidenceTarget(player.transform.position+Vector3.forward*1.85f);float health=target.Health.Value;
            string name=(record ? "Polish-hammer-pair-" : "NativeRig-NoPNG-")+branch+(normal ? "-player-camera" : "-review-yaw"+yaw)+"-"+(reduced ? "reduced" : "full");title=name;
            Directory.CreateDirectory(FileAt(name));
            var trace=new GameObject("Explicit rendered-face contact trace").AddComponent<HammerContactTrace>();trace.Player=player;
            var recorder=record ? VisualFrameRecorder.Begin(FileAt(name),20,()=>"actual-light-"+player.Hammer.Value.Combo+"-frame-"+Time.frameCount+"-"+player.Hammer.Value.Action) : null;
            for(int strike=0;strike<2;strike++)
            {
                Check(player.TryBeginHammer(false,Vector3.forward),"polish accepted ordinary "+strike);
                Check(player.Hammer.Value.Combo==strike,"polish repeats left-right then right-left");
                yield return Until(()=>player.Hammer.Value.Action==HammerAction.Idle,5);
            }
            yield return Wait(.25f);if(recorder) recorder.Stop();trace.Save(FileAt(name+"/contact.csv"));
            Check(trace.ContactSamples[0]>=2 && trace.ContactSamples[1]>=2,"actual contact frames observed on both striking faces / "+name);
            Check(trace.CorrectOrder && trace.MinimumAlignment>.93f,"actual transformed striking-face normal follows measured contact motion");
            Check(trace.MaximumGripError<.002f,"actual floating hands remain on the two authored grip anchors");
            Check(target && target.Health.Value<health,"accepted ordinary pair damages the actual authoritative target");
            if(recorder) Check(recorder.FrameCount>=30,"actual ordinary pair recorded / "+(normal ? "normal player camera" : "close-up review camera"));
            Destroy(trace.gameObject);if(recorder) Destroy(recorder.gameObject);yield return Wait(.3f);
        }
        IEnumerator HammerPolish()
        {
            yield return MotionScene();driveHammer=polishHammerCamera=true;
            try
            {
                // First measure the actual rig at normal rendering cadence with no PNG IO.
                // Preserve the original narrow contact window and all geometric thresholds.
                foreach(var branch in new[]{HammerBranch.Universal,HammerBranch.ChargedThrow,HammerBranch.Axe})
                    yield return HammerPolishPair(branch,0,false,true,false);
                // A smaller real backbuffer lowers PNG encoding cost, keeping observation
                // cadence separate from capture load. No game timestamps/rates are changed.
                Screen.SetResolution(960,600,FullScreenMode.Windowed);yield return Wait(.35f);
                foreach(var variant in new[]{
                    (HammerBranch.Universal,-120f,false,false),(HammerBranch.Universal,120f,false,false),
                    (HammerBranch.ChargedThrow,-120f,false,false),(HammerBranch.Axe,-120f,false,false),
                    (HammerBranch.Universal,-120f,true,false),(HammerBranch.Universal,120f,true,false),
                    (HammerBranch.Universal,0f,false,true),(HammerBranch.Universal,0f,true,true)})
                {
                    yield return HammerPolishPair(variant.Item1,variant.Item2,variant.Item3,variant.Item4,true);
                }
            }
            finally { driveHammer=polishHammerCamera=polishHammerNormal=false;player.CancelHammerCombat();ClearEnemies();session.SetReducedEffects(oldReduced); }
        }
    }
}
#endif
