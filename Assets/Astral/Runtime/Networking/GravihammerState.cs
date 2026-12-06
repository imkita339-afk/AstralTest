using System;
using Unity.Netcode;
using UnityEngine;

namespace Astral
{
    public enum HammerBranch { Universal=0, Axe=1, Vibration=2, ChargedThrow=3 }
    public enum HammerMastery { None, Airburst, Ricochet, Spin, Irritation, Carapace }
    public struct IrritationMark : INetworkSerializable,IEquatable<IrritationMark>
    {
        public ulong Target;
        public byte Stacks;
        public void NetworkSerialize<T>(BufferSerializer<T> s) where T:IReaderWriter
        { s.SerializeValue(ref Target);s.SerializeValue(ref Stacks); }
        public bool Equals(IrritationMark other) => Target==other.Target && Stacks==other.Stacks;
    }
    public struct CarapaceGuard : INetworkSerializable,IEquatable<CarapaceGuard>
    {
        public float Health;
        public double Until;
        public void NetworkSerialize<T>(BufferSerializer<T> s) where T:IReaderWriter
        { s.SerializeValue(ref Health);s.SerializeValue(ref Until); }
        public bool Equals(CarapaceGuard other) => Health==other.Health && Until==other.Until;
    }
    public enum HammerAction { Idle, Charge, Light, Heavy, Falling, Throw, Spin }
    public struct HammerState : INetworkSerializable, IEquatable<HammerState>
    {
        public HammerAction Action;
        public int Sequence,Combo,Ricochets;
        public double Began,HitAt,Ends,Launched,ReturnAt,FlightEnds;
        public float Strength;
        public Vector3 Aim,Origin,Point,Projectile,ReturnOrigin;
        public Vector3 GroundContact,GroundNormal;
        public bool Resolved,Returning,Exploded;
        public void NetworkSerialize<T>(BufferSerializer<T> s) where T:IReaderWriter
        {
            s.SerializeValue(ref Action);s.SerializeValue(ref Sequence);s.SerializeValue(ref Combo);s.SerializeValue(ref Ricochets);
            s.SerializeValue(ref Began);s.SerializeValue(ref HitAt);s.SerializeValue(ref Ends);s.SerializeValue(ref Strength);
            s.SerializeValue(ref Aim);s.SerializeValue(ref Origin);s.SerializeValue(ref Point);s.SerializeValue(ref Resolved);
            s.SerializeValue(ref Launched);s.SerializeValue(ref ReturnAt);s.SerializeValue(ref FlightEnds);
            s.SerializeValue(ref Projectile);s.SerializeValue(ref ReturnOrigin);s.SerializeValue(ref Returning);s.SerializeValue(ref Exploded);
            if(Resolved && (Action==HammerAction.Heavy || Action==HammerAction.Falling))
            { s.SerializeValue(ref GroundContact);s.SerializeValue(ref GroundNormal); }
        }
        public bool Equals(HammerState o) => Action==o.Action && Sequence==o.Sequence && Combo==o.Combo && Ricochets==o.Ricochets && Began==o.Began && HitAt==o.HitAt && Ends==o.Ends && Strength==o.Strength && Aim==o.Aim && Origin==o.Origin && Point==o.Point && Resolved==o.Resolved && Launched==o.Launched && ReturnAt==o.ReturnAt && FlightEnds==o.FlightEnds && Projectile==o.Projectile && ReturnOrigin==o.ReturnOrigin && Returning==o.Returning && Exploded==o.Exploded && GroundContact==o.GroundContact && GroundNormal==o.GroundNormal;
    }
}
