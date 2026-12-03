using System.Collections.Generic;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Astral
{
    // An authored anomaly (Resources/Anomalies, rigged by Tools/Blender/rig_anomalies.py): its bones by name, reset to
    // rest every frame and turned by AnomalyVisual, a two-bone IK for legs, an arm that stretches to any length and the
    // body's material. Presentation only.
    public sealed class AnomalyRig
    {
        static readonly string[] Packages={"Bent","Watcher","Maw"};
        static readonly float[] RestHeights={.997f,1.193f,.573f};
        sealed class Bone { public Transform T;public Quaternion Rest,World;public Vector3 Position,Scale; }

        readonly Dictionary<string,Bone> bones=new Dictionary<string,Bone>();
        readonly Transform instance;
        public readonly Transform Model;
        public readonly SkinnedMeshRenderer Skin;
        public readonly Material Body;
        readonly Material throat,shroud;
        public readonly float Height;

        public static AnomalyRig Create(Transform owner,int kind)
        {
            var prefab=Resources.Load<GameObject>("Anomalies/"+Packages[kind]);
            if(!prefab || !prefab.GetComponentInChildren<SkinnedMeshRenderer>(true)) { Debug.LogError("Missing boss package Resources/Anomalies/"+Packages[kind]);return null; }
            return new AnomalyRig(owner,prefab,kind);
        }

        static Texture Load(int kind,string map) => Resources.Load<Texture>("Anomalies/Textures/"+Packages[kind]+"_"+map);

        AnomalyRig(Transform owner,GameObject prefab,int kind)
        {
            Model=new GameObject("Anomaly "+Packages[kind]){layer=2}.transform;
            Model.SetParent(owner,false);
            instance=Object.Instantiate(prefab,Model,false).transform;
            instance.name="Authored "+Packages[kind];
            foreach(var t in instance.GetComponentsInChildren<Transform>(true)) t.gameObject.layer=2;
            Skin=instance.GetComponentInChildren<SkinnedMeshRenderer>(true);
            var shader=Resources.Load<Shader>("Anomalies/AnomalyBody");
            Body=new Material(shader ? shader : Shader.Find("Standard"));
            Body.SetTexture("_MainTex",Load(kind,"BaseColor"));Body.SetTexture("_BumpMap",Load(kind,"Normal"));
            Body.SetTexture("_MetalGloss",Load(kind,"MetalGloss"));Body.SetTexture("_EmissionMap",Load(kind,"Emission"));
            // The sheet paints the Watcher almost black and the Maw a deep violet; the sun washes their maps out.
            Body.color=kind==0 ? Color.white : kind==1 ? new Color(.13f,.12f,.18f) : new Color(.42f,.4f,.56f);
            var mats=new Material[Mathf.Max(1,Skin.sharedMesh.subMeshCount)];
            for(int i=0;i<mats.Length;i++) mats[i]=Body;
            if(mats.Length>1)
            {
                // The lining of the mouth: wet flesh, lit from inside when the throat is bare.
                throat=new Material(Body){color=new Color(.16f,.05f,.1f)};
                throat.SetTexture("_MainTex",null);throat.SetTexture("_BumpMap",null);throat.SetTexture("_EmissionMap",null);throat.SetFloat("_Smooth",.5f);
                mats[1]=throat;
            }
            Skin.sharedMaterials=mats;Skin.updateWhenOffscreen=true;
            var smoke=kind==2 ? Resources.Load<Shader>("Anomalies/AnomalyShroud") : null;
            if(smoke)
            {
                // The Maw's shroud: the same skin drawn again as smoke standing on it.
                shroud=new Material(smoke);shroud.SetTexture("_MainTex",Load(kind,"BaseColor"));Body.SetFloat("_Void",1);
                var go=new GameObject("Shroud"){layer=2};go.transform.SetParent(Skin.transform.parent,false);
                go.transform.localPosition=Skin.transform.localPosition;go.transform.localRotation=Skin.transform.localRotation;go.transform.localScale=Skin.transform.localScale;
                var r=go.AddComponent<SkinnedMeshRenderer>();r.sharedMesh=Skin.sharedMesh;r.bones=Skin.bones;r.rootBone=Skin.rootBone;r.localBounds=Skin.localBounds;
                r.sharedMaterials=new[]{shroud};r.updateWhenOffscreen=true;r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;r.receiveShadows=false;
            }

            // Face +Z: the line between the two sides of the body (or its nose) tells the way.
            Vector3 ahead;
            if(kind==2) ahead=Local("Nose")-Local("Body");
            else ahead=Vector3.Cross(Local("Leg_R_Upper")-Local("Leg_L_Upper"),Vector3.up);
            ahead.y=0;
            instance.localRotation=Quaternion.FromToRotation(ahead.normalized,Vector3.forward)*instance.localRotation;
            // Size and floor from the skinned shape itself.
            Height=RestHeights[kind]*AnomalyArena.ModelScale[kind];
            Measure(out float low,out float high,out Vector3 middle);
            instance.localScale*=Height/Mathf.Max(1e-4f,high-low);
            Measure(out low,out high,out middle);
            instance.localPosition-=new Vector3(middle.x,low,middle.z);
            foreach(var t in instance.GetComponentsInChildren<Transform>(true))
                if(!bones.ContainsKey(t.name)) bones[t.name]=new Bone{T=t,Rest=t.localRotation,Position=t.localPosition,Scale=t.localScale,World=Quaternion.Inverse(Model.rotation)*t.rotation};
        }

        static Transform Find(Transform t,string name)
        {
            if(t.name==name) return t;
            foreach(Transform c in t) { var f=Find(c,name);if(f) return f; }
            return null;
        }
        Vector3 Local(string name) { var t=Find(instance,name);return t ? Model.InverseTransformPoint(t.position) : Vector3.zero; }
        void Measure(out float low,out float high,out Vector3 middle)
        {
            var mesh=new Mesh();Skin.BakeMesh(mesh,true);
            low=float.MaxValue;high=float.MinValue;Vector3 sum=Vector3.zero;int n=0;
            foreach(var v in mesh.vertices)
            {
                Vector3 p=Model.InverseTransformPoint(Skin.transform.TransformPoint(v));
                low=Mathf.Min(low,p.y);high=Mathf.Max(high,p.y);sum+=p;n++;
            }
            middle=n>0 ? sum/n : Vector3.zero;
            Object.Destroy(mesh);
        }

        // ------------------------------------------------------------------ posing
        public void Reset()
        {
            foreach(var b in bones.Values) { b.T.localRotation=b.Rest;b.T.localPosition=b.Position;b.T.localScale=b.Scale; }
        }
        public Vector3 Point(string name) => bones.TryGetValue(name,out var b) ? b.T.position : Model.position;
        public void Turn(string name,Vector3 axis,float degrees)
        {
            if(bones.TryGetValue(name,out var b) && Mathf.Abs(degrees)>.01f) b.T.rotation=Quaternion.AngleAxis(degrees,axis)*b.T.rotation;
        }
        public void Move(string name,Vector3 offset) { if(bones.TryGetValue(name,out var b)) b.T.position+=offset; }
        // Turns a joint so that a point hanging from it looks at a target.
        public void Aim(string joint,string end,Vector3 target,float weight,float limit=180)
        {
            if(weight<.001f || !bones.TryGetValue(joint,out var j) || !bones.TryGetValue(end,out var e)) return;
            Vector3 from=e.T.position-j.T.position,to=target-j.T.position;
            if(from.sqrMagnitude<1e-5f || to.sqrMagnitude<1e-5f) return;
            var turn=Quaternion.FromToRotation(from,to);
            turn=Quaternion.RotateTowards(Quaternion.identity,turn,limit);
            j.T.rotation=Quaternion.Slerp(Quaternion.identity,turn,weight)*j.T.rotation;
        }
        static void Swing(Transform t,Vector3 from,Vector3 to) { if(from.sqrMagnitude>1e-8f && to.sqrMagnitude>1e-8f) t.rotation=Quaternion.FromToRotation(from,to)*t.rotation; }

        static Vector3 Knee(Vector3 hip,Vector3 end,float a,float b,Vector3 pole)
        {
            Vector3 dir=end-hip;float d=Mathf.Clamp(dir.magnitude,Mathf.Abs(a-b)+.01f,a+b-.005f);dir=dir.sqrMagnitude>1e-8f ? dir.normalized : Vector3.down;
            float x=(a*a-b*b+d*d)/(2*d),h=Mathf.Sqrt(Mathf.Max(0,a*a-x*x));
            Vector3 bend=Vector3.ProjectOnPlane(pole,dir);
            return hip+dir*x+(bend.sqrMagnitude>1e-6f ? bend.normalized : Vector3.zero)*h;
        }
        // A leg: the ankle goes to a point, the foot keeps its rest turn.
        public void Leg(string side,Vector3 ankle,Vector3 pole)
        {
            if(!bones.TryGetValue("Leg_"+side+"_Upper",out var u) || !bones.TryGetValue("Leg_"+side+"_Lower",out var l) || !bones.TryGetValue("Foot_"+side,out var f)) return;
            float a=Vector3.Distance(u.T.position,l.T.position),b=Vector3.Distance(l.T.position,f.T.position);
            Vector3 knee=Knee(u.T.position,ankle,a,b,pole);
            Swing(u.T,l.T.position-u.T.position,knee-u.T.position);
            Swing(l.T,f.T.position-l.T.position,ankle-l.T.position);
            f.T.rotation=Model.rotation*f.World;
        }
        // The Bent's long arm: upper, lower and hand hang side by side under the chest, so each is laid along the way
        // to the target and drawn out along itself as far as it takes.
        public void StretchArm(Vector3 target,Vector3 pole,float press)
        {
            if(!bones.TryGetValue("Long_Upper",out var u) || !bones.TryGetValue("Long_Lower",out var l) || !bones.TryGetValue("Long_Hand",out var h) || !bones.TryGetValue("Long_Tip",out var tip)) return;
            Vector3 s=u.T.position,e=l.T.position,w=h.T.position,t=tip.T.position;
            float a=Vector3.Distance(s,e),b=Vector3.Distance(e,w),c=Vector3.Distance(w,t);
            Vector3 way=(target-s).normalized;
            Vector3 fingers=Vector3.Slerp(way,Vector3.down,press).normalized;
            Vector3 wrist=target-fingers*c;
            float reach=Vector3.Distance(s,wrist),k=Mathf.Max(1,reach/((a+b)*.94f));
            Vector3 elbow=Knee(s,wrist,a*k,b*k,pole);
            Lengthen(u,e-s,k);Lengthen(l,w-e,k);
            Swing(u.T,e-s,elbow-s);
            l.T.position=elbow;Swing(l.T,w-e,wrist-elbow);
            h.T.position=wrist;Swing(h.T,t-w,target-wrist);
        }
        // The long hand points: the first finger straight and turned about an axis, the others drawn into the palm.
        public void PointFinger(float amount,Vector3 axis,float swing)
        {
            if(amount<.01f) return;
            Vector3 palm=Point("Finger_3_A")-Point("Finger_0_A");
            Curl(1,70*amount,80*amount,palm);Curl(2,60*amount,70*amount,palm);Curl(3,-25*amount,-35*amount,palm);Curl(0,-12*amount,-18*amount,palm);
            Turn("Finger_0_A",axis,swing*amount);Turn("Finger_0_B",axis,swing*.4f*amount);
        }
        public void Curl(int finger,float root,float tip,Vector3 palm)
        {
            string a="Finger_"+finger+"_A",b="Finger_"+finger+"_B";
            Turn(a,Vector3.Cross(Point(b)-Point(a),palm),root);
            Turn(b,Vector3.Cross(Point("Finger_"+finger+"_Tip")-Point(b),palm),tip);
        }
        static void Lengthen(Bone b,Vector3 along,float k)
        {
            if(k<1.001f) return;
            Vector3 d=b.T.InverseTransformDirection(along);
            int axis=Mathf.Abs(d.x)>Mathf.Abs(d.y) ? Mathf.Abs(d.x)>Mathf.Abs(d.z) ? 0 : 2 : Mathf.Abs(d.y)>Mathf.Abs(d.z) ? 1 : 2;
            Vector3 scale=b.Scale;scale[axis]*=k;
            // Drawn out, it grows thinner.
            float thin=1/Mathf.Pow(k,.35f);
            for(int i=0;i<3;i++) if(i!=axis) scale[i]*=thin;
            b.T.localScale=scale;
        }

        public void Set(string name,float value) { Body.SetFloat(name,value);if(throat && name!="_Void") throat.SetFloat(name,value);if(shroud) shroud.SetFloat(name,value); }
        public void Set(string name,Vector4 value) { Body.SetVector(name,value);if(throat) throat.SetVector(name,value);if(shroud) shroud.SetVector(name,value); }
        public void Set(string name,Color value) { Body.SetColor(name,value);if(throat) throat.SetColor(name,value); }

        // The despawning enemy leaves its body to the remains that play its death.
        public void Detach(Transform to) { Model.SetParent(to,true); }
        public void Destroy()
        {
            if(Model) Object.Destroy(Model.gameObject);
            Object.Destroy(Body);if(throat) Object.Destroy(throat);if(shroud) Object.Destroy(shroud);
        }
    }
}
