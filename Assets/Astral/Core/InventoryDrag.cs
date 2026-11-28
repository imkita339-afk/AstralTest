using System;
using System.Collections.Generic;
using System.Linq;

namespace Astral.Core
{
    public enum InventoryDragMode : byte { Single,Group }

    public readonly struct InventoryDragCommand
    {
        public readonly int Sequence,ItemId;
        public readonly float X,Y;
        public readonly bool Begin,Move,OnField,End;
        public readonly InventoryDragMode Mode;
        public InventoryDragCommand(int sequence,int itemId,InventoryDragMode mode,float x=0,float y=0,
            bool begin=false,bool move=false,bool onField=false,bool end=false)
        { Sequence=sequence;ItemId=itemId;Mode=mode;X=x;Y=y;Begin=begin;Move=move;OnField=onField;End=end; }
        public bool Valid => Sequence>0 && ItemId>=0 && (Mode==InventoryDragMode.Single || Mode==InventoryDragMode.Group) &&
            (!Move || float.IsFinite(X) && float.IsFinite(Y) && Math.Abs(X)<=FreeField.MaxCoordinate && Math.Abs(Y)<=FreeField.MaxCoordinate);
    }

    public readonly struct InventoryDragState
    {
        public readonly int ItemId;
        public readonly InventoryDragMode Mode;
        public readonly bool EnteredField,Overflowed;
        public InventoryDragState(int itemId,InventoryDragMode mode,bool enteredField,bool overflowed)
        { ItemId=itemId;Mode=mode;EnteredField=enteredField;Overflowed=overflowed; }
        public static InventoryDragState Idle => new InventoryDragState(-1,InventoryDragMode.Single,false,false);
    }

    // The same atomic commands run on the authority and on prediction. A single drag
    // remains detached until End, and an ejected item cannot reinsert itself mid-drag.
    public sealed class InventoryDragModel
    {
        public InventoryDragState State { get; private set; }=InventoryDragState.Idle;
        public void Restore(InventoryDragState state) { State=state; }
        public bool Apply(IList<InventoryItem> inventory,InventoryDragCommand command)
        {
            if(!command.Valid) return false;
            var item=inventory.FirstOrDefault(i=>i.InstanceId==command.ItemId);
            if(item==null) { if(State.ItemId==command.ItemId) Cancel(inventory);return false; }
            if(command.Begin)
            {
                Cancel(inventory);
                State=new InventoryDragState(item.InstanceId,command.Mode,item.OnField,false);
                if(command.Mode==InventoryDragMode.Single) FreeField.Detach(inventory,item.InstanceId);
            }
            if(State.ItemId!=command.ItemId || State.Mode!=command.Mode) return false;
            if(command.Move && !State.Overflowed)
            {
                bool entered=State.EnteredField || command.OnField;
                if(command.Mode==InventoryDragMode.Single) FreeField.Detach(inventory,item.InstanceId);
                FreeField.Move(inventory,item.InstanceId,command.X,command.Y,command.OnField);
                State=new InventoryDragState(item.InstanceId,command.Mode,entered,entered && !item.OnField);
                // Storage may clear Detached. Keep the single-drag contact suppression
                // explicit until the matching End, including server reconciliation.
                if(command.Mode==InventoryDragMode.Single) FreeField.Detach(inventory,item.InstanceId);
            }
            if(command.End) Cancel(inventory);
            FreeField.RememberLinks(inventory);return true;
        }
        public void Cancel(IList<InventoryItem> inventory)
        {
            if(State.ItemId>=0)
            {
                var item=inventory.FirstOrDefault(i=>i.InstanceId==State.ItemId);
                if(item!=null) item.Detached=false;
            }
            State=InventoryDragState.Idle;FreeField.RememberLinks(inventory);
        }
    }

    // Acknowledgements carry a complete board and the matching drag state. Replay only
    // commands newer than that snapshot; an unrelated NetworkList revision is not an ack.
    public sealed class InventoryDragPrediction
    {
        readonly List<InventoryDragCommand> pending=new List<InventoryDragCommand>();
        readonly InventoryDragModel model=new InventoryDragModel();
        public List<InventoryItem> Items { get; private set; }
        public InventoryDragState State => model.State;
        public int PendingCount => pending.Count;
        public int AcknowledgedSequence { get; private set; }
        public int Revision { get; private set; }
        public InventoryDragPrediction(IReadOnlyList<InventoryItem> inventory,int revision)
        { Items=FreeField.Clone(inventory);Revision=revision; }
        public bool Enqueue(InventoryDragCommand command)
        {
            if(command.Sequence<=AcknowledgedSequence || pending.Count>0 && command.Sequence<=pending[pending.Count-1].Sequence || !command.Valid) return false;
            pending.Add(command);model.Apply(Items,command);return true;
        }
        public List<InventoryItem> Preview(InventoryDragCommand command)
        {
            var copy=FreeField.Clone(Items);var preview=new InventoryDragModel();preview.Restore(State);preview.Apply(copy,command);return copy;
        }
        public bool Acknowledge(int sequence,int revision,IReadOnlyList<InventoryItem> inventory,InventoryDragState state)
        {
            if(sequence<AcknowledgedSequence || revision<Revision) return false;
            AcknowledgedSequence=sequence;Revision=revision;pending.RemoveAll(c=>c.Sequence<=sequence);
            Items=FreeField.Clone(inventory);model.Restore(state);
            foreach(var command in pending) model.Apply(Items,command);
            return true;
        }
    }

    // GUI-independent button routing used by the HUD itself. A release from another
    // button cannot place an item or terminate the captured drag.
    public sealed class InventoryDragInput
    {
        public int Button { get; private set; }=-1;
        public InventoryDragMode Mode => Button==1 ? InventoryDragMode.Group : InventoryDragMode.Single;
        public bool Dragging { get; private set; }
        float startX,startY;
        public bool Press(int button,float screenX,float screenY)
        {
            if(button<0 || button>1 || Button>=0) return false;
            Button=button;startX=screenX;startY=screenY;Dragging=false;return true;
        }
        public bool Drag(int button,float screenX,float screenY)
        {
            if(Button!=button || Button<0) return false;
            float x=screenX-startX,y=screenY-startY;
            if(x*x+y*y>25) Dragging=true;
            return Dragging;
        }
        public bool Release(int button)
        { if(Button!=button || Button<0) return false;Button=-1;return true; }
        public void Cancel() { Button=-1;Dragging=false; }
    }
}
