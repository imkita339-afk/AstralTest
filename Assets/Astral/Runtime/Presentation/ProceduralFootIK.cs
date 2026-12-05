using System;
using UnityEngine;

namespace Astral
{
    [Serializable]
    public sealed class FootRig
    {
        public Transform Foot,UpperLeg,LowerLeg,Pole;
        public Vector3 Home=new Vector3(.25f,.18f,.1f);
        public int StepGroup;
    }
    [DefaultExecutionOrder(100)]
    public sealed class ProceduralFootIK : MonoBehaviour
    {
        public Transform Root;
        public FootIKProfile Profile;
        public FootRig[] Feet=Array.Empty<FootRig>();
        public bool AutomaticUpdate=true;
        public event Action<Vector3,Vector3> FootPlanted;
        public RaycastHit PlantedHit { get; private set; }
        public Transform PlantedSurface => PlantedHit.collider ? PlantedHit.collider.transform : null;
        public bool Supported { get; private set; }
        public int CompletedSteps { get; private set; }
        public int MovingFeet
        {
            get { int count=0;if(states!=null) foreach(var state in states) if(state.Moving) count++;return count; }
        }
        public Vector3 Velocity { get; private set; }
        public float GaitPhase { get; private set; }
        sealed class State
        {
            public Vector3 Position,From,Target,Normal=Vector3.up,LocalAnchor;
            public Quaternion Rotation;
            public Transform Surface;
            public float Progress,LastStep=-10;
            public bool Moving,Contact;
        }
        State[] states;
        Vector3 lastRoot;
        float clock;
        int nextGroup;
        public void Initialize(Transform root,FootIKProfile profile,FootRig[] feet)
        {
            Root=root;Profile=profile;Feet=feet;states=null;ResetFeet();
        }
        public void ResetFeet()
        {
            if(!Root || Feet==null) return;
            states=new State[Feet.Length];lastRoot=Root.position;Supported=false;nextGroup=0;
            for(int i=0;i<Feet.Length;i++)
            {
                var foot=Feet[i];Vector3 home=Root.TransformPoint(foot.Home);
                states[i]=new State{Position=home,From=home,Target=home,Rotation=Root.rotation};
            }
        }
        void LateUpdate()
        {
            if(!AutomaticUpdate || !Root) return;
            float dt=Mathf.Max(.001f,Time.deltaTime);Vector3 velocity=(Root.position-lastRoot)/dt;
            Tick(dt,velocity);lastRoot=Root.position;
        }
        public void Tick(float dt,Vector3 velocity,bool? grounded=null)
        {
            if(!Root || !Profile || Feet==null || Feet.Length==0 || dt<=0) return;
            if(states==null || states.Length!=Feet.Length || Vector3.Distance(Root.position,lastRoot)>5) ResetFeet();
            Vector3 rootTravel=Root.position-lastRoot;
            dt=Mathf.Min(.1f,dt);clock+=dt;Velocity=velocity;lastRoot=Root.position;
            Supported=grounded ?? RootSupported(velocity);
            float planarSpeed=new Vector2(velocity.x,velocity.z).magnitude;
            Vector3 travelDirection=planarSpeed>.1f ? new Vector3(velocity.x,0,velocity.z)/planarSpeed : Vector3.zero;
            // Quicker steps at speed: a swing never lasts longer than the body needs to cover one full stride,
            // so a small character patters instead of stretching its feet far behind it.
            float longest=planarSpeed>.1f ? 2*Profile.MaximumReach*.78f/planarSpeed : 1;
            float duration=Mathf.Clamp(Mathf.Min(Profile.StepDuration/(1+planarSpeed*.06f),longest),.085f,.3f);
            // A stance lasts one swing of the opposite foot. Match its travel with half a stride
            // on either side of the body, instead of chasing a target left behind in world space.
            float strideReach=Mathf.Clamp(Mathf.Max(Profile.StepDistance,planarSpeed*duration*.5f),Profile.StepDistance,Profile.MaximumReach*.78f);
            if(Supported) GaitPhase=Mathf.Repeat(GaitPhase+new Vector2(rootTravel.x,rootTravel.z).magnitude/Mathf.Max(.1f,strideReach*4)*Mathf.PI*2,Mathf.PI*2);
            for(int i=0;i<Feet.Length;i++)
            {
                var rig=Feet[i];if(!rig.Foot) continue;var s=states[i];
                Vector3 home=Root.TransformPoint(rig.Home);
                if(!Supported || !FindGround(home,out var hit))
                {
                    // Free feet inherit root translation immediately; only the pose is damped.
                    // Damping a world position makes a fast dash leave both feet behind the body.
                    s.Position+=rootTravel;
                    s.Moving=s.Contact=false;s.Surface=null;
                    Vector3 tuck=home+Root.forward*Mathf.Clamp(-velocity.y*.015f,-.12f,.12f)+Vector3.up*.08f;
                    s.Position=Vector3.Lerp(s.Position,tuck,1-Mathf.Exp(-Profile.AirReturnSpeed*dt));
                    s.Rotation=Quaternion.Slerp(s.Rotation,Root.rotation,1-Mathf.Exp(-Profile.RotationSpeed*dt));
                    Apply(rig,s.Position,s.Rotation);continue;
                }
                Vector3 normal=hit.normal;
                Vector3 candidate=hit.point+normal*Profile.FootClearance;
                if(!s.Contact)
                {
                    s.Position=candidate;s.Rotation=GroundRotation(normal);s.Contact=true;Anchor(s,hit);
                }
                if(s.Surface && !s.Moving) s.Position=s.Surface.TransformPoint(s.LocalAnchor);
                float drift=Vector3.Distance(s.Position,candidate);
                bool canStep=!OtherGroupMoving(rig.StepGroup) && clock-s.LastStep>.06f;
                float behind=Vector3.Dot(home-s.Position,travelDirection);
                bool needsStep=planarSpeed>.3f
                    ? behind>strideReach*.9f || drift>strideReach*1.25f || (rig.StepGroup==nextGroup && behind>strideReach*.55f)
                    : drift>Profile.StepDistance;
                if(!s.Moving && canStep && (needsStep || Mathf.Abs(s.Position.y-candidate.y)>.16f))
                {
                    Vector3 predicted=home+travelDirection*strideReach;
                    if(FindGround(predicted,out var ahead)) candidate=ahead.point+ahead.normal*Profile.FootClearance;
                    if(Vector3.ProjectOnPlane(candidate-home,Vector3.up).magnitude<Profile.MaximumReach)
                    {
                        s.Moving=true;s.Progress=0;s.From=s.Position;s.LastStep=clock;
                    }
                }
                RaycastHit touchdown=default;
                if(s.Moving)
                {
                    // The lifted foot travels with the body and aims at its current leading side.
                    // Ground probes remain independent, so steps and slopes still set sole height.
                    s.From+=rootTravel;
                    Vector3 lead=home+travelDirection*Mathf.Min(strideReach,planarSpeed*(duration*.5f+Profile.VelocityPrediction));
                    // If the leading edge disappears, finish on the ground under this foot.
                    // Only this frame's contact may supply the sound and the footprint.
                    if(!FindGround(lead,out var landing) ||
                       (landing.point + landing.normal * Profile.FootClearance - home).sqrMagnitude > Profile.MaximumReach * Profile.MaximumReach)
                        landing=hit;
                    s.Target=landing.point+landing.normal*Profile.FootClearance;s.Normal=landing.normal;
                    s.Surface=landing.collider.transform;s.LocalAnchor=s.Surface.InverseTransformPoint(s.Target);
                    s.Progress=Mathf.Min(1,s.Progress+dt/duration);
                    float ease=s.Progress*s.Progress*(3-2*s.Progress);
                    s.Position=Vector3.Lerp(s.From,s.Target,ease)+Vector3.up*(Mathf.Sin(s.Progress*Mathf.PI)*Profile.StepHeight);
                    if(s.Progress>=1)
                    {
                        s.Position=s.Target;s.Moving=false;normal=landing.normal;nextGroup=rig.StepGroup==0 ? 1 : 0;
                        if ((s.Target-home).sqrMagnitude <= Profile.MaximumReach * Profile.MaximumReach)
                            touchdown=landing;
                    }
                }
                // During takeoff, a sharp reversal or a turn, the other foot may still be in swing.
                // Keep the supporting sole within the silhouette instead of stretching it backwards.
                if(!s.Moving && !touchdown.collider && planarSpeed>.3f)
                {
                    Vector3 offset=Vector3.ProjectOnPlane(s.Position-home,Vector3.up);
                    if(offset.magnitude>strideReach && FindGround(home+Vector3.ClampMagnitude(offset,strideReach),out var support))
                    {
                        s.Position=support.point+support.normal*Profile.FootClearance;Anchor(s,support);
                    }
                }
                Vector3 relative=s.Position-home;
                if(relative.magnitude>Profile.MaximumReach) s.Position=home+relative.normalized*Profile.MaximumReach;
                s.Rotation=Quaternion.Slerp(s.Rotation,GroundRotation(s.Moving ? s.Normal : normal),1-Mathf.Exp(-Profile.RotationSpeed*dt));
                Apply(rig,s.Position,s.Rotation);
                if(touchdown.collider)
                {
                    CompletedSteps++;
                    PlantedHit=touchdown;
                    FootPlanted?.Invoke(touchdown.point,touchdown.normal);
                }
            }
        }
        internal bool RootSupported(Vector3 velocity)
        {
            return velocity.y<.8f && Physics.Raycast(Root.position+Vector3.up*.25f,Vector3.down,.5f,Profile.GroundMask,QueryTriggerInteraction.Ignore);
        }
        bool FindGround(Vector3 home,out RaycastHit hit)
        {
            return Physics.Raycast(home+Vector3.up*Profile.ProbeUp,Vector3.down,out hit,Profile.ProbeUp+Profile.ProbeDown,Profile.GroundMask,QueryTriggerInteraction.Ignore) && Vector3.Angle(hit.normal,Vector3.up)<=Profile.MaximumGroundAngle;
        }
        bool OtherGroupMoving(int group)
        {
            for(int i=0;i<states.Length;i++) if(Feet[i].StepGroup!=group && states[i].Moving) return true;
            return false;
        }
        void Anchor(State s,RaycastHit hit)
        {
            s.Normal=hit.normal;s.Surface=hit.collider.transform;s.LocalAnchor=s.Surface.InverseTransformPoint(s.Position);
        }
        Quaternion GroundRotation(Vector3 normal)
        {
            Vector3 limited=Vector3.RotateTowards(Vector3.up,normal,Profile.MaximumFootTilt*Mathf.Deg2Rad,0);
            return Quaternion.FromToRotation(Vector3.up,limited)*Root.rotation;
        }
        static void Apply(FootRig rig,Vector3 position,Quaternion rotation)
        {
            if(rig.UpperLeg && rig.LowerLeg)
            {
                Vector3 pole=rig.Pole ? rig.Pole.position : rig.UpperLeg.position+rig.UpperLeg.forward;
                SolveTwoBone(rig.UpperLeg,rig.LowerLeg,rig.Foot,position,pole);
            }
            else rig.Foot.position=position;
            rig.Foot.rotation=rotation;
        }
        public static void SolveTwoBone(Transform upper,Transform lower,Transform end,Vector3 target,Vector3 pole)
        {
            Vector3 root=upper.position;float a=Vector3.Distance(root,lower.position),b=Vector3.Distance(lower.position,end.position);
            if(a<.0001f || b<.0001f) return;
            Vector3 direction=target-root;float distance=Mathf.Clamp(direction.magnitude,Mathf.Abs(a-b)+.0001f,a+b-.0001f);direction.Normalize();
            if(direction.sqrMagnitude<.1f) direction=upper.forward;
            Vector3 bend=Vector3.ProjectOnPlane(pole-root,direction).normalized;
            if(bend.sqrMagnitude<.1f) bend=Vector3.ProjectOnPlane(upper.forward,direction).normalized;
            if(bend.sqrMagnitude<.1f) bend=Vector3.Cross(direction,Mathf.Abs(direction.y)<.9f ? Vector3.up : Vector3.forward).normalized;
            float along=(a*a+distance*distance-b*b)/(2*distance),height=Mathf.Sqrt(Mathf.Max(0,a*a-along*along));
            Vector3 knee=root+direction*along+bend*height;
            upper.rotation=Quaternion.FromToRotation(lower.position-root,knee-root)*upper.rotation;
            Vector3 reachable=root+direction*distance;
            lower.rotation=Quaternion.FromToRotation(end.position-lower.position,reachable-lower.position)*lower.rotation;
        }
        void OnDrawGizmosSelected()
        {
            if(!Profile || !Profile.DrawGizmos || states==null) return;
            Gizmos.color=new Color(.5f,1,.8f);
            for(int i=0;i<states.Length;i++) { Gizmos.DrawWireSphere(states[i].Position,.065f);Gizmos.DrawLine(states[i].Position,states[i].Position+states[i].Normal*.2f); }
        }
    }
}
