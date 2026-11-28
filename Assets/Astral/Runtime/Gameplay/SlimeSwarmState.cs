using System;
using Unity.Netcode;
using UnityEngine;

namespace Astral
{
    public enum SlimeBodyPhase : byte { Cohesive, Scattering, Dispersed, Gathering, Fusing }
    public enum SlimeClotPhase : byte { Resting, Hopping, Windup, Attacking, Recovery, Falling }
    public struct SlimeClotState : INetworkSerializable,IEquatable<SlimeClotState>
    {
        public Vector3 Position,Origin,Point;
        public SlimeClotPhase Phase;
        public double At;
        public float Duration;
        public uint Sequence;
        public void NetworkSerialize<T>(BufferSerializer<T> s) where T:IReaderWriter
        {s.SerializeValue(ref Position);s.SerializeValue(ref Origin);s.SerializeValue(ref Point);s.SerializeValue(ref Phase);s.SerializeValue(ref At);s.SerializeValue(ref Duration);s.SerializeValue(ref Sequence);}
        public bool Equals(SlimeClotState o) => Position==o.Position && Origin==o.Origin && Point==o.Point && Phase==o.Phase && At==o.At && Duration==o.Duration && Sequence==o.Sequence;
    }
    public struct SlimeSwarmState : INetworkSerializable,IEquatable<SlimeSwarmState>
    {
        public SlimeBodyPhase Phase;
        public SlimeClotState A,B,C;
        public Vector3 Anchor,MergePoint;
        public double At,EndsAt,SampleAt;
        public uint Sequence;
        public SlimeClotState Clot(int i) => i==0 ? A : i==1 ? B : C;
        public void Set(int i,SlimeClotState v) {if(i==0) A=v;else if(i==1) B=v;else C=v;}
        public void NetworkSerialize<T>(BufferSerializer<T> s) where T:IReaderWriter
        {s.SerializeValue(ref Phase);s.SerializeValue(ref A);s.SerializeValue(ref B);s.SerializeValue(ref C);s.SerializeValue(ref Anchor);s.SerializeValue(ref MergePoint);s.SerializeValue(ref At);s.SerializeValue(ref EndsAt);s.SerializeValue(ref SampleAt);s.SerializeValue(ref Sequence);}
        public bool Equals(SlimeSwarmState o) => Phase==o.Phase && A.Equals(o.A) && B.Equals(o.B) && C.Equals(o.C) && Anchor==o.Anchor && MergePoint==o.MergePoint && At==o.At && EndsAt==o.EndsAt && SampleAt==o.SampleAt && Sequence==o.Sequence;
    }
}
