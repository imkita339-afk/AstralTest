using System;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Astral
{
    // What CibariusRig poses each frame. Directions are world-space and horizontal; angles are degrees unless noted.
    public sealed class CibariusPose
    {
        public Vector3 Lean,CapSkew;            // body / cap tilt toward a direction, magnitude in degrees
        public float Drop;                      // the trunk sinks this far (m); the supports bend to keep their feet
        public readonly float[] Rim=new float[3];     // cap edge droop over each sector (negative lifts it)
        public readonly float[] Bulge=new float[3];   // a support's root bends outward (m)
        public readonly Vector3[] FootShift=new Vector3[3]; // where a foot drags to (world offset)
        public float PlateOpen,PlateTwitch;     // chest plates part (degrees)
        public float BellYaw,BellSwing;         // pendulum: world heading (deg) and swing out (rad)
        public float BellLower;                 // 0 hanging, 1 at BellLowTop with BellLowRotation
        public Vector3 BellLowTop;
        public Quaternion BellLowTilt=Quaternion.identity; // applied to the upright hanging bell
        public Vector3 BellSway;                // extra tilt while it hangs low (axis * degrees)
        public float BellRattle;                // jitter amplitude (degrees)
        public readonly float[] Glow={1,1,1,1,1}; // emission per slot: body, three supports (by sector), bell
    }

    // Authored skinned Cibarius (Resources/Cibarius, cut by Tools/Blender/rig_cibarius.py), posed procedurally:
    // body tilt and sink, cap and its three rims, chest plates, a two-bone IK per support that keeps its foot
    // on the ground, and the amber bell on a pendulum that can be lowered on a cord. Presentation only.
    public sealed class CibariusRig
    {
        [Serializable] sealed class RigData
        {
            public string body,front,cap,bell;
            public string[] rims,plates,upperLegs,lowerLegs;
            public float hipHeight,bellTop,bellBottom;
            public Vector3 hook;
            public Vector3[] feet;
        }
        struct Bone { public Transform T;public Quaternion Rest;public Vector3 RestPosition; }
        static GameObject prefab;static Material material;static RigData data;static bool loaded;

        public readonly Transform Model;
        readonly Transform root;
        readonly SkinnedMeshRenderer skin;
        readonly MaterialPropertyBlock block=new MaterialPropertyBlock();
        readonly Color emission;
        readonly int slotCount;
        Bone body,cap,bell;
        readonly Bone[] rims=new Bone[3],uppers=new Bone[3],lowers=new Bone[3],plates=new Bone[2];
        readonly float[] plateSign=new float[2];
        readonly bool hasPlates;
        // Per sector (support index in the arena): its leg in the model.
        readonly int[] leg=new int[3];
        readonly Vector3[] footModel=new Vector3[3],tipLocal=new Vector3[3];
        readonly float[] upperLength=new float[3],lowerLength=new float[3];
        readonly Vector3[] sector=new Vector3[3];
        Vector3 hookInBody,pivotInBody,cordRestInModel;
        Quaternion bellRestInModel;
        readonly LineRenderer cord;
        public readonly float BellLength;
        public float RestYaw { get; }
        public float RestSwing { get; }
        public Vector3 BellTop { get; private set; }
        public Vector3 BellCenter { get; private set; }
        public Vector3 SectorDirection(int s) => sector[s];
        public Vector3 HipOf(int s) => uppers[leg[s]].T.position;
        public Vector3 FootOf(int s) => lowers[leg[s]].T.TransformPoint(tipLocal[leg[s]]);

        public static CibariusRig Create(Transform owner)
        {
            if(!Load()) return null;
            return new CibariusRig(owner);
        }

        static bool Load()
        {
            if(loaded) return prefab && material && data!=null;
            loaded=true;
            var json=Resources.Load<TextAsset>("Cibarius/Cibarius.rig");
            prefab=Resources.Load<GameObject>("Cibarius/Cibarius");
            material=Resources.Load<Material>("Cibarius/Cibarius");
            data=json ? JsonUtility.FromJson<RigData>(json.text) : null;
            bool ok=prefab && material && data!=null && data.feet!=null && data.feet.Length==3 && prefab.GetComponentInChildren<SkinnedMeshRenderer>(true);
            if(!ok) Debug.LogError("Missing boss package Resources/Cibarius; Cibarius shows no body.");
            return ok;
        }

        CibariusRig(Transform owner)
        {
            Model=new GameObject("Cibarius"){layer=2}.transform;
            Model.SetParent(owner,false);
            var instance=Object.Instantiate(prefab,Model,false);
            instance.name="Authored Cibarius";
            foreach(var t in instance.GetComponentsInChildren<Transform>(true)) t.gameObject.layer=2;
            root=instance.transform;
            skin=instance.GetComponentInChildren<SkinnedMeshRenderer>(true);
            slotCount=Mathf.Max(1,skin.sharedMesh ? skin.sharedMesh.subMeshCount : 1);
            var mats=new Material[slotCount];for(int i=0;i<slotCount;i++) mats[i]=material;
            skin.sharedMaterials=mats;
            skin.updateWhenOffscreen=true;
            emission=material.HasProperty("_EmissionColor") ? material.GetColor("_EmissionColor") : new Color(1.2f,.8f,.35f);

            // Placement from two marker bones: the bell side faces +Z, the hips stand at their authored height.
            var bodyT=Find(data.body);var frontT=Find(data.front);
            Vector3 ahead=Model.InverseTransformPoint(frontT.position)-Model.InverseTransformPoint(bodyT.position);
            float measured=Mathf.Max(1e-5f,ahead.magnitude);ahead.y=0;
            if(ahead.sqrMagnitude>1e-10f) root.localRotation=Quaternion.FromToRotation(ahead.normalized,Vector3.forward)*root.localRotation;
            root.localScale*=.3f*CibariusArena.ModelScale/measured;
            root.localPosition+=Vector3.up*(data.hipHeight*CibariusArena.ModelScale)-Model.InverseTransformPoint(bodyT.position);

            body=Capture(data.body);cap=Capture(data.cap);bell=Capture(data.bell);
            hasPlates=data.plates!=null && data.plates.Length==2 && Find(data.plates[0]) && Find(data.plates[1]);
            if(hasPlates) for(int i=0;i<2;i++)
            {
                plates[i]=Capture(data.plates[i]);
                plateSign[i]=Mathf.Sign(Model.InverseTransformPoint(plates[i].T.position).x);
            }
            // The FBX may mirror X: pick the mapping of the authored feet that matches the knees.
            Vector3 Map(Vector3 b,float mirror) => new Vector3(mirror*b.x,b.z,-b.y)*CibariusArena.ModelScale;
            float score(float mirror)
            {
                float total=0;
                for(int j=0;j<3;j++)
                {
                    Vector3 knee=Model.InverseTransformPoint(Find(data.lowerLegs[j]).position);knee.y=0;
                    Vector3 f=Map(data.feet[j],mirror);f.y=0;
                    total+=Vector3.Angle(knee,f);
                }
                return total;
            }
            float m=score(-1)<=score(1) ? -1 : 1;
            for(int j=0;j<3;j++)
            {
                uppers[j]=Capture(data.upperLegs[j]);lowers[j]=Capture(data.lowerLegs[j]);
                footModel[j]=Map(data.feet[j],m);footModel[j].y=0;
                Vector3 tip=Model.TransformPoint(footModel[j]);
                tipLocal[j]=lowers[j].T.InverseTransformPoint(tip);
                upperLength[j]=Vector3.Distance(uppers[j].T.position,lowers[j].T.position);
                lowerLength[j]=Vector3.Distance(lowers[j].T.position,tip);
            }
            for(int s=0;s<3;s++)
            {
                sector[s]=CibariusArena.Direction(owner,s);
                float best=999;
                for(int j=0;j<3;j++)
                {
                    Vector3 f=Model.TransformDirection(footModel[j]);f.y=0;
                    float angle=Vector3.Angle(f,sector[s]);
                    if(angle<best) { best=angle;leg[s]=j; }
                }
                // Rims are named after legs in the model too.
                rims[s]=Capture(data.rims[leg[s]]);
            }
            // The bell hangs from a pivot on the trunk axis above its hook, so it can swing round the trunk.
            Vector3 hookModel=Model.InverseTransformPoint(bell.T.position);
            Vector3 pivotModel=new Vector3(0,hookModel.y+1.6f,0);
            hookInBody=body.T.InverseTransformPoint(bell.T.position);
            pivotInBody=body.T.InverseTransformPoint(Model.TransformPoint(pivotModel));
            cordRestInModel=hookModel-pivotModel;
            bellRestInModel=Quaternion.Inverse(Model.rotation)*bell.T.rotation;
            BellLength=(data.bellTop-data.bellBottom)*CibariusArena.ModelScale;
            Vector3 flat=cordRestInModel;flat.y=0;
            Vector3 flatWorld=Model.TransformDirection(flat);
            RestYaw=Mathf.Atan2(flatWorld.x,flatWorld.z)*Mathf.Rad2Deg;
            RestSwing=Vector3.Angle(Vector3.down,cordRestInModel)*Mathf.Deg2Rad;
            cord=CosmicVisuals.Line("Bell cord",Model,new Color(.62f,.42f,.5f),.11f);
            cord.useWorldSpace=true;cord.gameObject.layer=2;cord.enabled=false;cord.positionCount=2;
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
            if(!t) throw new InvalidOperationException("Cibarius rig has no bone "+name);
            return new Bone{T=t,Rest=t.localRotation,RestPosition=t.localPosition};
        }
        static void Reset(Bone b) { b.T.localRotation=b.Rest;b.T.localPosition=b.RestPosition; }
        static Quaternion Toward(Vector3 tilt)
        {
            float angle=tilt.magnitude;
            if(angle<1e-3f) return Quaternion.identity;
            Vector3 d=tilt/angle;float a=angle*Mathf.Deg2Rad;
            return Quaternion.FromToRotation(Vector3.up,Vector3.up*Mathf.Cos(a)+d*Mathf.Sin(a));
        }

        public void Apply(CibariusPose pose)
        {
            Reset(body);Reset(cap);Reset(bell);
            foreach(var r in rims) Reset(r);
            for(int j=0;j<3;j++) { Reset(uppers[j]);Reset(lowers[j]); }
            if(hasPlates) foreach(var p in plates) Reset(p);

            body.T.rotation=Toward(pose.Lean)*body.T.rotation;
            body.T.position+=Vector3.down*pose.Drop;
            cap.T.rotation=Toward(pose.CapSkew)*cap.T.rotation;
            for(int s=0;s<3;s++)
            {
                float a=pose.Rim[s]*Mathf.Deg2Rad;Vector3 d=sector[s];
                rims[s].T.rotation=Quaternion.FromToRotation(d,d*Mathf.Cos(a)-Vector3.up*Mathf.Sin(a))*rims[s].T.rotation;
            }
            if(hasPlates) for(int i=0;i<2;i++)
            {
                float open=pose.PlateOpen+pose.PlateTwitch;
                plates[i].T.rotation=Quaternion.AngleAxis(plateSign[i]*open,body.T.up)*plates[i].T.rotation;
            }
            for(int s=0;s<3;s++) SolveLeg(leg[s],Model.TransformPoint(footModel[leg[s]])+pose.FootShift[s],pose.Bulge[s]);
            PoseBell(pose);
            for(int i=0;i<slotCount && i<5;i++)
            {
                int slot=i>=1 && i<=3 ? SectorOfLeg(i-1)+1 : i;
                block.SetColor("_EmissionColor",emission*Mathf.Max(0,pose.Glow[slot]));
                skin.SetPropertyBlock(block,i);
            }
        }
        int SectorOfLeg(int j) { for(int s=0;s<3;s++) if(leg[s]==j) return s;return j; }

        void SolveLeg(int j,Vector3 target,float bulge)
        {
            var up=uppers[j].T;var lo=lowers[j].T;
            float a=upperLength[j],b=lowerLength[j];
            Vector3 hip=up.position,knee=lo.position;
            Vector3 toTarget=target-hip;
            float d=Mathf.Clamp(toTarget.magnitude,Mathf.Abs(a-b)+.05f,(a+b)*.999f);
            Vector3 dir=toTarget.normalized;
            Vector3 pole=knee-hip;pole-=dir*Vector3.Dot(pole,dir);
            if(pole.sqrMagnitude<1e-6f) { pole=knee-Model.position;pole.y=0;pole-=dir*Vector3.Dot(pole,dir); }
            pole.Normalize();
            float x=(a*a+d*d-b*b)/(2*d),h=Mathf.Sqrt(Mathf.Max(0,a*a-x*x))+bulge;
            Vector3 kneeTarget=hip+dir*x+pole*h;
            up.rotation=Quaternion.FromToRotation(knee-hip,kneeTarget-hip)*up.rotation;
            knee=lo.position;
            Vector3 foot=lo.TransformPoint(tipLocal[j]);
            lo.rotation=Quaternion.FromToRotation(foot-knee,hip+dir*d-knee)*lo.rotation;
        }

        void PoseBell(CibariusPose pose)
        {
            Vector3 hook=body.T.TransformPoint(hookInBody),pivot=body.T.TransformPoint(pivotInBody);
            float length=cordRestInModel.magnitude;
            Quaternion restWorld=Model.rotation*bellRestInModel;
            Vector3 restCord=Model.TransformDirection(cordRestInModel).normalized;
            // Hanging: swing out by BellSwing toward BellYaw.
            Vector3 heading=Quaternion.Euler(0,pose.BellYaw,0)*Vector3.forward;
            Vector3 cordDir=Vector3.down*Mathf.Cos(pose.BellSwing)+heading*Mathf.Sin(pose.BellSwing);
            Vector3 hangTop=pivot+cordDir*length;
            Quaternion hangRotation=Quaternion.FromToRotation(restCord,cordDir)*restWorld;
            // Lowered: upright (or on its side) with its top at BellLowTop.
            Quaternion low=pose.BellLowTilt*restWorld;
            float k=Mathf.Clamp01(pose.BellLower);
            Vector3 top=Vector3.Lerp(hangTop,pose.BellLowTop,k);
            Quaternion rotation=Quaternion.Slerp(hangRotation,low,k);
            float sway=pose.BellSway.magnitude;
            if(sway>.01f) rotation=Quaternion.AngleAxis(sway,pose.BellSway/sway)*rotation;
            if(pose.BellRattle>.01f)
            {
                float t=Time.time*31;
                rotation=Quaternion.Euler(Mathf.Sin(t)*pose.BellRattle,Mathf.Sin(t*1.37f)*pose.BellRattle*.6f,Mathf.Cos(t*.83f)*pose.BellRattle)*rotation;
            }
            bell.T.position=top;bell.T.rotation=rotation;
            BellTop=top;
            BellCenter=top+rotation*Quaternion.Inverse(restWorld)*Vector3.down*(BellLength*.5f);
            float stretch=Vector3.Distance(top,hook);
            cord.enabled=stretch>.25f;
            if(cord.enabled)
            {
                cord.SetPosition(0,hook);cord.SetPosition(1,top);
                cord.widthMultiplier=Mathf.Lerp(1.2f,.6f,Mathf.Clamp01(stretch/4));
            }
        }

        public void Detach(Transform parent) { Model.SetParent(parent,true); }
        public void Destroy() { if(Model) { Model.gameObject.SetActive(false);Object.Destroy(Model.gameObject); } }
    }
}
