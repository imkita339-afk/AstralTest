using System;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Astral
{
    // What KaraxRig poses each frame. Directions are world space; angles in degrees.
    public sealed class KaraxPose
    {
        public Vector3 Lean;                         // body tilt toward a direction (magnitude = degrees)
        public float Twist;                          // the body turns on its legs (degrees, to the right)
        public float Drop;                           // the body sinks (m); legs bend to keep their feet
        public float Rise;                           // the body lifts (m)
        public float ShellOpen;                      // 0 closed .. 1 the lower sides of the dome lifted open
        public float Tremble;                        // jitter of the plates and body (degrees)
        public readonly float[] ClawLift=new float[2];   // raise each arm at the shoulder (degrees up)
        public readonly float[] ClawWrist=new float[2];  // bend each hand up at the wrist (degrees)
        public readonly float[] ClawSpread=new float[2]; // swing each arm outward (degrees)
        public readonly Vector3[] ClawAim=new Vector3[2];// world point the claw tip reaches toward ...
        public readonly float[] ClawAimWeight=new float[2]; // ... with this weight
        public readonly Vector3[] Feet=new Vector3[10];  // world foot targets (IK)
        public Vector3 Look;                         // world point the eyes follow
        public float EyeDroop;                       // eyes sag (degrees)
        public float EyeRetract;                     // eye stalks pull in (0..1), when hurt
        public float Glow=1;                         // emission of the cracks
    }

    // The authored Karax (Resources/Karax, rigged by Tools/Blender/rig_karax.py), posed procedurally: body tilt and
    // sink, the two shell plates, two-joint claws (shoulder and wrist) that rise, spread and reach for points, eye
    // stalks that follow the heroes and a two-bone IK on each of the ten legs. Presentation only.
    public sealed class KaraxRig
    {
        [Serializable] sealed class RigData
        {
            public string body,front,core;
            public string[] legsUpper,legsLower,legTips,claws,hands,clawTips,eyes,shells,flanks;
            public float height,domeRadius,domeTop;
        }
        struct Bone { public Transform T;public Quaternion Rest;public Vector3 RestPosition; }
        static GameObject prefab;static Material material;static RigData data;static bool loaded;
        static Shader shieldShader;

        public readonly Transform Model;
        readonly Transform root;
        readonly SkinnedMeshRenderer skin;
        SkinnedMeshRenderer shield;
        Material shieldMaterial;
        bool reducedShield;
        readonly MaterialPropertyBlock block=new MaterialPropertyBlock();
        readonly Color emission;
        Bone body;
        readonly Bone[] uppers=new Bone[10],lowers=new Bone[10],arms=new Bone[2],hands=new Bone[2],eyes=new Bone[2],shells=new Bone[2];
        readonly Transform[] tips=new Transform[10],clawTips=new Transform[2],flanks=new Transform[2];
        readonly Vector3[] tipLocal=new Vector3[10],clawTipLocal=new Vector3[2];
        readonly float[] upperLength=new float[10],lowerLength=new float[10];
        readonly float[] shellSign=new float[2];
        Transform core;
        readonly Vector3[] restFeet=new Vector3[10];
        public Vector3 RestFootLocal(int i) => restFeet[i];
        // How far forward a leg stands (-1 back .. 1 front), for poses that lift the front legs.
        public float Frontness(int i) => Mathf.Clamp(restFeet[i].z/Mathf.Max(.1f,KaraxArena.ShellRadius*1.6f),-1,1);
        public Vector3 Core => core ? core.position : Model.position+Vector3.up*KaraxArena.BodyHeight;
        public Vector3 Flank(int side) => flanks[side] ? flanks[side].position : Core;
        public Vector3 ClawTip(int side) => hands[side].T.TransformPoint(clawTipLocal[side]);
        public Vector3 Foot(int i) => lowers[i].T.TransformPoint(tipLocal[i]);
        public Vector3 Eye(int side) => eyes[side].T.position;
        public Renderer Renderer => skin;
        internal SkinnedMeshRenderer ShieldRenderer => shield;

        public static KaraxRig Create(Transform owner)
        {
            if(!Load()) return null;
            return new KaraxRig(owner);
        }

        static bool Load()
        {
            if(loaded) return prefab && material && data!=null;
            loaded=true;
            var json=Resources.Load<TextAsset>("Karax/Karax.rig");
            prefab=Resources.Load<GameObject>("Karax/Karax");
            material=Resources.Load<Material>("Karax/Karax");
            shieldShader=Resources.Load<Shader>("Karax/KaraxCarapace");
            data=json ? JsonUtility.FromJson<RigData>(json.text) : null;
            bool ok=prefab && material && data!=null && data.legsUpper!=null && data.legsUpper.Length==10 && data.hands!=null && data.hands.Length==2 &&
                prefab.GetComponentInChildren<SkinnedMeshRenderer>(true);
            if(!ok) Debug.LogError("Missing boss package Resources/Karax; Karax shows no body.");
            return ok;
        }

        KaraxRig(Transform owner)
        {
            Model=new GameObject("Karax"){layer=2}.transform;
            Model.SetParent(owner,false);
            var instance=Object.Instantiate(prefab,Model,false);
            instance.name="Authored Karax";
            foreach(var t in instance.GetComponentsInChildren<Transform>(true)) t.gameObject.layer=2;
            root=instance.transform;
            skin=instance.GetComponentInChildren<SkinnedMeshRenderer>(true);
            var mats=new Material[Mathf.Max(1,skin.sharedMesh ? skin.sharedMesh.subMeshCount : 1)];
            for(int i=0;i<mats.Length;i++) mats[i]=material;
            skin.sharedMaterials=mats;skin.updateWhenOffscreen=true;
            emission=material.HasProperty("_EmissionColor") ? material.GetColor("_EmissionColor") : new Color(.7f,.45f,1.2f);

            // Placement: the Front marker faces +Z, the body stands at its authored height.
            var bodyT=Find(data.body);var frontT=Find(data.front);
            Vector3 ahead=Model.InverseTransformPoint(frontT.position)-Model.InverseTransformPoint(bodyT.position);ahead.y=0;
            float measured=Mathf.Max(1e-5f,ahead.magnitude);
            root.localRotation=Quaternion.FromToRotation(ahead.normalized,Vector3.forward)*root.localRotation;
            root.localScale*=data.domeRadius*KaraxArena.ModelScale/measured;
            Vector3 b=Model.InverseTransformPoint(bodyT.position);
            root.localPosition+=Vector3.up*(.13f*KaraxArena.ModelScale)-b;
            float lowest=float.MaxValue;
            for(int i=0;i<10;i++) lowest=Mathf.Min(lowest,Model.InverseTransformPoint(Find(data.legTips[i]).position).y);
            root.localPosition+=Vector3.down*lowest;

            body=Capture(data.body);
            for(int i=0;i<10;i++)
            {
                uppers[i]=Capture(data.legsUpper[i]);lowers[i]=Capture(data.legsLower[i]);tips[i]=Find(data.legTips[i]);
                tipLocal[i]=lowers[i].T.InverseTransformPoint(tips[i].position);
                upperLength[i]=Vector3.Distance(uppers[i].T.position,lowers[i].T.position);
                lowerLength[i]=Vector3.Distance(lowers[i].T.position,tips[i].position);
                restFeet[i]=Model.InverseTransformPoint(tips[i].position);
            }
            for(int s=0;s<2;s++)
            {
                arms[s]=Capture(data.claws[s]);hands[s]=Capture(data.hands[s]);clawTips[s]=Find(data.clawTips[s]);
                clawTipLocal[s]=hands[s].T.InverseTransformPoint(clawTips[s].position);
                eyes[s]=Capture(data.eyes[s]);
                shells[s]=Capture(data.shells[s]);
                flanks[s]=Find(data.flanks[s]);
            }
            core=Find(data.core);
            // Which way each plate turns to open: the way that lifts its flank marker outward and up.
            for(int s=0;s<2;s++)
            {
                Vector3 before=Model.InverseTransformPoint(flanks[s] ? flanks[s].position : shells[s].T.position);
                shells[s].T.rotation=Quaternion.AngleAxis(10,Model.forward)*shells[s].T.rotation;
                Vector3 after=Model.InverseTransformPoint(flanks[s] ? flanks[s].position : shells[s].T.position);
                Reset(shells[s]);
                float outward=Mathf.Sign(before.x);
                shellSign[s]=(after.x-before.x)*outward+(after.y-before.y)>0 ? 1 : -1;
            }
        }

        Transform Find(string name) => Find(root,name);
        static Transform Find(Transform t,string name)
        {
            if(t.name==name) return t;
            foreach(Transform c in t) { var f=Find(c,name);if(f) return f; }
            return null;
        }
        Bone Capture(string name)
        {
            var t=Find(name);
            if(!t) throw new InvalidOperationException("Karax rig has no bone "+name);
            return new Bone{T=t,Rest=t.localRotation,RestPosition=t.localPosition};
        }
        static void Reset(Bone b) { b.T.localRotation=b.Rest;b.T.localPosition=b.RestPosition; }
        internal static Quaternion Toward(Vector3 tilt)
        {
            float angle=tilt.magnitude;
            if(angle<1e-3f) return Quaternion.identity;
            Vector3 d=tilt/angle;float a=angle*Mathf.Deg2Rad;
            return Quaternion.FromToRotation(Vector3.up,Vector3.up*Mathf.Cos(a)+d*Mathf.Sin(a));
        }

        public void Apply(KaraxPose pose)
        {
            Reset(body);
            for(int i=0;i<10;i++) { Reset(uppers[i]);Reset(lowers[i]); }
            for(int s=0;s<2;s++) { Reset(arms[s]);Reset(hands[s]);Reset(eyes[s]);Reset(shells[s]); }

            float t=Time.time;
            Vector3 tremble=pose.Tremble>.01f ? new Vector3(Mathf.Sin(t*37),0,Mathf.Cos(t*29))*pose.Tremble : Vector3.zero;
            body.T.rotation=Toward(pose.Lean+tremble)*Quaternion.AngleAxis(pose.Twist,Vector3.up)*body.T.rotation;
            body.T.position+=Vector3.up*(pose.Rise-pose.Drop);
            for(int s=0;s<2;s++)
            {
                float open=pose.ShellOpen*26+(pose.Tremble>.01f ? Mathf.Sin(t*41+s*2)*pose.Tremble*.6f : 0);
                shells[s].T.rotation=Quaternion.AngleAxis(shellSign[s]*open,body.T.forward)*shells[s].T.rotation;
            }
            // Claws: the arm lifts and spreads at the shoulder, the hand bends at the wrist; then both reach
            // toward the aim point (two passes, arm first), so the tip lands where it is sent.
            for(int s=0;s<2;s++)
            {
                var a=arms[s].T;var h=hands[s].T;
                float sideSign=s==0 ? -1 : 1;
                Vector3 outward=body.T.right*sideSign;
                a.rotation=Quaternion.AngleAxis(-pose.ClawLift[s],body.T.right)*Quaternion.AngleAxis(sideSign*pose.ClawSpread[s],body.T.up)*a.rotation;
                // The wrist bends around the axis across the hand (perpendicular to the hand and up).
                Vector3 along=ClawTip(s)-h.position;
                Vector3 hinge=Vector3.Cross(Vector3.up,along);
                if(hinge.sqrMagnitude<1e-4f) hinge=outward;
                h.rotation=Quaternion.AngleAxis(-pose.ClawWrist[s],hinge.normalized)*h.rotation;
                float w=Mathf.Clamp01(pose.ClawAimWeight[s]);
                if(w>.001f)
                    for(int pass=0;pass<2;pass++)
                    {
                        Reach(a,s,pose.ClawAim[s],w*.55f);
                        Reach(h,s,pose.ClawAim[s],w*.8f);
                    }
            }
            // Eye stalks follow the look point; they sag when he is stunned open and pull in when hurt.
            for(int s=0;s<2;s++)
            {
                var e=eyes[s].T;
                Vector3 look=pose.Look-e.position;
                Vector3 bend=Vector3.ProjectOnPlane(look,body.T.up);
                Vector3 tilt=bend.sqrMagnitude>.01f ? bend.normalized*18 : Vector3.zero;
                tilt+=body.T.forward*pose.EyeDroop+body.T.right*(s==0 ? -1 : 1)*Mathf.Sin(t*1.3f+s*2)*4;
                e.rotation=Toward(tilt)*e.rotation;
                if(pose.EyeRetract>.01f) e.localScale=Vector3.one*Mathf.Lerp(1,.72f,pose.EyeRetract);
                else e.localScale=Vector3.one;
            }
            for(int i=0;i<10;i++) SolveLeg(i,pose.Feet[i]);
            block.SetColor("_EmissionColor",emission*Mathf.Max(0,pose.Glow));
            skin.SetPropertyBlock(block);
        }

        void Reach(Transform joint,int side,Vector3 aim,float weight)
        {
            Vector3 from=ClawTip(side)-joint.position,to=aim-joint.position;
            if(from.sqrMagnitude<1e-4f || to.sqrMagnitude<1e-4f) return;
            joint.rotation=Quaternion.Slerp(Quaternion.identity,Quaternion.FromToRotation(from,to),weight)*joint.rotation;
        }

        void SolveLeg(int j,Vector3 target)
        {
            var up=uppers[j].T;var lo=lowers[j].T;
            float a=upperLength[j],b=lowerLength[j];
            Vector3 hip=up.position,knee=lo.position;
            Vector3 toTarget=target-hip;
            float d=Mathf.Clamp(toTarget.magnitude,Mathf.Abs(a-b)+.05f,(a+b)*.999f);
            Vector3 dir=toTarget.sqrMagnitude>1e-6f ? toTarget.normalized : Vector3.down;
            // Crab legs arch upward: bend the knee toward up and out.
            Vector3 pole=knee-hip;pole-=dir*Vector3.Dot(pole,dir);
            if(pole.sqrMagnitude<1e-6f) pole=Vector3.up;
            pole=(pole.normalized+Vector3.up*.6f).normalized;pole-=dir*Vector3.Dot(pole,dir);pole.Normalize();
            float x=(a*a+d*d-b*b)/(2*d),h=Mathf.Sqrt(Mathf.Max(0,a*a-x*x));
            Vector3 kneeTarget=hip+dir*x+pole*h;
            up.rotation=Quaternion.FromToRotation(knee-hip,kneeTarget-hip)*up.rotation;
            knee=lo.position;
            Vector3 foot=lo.TransformPoint(tipLocal[j]);
            lo.rotation=Quaternion.FromToRotation(foot-knee,hip+dir*d-knee)*lo.rotation;
        }

        // Bind both renderers before the entrance and distance LOD collect the model's renderers.
        internal void BindShield()
        {
            if(shield || !shieldShader) return;
            var layer=new GameObject("Karax carapace"){layer=skin.gameObject.layer};
            layer.transform.SetParent(skin.transform,false);
            shield=layer.AddComponent<SkinnedMeshRenderer>();
            shield.enabled=false;
            shield.sharedMesh=skin.sharedMesh;
            shield.rootBone=skin.rootBone;
            shield.bones=skin.bones;
            shield.localBounds=skin.localBounds;
            shield.updateWhenOffscreen=skin.updateWhenOffscreen;
            shield.quality=skin.quality;
            shield.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            shield.receiveShadows=false;
            shield.skinnedMotionVectors=false;
            shieldMaterial=new Material(shieldShader);
            var layers=new Material[skin.sharedMesh.subMeshCount];
            for(int i=0;i<layers.Length;i++) layers[i]=shieldMaterial;
            shield.sharedMaterials=layers;
        }

        public void ShowShield(bool visible,bool reduced=false)
        {
            if(!shield) return;
            shield.enabled=visible && skin.enabled && !skin.forceRenderingOff;
            shield.forceRenderingOff=skin.forceRenderingOff;
            if(visible && reducedShield!=reduced)
            {
                reducedShield=reduced;
                shieldMaterial.SetFloat("_Motion",reduced ? 0 : 1);
            }
        }

        public void Detach(Transform parent) { Model.SetParent(parent,true); }
        public void Destroy()
        {
            if(Model) { Model.gameObject.SetActive(false);Object.Destroy(Model.gameObject); }
            if(shieldMaterial) Object.Destroy(shieldMaterial);
        }
    }

    // What KaraxMinionRig poses each frame.
    public sealed class MinionPose
    {
        public float Height;                         // body up (+) or down (-), metres
        public float Pitch,Roll;                     // degrees: nose down (+), right side down (+)
        public float Yaw;                            // degrees: body twist
        public Vector3[] Feet=new Vector3[0];        // world foot targets (IK)
        public readonly float[] Claw=new float[4];   // each claw raised forward (0..1, negative lowers)
        public readonly float[] ClawSpread=new float[4];
        public float Shield;                         // degrees the shield claw swings out (+) or across (-)
        public float ShieldLift;                     // degrees the shield claw rises
        public float Crystal=1;                      // crystal scale pulse
        public float Glow=1,Flash;
    }

    // A minion of Karax (Resources/KaraxMinions): a body, two-bone legs on IK, claws, and a shield or a crystal.
    public sealed class KaraxMinionRig
    {
        [Serializable] sealed class RigData
        {
            public string body,front,shield,crystal;
            public string[] legs,legsLower,legTips,claws,clawTips;
            public float height,shellTop,bodyRadius,span;
        }
        struct Bone { public Transform T;public Quaternion Rest;public Vector3 RestPosition; }
        static Material material;

        public readonly Transform Model;
        readonly Transform root;
        readonly SkinnedMeshRenderer skin;
        readonly MaterialPropertyBlock block=new MaterialPropertyBlock();
        readonly Color emission;
        Bone body,shield,crystal;
        readonly bool hasShield,hasCrystal;
        readonly Bone[] uppers,lowers,claws;
        readonly Vector3[] tipLocal,restFeet;
        readonly float[] upperLength,lowerLength;
        public readonly float Height;
        public int Legs => uppers.Length;
        public int Claws => claws.Length;
        public Renderer Renderer => skin;
        public float Scale { get; }
        public Vector3 RestFootLocal(int i) => restFeet[i];
        public Vector3 Body => body.T.position;

        public static KaraxMinionRig Create(Transform owner,string name,float width)
        {
            var prefab=Resources.Load<GameObject>("KaraxMinions/"+name);
            var json=Resources.Load<TextAsset>("KaraxMinions/"+name+".rig");
            if(!material) material=Resources.Load<Material>("KaraxMinions/KaraxMinions");
            var data=json ? JsonUtility.FromJson<RigData>(json.text) : null;
            if(!prefab || !material || data==null || data.legs==null || data.legsLower==null || data.legsLower.Length!=data.legs.Length)
            { Debug.LogError("Missing minion package Resources/KaraxMinions/"+name);return null; }
            return new KaraxMinionRig(owner,prefab,data,width);
        }

        KaraxMinionRig(Transform owner,GameObject prefab,RigData data,float width)
        {
            Model=new GameObject(prefab.name){layer=2}.transform;
            Model.SetParent(owner,false);
            var instance=Object.Instantiate(prefab,Model,false);
            foreach(var t in instance.GetComponentsInChildren<Transform>(true)) t.gameObject.layer=2;
            root=instance.transform;
            skin=instance.GetComponentInChildren<SkinnedMeshRenderer>(true);
            var mats=new Material[Mathf.Max(1,skin.sharedMesh ? skin.sharedMesh.subMeshCount : 1)];
            for(int i=0;i<mats.Length;i++) mats[i]=material;
            skin.sharedMaterials=mats;skin.updateWhenOffscreen=true;
            emission=material.HasProperty("_EmissionColor") ? material.GetColor("_EmissionColor") : new Color(.7f,.45f,1.2f);
            var bodyT=Find(root,data.body);var frontT=Find(root,data.front);
            Vector3 ahead=Model.InverseTransformPoint(frontT.position)-Model.InverseTransformPoint(bodyT.position);ahead.y=0;
            float measured=Mathf.Max(1e-5f,ahead.magnitude);
            root.localRotation=Quaternion.FromToRotation(ahead.normalized,Vector3.forward)*root.localRotation;
            Scale=width/Mathf.Max(.05f,data.span);
            root.localScale*=data.bodyRadius*Scale/measured;
            Vector3 b=Model.InverseTransformPoint(bodyT.position);
            root.localPosition+=Vector3.up*(data.shellTop*.45f*Scale)-b;
            float lowest=float.MaxValue;
            foreach(var tip in data.legTips) { var t=Find(root,tip);if(t) lowest=Mathf.Min(lowest,Model.InverseTransformPoint(t.position).y); }
            if(lowest<float.MaxValue) root.localPosition+=Vector3.down*lowest;
            Height=data.height*Scale;
            body=Capture(data.body);
            int n=data.legs.Length;
            uppers=new Bone[n];lowers=new Bone[n];tipLocal=new Vector3[n];restFeet=new Vector3[n];upperLength=new float[n];lowerLength=new float[n];
            for(int i=0;i<n;i++)
            {
                uppers[i]=Capture(data.legs[i]);lowers[i]=Capture(data.legsLower[i]);
                var tip=Find(root,data.legTips[i]);
                tipLocal[i]=lowers[i].T.InverseTransformPoint(tip.position);
                upperLength[i]=Vector3.Distance(uppers[i].T.position,lowers[i].T.position);
                lowerLength[i]=Vector3.Distance(lowers[i].T.position,tip.position);
                restFeet[i]=Model.InverseTransformPoint(tip.position);
            }
            claws=new Bone[data.claws!=null ? data.claws.Length : 0];
            for(int i=0;i<claws.Length;i++) claws[i]=Capture(data.claws[i]);
            hasShield=!string.IsNullOrEmpty(data.shield) && Find(root,data.shield);
            if(hasShield) shield=Capture(data.shield);
            hasCrystal=!string.IsNullOrEmpty(data.crystal) && Find(root,data.crystal);
            if(hasCrystal) crystal=Capture(data.crystal);
        }

        static Transform Find(Transform t,string name)
        {
            if(t.name==name) return t;
            foreach(Transform c in t) { var f=Find(c,name);if(f) return f; }
            return null;
        }
        Bone Capture(string name)
        {
            var t=Find(root,name);
            if(!t) throw new InvalidOperationException("Karax minion rig has no bone "+name);
            return new Bone{T=t,Rest=t.localRotation,RestPosition=t.localPosition};
        }
        static void Reset(Bone b) { b.T.localRotation=b.Rest;b.T.localPosition=b.RestPosition;b.T.localScale=Vector3.one; }

        public void Apply(MinionPose pose)
        {
            Reset(body);
            for(int i=0;i<uppers.Length;i++) { Reset(uppers[i]);Reset(lowers[i]); }
            foreach(var c in claws) Reset(c);
            if(hasShield) Reset(shield);
            if(hasCrystal) Reset(crystal);
            body.T.rotation=Quaternion.AngleAxis(pose.Yaw,Vector3.up)*Quaternion.AngleAxis(pose.Pitch,Model.right)*Quaternion.AngleAxis(-pose.Roll,Model.forward)*body.T.rotation;
            body.T.position+=Vector3.up*pose.Height;
            for(int i=0;i<claws.Length;i++)
            {
                float raise=i<pose.Claw.Length ? pose.Claw[i] : 0,spread=i<pose.ClawSpread.Length ? pose.ClawSpread[i] : 0;
                Vector3 side=Vector3.Cross(Vector3.up,claws[i].T.position-body.T.position);
                if(side.sqrMagnitude<1e-6f) side=Model.right;
                claws[i].T.rotation=Quaternion.AngleAxis(spread,Vector3.up)*Quaternion.AngleAxis(-raise*40,side.normalized)*claws[i].T.rotation;
            }
            if(hasShield) shield.T.rotation=Quaternion.AngleAxis(pose.Shield,Vector3.up)*Quaternion.AngleAxis(-pose.ShieldLift,Model.right)*shield.T.rotation;
            if(hasCrystal) crystal.T.localScale=Vector3.one*pose.Crystal;
            if(pose.Feet!=null && pose.Feet.Length==uppers.Length)
                for(int i=0;i<uppers.Length;i++) SolveLeg(i,pose.Feet[i]);
            block.SetColor("_EmissionColor",emission*pose.Glow+Color.white*pose.Flash);
            skin.SetPropertyBlock(block);
        }

        void SolveLeg(int j,Vector3 target)
        {
            var up=uppers[j].T;var lo=lowers[j].T;
            float a=upperLength[j],b=lowerLength[j];
            if(a<1e-4f || b<1e-4f) return;
            Vector3 hip=up.position,knee=lo.position;
            Vector3 toTarget=target-hip;
            float d=Mathf.Clamp(toTarget.magnitude,Mathf.Abs(a-b)+.01f,(a+b)*.999f);
            Vector3 dir=toTarget.sqrMagnitude>1e-8f ? toTarget.normalized : Vector3.down;
            Vector3 pole=knee-hip;pole-=dir*Vector3.Dot(pole,dir);
            if(pole.sqrMagnitude<1e-8f) pole=Vector3.up;
            pole=(pole.normalized+Vector3.up*.5f).normalized;pole-=dir*Vector3.Dot(pole,dir);pole.Normalize();
            float x=(a*a+d*d-b*b)/(2*d),h=Mathf.Sqrt(Mathf.Max(0,a*a-x*x));
            Vector3 kneeTarget=hip+dir*x+pole*h;
            up.rotation=Quaternion.FromToRotation(knee-hip,kneeTarget-hip)*up.rotation;
            knee=lo.position;
            Vector3 foot=lo.TransformPoint(tipLocal[j]);
            lo.rotation=Quaternion.FromToRotation(foot-knee,hip+dir*d-knee)*lo.rotation;
        }

        public void Destroy() { if(Model) { Model.gameObject.SetActive(false);Object.Destroy(Model.gameObject); } }
    }
}
