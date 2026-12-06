using System;
using Unity.Netcode;
using UnityEngine;

namespace Astral
{
    public enum SummonAction : byte { Rest, Bite, Fire, Vise, Hop }

    public struct ImprintLash : INetworkSerializable, IEquatable<ImprintLash>
    {
        public double Started;
        public Vector3 Aim;
        public int Side;
        public float Duration;

        public void NetworkSerialize<T>(BufferSerializer<T> s) where T:IReaderWriter
        {
            s.SerializeValue(ref Started); s.SerializeValue(ref Aim);
            s.SerializeValue(ref Side); s.SerializeValue(ref Duration);
        }
        public bool Equals(ImprintLash other) => Started==other.Started && Side==other.Side && Aim.Equals(other.Aim) && Duration==other.Duration;
    }

    public struct ImprintSummon : INetworkSerializable, IEquatable<ImprintSummon>
    {
        public ImprintKind Kind;
        public SummonAction Action;
        public Vector3 Position, Facing, BaseFacing, From, To;
        public double PlacedAt, ActAt, StruckAt;
        public float Lift;

        public void NetworkSerialize<T>(BufferSerializer<T> s) where T:IReaderWriter
        {
            s.SerializeValue(ref Kind); s.SerializeValue(ref Action); s.SerializeValue(ref Position);
            s.SerializeValue(ref Facing); s.SerializeValue(ref BaseFacing); s.SerializeValue(ref From); s.SerializeValue(ref To);
            s.SerializeValue(ref PlacedAt); s.SerializeValue(ref ActAt); s.SerializeValue(ref StruckAt); s.SerializeValue(ref Lift);
        }
        public bool Equals(ImprintSummon o) => Kind==o.Kind && Action==o.Action && Position.Equals(o.Position) &&
            Facing.Equals(o.Facing) && BaseFacing.Equals(o.BaseFacing) && From.Equals(o.From) && To.Equals(o.To) &&
            PlacedAt==o.PlacedAt && ActAt==o.ActAt && StruckAt==o.StruckAt && Lift==o.Lift;
    }

    // Server contacts and client animation share the same rope curve, lunge and hop clock.
    public static class ImprintMotion
    {
        public const float Reach=4.8f, Cycle=.74f, ContactStart=.24f, ContactEnd=.68f;
        public const float PounceStart=.19f, BiteAt=.36f, BiteEnd=.67f, FireAt=.39f, FireEnd=.69f;
        public const float HopLift=.12f, HopAcross=.34f, HopDrop=.65f, HopLand=.85f, HopEnd=1.08f;
        public static float Ease(float a,float b,float t) => Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,t));
        public static Quaternion Frame(Vector3 aim) => Quaternion.LookRotation(Vector3.ProjectOnPlane(aim,Vector3.up).normalized);

        public static Vector3 Grip(Vector3 feet,Vector3 aim,int side,float t)
        {
            float sweep=Ease(.14f,.58f,t), lift=Mathf.Sin(Mathf.PI*Ease(0,.60f,t));
            float pose=Ease(0,.16f,t)*(1-Ease(.69f,1,t));
            var hand=new Vector3(.56f+side*Mathf.Lerp(.30f,-.49f,sweep)*pose,1.08f+.23f*lift,
                .28f+(.14f+.53f*Mathf.Sin(sweep*Mathf.PI))*pose);
            return feet+Frame(aim)*hand;
        }

        public static Quaternion HandleRotation(ImprintLash lash,float t)
        {
            float turn=Mathf.Lerp(76,-63,Ease(.17f,.58f,t))*lash.Side*Mathf.Deg2Rad;
            var outward=new Vector3(Mathf.Sin(turn),.15f+lash.Aim.y,Mathf.Cos(turn)).normalized;
            Vector3 axis=Vector3.Slerp(new Vector3(.66f,-.41f,.62f).normalized,outward,Ease(.05f,.24f,t)*(1-Ease(.69f,1,t)));
            return Frame(lash.Aim)*Quaternion.FromToRotation(Vector3.down,axis);
        }

        public static Vector3 Rope(Vector3 feet,ImprintLash lash,float t,float u,Vector3 socket)
        {
            var frame=Frame(lash.Aim);
            float extension=Ease(.10f+u*.14f,.32f+u*.07f,t)*(1-Ease(.61f+u*.05f,.98f,t));
            float swing=Ease(.23f+u*.07f,.57f+u*.08f,t);
            float angle=(Mathf.Lerp(78,-66,swing)+(1-u)*16)*lash.Side*Mathf.Deg2Rad;
            float radius=u*(Reach-.46f);
            float wave=(u-(t-.13f)*2.6f)/.21f;
            float kink=1.65f*wave*Mathf.Exp(-.8f*wave*wave)*Mathf.Sin(Mathf.PI*u)*lash.Side;
            Vector3 cast=new Vector3(Mathf.Sin(angle)*radius+Mathf.Cos(angle)*kink,
                lash.Aim.y*radius-.14f*Mathf.Sin(u*Mathf.PI)+.21f*Mathf.Exp(-wave*wave),
                Mathf.Cos(angle)*radius-Mathf.Sin(angle)*kink);
            Vector3 slack=new Vector3(.23f*u*u,-1.03f*u,.26f*u*u);
            return Grip(feet,lash.Aim,lash.Side,t)+HandleRotation(lash,t)*socket*(1-u)+frame*Vector3.Lerp(slack,cast,extension);
        }

        public static Vector3 Hop(Vector3 from,Vector3 to,float age)
        {
            float top=Mathf.Max(from.y,to.y)+1.55f;
            Vector3 highStart=new Vector3(from.x,top,from.z), highEnd=new Vector3(to.x,top,to.z);
            if(age<HopAcross) return Vector3.Lerp(from,highStart,Ease(HopLift,HopAcross,age));
            if(age<HopDrop) return Vector3.Lerp(highStart,highEnd,Ease(HopAcross,HopDrop,age));
            return Vector3.Lerp(highEnd,to,Ease(HopDrop,HopLand,age));
        }

        public static Vector3 Pounce(ImprintSummon unit,float age)
        {
            float p=Ease(PounceStart,BiteAt+.055f,age);
            float flight=Mathf.InverseLerp(PounceStart,.52f,age);
            return Vector3.Lerp(unit.From,unit.To,p)+Vector3.up*(Mathf.Sin(Mathf.PI*flight)*unit.Lift);
        }
    }
}
