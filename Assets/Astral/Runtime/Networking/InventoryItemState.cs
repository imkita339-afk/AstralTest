using System;
using Astral.Core;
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
        public static InventoryItemState Capture(InventoryItem item)
        {
            var peers=item.BoundItems;
            int Peer(int index) => index<peers.Count ? peers[index] : 0;
            return new InventoryItemState{Id=item.InstanceId,Definition=new FixedString64Bytes(item.Spec.Id),
                X=item.X,Y=item.Y,OnField=item.OnField,Detached=item.Detached,BondCount=(byte)Math.Min(6,peers.Count),
                Bond0=Peer(0),Bond1=Peer(1),Bond2=Peer(2),Bond3=Peer(3),Bond4=Peer(4),Bond5=Peer(5)};
        }
        public InventoryItem Restore(ItemSpec definition)
        {
            var item=new InventoryItem(Id,definition,new Cell(-1,-1)){X=X,Y=Y,OnField=OnField,Detached=Detached};
            for(int i=0;i<Math.Min(6,(int)BondCount);i++) item.BoundItems.Add(Bond(i));
            return item;
        }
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
