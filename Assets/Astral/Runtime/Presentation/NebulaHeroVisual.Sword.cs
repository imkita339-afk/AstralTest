using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Astral
{
    public sealed partial class NebulaHeroVisual
    {
        Transform swordRig,straightSword,katana,shadowKatana,scabbard;
        SwordStrokeVisual bladeSweep;
        Renderer[] blinkSilhouette;
        bool blinkHidden;
        int shownTier;
        readonly List<ShadowRig> shadows=new List<ShadowRig>();
        readonly SwingEdgeTracker swordEdge=new SwingEdgeTracker();
        int lungeShown=int.MinValue,lungeTipShown=int.MinValue;
        // Robe mesh units from its collar. The two leather loops sit against its left waist.
        static readonly Vector3 HipSocket=new Vector3(-.222f,-.152f,.092f);
        static readonly Quaternion HipSheathRotation=new BladePose(Vector3.zero,new Vector3(-.085f,-.255f,-1),Vector3.right).Rotation;

        sealed class ShadowRig
        {
            public Transform Root,Form,Blade,Scabbard,Hand,FreeHand;
            public SwordStrokeVisual Sweep;
            public readonly List<Renderer> Mist=new List<Renderer>();
        }

        void TickSwordPresentation()
        {
            if(!Owner || Preview || !Owner.IsSpawned) return;
            var spec=Owner.Blade;
            if(!Owner.HasSword || Owner.Health.Value<=0 || !spec || !spec.SwordModel || !spec.KatanaModel || !spec.ScabbardModel)
            {
                HideBlinkSilhouette(false);
                if(swordRig && swordRig.gameObject.activeSelf) swordRig.gameObject.SetActive(false);
                return;
            }
            if(!swordRig)
            {
                swordRig=new GameObject("Equipped one-handed blade").transform;
                swordRig.SetParent(bodyRoot,false);
                straightSword=BladeModel(spec.SwordModel,swordRig);
                katana=BladeModel(spec.KatanaModel,swordRig);
                if(spec.ShadowKatanaModel) shadowKatana=BladeModel(spec.ShadowKatanaModel,swordRig);
                scabbard=BladeModel(spec.ScabbardModel,swordRig);
                // Capture the living silhouette and equipment before adding the independent
                // route effect or echoes. They must remain visible while the bearer phases out.
                blinkSilhouette=bodyRoot.GetComponentsInChildren<Renderer>(true);
                bladeSweep=SwordStrokeVisual.Create(swordRig);
            }
            if(!swordRig.gameObject.activeSelf) swordRig.gameObject.SetActive(true);
            int tier=Owner.Evolution.Value;
            if(shownTier!=tier)
            {
                straightSword.gameObject.SetActive(tier==1);
                katana.gameObject.SetActive(tier==2 || tier>=3 && !shadowKatana);
                if(shadowKatana) shadowKatana.gameObject.SetActive(tier>=3);
                else ShadeKatana(katana,tier>=3);
                scabbard.gameObject.SetActive(tier>=2);
                shownTier=tier;
            }

            var stroke=Owner.Sword.Value;
            // Hit-stop holds the weapon pose; a blink stays on the gameplay clock so the body never snaps back.
            double now=stroke.Blink ? Owner.CombatTime : Owner.PresentationTime;
            float phase=stroke.Phase(now);
            bool busy=stroke.Action!=SwordAction.Idle;
            bool reduced=PlanetVfxStyle.Reduced;
            float visibility=PlanetVfxStyle.Opacity(Owner);
            Quaternion facing=busy ? Quaternion.LookRotation(stroke.Action==SwordAction.Charge ? Owner.SwordChargeAim : stroke.Aim) : Owner.transform.rotation;
            Vector3 foot=Owner.transform.position;
            var pose=SwordAttackAnimation.Pose(stroke,phase,tier>=2,spec.Range,spec.Arc);
            HideBlinkSilhouette(InBlink(stroke,phase,reduced));
            if(busy)
            {
                if(stroke.Blink)
                {
                    // NetworkTransform and the stroke can arrive on different frames. The
                    // opening and the first frame at the exit belong to the recorded route.
                    Vector3 anchor=phase<SwordMotion.BlinkPhase ? stroke.Origin : stroke.BlinkDestination;
                    float release=Ease(SwordMotion.BlinkPhase+.08f,SwordMotion.BlinkPhase+.30f,phase);
                    Vector3 correction=(anchor-foot)*(1-release);
                    bodyRoot.position+=correction;
                    foot+=correction;
                }
                float weight=StanceWeight(stroke,phase);
                bodyRoot.rotation=Quaternion.Slerp(bodyRoot.rotation,facing*Stance(stroke,pose,phase),weight);
                if(stroke.Action==SwordAction.Thrust && !stroke.Blink && !stroke.Hit)
                {
                    Vector3 path=SwordMotion.LungeFoot(stroke,SwordMotion.Advance(stroke,phase));
                    foot=Vector3.Lerp(path,foot,Ease(SwordMotion.ThrustEnd,1,phase));
                }
                foot+=SwordMotion.ChestOffset(facing);
                bodyRoot.position+=Vector3.down*(Crouch(stroke,phase)*weight);
                hands[0].position=Vector3.Lerp(hands[0].position,foot+facing*OffHand(stroke,pose,phase),weight);
            }
            else foot+=Vector3.up*bodyRoot.localPosition.y;

            Transform weapon=tier>=2 ? katana : straightSword;
            if(tier>=3 && shadowKatana) weapon=shadowKatana;
            if(tier>=2)
            {
                var mount=robe ? robe : bodyRoot;
                scabbard.SetPositionAndRotation(mount.TransformPoint(robe ? HipSocket : new Vector3(-.36f,-.26f,.15f)),mount.rotation*HipSheathRotation);
                pose=MountedBlade(stroke,phase,spec,foot,facing,scabbard,pose);
                float brace=BraceWeight(stroke,phase);
                if(brace>0) GripHand(0,scabbard.TransformPoint(Vector3.up*.085f),-scabbard.up,-scabbard.right,Grip.Handle,brace);
            }
            if(busy) SetBladePose(weapon,foot,facing,pose);
            else weapon.SetPositionAndRotation(bodyRoot.TransformPoint(pose.Grip-Vector3.up*RootHeight),bodyRoot.rotation*pose.Rotation);
            GripHand(1,weapon.position,weapon.up,weapon.right,Grip.Handle);
            Vector3 effectOrigin=stroke.Action==SwordAction.Thrust ? stroke.Origin+SwordMotion.ChestOffset(facing) : foot;
            bladeSweep.Draw(stroke,now,tier,spec.Range,spec.Arc,effectOrigin,facing,false,reduced,visibility);
            PresentSwordMotion(stroke,phase,tier,weapon,spec.Range,visibility);
            ShowSwordEchoes(spec,now,reduced,visibility);
        }

        // Particle layer of the blade: stardust shed by the edge, the lunge's pressure and
        // wind, and the rift of a katana blink. Pure presentation of the replicated stroke.
        void PresentSwordMotion(SwordStroke stroke,float phase,int tier,Transform weapon,float length,float visibility)
        {
            Color tint=tier>=3 ? new Color(.58f,.36f,.95f) : tier==2 ? new Color(.62f,.93f,1) : new Color(.5f,.8f,1);
            Color edge=tier>=3 ? new Color(.93f,.77f,1) : new Color(.86f,1,1);
            bool slash=stroke.Action==SwordAction.Slash,thrust=stroke.Action==SwordAction.Thrust;
            bool active=slash ? phase>=SwordMotion.SlashStart-.04f && phase<=SwordMotion.SlashEnd+.02f :
                thrust && !stroke.Blink && !stroke.Hit && phase>=SwordMotion.ThrustStart && phase<=SwordMotion.ThrustEnd;
            Vector3 heel=weapon.position+weapon.up*(length*.28f),tip=weapon.position+weapon.up*length;
            swordEdge.Sample(stroke.Sequence,heel,tip,active,edge,thrust ? 1.35f : tier>=2 ? 1.15f : 1,visibility);
            if(!thrust) return;
            if(stroke.Sequence!=lungeShown && phase>=(stroke.Blink ? SwordMotion.BlinkPhase+.02f : SwordMotion.ThrustStart))
            {
                lungeShown=stroke.Sequence;
                if(stroke.Blink)
                {
                    if(stroke.StopAt>.05f) WeaponSwingVfx.Blink(stroke.Origin,stroke.BlinkDestination,SwordMotion.BlinkCutRadius,tint,edge,visibility);
                }
                else WeaponSwingVfx.Lunge(stroke.Origin,stroke.Aim,Mathf.Max(stroke.StopAt,stroke.Travel),tint,visibility);
            }
            if(!stroke.Blink && stroke.Sequence!=lungeTipShown && (stroke.Hit ? phase>=stroke.ContactPhase : phase>=SwordMotion.ThrustEnd))
            {
                lungeTipShown=stroke.Sequence;
                WeaponSwingVfx.LungeTip(tip,stroke.Aim,edge,visibility,stroke.Hit);
            }
        }

        static float Ease(float a,float b,float phase) => Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,phase));
        static bool InBlink(SwordStroke stroke,float phase,bool reduced) => stroke.Blink &&
            phase>=SwordMotion.BlinkPhase-(reduced ? .045f : .09f) && phase<SwordMotion.BlinkPhase+(reduced ? .025f : .05f);

        void HideBlinkSilhouette(bool hidden)
        {
            if(blinkHidden==hidden) return;
            blinkHidden=hidden;
            foreach(var renderer in blinkSilhouette)
                if(renderer) renderer.forceRenderingOff=hidden;
        }

        static float StanceWeight(SwordStroke stroke,float phase)
        {
            if(stroke.Action==SwordAction.Charge) return Ease(0,.35f,phase);
            float entry=stroke.Action==SwordAction.Thrust && stroke.Combo==0 ? 1 : Ease(0,.18f,phase);
            return entry*(1-Ease(.80f,1,phase));
        }

        static float Crouch(SwordStroke stroke,float phase) => stroke.Action==SwordAction.Charge ? .11f :
            stroke.Action==SwordAction.Thrust ? .11f*(1-Ease(SwordMotion.ThrustStart,SwordMotion.ThrustEnd,phase)) : 0;

        static Quaternion Stance(SwordStroke stroke,BladePose pose,float phase)
        {
            if(stroke.Action==SwordAction.Slash)
                return Quaternion.Euler(4-10*pose.Axis.y,19*pose.Axis.x,-6*pose.Axis.x);
            float draw=stroke.Action==SwordAction.Charge ? 0 : Ease(SwordMotion.ThrustStart,SwordMotion.ThrustEnd,phase);
            return Quaternion.Euler(Mathf.Lerp(8,16,draw),Mathf.Lerp(-17,13,draw),Mathf.Lerp(-5,4,draw));
        }

        static Vector3 OffHand(SwordStroke stroke,BladePose pose,float phase)
        {
            if(stroke.Action==SwordAction.Slash)
                return new Vector3(-.79f,.86f-.12f*pose.Axis.y,.13f-.21f*pose.Axis.x);
            Vector3 brace=new Vector3(-.71f,.99f,.36f);
            float draw=stroke.Action==SwordAction.Charge ? 0 : Ease(SwordMotion.ThrustStart,SwordMotion.ThrustEnd,phase);
            return Vector3.Lerp(brace,new Vector3(-.78f,.85f,-.30f),draw);
        }

        static float BraceWeight(SwordStroke stroke,float phase)
        {
            if(stroke.Action==SwordAction.Idle || stroke.Action==SwordAction.Charge) return 1;
            if(stroke.Blink) return (stroke.Combo==0 ? 1 : Ease(0,.12f,phase))*(1-Ease(SwordMotion.ThrustStart,SwordMotion.BlinkPhase,phase))+Ease(.82f,1,phase);
            return 1-Ease(0,.18f,phase)+Ease(.82f,1,phase);
        }

        static BladePose MountedBlade(SwordStroke stroke,float phase,SwordAsset spec,Vector3 foot,Quaternion facing,Transform sheath,BladePose pose)
        {
            if(stroke.Action!=SwordAction.Charge && !(stroke.Blink && phase<SwordMotion.BlinkPhase)) return pose;
            var inverse=Quaternion.Inverse(facing);
            var socket=new BladePose { Grip=inverse*(sheath.position-foot),Rotation=inverse*sheath.rotation };
            return SwordAttackAnimation.Pose(stroke,phase,true,spec.Range,spec.Arc,socket,sheath.lossyScale.y);
        }

        static Transform BladeModel(GameObject prefab,Transform parent)
        {
            var model=Instantiate(prefab,parent).transform;
            model.name=prefab.name;
            foreach(var part in model.GetComponentsInChildren<Transform>()) part.gameObject.layer=2;
            return model;
        }
        static void SetBladePose(Transform model,Vector3 origin,Quaternion facing,BladePose pose) =>
            model.SetPositionAndRotation(origin+facing*pose.Grip,facing*pose.Rotation);

        static void ShadeKatana(Transform model,bool shadow)
        {
            var block=new MaterialPropertyBlock();
            foreach(var renderer in model.GetComponentsInChildren<MeshRenderer>(true))
            {
                var materials=renderer.sharedMaterials;
                for(int i=0;i<materials.Length;i++)
                {
                    var material=materials[i];
                    if(shadow && material && material.name.Contains("Moonsteel"))
                    {
                        block.SetColor("_Color",new Color(.16f,.09f,.26f));renderer.SetPropertyBlock(block,i);
                    }
                    else renderer.SetPropertyBlock(null,i);
                }
            }
        }

        void ShowSwordEchoes(SwordAsset spec,double now,bool reduced,float visibility)
        {
            int visible=0;
            for(int i=0;i<Owner.SwordEchoes.Count;i++)
            {
                var echo=Owner.SwordEchoes[i];
                if(now<echo.Began || now>=echo.Began+echo.Duration) continue;
                if(shadows.Count==visible) shadows.Add(CreateSwordShadow(spec));
                var ghost=shadows[visible++];
                ghost.Root.gameObject.SetActive(true);
                float phase=echo.Phase(now);
                var facing=Quaternion.LookRotation(echo.Aim);
                Vector3 foot=echo.Blink ? (phase<SwordMotion.BlinkPhase ? echo.Origin : echo.BlinkDestination)
                    : SwordMotion.LungeFoot(echo,SwordMotion.Advance(echo,phase));
                if(!echo.Blink && echo.Hit && echo.Remaining==1)
                {
                    float t=Mathf.Max(0,phase-echo.ContactPhase)*echo.Duration;
                    foot-=echo.Aim*(SwordMotion.ReboundSpeed*t);
                    foot.y+=Mathf.Max(0,SwordMotion.ReboundLift*t-.5f*Owner.Motor.Profile.Gravity*Owner.Motor.Profile.LowJumpMultiplier*t*t);
                }
                ghost.Root.SetPositionAndRotation(foot,facing);
                foot+=SwordMotion.ChestOffset(facing);
                ghost.Root.position=foot;
                PresentShadowEcho(echo,phase,foot,now,reduced,visibility);
                ghost.Form.gameObject.SetActive(!InBlink(echo,phase,reduced));
                var pose=SwordAttackAnimation.Pose(echo,phase,true,spec.Range,spec.Arc);
                float weight=StanceWeight(echo,phase);
                ghost.Form.localPosition=Vector3.up*(.92f-Crouch(echo,phase)*weight);
                ghost.Form.localRotation=Quaternion.Slerp(Quaternion.identity,Stance(echo,pose,phase),weight);
                pose=MountedBlade(echo,phase,spec,foot,facing,ghost.Scabbard,pose);
                SetBladePose(ghost.Blade,foot,facing,pose);
                ghost.Hand.position=ghost.Blade.position;
                ghost.FreeHand.position=Vector3.Lerp(foot+facing*OffHand(echo,pose,phase),
                    ghost.Scabbard.TransformPoint(Vector3.up*.085f),BraceWeight(echo,phase));
                properties.Clear();
                properties.SetFloat(OpacityId,(.30f+.60f*visibility)*(.58f+.42f*Ease(0,.11f,phase))*(1-.66f*Ease(.82f,1,phase)));
                properties.SetFloat(PhaseId,reduced ? 0 : phase);
                foreach(var renderer in ghost.Mist) renderer.SetPropertyBlock(properties);
                ghost.Sweep.Draw(echo,now,3,spec.Range,spec.Arc,echo.Origin+SwordMotion.ChestOffset(facing),facing,true,reduced,visibility);
            }
            for(int i=visible;i<shadows.Count;i++)
            {
                var ghost=shadows[i];
                if(!ghost.Root.gameObject.activeSelf) continue;
                ghost.Form.gameObject.SetActive(false);
                if(!ghost.Sweep.Draw(default,now,3,spec.Range,spec.Arc,Vector3.zero,Quaternion.identity,true,reduced,visibility))
                    ghost.Root.gameObject.SetActive(false);
            }
        }

        ShadowRig CreateSwordShadow(SwordAsset spec)
        {
            var ghost=new ShadowRig{Root=new GameObject("Katana shadow").transform};
            ghost.Root.SetParent(swordRig,false);
            ghost.Form=new GameObject("Phasing silhouette").transform;
            ghost.Form.SetParent(ghost.Root,false);
            var mist=Resources.Load<Material>("SwordShadowMist");
            Transform Part(string label,Vector3 position,Vector3 scale,bool eye=false)
            {
                var go=new GameObject(label){layer=2};var part=go.transform;part.SetParent(ghost.Form,false);
                part.localPosition=position;part.localScale=scale;go.AddComponent<MeshFilter>().sharedMesh=bodyMesh;
                var r=go.AddComponent<MeshRenderer>();
                r.sharedMaterial=eye ? Appearance.EyeMaterial : mist;
                r.shadowCastingMode=ShadowCastingMode.Off;r.receiveShadows=false;
                if(!eye) ghost.Mist.Add(r);
                return part;
            }
            Part("Shadow mantle",new Vector3(0,.03f,0),new Vector3(1.35f,1.17f,1.2f));
            for(int i=-1;i<=1;i+=2)
            {
                Part("Eye",new Vector3(i*.19f,.13f,.60f),new Vector3(.145f,.32f,.068f),true);
                Part("Foot",new Vector3(i*.27f,-.72f,.08f),new Vector3(.29f,.20f,.34f));
            }
            ghost.FreeHand=Part("Free hand",Vector3.zero,Vector3.one*.27f);
            ghost.Hand=Part("Sword hand",Vector3.zero,Vector3.one*.27f);
            ghost.Blade=BladeModel(spec.ShadowKatanaModel ? spec.ShadowKatanaModel : spec.KatanaModel,ghost.Form);
            if(!spec.ShadowKatanaModel) ShadeKatana(ghost.Blade,true);
            ghost.Scabbard=BladeModel(spec.ScabbardModel,ghost.Form);
            ghost.Scabbard.localPosition=new Vector3(-.64f,-.20f,.15f);
            ghost.Scabbard.localRotation=HipSheathRotation;
            ghost.Sweep=SwordStrokeVisual.Create(ghost.Root);
            return ghost;
        }
    }
}
