using System.Collections.Generic;
using System.Linq;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    public sealed partial class AstralHUD
    {
        int detachedDrag=-1;
        readonly InventoryDragInput inventoryDragInput=new InventoryDragInput();
        InventoryDragMode inventoryDragMode;
        List<InventoryItem> unsentDragPreview;
        Vector2 dragProjectionCenter,lastGuidedPointer,lastLogicalDragSend;
        float dragProjectionScale,dragItemRadius;
        bool dragStartedInStorage;
        bool placementPointerArmed,sentDragPosition,lastDragOnField;
        bool HoldingOutsideField => guidedDrag!=null && !guidedDrag.Released && !PointerOnField(lastGuidedPointer);
        Vector2 DragGripPoint => new Vector2(guidedDrag.TargetX,guidedDrag.TargetY);

        internal bool ArmInventoryItem(InventoryItem item,Vector2 origin,Vector2 pointer,Event evt)
        {
            if(!CanEdit || evt.type!=EventType.MouseDown || evt.button<0 || evt.button>1 || inventoryDragInput.Button>=0) return false;
            FinishGuidedDrag();
            Vector2 screen=GUIUtility.GUIToScreenPoint(pointer);
            if(!inventoryDragInput.Press(evt.button,screen.x,screen.y)) return false;
            selected=pressedStar=item.InstanceId;pressPosition=screen;pressUIPoint=pointer;pressedItemPoint=origin;
            pointerArmed=true;placementPointerArmed=false;detailScroll=Vector2.zero;return true;
        }
        internal void BeginGuidedDrag(int id,Vector2 origin,Vector2 pointer,InventoryDragMode mode=InventoryDragMode.Single)
        {
            FinishGuidedDrag();
            if(!Player || !CanEdit) return;
            var item=Player.InventoryPreview.FirstOrDefault(i=>i.InstanceId==id);
            if(item==null || !Player.BeginInventoryDrag(id,mode)) return;
            dragStartedInStorage=!item.OnField;dragItemRadius=item.Radius;
            Vector2 grip=pointer-origin;
            if(item.OnField) origin=FieldCenter+new Vector2(item.X,item.Y)*FieldRadius;
            flights.RemoveAll(flight=>flight.Item.InstanceId==id);
            selected=dragging=id;inventoryDragMode=mode;detachedDrag=mode==InventoryDragMode.Single ? id : -1;
            guidedDrag=new GuidedDrag(origin.x,origin.y,origin.x+grip.x,origin.y+grip.y,item.IsPlanet,FieldRadius*(item.IsPlanet ? 1.65f : 2.4f));
            dragProjectionCenter=FieldCenter;dragProjectionScale=FieldRadius;lastGuidedPointer=pointer;
            sentDragPosition=false;lastDragSend=-1;unsentDragPreview=null;pendingPreview=null;
        }
        void SyncDragProjection()
        {
            if(guidedDrag==null) return;
            float nextScale=FieldRadius;
            if(nextScale==dragProjectionScale && FieldCenter==dragProjectionCenter) return;
            if(dragProjectionScale>0 && nextScale>0)
            {
                float ratio=nextScale/dragProjectionScale;
                Vector2 translation=FieldCenter-dragProjectionCenter*ratio;
                guidedDrag.Transform(ratio,translation.x,translation.y);
                GuidePointer(lastGuidedPointer);
            }
            dragProjectionCenter=FieldCenter;dragProjectionScale=nextScale;
        }
        internal void GuideDraggedItem(Vector2 pointer)
        {
            SyncDragProjection();lastGuidedPointer=pointer;GuidePointer(pointer);
        }
        void GuidePointer(Vector2 pointer) => guidedDrag?.Guide(pointer.x,pointer.y,
            dragStartedInStorage && Player && !Player.InventoryDragState.EnteredField);
        internal void ReleaseGuidedDrag()
        {
            if(guidedDrag==null || guidedDrag.Released) return;
            SyncDragProjection();
            if(!Player || Player.InventoryDragState.Overflowed) { EndGuidedDrag();return; }
            if(CanEdit && BagRect.Contains(lastGuidedPointer))
            {
                previousFieldPositions.Remove(dragging);
                Player.MoveInventoryDrag(dragging,inventoryDragMode,0,0,false);EndGuidedDrag();return;
            }
            if(dragStartedInStorage && CanEdit && PointerOnField(lastGuidedPointer))
            {
                // MouseUp can reach the field before the next movement tick.
                Vector2 drop=FieldPosition(lastGuidedPointer);
                Player.MoveInventoryDrag(dragging,inventoryDragMode,drop.x,drop.y,true);
            }
            else SendGuidedPosition();
            var item=Player.InventoryPreview.FirstOrDefault(i=>i.InstanceId==dragging);
            if(item==null || !item.OnField || Player.InventoryDragState.Overflowed) { EndGuidedDrag();return; }
            Vector2 point=FieldCenter+new Vector2(item.X,item.Y)*FieldRadius;
            float half=FreeField.HalfSize(Player.InventoryPreview),limit=Mathf.Max(0,half-item.Radius)*FieldRadius;
            guidedDrag.ReleaseWithin(point.x,point.y,item.Radius*.12f*FieldRadius,
                FieldCenter.x-limit,FieldCenter.x+limit,FieldCenter.y-limit,FieldCenter.y+limit);
            unsentDragPreview=null;
        }
        void TickGuidedDrag()
        {
            if(guidedDrag==null || dragging<0) return;
            if(!CanEdit || !boardOpen || !Player || Player.InventoryDragState.ItemId!=dragging) { EndGuidedDrag();return; }
            SyncDragProjection();guidedDrag.Tick(Mathf.Min(Time.unscaledDeltaTime,1/30f));
            if(Time.unscaledTime-lastDragSend>=.05f) SendGuidedPosition();
            if(Player.InventoryDragState.Overflowed)
            {
                // The solver has stored the item. Keep its exterior image under the
                // captured mouse until release, without moving it back onto the board.
                unsentDragPreview=null;
                if(!HoldingOutsideField) EndGuidedDrag();
                return;
            }
            DragTarget(out var pos,out bool active);
            unsentDragPreview=Player.PreviewInventoryDrag(dragging,inventoryDragMode,pos.x,pos.y,active);
            if(guidedDrag.Settled) FinishGuidedDrag();
        }
        Vector2 FieldPosition(Vector2 pointer) => (pointer-FieldCenter)/Mathf.Max(.001f,FieldRadius);
        void DragTarget(out Vector2 pos,out bool active)
        {
            Vector2 point=new Vector2(guidedDrag.X,guidedDrag.Y);
            pos=FieldPosition(point);
            pos=new Vector2(Mathf.Clamp(pos.x,-FreeField.MaxCoordinate,FreeField.MaxCoordinate),Mathf.Clamp(pos.y,-FreeField.MaxCoordinate,FreeField.MaxCoordinate));
            // View clipping, zoom and panning never shrink the logical field. Once
            // entered, only the shared solver decides physical overflow.
            // A stored disc crosses the edge from outside. Inserting it half outside
            // would immediately eject it and end the gesture before it moved inward.
            active=Player.InventoryDragState.EnteredField ||
                PointerOnField(lastGuidedPointer) && PointerOnField(point) && !BagRect.Contains(point) &&
                Mathf.Max(Mathf.Abs(pos.x),Mathf.Abs(pos.y))+dragItemRadius<=logicalHalf;
            if(!active) pos=Vector2.zero;
        }
        void SendGuidedPosition()
        {
            if(guidedDrag==null || !Player || !CanEdit || dragging<0 || Player.InventoryDragState.Overflowed) return;
            DragTarget(out var pos,out bool active);
            lastDragSend=Time.unscaledTime;
            if(sentDragPosition && active==lastDragOnField && (pos-lastLogicalDragSend).sqrMagnitude<.00000001f) return;
            Player.MoveInventoryDrag(dragging,inventoryDragMode,pos.x,pos.y,active);
            sentDragPosition=true;lastLogicalDragSend=pos;lastDragOnField=active;unsentDragPreview=null;
        }
        void FinishGuidedDrag()
        {
            if(guidedDrag==null) return;
            SendGuidedPosition();EndGuidedDrag();
        }
        void EndGuidedDrag()
        {
            if(guidedDrag!=null && Player) Player.EndInventoryDrag(dragging,inventoryDragMode);
            detachedDrag=-1;guidedDrag=null;dragging=-1;unsentDragPreview=null;pendingPreview=null;
            ResetInventoryPointer();
        }
        void ResetInventoryPointer()
        {
            inventoryDragInput.Cancel();pointerArmed=false;placementPointerArmed=false;pressedStar=-1;
        }
        List<InventoryItem> PreviewInventoryItems(Vector2 pointer)
            => Player ? dragging>=0 && CanEdit ? unsentDragPreview ?? Player.InventoryPreview : Player.InventoryPreview : new List<InventoryItem>();

        internal bool TryPlaceInventoryItem(int id,Vector2 pointer,int button=0)
        {
            if(!CanEdit || button<0 || button>1 || !Player.InventoryPreview.Any(i=>i.InstanceId==id)) return false;
            bool active=PointerOnField(pointer) && !BagRect.Contains(pointer);
            if(!active && !BagRect.Contains(pointer)) return false;
            FinishGuidedDrag();
            Vector2 pos=active ? FieldPosition(pointer) : Vector2.zero;
            pendingPreview=null;unsentDragPreview=null;
            return Player.PlaceInventoryItem(id,button==0 ? InventoryDragMode.Single : InventoryDragMode.Group,pos.x,pos.y,active);
        }
        void HandleInventoryPointer(Event evt)
        {
            if(evt.type==EventType.MouseDown && evt.button>=0 && evt.button<=1 && selected>=0 && CanEdit &&
                (PointerOnField(evt.mousePosition) || BagRect.Contains(evt.mousePosition)))
            {
                Vector2 screen=GUIUtility.GUIToScreenPoint(evt.mousePosition);
                if(inventoryDragInput.Press(evt.button,screen.x,screen.y))
                { placementPointerArmed=true;pressedStar=-1;evt.Use(); }
            }
            if(evt.rawType==EventType.MouseDrag && evt.button==inventoryDragInput.Button)
            {
                Vector2 screen=GUIUtility.GUIToScreenPoint(evt.mousePosition);
                bool moving=inventoryDragInput.Drag(evt.button,screen.x,screen.y);
                if(pointerArmed && moving && CanEdit)
                {
                    if(guidedDrag==null) BeginGuidedDrag(selected,pressedItemPoint,pressUIPoint,inventoryDragInput.Mode);
                    GuideDraggedItem(evt.mousePosition);
                }
                if(evt.type!=EventType.Used) evt.Use();
            }
            if(evt.rawType!=EventType.MouseUp || evt.button<0 || evt.button>1 || evt.button!=inventoryDragInput.Button) return;
            bool wasMoving=inventoryDragInput.Dragging,wasUsed=evt.type==EventType.Used;
            if(!inventoryDragInput.Release(evt.button)) return;
            pointerArmed=false;
            if(guidedDrag!=null && dragging>=0)
            { lastGuidedPointer=evt.mousePosition;ReleaseGuidedDrag(); }
            else if(pressedStar<0 && placementPointerArmed && !wasMoving && !wasUsed)
                TryPlaceInventoryItem(selected,evt.mousePosition,evt.button);
            placementPointerArmed=false;pressedStar=-1;
            if(!wasUsed) evt.Use();
        }
        void OnApplicationFocus(bool focused) { if(!focused) EndGuidedDrag(); }
        void OnApplicationPause(bool paused) { if(paused) EndGuidedDrag(); }
        void OnDisable() { FinishGuidedDrag();ResetInventoryPointer(); }
    }
}
