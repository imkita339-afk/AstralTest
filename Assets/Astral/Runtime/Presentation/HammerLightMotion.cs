using System;
using UnityEngine;

namespace Astral
{
    // Deterministic presentation sampled from the accepted server timestamps.
    // The active striking face follows the arc; it does not arrive at HitAt with zero speed.
    public static class HammerLightMotion
    {
        public const float HammerFaceOffset=.99f,AxeEdgeOffset=2.13f;
        public const float WindAngle=98,FollowAngle=89;
        // Keep the loaded pose and its preparation. Compress only the accelerating stroke and follow-through.
        public const float StrikeDuration=.55f,PrepareShare=.68f;
        public const float ContactScale=PrepareShare+(1-PrepareShare)*StrikeDuration;
        public const float DriveShare=(1-PrepareShare)*StrikeDuration/ContactScale;
        public static float CycleLength(float windup,float recovery) =>
            windup+recovery-windup*(1-ContactScale)*(1+FollowAngle/WindAngle);
        public readonly struct Sample
        {
            public readonly Vector3 FacePosition,FaceNormal,ShaftDirection,FaceVelocity,BodyShift;
            public readonly float Weight,BodyYaw,BodyPitch,BodyRoll,SpeedFraction,Angle;
            public readonly bool Driving;
            public Sample(Vector3 point,Vector3 normal,Vector3 shaft,Vector3 velocity,Vector3 shift,float weight,float yaw,float pitch,float roll,float speed,float angle,bool driving)
            { FacePosition=point;FaceNormal=normal;ShaftDirection=shaft;FaceVelocity=velocity;BodyShift=shift;Weight=weight;BodyYaw=yaw;BodyPitch=pitch;BodyRoll=roll;SpeedFraction=speed;Angle=angle;Driving=driving; }
        }
        static float Smooth(float value) { float t=Mathf.Clamp01(value);return t*t*(3-2*t); }
        internal static Quaternion FaceRotation(Sample swing,int side,Vector3 carrierVelocity)
        {
            Quaternion orientation=Quaternion.LookRotation(Vector3.Cross(swing.FaceNormal*side,swing.ShaftDirection),swing.ShaftDirection);
            if(!swing.Driving) return orientation;
            Vector3 velocity=swing.FaceVelocity+carrierVelocity;
            if(velocity.sqrMagnitude<.0001f) return orientation;
            // Rotate the rigid head and haft together, even when running across the shaft axis.
            Vector3 normal=Vector3.Slerp(swing.FaceNormal,velocity.normalized,Smooth((swing.SpeedFraction-.1f)/.3f));
            return Quaternion.FromToRotation(swing.FaceNormal,normal)*orientation;
        }
        static void Arc(float elapsed,float hit,float before,float after,out float angle,out float speed)
        {
            if(elapsed<hit-before) { angle=-WindAngle;speed=0; }
            else if(elapsed<=hit)
            {
                float t=Mathf.Clamp01((elapsed-hit+before)/before);
                angle=-WindAngle+WindAngle*t*t;speed=2*WindAngle*t/before;
            }
            else if(elapsed<hit+after)
            {
                float t=Mathf.Clamp01((elapsed-hit)/after);
                angle=FollowAngle*(2*t-t*t);speed=2*FollowAngle*(1-t)/after;
            }
            else { angle=FollowAngle;speed=0; }
        }
        public static Sample Evaluate(double now,double began,double hitAt,double ends,int combo,bool axe)
        {
            float windup=(float)Math.Max(.0001,hitAt-began),recovery=(float)Math.Max(.0001,ends-hitAt);
            float before=windup*DriveShare,after=before*FollowAngle/WindAngle;
            float settle=Mathf.Min(.075f,recovery*.1f),prepare=windup-before,recoverAt=windup+after+settle;
            float elapsed=Mathf.Clamp((float)(now-began),0,windup+recovery),sign=(combo&1)==0 ? 1 : -1;
            Arc(elapsed,windup,before,after,out float angle,out float angularSpeed);
            float lead=Mathf.Min(.085f,prepare*.24f);
            float weight=elapsed<prepare ? Smooth((elapsed-lead)/Mathf.Max(.0001f,prepare-lead)) : elapsed>recoverAt ? 1-Smooth((elapsed-recoverAt)/Mathf.Max(.0001f,windup+recovery-recoverAt)) : 1;
            float radians=angle*sign*Mathf.Deg2Rad,radius=axe ? 1.75f : 1.36f;
            Vector3 radial=new Vector3(Mathf.Sin(radians),0,Mathf.Cos(radians));
            Vector3 tangent=new Vector3(Mathf.Cos(radians),0,-Mathf.Sin(radians));
            Vector3 point=radial*radius+new Vector3(0,-.015f,.50f);
            // No vertical slash: a level striking face traverses the target during the whole contact interval.
            Vector3 velocity=tangent*(angularSpeed*sign*Mathf.Deg2Rad*radius);
            float lag=Mathf.Min(.045f,before*.2f);
            Arc(elapsed-lag,windup,before,after,out float bodyAngle,out _);
            float through=Smooth((bodyAngle+WindAngle)/(WindAngle+FollowAngle));
            float bodyWeight=elapsed<prepare ? Smooth(elapsed/(prepare*.76f)) : weight;
            float yaw=sign*Mathf.Lerp(-39,36,through)*bodyWeight;
            float pitch=Mathf.Lerp(-9,13,through)*bodyWeight,roll=sign*Mathf.Lerp(9,-7,through)*bodyWeight;
            // Brace away from the loaded head, then take its weight across the stance.
            Vector3 shift=new Vector3(sign*Mathf.Lerp(.10f,-.075f,through),-.085f,Mathf.Lerp(-.08f,.09f,through))*bodyWeight;
            float speedFraction=angularSpeed/(2*WindAngle/before);
            return new Sample(point,tangent*sign,(radial+Vector3.up*.08f).normalized,velocity,shift,weight,yaw,pitch,roll,speedFraction,angle*sign,elapsed>=prepare && elapsed<=windup+after);
        }
    }
}
