using System;
using Unity.Collections;
using Unity.Netcode;

namespace Astral
{
    public struct InventoryItemState : INetworkSerializable,IEquatable<InventoryItemState>
    {
        public int Id;
        public FixedString64Bytes Definition;
        public float X,Y;
        public bool OnField,Detached;
        public byte BondCount;
        public int Bond0,Bond1,Bond2,Bond3,Bond4,Bond5;
        public int Bond(int index) => index==0 ? Bond0 : index==1 ? Bond1 : index==2 ? Bond2 : index==3 ? Bond3 : index==4 ? Bond4 : Bond5;
        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T:IReaderWriter
        {
            serializer.SerializeValue(ref Id);serializer.SerializeValue(ref Definition);
            serializer.SerializeValue(ref X);serializer.SerializeValue(ref Y);serializer.SerializeValue(ref OnField);
            serializer.SerializeValue(ref Detached);
            serializer.SerializeValue(ref BondCount);serializer.SerializeValue(ref Bond0);serializer.SerializeValue(ref Bond1);serializer.SerializeValue(ref Bond2);
            serializer.SerializeValue(ref Bond3);serializer.SerializeValue(ref Bond4);serializer.SerializeValue(ref Bond5);
        }
        public bool Equals(InventoryItemState other) => Id==other.Id && Definition.Equals(other.Definition) && X==other.X && Y==other.Y && OnField==other.OnField && Detached==other.Detached && BondCount==other.BondCount && Bond0==other.Bond0 && Bond1==other.Bond1 && Bond2==other.Bond2 && Bond3==other.Bond3 && Bond4==other.Bond4 && Bond5==other.Bond5;
    }
}
