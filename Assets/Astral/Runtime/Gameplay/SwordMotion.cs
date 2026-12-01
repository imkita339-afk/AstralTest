using System;
using Unity.Netcode;
using UnityEngine;

namespace Astral
{
    public enum SwordAction : byte { Idle, Slash, Charge, Thrust }

    public struct SwordStroke : INetworkSerializable, IEquatable<SwordStroke>
    {
        public SwordAction Action;
        public int Sequence, Combo, Remaining;
        public Vector3 Origin, Aim;
        public double Began;
        public float Duration, Travel, StopAt, ContactPhase, Rise;
        public bool Hit, Blink;
        public Vector3 BlinkDestination => Origin+Aim*StopAt+Vector3.up*Rise;
        public Vector3 CutDisplacement => Aim*StopAt;
        public float Phase(double now) => Mathf.Clamp01((float)(now-Began)/Mathf.Max(.001f,Duration));
        public void NetworkSerialize<T>(BufferSerializer<T> s) where T:IReaderWriter
        {
            s.SerializeValue(ref Action);s.SerializeValue(ref Sequence);s.SerializeValue(ref Combo);s.SerializeValue(ref Remaining);
            s.SerializeValue(ref Origin);s.SerializeValue(ref Aim);s.SerializeValue(ref Began);s.SerializeValue(ref Duration);
            s.SerializeValue(ref Travel);s.SerializeValue(ref StopAt);s.SerializeValue(ref ContactPhase);s.SerializeValue(ref Hit);
            s.SerializeValue(ref Blink);s.SerializeValue(ref Rise);
        }
        public bool Equals(SwordStroke o) => Action==o.Action && Sequence==o.Sequence && Combo==o.Combo && Remaining==o.Remaining &&
            Origin.Equals(o.Origin) && Aim.Equals(o.Aim) && Began==o.Began && Duration==o.Duration && Travel==o.Travel &&
            StopAt==o.StopAt && ContactPhase==o.ContactPhase && Hit==o.Hit && Blink==o.Blink && Rise==o.Rise;
    }

    // Coordinates are measured from the player's feet. Imported weapons point along local +Y.
    public struct BladePose
    {
        public Vector3 Grip;
        public Quaternion Rotation;
        public Vector3 Axis => Rotation*Vector3.up;
        public BladePose(Vector3 grip,Vector3 axis,Vector3 edge)
        {
            Grip=grip;
            Rotation=Quaternion.LookRotation(Vector3.Cross(edge,axis).normalized,axis.normalized);
        }
        public static BladePose Blend(BladePose a,BladePose b,float t) => new BladePose {
            Grip=Vector3.Lerp(a.Grip,b.Grip,t),Rotation=Quaternion.Slerp(a.Rotation,b.Rotation,t)
        };
    }

    public static class SwordMotion
    {
        public const float EdgeStart=.22f, SlashStart=.27f, SlashEnd=.72f, ThrustStart=.20f, ThrustEnd=.68f;
        public const float ThrustDuration=.52f;
        public const float BlinkPhase=.30f;
        public const float BlinkCutRadius=1.75f;
        public static Vector3 ChestOffset(Quaternion facing) => (Vector3.up-facing*Vector3.up)*.92f;
        public const float ReboundSpeed=6.5f, ReboundLift=8.4f;
        public static readonly Vector3 Mouth=new Vector3(-.63f,.82f,.09f);
        static readonly Vector3 sheathAxis=new Vector3(-.08f,-.20f,-1).normalized;
        public static readonly BladePose Scabbard=new BladePose(Mouth,sheathAxis,Vector3.right);
        public static readonly BladePose Ready=new BladePose(new Vector3(.65f,.88f,.43f),new Vector3(.42f,.63f,.70f),Vector3.right);
        public static float Advance(SwordStroke stroke,float p)
        {
            if(stroke.Blink) return p<BlinkPhase ? 0 : stroke.StopAt;
            // Front-load the step so the blade extends from a moving shoulder, then settles.
            float remaining=1-Mathf.InverseLerp(ThrustStart,ThrustEnd,p);
            return Mathf.Min(stroke.StopAt,stroke.Travel*(1-remaining*remaining*remaining));
        }

        // The lunge path, never below the ground: a lunge aimed down from the air runs on along the surface.
        public static Vector3 LungeFoot(SwordStroke stroke,float advance)
        {
            Vector3 foot=stroke.Origin+stroke.Aim*advance;
            if(SectorWorld.Instance) foot.y=Mathf.Max(foot.y,SectorWorld.Instance.HeightAt(foot));
            return foot;
        }

        public static BladePose Pose(SwordStroke stroke,float p,bool katana,float length,float arc) =>
            SwordAttackAnimation.Pose(stroke,p,katana,length,arc);
    }
}
