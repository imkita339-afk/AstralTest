using System.Collections.Generic;
using UnityEngine;

namespace Astral
{
    internal sealed class SummonView
    {
        public readonly ImprintKind Kind;
        public readonly Transform Root;
        readonly Transform pose;
        readonly Joint body,head,jaw,tail,crown;
        readonly Leg[] legs;
        readonly LineRenderer focus, cover;
        readonly LineRenderer[] liftTrails;
        readonly float height;
        Vector3 lastPosition;
        float phase,pace;
        double placement,launchedHop,landedHop;
        Vector3 wardCenter;
        bool wardDrawn;

        sealed class Joint
        {
            public readonly Transform T;
            public readonly Quaternion Rest;
            public readonly Vector3 RestPosition;
            public Joint(Transform t) { T=t; Rest=t.localRotation; RestPosition=t.localPosition; }
            public void Reset() => T.localRotation=Rest;
            public void Turn(Vector3 axis,float angle) => T.rotation=Quaternion.AngleAxis(angle,axis)*T.rotation;
        }

        sealed class Leg
        {
            readonly Joint thigh,shin,paw;
            readonly Vector3 home;
            Vector3 planted,departure;
            bool initialized,swinging;
            public Leg(Joint upper,Joint lower,Joint foot,Transform root)
            { thigh=upper; shin=lower; paw=foot; home=root.InverseTransformPoint(foot.T.position); }
            public void Reset() { initialized=false; }
            public void Pose(Transform root,float cycle,float speed,float height,float airborne,bool lunge,float weight)
            {
                thigh.Reset(); shin.Reset(); paw.Reset();
                Vector3 neutral=root.TransformPoint(home);
                Vector3 Surface(Vector3 p)
                {
                    p.y=SectorWorld.Instance ? SectorWorld.Instance.HeightAt(p)+home.y*root.lossyScale.y+.02f : neutral.y;
                    return p;
                }
                if(!initialized) { departure=planted=Surface(neutral); swinging=false; initialized=true; }
                bool stepping=speed>.065f && cycle>.54f;
                Vector3 goal=planted;
                if(lunge)
                {
                    goal=neutral+root.forward*(airborne*.16f*height)+Vector3.up*(airborne*.17f*height);
                    planted=Surface(neutral); swinging=false;
                }
                else if(stepping)
                {
                    if(!swinging) departure=planted;
                    float t=(cycle-.54f)/.46f;
                    Vector3 next=Surface(neutral+root.forward*(.27f*height*speed));
                    goal=Vector3.Lerp(departure,next,Mathf.SmoothStep(0,1,t))+Vector3.up*(Mathf.Sin(Mathf.PI*t)*.18f*height*speed);
                    planted=goal; swinging=true;
                }
                else
                {
                    if(swinging || (goal-neutral).sqrMagnitude>height*height*.42f*.42f)
                        planted=goal=Surface(neutral+root.forward*(speed*.12f*height));
                    swinging=false;
                }
                goal=Vector3.Lerp(paw.T.position,goal,weight);
                // Solve the two rigid links analytically; the paw holds its sole angle through stance.
                Quaternion sole=paw.T.rotation;
                Vector3 hip=thigh.T.position,knee=shin.T.position,ankle=paw.T.position;
                float upper=(knee-hip).magnitude,lower=(ankle-knee).magnitude;
                Vector3 dir=(goal-hip).normalized;
                float length=Mathf.Clamp(Vector3.Distance(hip,goal),Mathf.Abs(upper-lower)+.001f,upper+lower-.0001f);
                if(length<.002f) return;
                Vector3 pole=Vector3.ProjectOnPlane(knee-hip,dir);
                Vector3 bend=Vector3.ProjectOnPlane(root.forward*(home.z>0 ? -1 : 1),dir);
                if(pole.sqrMagnitude>.0002f && Vector3.Dot(pole,bend)>0) bend=pole;
                float along=(upper*upper-lower*lower+length*length)/(2*length);
                Vector3 newKnee=hip+dir*along+bend.normalized*Mathf.Sqrt(Mathf.Max(0,upper*upper-along*along));
                thigh.T.rotation=Quaternion.FromToRotation(knee-hip,newKnee-hip)*thigh.T.rotation;
                shin.T.rotation=Quaternion.FromToRotation(paw.T.position-shin.T.position,hip+dir*length-shin.T.position)*shin.T.rotation;
                paw.T.rotation=Quaternion.Slerp(sole,paw.T.rotation,swinging ? .47f : .07f);
            }
        }

        public SummonView(AstralPlayer owner,ImprintSummon unit,GameObject prefab)
        {
            Kind=unit.Kind;
            Root=new GameObject(Kind+" / "+owner.NetworkObjectId).transform;
            Root.SetPositionAndRotation(unit.Position,Quaternion.LookRotation(unit.BaseFacing));
            pose=new GameObject("Art pivot").transform; pose.SetParent(Root,false);
            var art=Object.Instantiate(prefab,pose,false);
            var joints=new Dictionary<string,Transform>();
            foreach(var part in art.GetComponentsInChildren<Transform>(true)) joints[part.name]=part;
            Joint Find(string name) => joints.TryGetValue(name,out var t) ? new Joint(t) : null;
            height=art.GetComponentInChildren<Renderer>().bounds.size.y;
            height=Mathf.Clamp(height,.45f,1.55f);
            if(ImprintForms.Sentry(Kind))
            {
                crown=Find("Crown");
                focus=ImprintEffects.Thread("Focusing seal",Root,Kind==ImprintKind.Bastion ? ImprintEffects.Gold : ImprintEffects.Ice,.05f,33);
                if(Kind==ImprintKind.Bastion)
                {
                    cover=ImprintEffects.Thread("Bastion ward",Root,ImprintEffects.Gold,.047f,49);
                    liftTrails=new[]{
                        ImprintEffects.Thread("Left plinth wake",Root,ImprintEffects.Gold,.095f,12),
                        ImprintEffects.Thread("Right plinth wake",Root,ImprintEffects.Gold,.095f,12)};
                }
            }
            else
            {
                body=Find("Body"); head=Find("Head"); jaw=Find("Jaw"); tail=Find("Tail");
                var built=new List<Leg>();
                foreach(string limb in new[]{"ForeL","ForeR","HindL","HindR"})
                {
                    var hip=Find(limb); var knee=Find(limb+"Shin"); var paw=Find(limb+"Paw");
                    if(hip!=null && knee!=null && paw!=null) built.Add(new Leg(hip,knee,paw,Root));
                }
                legs=built.ToArray();
            }
            lastPosition=unit.Position;
        }

        public void Tick(AstralPlayer owner,ImprintSummon unit,int slot)
        {
            float dt=Mathf.Max(.001f,Time.deltaTime);
            double now=owner.CombatTime;
            bool placed=placement!=unit.PlacedAt;
            if(placed)
            {
                if(placement>0) ImprintEffects.Stamp(owner,Root.position,height*.72f,ImprintEffects.Iris);
                placement=unit.PlacedAt; lastPosition=unit.Position;
                if(legs!=null) foreach(var leg in legs) leg.Reset();
                if(now-placement<.65) ImprintEffects.Stamp(owner,unit.Position,Mathf.Max(.75f,height),ImprintEffects.Iris);
            }
            float age=(float)(now-unit.ActAt);
            bool hop=unit.Action==SummonAction.Hop, bite=unit.Action==SummonAction.Bite;
            Vector3 p=hop ? ImprintMotion.Hop(unit.From,unit.To,age) : bite ? ImprintMotion.Pounce(unit,age) :
                placed ? unit.Position : Vector3.Lerp(Root.position,unit.Position,1-Mathf.Exp(-24*dt));
            bool sentry=ImprintForms.Sentry(Kind);
            var facing=Quaternion.LookRotation(sentry ? unit.BaseFacing : unit.Facing);
            Root.SetPositionAndRotation(p,placed ? facing : Quaternion.Slerp(Root.rotation,facing,1-Mathf.Exp(-16*dt)));
            float travel=Vector3.ProjectOnPlane(p-lastPosition,Vector3.up).magnitude;
            lastPosition=p;
            float appear=Mathf.Clamp01((float)(now-placement)/.26f);
            float reveal=.24f+.76f*Mathf.SmoothStep(0,1,appear);
            pose.localScale=Vector3.one*reveal;
            if(sentry) Sentry(owner,unit,now,age,hop,placed);
            else Animal(unit,slot,dt,age,travel,bite,appear,now);
        }

        void Sentry(AstralPlayer owner,ImprintSummon unit,double now,float age,bool hop,bool placed)
        {
            float recoil=(float)(now-unit.StruckAt);
            float kick=unit.StruckAt>0 && recoil>=0 ? Mathf.Exp(-20*recoil)*Mathf.Cos(recoil*29) : 0;
            float load=hop ? Mathf.Sin(Mathf.PI*ImprintMotion.Ease(0,ImprintMotion.HopLift,age)) : 0;
            float impact=hop ? Mathf.Sin(Mathf.PI*ImprintMotion.Ease(ImprintMotion.HopLand,ImprintMotion.HopEnd,age)) : 0;
            var scale=pose.localScale.x;
            pose.localScale=new Vector3(1+.012f*(load+impact),1-.025f*(load+impact),1+.012f*(load+impact))*scale;
            if(crown!=null)
            {
                var joint=crown.T; var old=joint.localRotation; crown.Reset();
                var desired=Quaternion.AngleAxis(Vector3.SignedAngle(unit.BaseFacing,unit.Facing,Vector3.up),Root.up)*joint.rotation;
                joint.localPosition=crown.RestPosition;
                joint.position-=unit.Facing*(.012f*kick);
                joint.rotation=desired;
                joint.localRotation=Quaternion.Slerp(old,joint.localRotation,placed ? 1 : 1-Mathf.Exp(-19*Time.deltaTime));
            }
            bool charge=(unit.Action==SummonAction.Fire || unit.Action==SummonAction.Vise) && age>=0 && age<ImprintMotion.FireAt;
            float opacity=PlanetVfxStyle.Opacity(owner);
            focus.enabled=opacity>.01f && (charge || kick>.1f);
            if(focus.enabled)
            {
                float t=charge ? ImprintMotion.Ease(0,ImprintMotion.FireAt,age) : 1;
                Vector3 center=AstralPlayer.ImprintMuzzle(unit);
                Vector3 right=Vector3.Cross(Vector3.up,unit.Facing);
                Color color=Kind==ImprintKind.Bastion ? ImprintEffects.Gold : ImprintEffects.Ice;
                color.a=opacity*(charge ? .45f+.55f*t : kick);
                focus.startColor=focus.endColor=color; focus.widthMultiplier=.04f+.035f*t;
                for(int i=0;i<33;i++)
                {
                    float ang=i*Mathf.PI/16+age*4;
                    focus.SetPosition(i,center+(right*Mathf.Cos(ang)+Vector3.up*Mathf.Sin(ang))*Mathf.Lerp(.29f,.095f,t));
                }
            }
            if(cover)
            {
                if(hop && age>=ImprintMotion.HopLift && age<ImprintMotion.HopAcross && launchedHop!=unit.ActAt)
                {
                    launchedHop=unit.ActAt;
                    ImprintEffects.Stamp(owner,unit.From,.96f,ImprintEffects.Gold);
                }
                for(int side=0;side<liftTrails.Length;side++)
                {
                    var trail=liftTrails[side];
                    trail.enabled=hop && age>ImprintMotion.HopLift && age<ImprintMotion.HopLand && !PlanetVfxStyle.Reduced && opacity>.01f;
                    if(!trail.enabled) continue;
                    var warm=ImprintEffects.Gold; warm.a=.65f*opacity; trail.startColor=warm; warm.a=0; trail.endColor=warm;
                    Vector3 rim=Root.right*(side==0 ? -.38f : .38f)+Root.forward*.23f+Vector3.up*.10f;
                    for(int i=0;i<12;i++)
                        trail.SetPosition(i,ImprintMotion.Hop(unit.From,unit.To,age-i*.012f)+rim);
                }
                cover.enabled=!hop && opacity>.01f;
                if(cover.enabled)
                {
                    var color=ImprintEffects.Gold; color.a=opacity*(.33f+.13f*owner.ImprintShell.Value);
                    cover.startColor=cover.endColor=color;
                    if(!wardDrawn || (Root.position-wardCenter).sqrMagnitude>.0001f)
                    {
                        wardDrawn=true; wardCenter=Root.position;
                        for(int i=0;i<49;i++)
                        {
                            float a=i*Mathf.PI/24;
                            var pos=Root.position+new Vector3(Mathf.Cos(a),0,Mathf.Sin(a))*owner.ImprintSpec.CoverRadius;
                            cover.SetPosition(i,SectorWorld.Instance.SurfacePoint(pos,.065f));
                        }
                    }
                }
            }
            if(hop && age>=ImprintMotion.HopLand && landedHop!=unit.ActAt)
            {
                landedHop=unit.ActAt;
                ImprintEffects.Stamp(owner,Root.position,1.25f,ImprintEffects.Gold);
                if(!PlanetVfxStyle.Reduced && opacity>.12f) AttackImpactVfx.Shock(Root.position,1.14f,ImprintEffects.Gold);
                GameplayAudio.Play(GameSound.Land,owner.NetworkObjectId,Root.position,false,.64f);
            }
        }

        void Animal(ImprintSummon unit,int slot,float dt,float age,float travel,bool bite,float appear,double now)
        {
            float speed=bite ? 0 : Mathf.Clamp01(travel/(dt*3.9f));
            pace=Mathf.MoveTowards(pace,speed,dt*7);
            phase=Mathf.Repeat(phase+(bite ? 0 : travel)/Mathf.Max(.46f,height*1.24f),1);
            float beat=phase*2*Mathf.PI;
            float breathe=Mathf.Sin((float)now*2.7f+slot*1.6f);
            float coil=bite ? ImprintMotion.Ease(0,.14f,age)*(1-ImprintMotion.Ease(.16f,.27f,age)) : 0;
            float spring=bite ? Mathf.Sin(Mathf.PI*ImprintMotion.Ease(ImprintMotion.PounceStart,ImprintMotion.BiteAt+.055f,age)) : 0;
            float snap=bite ? Mathf.Sin(Mathf.PI*ImprintMotion.Ease(.29f,.49f,age)) : 0;
            float settle=bite ? Mathf.Sin(Mathf.PI*ImprintMotion.Ease(.41f,.62f,age)) : 0;
            pose.localPosition=new Vector3(0,(breathe*.012f+Mathf.Cos(beat*2)*.034f*pace-.14f*coil-.07f*settle)*height,0);
            if(body!=null) { body.Reset(); body.Turn(Root.right,coil*12-spring*11+settle*7+Mathf.Sin(beat*2)*pace*4); }
            if(head!=null) { head.Reset(); head.Turn(Root.right,-6*coil+snap*15-spring*9-breathe*1.4f); }
            if(jaw!=null) { jaw.Reset(); jaw.Turn(Root.right,26*(coil+spring)*(1-ImprintMotion.Ease(.29f,.36f,age))); }
            if(tail!=null) { tail.Reset(); tail.Turn(Root.up,Mathf.Sin(beat+.6f)*14*pace+breathe*5); tail.Turn(Root.right,coil*13-spring*16); }
            for(int j=0;j<legs.Length;j++)
            {
                float offset=(j==0 || j==3 ? 0 : .5f)+(j>=2 ? .07f : 0)+slot*.13f;
                legs[j].Pose(Root,Mathf.Repeat(phase+offset,1),pace,height,spring,bite,appear);
            }
        }
    }
}
