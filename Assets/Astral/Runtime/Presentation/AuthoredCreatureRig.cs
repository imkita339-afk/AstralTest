using System;
using System.Collections.Generic;
using Astral.Core;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Astral
{
    // Authored skinned Mushroom Eye and Coil Robot (Resources/<Id>, cut from the creature sheet by
    // Tools/Blender/rig_sheet_creatures.py). Placed from two marker bones (Body, Front), so no FBX axis
    // setting is assumed; posed procedurally from the replicated attack state. Presentation only.
    //   Mushroom Eye: sinks into the ground while it travels (only the cap glides at ground level), its eye
    //     follows the local hero, the cap rears back and swells through the windup while the spore bomb grows
    //     on top, then the bomb flies the attack's real arc.
    //   Coil Robot: four legs step with travel, arcs crawl over the coil during the windup and a jagged
    //     lightning ring runs along the ground at the moment the ring attack lands.
    public sealed class AuthoredCreatureRig
    {
        [Serializable] sealed class RigData
        {
            public int version;
            public string body,front,cap,eye,bomb;
            public float frontToBody,bodyHeight,height,eyeRadius,bodyRadius;
            public string[] legs;
        }
        struct Part { public Transform Bone; public Quaternion Rest,RestInModel;public Vector3 RestScale,Out; public int Index; }
        sealed class Package { public GameObject Prefab;public Material Material;public RigData Data; }

        // Model units per authored metre: both stand about one body size tall.
        const float Scale=3.4f;
        // The spore bomb is the attack: shown larger than on the sheet so its arc reads at range.
        const float BombScale=1.7f;
        static readonly Dictionary<EnemyArchetype,Package> loaded=new Dictionary<EnemyArchetype,Package>();

        public readonly Transform Root;
        readonly EnemyArchetype kind;
        readonly Transform model;
        readonly RigData data;
        readonly SkinnedMeshRenderer skin;
        readonly Vector3 restPosition,pivot;
        readonly Quaternion restRotation;
        readonly Part[] legs;
        Part cap,eye,bomb;
        readonly bool hasCap,hasEye,hasBomb;
        AstralEnemy enemy;
        Vector3 lastPosition;
        float burrow,stride,kick,spin;
        EnemyAttackPhase previousPhase;
        // Coil electricity.
        LineRenderer[] arcs;
        LineRenderer ring;
        float ringAge=10,nextArc;

        public static AuthoredCreatureRig Create(Transform model,EnemyArchetype kind)
        {
            var package=Load(kind);
            return package==null ? null : new AuthoredCreatureRig(model,kind,package);
        }

        AuthoredCreatureRig(Transform model,EnemyArchetype kind,Package package)
        {
            this.model=model;this.kind=kind;data=package.Data;
            var instance=Object.Instantiate(package.Prefab,model,false);
            instance.name="Authored "+kind;
            foreach(var t in instance.GetComponentsInChildren<Transform>(true)) t.gameObject.layer=2;
            skin=instance.GetComponentInChildren<SkinnedMeshRenderer>(true);
            skin.sharedMaterial=package.Material;
            // The spore bomb flies far from the body: bounds follow the bones.
            skin.updateWhenOffscreen=kind==EnemyArchetype.MushroomEye;
            Root=instance.transform;
            var body=Find(Root,data.body);var front=Find(Root,data.front);
            Vector3 ahead=model.InverseTransformPoint(front.position)-model.InverseTransformPoint(body.position);
            float measured=Mathf.Max(1e-4f,ahead.magnitude);ahead.y=0;
            if(ahead.sqrMagnitude>1e-8f) Root.localRotation=Quaternion.FromToRotation(ahead.normalized,Vector3.forward)*Root.localRotation;
            Root.localScale*=data.frontToBody*Scale/measured;
            pivot=Vector3.up*(data.bodyHeight*Scale);
            Root.localPosition+=pivot-model.InverseTransformPoint(body.position);
            restPosition=Root.localPosition;restRotation=Root.localRotation;
            var list=new List<Part>();
            if(data.legs!=null) for(int i=0;i<data.legs.Length;i++) if(Limb(data.legs[i],i,out var leg)) list.Add(leg);
            legs=list.ToArray();
            hasCap=Limb(data.cap,0,out cap);hasEye=Limb(data.eye,0,out eye);hasBomb=Limb(data.bomb,0,out bomb);
            lastPosition=model.position;
            if(kind==EnemyArchetype.CoilRobot)
            {
                arcs=new LineRenderer[3];
                for(int i=0;i<arcs.Length;i++) arcs[i]=Wire("Coil arc",.05f);
                ring=Wire("Coil ring",.09f);
            }
        }

        LineRenderer Wire(string name,float width)
        {
            var line=CosmicVisuals.Line(name,model,new Color(1,.72f,.35f),width);
            line.useWorldSpace=true;line.gameObject.layer=2;line.enabled=false;
            return line;
        }

        bool Limb(string name,int index,out Part limb)
        {
            limb=default;
            var bone=string.IsNullOrEmpty(name) ? null : Find(Root,name);
            if(!bone) return false;
            Vector3 local=model.InverseTransformPoint(bone.position);local.y=0;
            limb=new Part{Bone=bone,Rest=bone.localRotation,RestInModel=Quaternion.Inverse(model.rotation)*bone.rotation,RestScale=bone.localScale,
                Out=local.sqrMagnitude>1e-6f ? local.normalized : Vector3.forward,Index=index};
            return true;
        }

        static void Pose(Part limb,Quaternion inModel) =>
            limb.Bone.localRotation=limb.Rest*(Quaternion.Inverse(limb.RestInModel)*inModel*limb.RestInModel);

        public void Present(EnemyAttackState attack,float charge,float dt)
        {
            if(!enemy) enemy=model.GetComponentInParent<AstralEnemy>();
            Vector3 travel=model.position-lastPosition;lastPosition=model.position;travel.y=0;
            float speed=dt>0 ? travel.magnitude/dt : 0;
            bool struck=previousPhase==EnemyAttackPhase.Windup && attack.Phase!=EnemyAttackPhase.Windup;
            previousPhase=attack.Phase;
            if(struck) kick=1;
            kick=Mathf.MoveTowards(kick,0,dt*3.5f);
            if(kind==EnemyArchetype.MushroomEye) PresentMushroom(attack,charge,dt,speed);
            else PresentCoil(attack,charge,dt,speed,travel,struck);
        }

        // The spore bomb's live position and how far it has grown out of the cap (0..1) during the windup.
        public Vector3 BombPoint { get; private set; }
        public float BombGrowth { get; private set; }
        // 0 standing, 1 travelling under the ground with only the cap showing.
        public float Burrow => burrow;

        void PresentMushroom(EnemyAttackState attack,float charge,float dt,float speed)
        {
            BombGrowth=0;
            float height=data.height*Scale;
            // Travelling means burrowing: the trunk goes under and the cap glides at ground level.
            bool moving=speed>.35f && attack.Phase!=EnemyAttackPhase.Windup && attack.Phase!=EnemyAttackPhase.Executing;
            burrow=Mathf.MoveTowards(burrow,moving ? 1 : 0,dt*(moving ? 2.6f : 1.8f));
            float sink=Mathf.SmoothStep(0,1,burrow)*height*.72f;
            float time=Time.time;
            var sway=Quaternion.Euler(Mathf.Sin(time*1.3f)*2*(1-burrow),0,Mathf.Sin(time*.9f)*2.5f*(1-burrow));
            Root.localRotation=sway*restRotation;
            Root.localPosition=pivot+sway*(restPosition-pivot)+Vector3.down*sink;
            if(hasCap)
            {
                // Rears back and swells through the windup, snaps forward when the bomb leaves.
                var pose=Quaternion.AngleAxis(-charge*11+kick*14,Vector3.right)*Quaternion.AngleAxis(Mathf.Sin(time*1.7f)*3,Vector3.forward);
                Pose(cap,pose);
                cap.Bone.localScale=cap.RestScale*(1+charge*.08f-kick*.05f);
            }
            if(hasEye)
            {
                var hero=AstralPlayer.Local;
                Vector3 look=attack.Phase==EnemyAttackPhase.Windup ? attack.Point : hero ? hero.transform.position+Vector3.up : eye.Bone.position+model.forward;
                Vector3 toward=model.InverseTransformDirection(look-eye.Bone.position);
                var aim=toward.sqrMagnitude>1e-4f ? Quaternion.FromToRotation(Vector3.forward,toward.normalized) : Quaternion.identity;
                Pose(eye,Quaternion.RotateTowards(Quaternion.identity,aim,32));
            }
            if(hasBomb)
            {
                if(enemy && enemy.LobInFlight(out var flying))
                {
                    spin+=dt*540;
                    bomb.Bone.position=flying;
                    bomb.Bone.localRotation=bomb.Rest*Quaternion.Euler(spin,spin*.6f,0);
                    bomb.Bone.localScale=bomb.RestScale*BombScale;
                }
                else
                {
                    // Grows out of the cap's crown as the windup runs; gone otherwise.
                    float grow=attack.Phase==EnemyAttackPhase.Windup ? Mathf.SmoothStep(.05f,1,charge) : 0;
                    bomb.Bone.position=model.TransformPoint(new Vector3(0,height*(1.02f+.08f*grow)-sink,0));
                    bomb.Bone.localRotation=bomb.Rest;
                    bomb.Bone.localScale=bomb.RestScale*Mathf.Max(.001f,grow*BombScale);
                    BombGrowth=grow;
                }
                BombPoint=bomb.Bone.position;
            }
        }

        void PresentCoil(EnemyAttackState attack,float charge,float dt,float speed,Vector3 travel,bool struck)
        {
            stride+=Mathf.Min(speed*dt,.5f)*5.5f;
            float moving=Mathf.Clamp01(speed/1.2f);
            // Its lightning field: it squats low and braces before the strikes.
            float crouch=attack.Variant==1 && attack.Phase==EnemyAttackPhase.Windup ? Mathf.SmoothStep(0,1,Mathf.Clamp01(charge*1.6f)) : 0;
            squat=Mathf.MoveTowards(squat,crouch,dt*(crouch>squat ? 6 : 2.5f));
            float bob=Mathf.Abs(Mathf.Sin(stride))*.035f*moving-charge*.07f-squat*.2f+kick*.05f;
            Vector3 lean=model.InverseTransformDirection(travel);
            var tilt=Quaternion.Euler(Mathf.Clamp(lean.z*40,-6,6),0,Mathf.Clamp(-lean.x*40,-6,6));
            Root.localRotation=tilt*restRotation;
            Root.localPosition=pivot+tilt*(restPosition-pivot)+Vector3.up*bob;
            foreach(var leg in legs)
            {
                // Diagonal pairs step together; a charge braces the legs wider.
                float phase=stride+(leg.Index%2)*Mathf.PI;
                float lift=Mathf.Max(0,Mathf.Sin(phase))*moving;
                float swing=Mathf.Cos(phase)*moving;
                Vector3 axis=Vector3.Cross(leg.Out,Vector3.up);
                var pose=Quaternion.AngleAxis(lift*22-charge*8-squat*24,axis)*Quaternion.AngleAxis(swing*14,Vector3.up);
                Pose(leg,pose);
            }
            // Arcs crawl over the coil while it charges.
            float height=data.height*Scale*model.lossyScale.y,radius=data.bodyRadius*Scale*model.lossyScale.x;
            bool charging=attack.Phase==EnemyAttackPhase.Windup && charge>.05f;
            if(Time.time>=nextArc)
            {
                nextArc=Time.time+.05f;
                for(int i=0;i<arcs.Length;i++)
                {
                    var arc=arcs[i];
                    arc.enabled=charging && UnityEngine.Random.value<.35f+charge*.6f;
                    if(!arc.enabled) continue;
                    float a0=UnityEngine.Random.value*Mathf.PI*2,a1=a0+UnityEngine.Random.Range(.6f,1.8f);
                    float y0=height*UnityEngine.Random.Range(.35f,.75f),y1=height*UnityEngine.Random.Range(.35f,.75f);
                    Jagged(arc,7,u=>model.position+Vector3.up*Mathf.Lerp(y0,y1,u)+Around(Mathf.Lerp(a0,a1,u))*radius*1.35f,radius*.25f);
                    arc.widthMultiplier=.6f+charge;
                }
            }
            // The ring attack lands: lightning runs around the real damage radius.
            if(struck && enemy && attack.Variant==0) { ringAge=0;ringRadius=enemy.Spec.AreaRadius; }
            ringAge+=dt;
            ring.enabled=ringAge<.32f;
            if(ring.enabled)
            {
                var world=SectorWorld.Instance;
                Vector3 center=model.position;
                Jagged(ring,40,u=>{var p=center+Around(u*Mathf.PI*2)*ringRadius*Mathf.Lerp(.85f,1,ringAge/.32f);return world ? world.SurfacePoint(p,.12f) : p;},.18f,true);
                ring.widthMultiplier=Mathf.Lerp(1.6f,.2f,ringAge/.32f);
            }
        }
        float ringRadius,squat;

        static Vector3 Around(float angle) => new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle));

        static void Jagged(LineRenderer line,int count,Func<float,Vector3> path,float jitter,bool closed=false)
        {
            line.positionCount=count+(closed ? 1 : 0);
            for(int i=0;i<count;i++)
            {
                float u=i/(float)(closed ? count : count-1);
                bool end=!closed && (i==0 || i==count-1);
                line.SetPosition(i,path(u)+(end ? Vector3.zero : UnityEngine.Random.insideUnitSphere*jitter));
            }
            if(closed) line.SetPosition(count,line.GetPosition(0));
        }

        static Transform Find(Transform root,string name)
        {
            if(root.name==name) return root;
            foreach(Transform child in root) { var found=Find(child,name);if(found) return found; }
            return null;
        }

        static Package Load(EnemyArchetype kind)
        {
            if(loaded.TryGetValue(kind,out var cached)) return cached;
            loaded[kind]=null;
            string id=kind==EnemyArchetype.MushroomEye ? "MushroomEye" : kind==EnemyArchetype.CoilRobot ? "CoilRobot" : null;
            if(id==null) return null;
            string path=id+"/"+id;
            var json=Resources.Load<TextAsset>(path+".rig");
            var prefab=Resources.Load<GameObject>(path);
            var material=Resources.Load<Material>(path);
            var data=json ? JsonUtility.FromJson<RigData>(json.text) : null;
            if(!prefab || !material || data==null || !Find(prefab.transform,data.body) || !Find(prefab.transform,data.front) ||
               !prefab.GetComponentInChildren<SkinnedMeshRenderer>(true))
            {
                Debug.LogError("Missing creature package Resources/"+id+"; showing the placeholder body.");
                return null;
            }
            return loaded[kind]=new Package{Prefab=prefab,Material=material,Data=data};
        }
    }
}
