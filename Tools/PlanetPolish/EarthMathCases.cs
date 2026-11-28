using System;
using System.Numerics;
using Astral.Core;

static class EarthMathCases
{
    static int checks;
    static void Check(bool condition,string message)
    {
        if(!condition) throw new Exception(message);checks++;Console.WriteLine("PASS "+message);
    }
    static bool Near(Vector3 a,Vector3 b,float tolerance=.0005f) => Vector3.Distance(a,b)<=tolerance;
    static void Main()
    {
        foreach(var target in new[]{new Vector3(6,1,0),new Vector3(-8,4,5),new Vector3(1,-4,3),new Vector3(0,1,0),new Vector3(180,1,0)})
        {
            var start=new Vector3(0,1,0);var plan=EarthBallistics.Plan(start,target);
            var apex=EarthBallistics.Step(plan.State,plan.Gravity,plan.ApexTime);
            var finish=EarthBallistics.Step(plan.State,plan.Gravity,plan.Duration);
            Check(plan.State.Velocity.Y>0 && Math.Abs(apex.Velocity.Y)<.0001f && finish.Velocity.Y<0,"up/apex/down for "+target);
            Check(Near(finish.Position,target),"closed-form endpoint for "+target);
            Check(apex.Position.Y>Math.Max(start.Y,target.Y)+3.3f,"apex above both endpoints for "+target);
            var horizontal=new Vector3(plan.State.Velocity.X,0,plan.State.Velocity.Z);
            Check(horizontal.Length()<=EarthBallistics.HorizontalSpeed+.0001f,"launch retains horizontal speed bound for "+target);
        }
        var flight=EarthBallistics.Plan(new Vector3(0,1,0),new Vector3(11,1,3));
        var direct=EarthBallistics.Step(flight.State,flight.Gravity,.85f);
        var sequence=EarthBallistics.Step(EarthBallistics.Step(flight.State,flight.Gravity,.31f),flight.Gravity,.54f);
        Check(Near(sequence.Position,direct.Position) && Near(sequence.Velocity,direct.Velocity),"snapshot prediction and authoritative split steps agree");
        foreach(int fps in new[]{20,30,60,144})
        {
            var state=flight.State;float advanced=0;
            while(advanced<flight.Duration)
            {
                float frame=Math.Min(1f/fps,flight.Duration-advanced),remaining=frame;
                while(remaining>0) { float dt=Math.Min(EarthBallistics.MaxStep,remaining);state=EarthBallistics.Step(state,flight.Gravity,dt);remaining-=dt; }
                advanced+=frame;
            }
            Check(Near(state.Position,new Vector3(11,1,3),.002f),"bounded substeps retain path at "+fps+" FPS");
        }
        Vector3 targetStart=new Vector3(8,1,0),targetVelocity=new Vector3(2,0,1.5f);
        var movingPlan=EarthBallistics.Plan(new Vector3(0,1,0),targetStart);var moving=movingPlan.State;float time=0;bool verticalUnchanged=true;
        while(time<movingPlan.Duration)
        {
            float dt=Math.Min(EarthBallistics.MaxStep,movingPlan.Duration-time);
            var guided=EarthBallistics.GuideDescent(moving,targetStart+targetVelocity*time,targetVelocity,movingPlan.Gravity,dt);
            verticalUnchanged&=Math.Abs(guided.Velocity.Y-moving.Velocity.Y)<1e-6f;
            moving=EarthBallistics.Step(guided,movingPlan.Gravity,dt);time+=dt;
        }
        Check(verticalUnchanged,"guidance preserves ballistic vertical velocity at every substep");
        Check(Vector3.Distance(moving.Position,targetStart+targetVelocity*movingPlan.Duration)<EarthBallistics.TargetRadius,"descending guidance intercepts a moving target physically");
        var rising=EarthBallistics.GuideDescent(movingPlan.State,new Vector3(100,1,0),Vector3.Zero,movingPlan.Gravity,.016f);
        Check(rising.Velocity==movingPlan.State.Velocity,"no horizontal homing is applied during ascent");
        var falling=new EarthBallistics.State(new Vector3(0,5,0),new Vector3(0,-1,0));
        var turning=EarthBallistics.GuideDescent(falling,new Vector3(50,1,0),Vector3.Zero,30,.01f);
        Check(turning.Position==falling.Position && Vector3.Distance(turning.Velocity,falling.Velocity)<=EarthBallistics.TurnAcceleration*.01f+.0001f,"retarget changes bounded velocity without teleport");
        Check(EarthBallistics.TargetContact(new Vector3(-2,0,0),new Vector3(2,0,0),Vector3.Zero,Vector3.Zero,.25f,out float t) && Math.Abs(t-.4375f)<.00001f,"CCD catches a crossed target even when both endpoints are outside");
        Check(EarthBallistics.TargetContact(Vector3.Zero,Vector3.UnitX,new Vector3(.5f,0,-1),new Vector3(.5f,0,1),.2f,out t),"relative CCD includes target motion between ticks");
        Check(EarthBallistics.TargetContact(new Vector3(-1,.25f,0),new Vector3(1,.25f,0),Vector3.Zero,Vector3.Zero,.25f,out t) && Math.Abs(t-.5f)<.00001f,"grazing sphere contact is detected");
        Check(!EarthBallistics.TargetContact(new Vector3(-1,.26f,0),new Vector3(1,.26f,0),Vector3.Zero,Vector3.Zero,.25f,out _),"near miss remains a miss");
        Check(EarthBallistics.TargetContact(Vector3.Zero,Vector3.UnitY,Vector3.Zero,Vector3.Zero,.25f,out t) && t==0,"initial overlap has exactly one earliest contact");
        var far=EarthBallistics.Plan(Vector3.UnitY,new Vector3(180,1,0));
        Check(far.Duration>8,"far launch cannot silently extend the existing eight-second lifetime");
        Console.WriteLine("RESULT PASS / "+checks+" checks");
    }
}
