using System;
using Unity.Netcode;
using UnityEngine;

namespace Astral
{
    public struct CemeteryLaserState : INetworkSerializable,IEquatable<CemeteryLaserState>
    {
        public uint Sequence;
        public bool Active,Hit,HitPlayer;
        public Vector3 Origin,End,Position;
        public double FiredAt,SampleAt;
        public float Speed,Radius;
        public ulong Victim;
        public void NetworkSerialize<T>(BufferSerializer<T> s) where T:IReaderWriter
        {
            s.SerializeValue(ref Sequence);s.SerializeValue(ref Active);s.SerializeValue(ref Hit);s.SerializeValue(ref HitPlayer);
            s.SerializeValue(ref Origin);s.SerializeValue(ref End);s.SerializeValue(ref Position);
            s.SerializeValue(ref FiredAt);s.SerializeValue(ref SampleAt);s.SerializeValue(ref Speed);s.SerializeValue(ref Radius);s.SerializeValue(ref Victim);
        }
        public bool Equals(CemeteryLaserState s) => Sequence==s.Sequence && Active==s.Active && Hit==s.Hit && HitPlayer==s.HitPlayer && Origin==s.Origin && End==s.End && Position==s.Position && FiredAt==s.FiredAt && SampleAt==s.SampleAt && Speed==s.Speed && Radius==s.Radius && Victim==s.Victim;
    }

}
