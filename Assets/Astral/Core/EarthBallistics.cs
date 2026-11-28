using System;
using System.Numerics;

namespace Astral.Core
{
    // Pure kinematics shared by authoritative simulation and the rendered snapshot predictor.
    // This owns no damage, targeting, cooldowns or physics queries.
    public static class EarthBallistics
    {
        public const float HorizontalSpeed=18,MinimumFlight=.95f,WorldRadius=.12f,TargetRadius=.25f;
        public const float MaxStep=1f/60,TurnAcceleration=36,MaxPrediction=.15f,TargetTeleportDistance=8;
        public readonly struct State
        {
            public readonly Vector3 Position,Velocity;
            public State(Vector3 position,Vector3 velocity) { Position=position;Velocity=velocity; }
        }
        public readonly struct Launch
        {
            public readonly State State;
            public readonly float Gravity,Duration,ApexTime;
            public Launch(State state,float gravity,float duration,float apexTime)
            { State=state;Gravity=gravity;Duration=duration;ApexTime=apexTime; }
        }
        public static Launch Plan(Vector3 from,Vector3 target)
        {
            Vector3 delta=target-from;
            float horizontal=(float)Math.Sqrt(delta.X*delta.X+delta.Z*delta.Z);
            float duration=Math.Max(MinimumFlight,delta.Length()/HorizontalSpeed);
            float height=3.4f+Math.Min(1.6f,horizontal*.06f);
            float apex=Math.Max(from.Y,target.Y)+height;
            float up=(float)Math.Sqrt(2*(apex-from.Y)),down=(float)Math.Sqrt(2*(apex-target.Y));
            float gravity=(up+down)*(up+down)/(duration*duration);
            float apexTime=up/(float)Math.Sqrt(gravity);
            var velocity=new Vector3(delta.X/duration,gravity*apexTime,delta.Z/duration);
            return new Launch(new State(from,velocity),gravity,duration,apexTime);
        }
        public static State Step(State state,float gravity,float dt)
        {
            dt=Math.Max(0,dt);var acceleration=new Vector3(0,-gravity,0);
            return new State(state.Position+state.Velocity*dt+acceleration*(dt*dt*.5f),state.Velocity+acceleration*dt);
        }
        public static State GuideDescent(State state,Vector3 target,Vector3 targetVelocity,float gravity,float dt)
        {
            if(state.Velocity.Y>0 || gravity<=0 || dt<=0) return state;
            float relativeY=state.Velocity.Y-targetVelocity.Y;
            float discriminant=relativeY*relativeY+2*gravity*(state.Position.Y-target.Y);
            if(discriminant<0) return state;
            float remaining=(relativeY+(float)Math.Sqrt(discriminant))/gravity;
            if(remaining<.04f) return state;
            Vector3 aim=target+targetVelocity*remaining;
            var desired=new Vector3((aim.X-state.Position.X)/remaining,0,(aim.Z-state.Position.Z)/remaining);
            float speed=desired.Length();if(speed>HorizontalSpeed) desired*=HorizontalSpeed/speed;
            var current=new Vector3(state.Velocity.X,0,state.Velocity.Z);Vector3 correction=desired-current;
            float change=correction.Length(),limit=TurnAcceleration*dt;
            if(change>limit) correction*=limit/change;
            current+=correction;
            return new State(state.Position,new Vector3(current.X,state.Velocity.Y,current.Z));
        }
        // Earliest relative swept-sphere contact, including a moving target, not just endpoint overlap.
        public static bool TargetContact(Vector3 from,Vector3 to,Vector3 targetFrom,Vector3 targetTo,float radius,out float fraction)
        {
            Vector3 relative=from-targetFrom,travel=(to-from)-(targetTo-targetFrom);
            float c=Vector3.Dot(relative,relative)-radius*radius;
            if(c<=0) { fraction=0;return true; }
            float a=Vector3.Dot(travel,travel),b=2*Vector3.Dot(relative,travel);
            if(a<1e-10f) { fraction=0;return false; }
            float discriminant=b*b-4*a*c;
            if(discriminant<0) { fraction=0;return false; }
            float t=(-b-(float)Math.Sqrt(discriminant))/(2*a);
            fraction=t;return t>=0 && t<=1;
        }
    }
}
