using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Astral.Core;

static class InventoryPolishCases
{
    static InventoryItem Star(int id,float x,float y,int tier=1,int ports=4,AttributeKind attribute=AttributeKind.Gravis)
        => new InventoryItem(id,new ItemSpec{Id=attribute+"_"+tier,Kind=ItemKind.Star,Power=tier,Rarity=tier,Radius=.12f+.04f*(tier-1),Ports=ports,Attribute=attribute},new Cell(-1,-1)){X=x,Y=y,OnField=true};
    static InventoryItem Planet(int id,float x=0,float y=0)
        => new InventoryItem(id,new ItemSpec{Id="mars",Kind=ItemKind.Planet,Radius=.28f,Power=0},new Cell(-1,-1)){X=x,Y=y,OnField=true};
    static bool Same(IReadOnlyList<InventoryItem> a,IReadOnlyList<InventoryItem> b)
    {
        if(a.Count!=b.Count) return false;
        foreach(var u in a)
        {
            var v=b.FirstOrDefault(i=>i.InstanceId==u.InstanceId);
            if(v==null || u.OnField!=v.OnField || u.Detached!=v.Detached || Math.Abs(u.X-v.X)>.000001f || Math.Abs(u.Y-v.Y)>.000001f ||
                !u.BoundItems.OrderBy(i=>i).SequenceEqual(v.BoundItems.OrderBy(i=>i))) return false;
        }
        return true;
    }
    static readonly List<string> trace=new List<string>();
    static void Trace(string scenario,int frame,IReadOnlyList<InventoryItem> items)
    {
        foreach(var i in items.OrderBy(i=>i.InstanceId)) trace.Add(string.Join(",",scenario,frame,(frame*.05f).ToString("F3",CultureInfo.InvariantCulture),i.InstanceId,
            i.X.ToString("R",CultureInfo.InvariantCulture),i.Y.ToString("R",CultureInfo.InvariantCulture),i.OnField ? 1 : 0,i.Detached ? 1 : 0,string.Join("|",i.BoundItems.OrderBy(x=>x))));
    }
    public static void Run(Action<bool,string> check)
    {
        trace.Clear();trace.Add("scenario,step,model_seconds,id,x,y,on_field,detached,bonds");
        var input=new InventoryDragInput();
        check(input.Press(0,100,100) && input.Mode==InventoryDragMode.Single && !input.Drag(0,103,102),"LMB selects the single-item action and a small click does not become a drag");
        check(input.Drag(0,107,100) && !input.Release(1) && input.Button==0,"An unrelated RMB release cannot finish a captured LMB drag");
        check(input.Release(0) && input.Press(1,100,100) && input.Mode==InventoryDragMode.Group && input.Drag(1,94,100),"RMB starts the actual linked-group action after the same drag threshold");
        check(!input.Press(0,0,0) && !input.Drag(0,0,0) && !input.Release(0) && input.Release(1),"Captured RMB input rejects other-button drag and click placement");
        input.Cancel();check(input.Button<0 && !input.Dragging && !input.Release(1),"Focus or board cancellation clears pointer capture without a click action");

        var pair=new List<InventoryItem>{Star(1,-.12f,0),Star(2,.12f,0)};FreeField.RememberLinks(pair);
        var single=FreeField.Clone(pair);var singleDrag=new InventoryDragModel();
        singleDrag.Apply(single,new InventoryDragCommand(1,1,InventoryDragMode.Single,begin:true));
        check(single[0].Detached && FreeField.Evaluate(single).Links.Count==0 && StarProgression.FusionPairs(single).Count==0,"A live single-item drag detaches before moving and suppresses false fusion readiness");
        singleDrag.Apply(single,new InventoryDragCommand(2,1,InventoryDragMode.Single,-.5f,.1f,move:true,onField:true));
        check(Math.Abs(single[1].X-.12f)<.000001 && Math.Abs(single[1].Y)<.000001,"LMB movement away from a touching star leaves that star in place");
        singleDrag.Apply(single,new InventoryDragCommand(3,1,InventoryDragMode.Single,end:true));
        check(single.All(i=>!i.Detached) && singleDrag.State.ItemId<0,"Matching release clears the detached state even after moving away");
        var group=FreeField.Clone(pair);var groupDrag=new InventoryDragModel();
        groupDrag.Apply(group,new InventoryDragCommand(1,1,InventoryDragMode.Group,begin:true));
        groupDrag.Apply(group,new InventoryDragCommand(2,1,InventoryDragMode.Group,-.3f,.14f,move:true,onField:true));
        check(group[1].X<.02f && group[1].Y>.1f && FreeField.Evaluate(group).Links.Count==1,"RMB carries the connected star and preserves the real reciprocal bond");
        groupDrag.Apply(group,new InventoryDragCommand(3,1,InventoryDragMode.Group,end:true));
        check(StarProgression.FusionPairs(group).Count==1 && group.All(i=>!i.Detached),"A released matching star pair retains real next-floor fusion readiness");
        foreach(var mode in new[]{InventoryDragMode.Single,InventoryDragMode.Group})
        {
            var clicked=FreeField.Clone(pair);var model=new InventoryDragModel();
            model.Apply(clicked,new InventoryDragCommand(1,1,mode,-.4f,.1f,begin:true,move:true,onField:true,end:true));
            check(clicked.All(i=>!i.Detached) && (mode==InventoryDragMode.Single ? Math.Abs(clicked[1].X-.12f)<.000001 : clicked[1].X<0),"Two-click placement applies "+mode+" mechanics atomically and releases its contacts");
        }

        float h=FreeField.BaseHalfSize;
        foreach(int side in new[]{-1,1})
        {
            var edge=new List<InventoryItem>{Star(1,side*.86f*h,0)};var model=new InventoryDragModel();
            model.Apply(edge,new InventoryDragCommand(1,1,InventoryDragMode.Single,begin:true));
            for(int frame=0;frame<12;frame++)
            {
                model.Apply(edge,new InventoryDragCommand(frame+2,1,InventoryDragMode.Single,side*.90f*h,0,move:true,onField:true));Trace("soft_edge_"+side,frame,edge);
            }
            check(edge[0].OnField && Math.Abs(edge[0].X)<.9f*h,"A small sustained "+(side<0 ? "left" : "right")+" overshoot compresses the edge without creeping into storage");
            model.Apply(edge,new InventoryDragCommand(14,1,InventoryDragMode.Single,side*1.1f*h,0,move:true,onField:true));Trace("edge_pressure_"+side,12,edge);
            check(!edge[0].OnField && model.State.Overflowed && edge.Count==1 && edge[0].InstanceId==1,"Sufficient "+(side<0 ? "left" : "right")+" pressure crosses the soft edge and preserves the stored item");
            model.Apply(edge,new InventoryDragCommand(15,1,InventoryDragMode.Single,0,0,move:true,onField:true));
            check(!edge[0].OnField,"A continuing drag cannot automatically resurrect its ejected item on the field");
            model.Apply(edge,new InventoryDragCommand(16,1,InventoryDragMode.Single,end:true));
            model.Apply(edge,new InventoryDragCommand(17,1,InventoryDragMode.Single,0,0,begin:true,move:true,onField:true,end:true));
            check(edge[0].OnField && !edge[0].Detached,"A new deliberate action can retrieve the exact ejected item from storage");
        }
        var pressure=new List<InventoryItem>{Planet(1,.2f*h,0),Star(2,.85f*h,0)};FreeField.Detach(pressure,1);
        FreeField.Move(pressure,1,.4f*h,0,true);check(pressure.All(i=>i.OnField),"Gentle pressure near an edge can leave both the pusher and neighbor on the field");
        FreeField.Move(pressure,1,.7f*h,0,true);Trace("neighbor_pressure",1,pressure);
        check(pressure[0].OnField && !pressure[1].OnField && pressure.Count==2,"A stronger physical push can eject a neighbor into storage without deleting it");

        foreach(bool heavy in new[]{false,true}) foreach(float dt in new[]{1/120f,1/30f,.5f})
        {
            var motor=new GuidedDrag(0,0,0,0,heavy);motor.Guide(220,0);for(int frame=0;frame<12;frame++) motor.Tick(dt);
            motor.ReleaseWithin(188,0,3,-188,188,-188,188);float released=motor.X;
            for(int frame=0;frame<120;frame++) motor.Tick(dt);
            check(motor.Settled && motor.X<=released+.00001 && float.IsFinite(motor.X),"Released "+(heavy ? "planet" : "star")+" inertia cannot push outward at an edge, dt="+dt.ToString("F4",CultureInfo.InvariantCulture));
        }
        var drifting=new GuidedDrag(0,0,0,0);drifting.Guide(300,0);for(int f=0;f<10;f++) drifting.Tick(1/60f);
        drifting.ReleaseWithin(50,0,3,-200,200,-200,200);for(int f=0;f<120;f++) drifting.Tick(1/60f);
        check(drifting.X>50 && drifting.X<=53.0001f,"Interior release preserves a short measurable drift within its explicit distance budget");
        foreach(float zoom in new[]{.6f,1f,2.5f})
        {
            float scale=215*zoom,origin=.88f*h*scale;
            var edge=new List<InventoryItem>{Star(1,.88f*h,0)};var session=new InventoryDragModel();
            session.Apply(edge,new InventoryDragCommand(1,1,InventoryDragMode.Single,begin:true));
            var motor=new GuidedDrag(origin,0,origin,0,false,scale*2.4f);motor.Guide(origin+1000,0);motor.Tick(1/60f);
            session.Apply(edge,new InventoryDragCommand(2,1,InventoryDragMode.Single,motor.X/scale,0,move:true,onField:true));
            motor.Guide(origin,0);
            for(int frame=0;frame<12;frame++)
            {
                motor.Tick(1/60f);session.Apply(edge,new InventoryDragCommand(frame+3,1,InventoryDragMode.Single,motor.X/scale,0,move:true,onField:true));
            }
            check(edge[0].OnField && !session.State.Overflowed,"A one-frame cursor spike and reversal do not eject an edge item at "+(zoom*100).ToString("F0",CultureInfo.InvariantCulture)+" percent zoom");
        }
        var projected=new GuidedDrag(180,210,185,213);projected.Guide(250,240);projected.Tick(.02f);
        float logicalX=(projected.X-100)/200,logicalY=(projected.Y-150)/200;
        projected.Transform(2.5f,200-100*2.5f,300-150*2.5f);
        check(Math.Abs((projected.X-200)/500-logicalX)<.000001 && Math.Abs((projected.Y-300)/500-logicalY)<.000001,"Zoom and pan reproject the live motor without changing its logical position");

        var planets=new List<InventoryItem>{Planet(1,-.28f,0),Planet(2,.28f,0)};
        float fill=FreeField.Evaluate(planets).Fill;FreeField.Move(planets,1,-.28f,0,true);
        check(FreeField.Distance(planets[0],planets[1])>.60f && planets.All(i=>i.OnField),"Two touching planets repel into a small halo beyond their physical discs");
        check(planets.All(i=>Math.Abs(i.Radius-.28f)<.000001) && Math.Abs(FreeField.Evaluate(planets).Fill-fill)<.000001 && Math.Abs(FreeField.HalfSize(planets)-FreeField.BaseHalfSize)<.0001f,"Planet repulsion does not change physical area, item radii or usable field size");
        var powered=new List<InventoryItem>{Planet(1),Star(2,.4f,0),Star(3,-.4f,0),Star(4,0,.4f,attribute:AttributeKind.Reson)};
        FreeField.Move(powered,1,0,0,true);var build=FreeField.Evaluate(powered);
        check(build.ActivePlanets.Contains(1) && build.PlanetCharges[1]==3 && Math.Abs(build[AttributeKind.Gravis]-.8f)<.00001 && Math.Abs(build[AttributeKind.Reson]-.4f)<.00001,"Planet activation counts distinct stars while directly linked tier I stars retain forty percent");
        var chain=new List<InventoryItem>{Planet(1),Star(2,.4f,0,ports:2),Star(3,.64f,0,ports:1)};FreeField.RememberLinks(chain);build=FreeField.Evaluate(chain);
        check(build.Links.Count==2 && Math.Abs(build[AttributeKind.Gravis]-1.4f)<.00001,"A star-star extension retains its port rules and full indirect attribute contribution");
        var capped=new List<InventoryItem>{Planet(1,-.4f),Planet(2,.4f),Star(3,0,0,ports:1)};
        check(FreeField.Evaluate(capped).Links.Count==1,"Planet halos do not invent feeding links or bypass a star's one-port capacity");
        var space=Planet(10);space.Spec.Id="spatium";space.Spec.FieldExpansion=.25f;
        var expanded=new List<InventoryItem>{space,Star(11,(float)Math.Sqrt(FreeField.BaseArea+.25f)-.118f,.2f),Star(12,0,0)};
        FreeField.SettleOverflow(expanded);check(expanded[1].OnField && Math.Abs(FreeField.Evaluate(expanded).SpaceBonus-.25f)<.00001,"Spatium still supplies its exact additive expansion before overflow is evaluated");
        var shrink=new InventoryDragModel();shrink.Apply(expanded,new InventoryDragCommand(1,10,InventoryDragMode.Single,begin:true,move:true,onField:false,end:true));Trace("spatium_shrink",1,expanded);
        check(expanded.Count==3 && !space.OnField && !expanded[1].OnField && expanded[2].OnField && Math.Abs(FreeField.HalfSize(expanded)-FreeField.BaseHalfSize)<.0001f && expanded.All(i=>!i.Detached),"Removing Spatium settles the shrink cascade into storage and clears drag state");

        // Simulate several outstanding commands, delayed authority, an unrelated board
        // update and out-of-date acks. These are state-reconciliation tests, not snapshots
        // computed from the same object reference on each side.
        var authority=FreeField.Clone(pair);var server=new InventoryDragModel();var prediction=new InventoryDragPrediction(pair,0);
        var commands=new[]{
            new InventoryDragCommand(1,1,InventoryDragMode.Group,begin:true),
            new InventoryDragCommand(2,1,InventoryDragMode.Group,-.3f,.1f,move:true,onField:true),
            new InventoryDragCommand(3,1,InventoryDragMode.Group,-.48f,.12f,move:true,onField:true),
            new InventoryDragCommand(4,1,InventoryDragMode.Group,end:true)};
        foreach(var c in commands) prediction.Enqueue(c);
        server.Apply(authority,commands[0]);server.Apply(authority,commands[1]);
        var ack2=FreeField.Clone(authority);var state2=server.State;
        prediction.Acknowledge(2,2,ack2,state2);
        server.Apply(authority,commands[2]);server.Apply(authority,commands[3]);
        check(Same(authority,prediction.Items) && prediction.PendingCount==2,"A delayed partial acknowledgement replays exactly the unacknowledged moves and release");
        check(!prediction.Acknowledge(1,1,pair,InventoryDragState.Idle) && Same(authority,prediction.Items),"An older board acknowledgement cannot roll prediction back");
        var beforePaint=FreeField.Clone(prediction.Items);
        for(int paint=0;paint<10;paint++) prediction.Preview(new InventoryDragCommand(5,1,InventoryDragMode.Group,0,0,move:true,onField:true));
        check(Same(beforePaint,prediction.Items) && prediction.PendingCount==2,"Repeated read-only previews never apply movement twice or mutate the command queue");
        prediction.Acknowledge(4,4,authority,server.State);
        check(prediction.PendingCount==0 && prediction.State.ItemId<0 && Same(authority,prediction.Items),"The final acknowledged board and drag state converge exactly");

        var divergent=new InventoryDragPrediction(pair,0);var serverBoard=FreeField.Clone(pair);var divergentServer=new InventoryDragModel();
        divergent.Enqueue(commands[0]);divergent.Enqueue(commands[1]);divergent.Enqueue(commands[2]);
        divergentServer.Apply(serverBoard,commands[0]);
        // The authority ejected the held item after a concurrent physical field change.
        serverBoard[0].OnField=false;FreeField.RememberLinks(serverBoard);
        var ejectedState=new InventoryDragState(1,InventoryDragMode.Group,true,true);
        divergent.Acknowledge(1,2,serverBoard,ejectedState);
        check(!divergent.Items[0].OnField && divergent.State.Overflowed && divergent.Items.Count==2,"Reconciliation after authoritative overflow cannot reinsert an item through queued moves");
        var reordered=FreeField.Clone(pair);reordered.Reverse();var reverseModel=new InventoryDragModel();
        foreach(var c in commands) reverseModel.Apply(reordered,c);
        check(Same(authority,reordered),"Shared command results are invariant under inventory enumeration order");
        var invalidBefore=FreeField.Clone(authority);
        check(!server.Apply(authority,new InventoryDragCommand(5,1,InventoryDragMode.Single,float.NaN,0,begin:true,move:true,onField:true)) && Same(invalidBefore,authority),"Invalid drag coordinates cannot detach, move or discard an item");
        var merging=FreeField.Clone(pair);int merged=StarProgression.MergeForNextFloor(merging,new[]{Star(100,0,0,tier:2).Spec});
        check(merged==1 && merging.Count==1 && merging[0].Spec.Power==2 && StarProgression.FusionPairs(merging).Count==0,"Next-floor fusion still merges the prepared pair exactly once after the input changes");

        string tracePath=Environment.GetEnvironmentVariable("ASTRAL_INVENTORY_TRACE");
        if(!string.IsNullOrWhiteSpace(tracePath)) File.WriteAllLines(tracePath,trace);
    }
}
