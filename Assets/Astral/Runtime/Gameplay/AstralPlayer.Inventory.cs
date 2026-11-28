using System.Collections.Generic;
using System.Linq;
using Astral.Core;
using Unity.Netcode;
using UnityEngine;

namespace Astral
{
    public sealed partial class AstralPlayer
    {
        readonly InventoryDragModel serverInventoryDrag=new InventoryDragModel();
        InventoryDragPrediction inventoryPrediction;
        int nextInventoryCommand,lastInventoryCommand;

        public List<InventoryItem> InventoryPreview
        {
            get
            {
                // RPC acknowledgements and NetworkList deltas need not arrive together.
                // Keep the acknowledged snapshot until the replicated board catches up.
                if(inventoryPrediction!=null && inventoryPrediction.PendingCount==0 &&
                    inventoryPrediction.State.ItemId<0 && !inventoryDirty && FieldRevision.Value>=inventoryPrediction.Revision)
                    inventoryPrediction=null;
                return inventoryPrediction?.Items ?? Inventory;
            }
        }
        public InventoryDragState InventoryDragState => inventoryPrediction?.State ?? Astral.Core.InventoryDragState.Idle;
        public bool BeginInventoryDrag(int id,InventoryDragMode mode)
            => QueueInventoryDrag(id,mode,0,0,true,false,false,false);
        public bool MoveInventoryDrag(int id,InventoryDragMode mode,float x,float y,bool onField)
            => QueueInventoryDrag(id,mode,x,y,false,true,onField,false);
        public bool EndInventoryDrag(int id,InventoryDragMode mode)
            => QueueInventoryDrag(id,mode,0,0,false,false,false,true);
        public bool PlaceInventoryItem(int id,InventoryDragMode mode,float x,float y,bool onField)
            => QueueInventoryDrag(id,mode,x,y,true,true,onField,true);

        bool QueueInventoryDrag(int id,InventoryDragMode mode,float x,float y,bool begin,bool move,bool onField,bool end)
        {
            if(!IsOwner || !IsSpawned || (!CanEditField && (begin || move || !end))) return false;
            if(inventoryPrediction==null) inventoryPrediction=new InventoryDragPrediction(Inventory,FieldRevision.Value);
            var command=new InventoryDragCommand(++nextInventoryCommand,id,mode,x,y,begin,move,onField,end);
            if(!command.Valid || !inventoryPrediction.Items.Any(i=>i.InstanceId==id)) return false;
            if(!inventoryPrediction.Enqueue(command)) return false;
            InventoryDragServerRpc(command.Sequence,id,(byte)mode,x,y,begin,move,onField,end);return true;
        }
        public List<InventoryItem> PreviewInventoryDrag(int id,InventoryDragMode mode,float x,float y,bool onField)
        {
            if(inventoryPrediction==null) return InventoryPreview;
            var command=new InventoryDragCommand(nextInventoryCommand+1,id,mode,x,y,move:true,onField:onField);
            return inventoryPrediction.Preview(command);
        }
        [ServerRpc] void InventoryDragServerRpc(int sequence,int id,byte mode,float x,float y,bool begin,bool move,bool onField,bool end)
        {
            if(sequence>lastInventoryCommand)
            {
                lastInventoryCommand=sequence;
                var command=new InventoryDragCommand(sequence,id,(InventoryDragMode)mode,x,y,begin,move,onField,end);
                if(!CanEditField)
                {
                    if(serverInventoryDrag.State.ItemId>=0) { serverInventoryDrag.Cancel(Inventory);PublishBoard(); }
                }
                else if(serverInventoryDrag.Apply(Inventory,command)) PublishBoard();
            }
            var state=serverInventoryDrag.State;
            var snapshot=new InventoryItemState[Items.Count];for(int i=0;i<snapshot.Length;i++) snapshot[i]=Items[i];
            var target=new ClientRpcParams{Send=new ClientRpcSendParams{TargetClientIds=new[]{OwnerClientId}}};
            AcknowledgeInventoryDragClientRpc(lastInventoryCommand,FieldRevision.Value,state.ItemId,(byte)state.Mode,
                state.EnteredField,state.Overflowed,snapshot,target);
        }
        [ClientRpc] void AcknowledgeInventoryDragClientRpc(int sequence,int revision,int id,byte mode,bool entered,bool overflowed,
            InventoryItemState[] snapshot,ClientRpcParams target=default)
        {
            if(!IsOwner || inventoryPrediction==null) return;
            var board=new List<InventoryItem>(snapshot.Length);
            foreach(var item in snapshot)
            {
                var asset=Catalog.Star(item.Definition.ToString());if(!asset) continue;
                var copy=new InventoryItem(item.Id,asset.Spec,new Cell(-1,-1)){X=item.X,Y=item.Y,OnField=item.OnField,Detached=item.Detached};
                for(int i=0;i<System.Math.Min(6,(int)item.BondCount);i++) copy.BoundItems.Add(item.Bond(i));
                board.Add(copy);
            }
            inventoryPrediction.Acknowledge(sequence,revision,board,new InventoryDragState(id,(InventoryDragMode)mode,entered,overflowed));
        }

        // Hook for the legacy/admin MoveItem RPC. A direct transfer terminates a drag
        // before changing the board, so an old Detached flag cannot survive the action.
        bool ApplyDirectInventoryMove(int id,float x,float y,bool onField)
        {
            if(!Inventory.Any(i=>i.InstanceId==id)) return false;
            serverInventoryDrag.Cancel(Inventory);
            return FreeField.Move(Inventory,id,x,y,onField);
        }
        void ResetInventoryDragState()
        {
            serverInventoryDrag.Cancel(Inventory);inventoryPrediction=null;nextInventoryCommand=lastInventoryCommand=0;
        }
        void CancelInventoryDragForFloor()
        {
            serverInventoryDrag.Cancel(Inventory);
        }
    }
}
