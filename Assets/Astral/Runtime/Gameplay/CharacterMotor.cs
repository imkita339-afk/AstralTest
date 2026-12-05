using System;
using UnityEngine;

namespace Astral
{
    public struct MotorInput
    {
        public Vector3 Move;
        public bool Sprint,JumpPressed,JumpHeld,DashPressed;
        // The body is positioned by an attack this frame (sword lunge): gravity must not
        // accumulate underneath it, or the stored fall speed releases all at once afterwards.
        public bool Suspended;
        // Held aloft by an attack (III Колодец): full rise, then a slow drift down. Steering stays.
        public bool Hover;
    }
    [RequireComponent(typeof(CharacterController))]
    public sealed class CharacterMotor : MonoBehaviour
    {
        public MovementProfile Profile;
        public Vector3 Velocity { get; private set; }
        public Vector3 GroundNormal { get; private set; }=Vector3.up;
        public Vector3 GroundPoint { get; private set; }
        public bool Grounded { get; private set; }
        public bool Dashing => clock<dashUntil;
        public Vector3 DashDirection => dashDirection;
        public bool JumpedThisFrame { get; private set; }
        public bool LandedThisFrame { get; private set; }
        public float LandingSpeed { get; private set; }
        public float DashRemaining => Mathf.Max(0,nextDash-clock);
        internal void ShortenDash(float seconds) => nextDash=Mathf.Max(clock,nextDash-seconds);
        public int JumpsUsed { get; private set; }
        public event Action Dashed;
        public event Action<int> Jumped;
        public event Action<float> Landed;
        public void StartPlunge(float speed)
        {
            vertical=-Mathf.Max(8,speed);jumpUntil=-100;JumpsUsed=2;ignoreGroundUntil=clock+.04f;
        }
        public void StopPlanarMotion()
        {
            planar=Vector3.zero;dashUntil=clock;wasDashing=false;
        }
        // A decaying shove added on top of steering: weapon weight, a lunge's slide.
        // It never replaces player input, so the body keeps answering the stick.
        public void Surge(Vector3 velocity,float seconds,float delay=0)
        {
            velocity.y=0;
            if(seconds<=0 || velocity.sqrMagnitude<.0001f) return;
            surge=velocity;surgeFrom=clock+Mathf.Max(0,delay);surgeDuration=seconds;
        }
        // Something outside the hero draws it along (metres a second); a dash breaks free.
        public Vector3 Drift;
        public void CancelSurge() { surgeDuration=0; }
        Vector3 SurgeVelocity()
        {
            if(surgeDuration<=0 || clock<surgeFrom) return Vector3.zero;
            float t=(clock-surgeFrom)/surgeDuration;
            if(t>=1) { surgeDuration=0;return Vector3.zero; }
            return surge*(1-t);
        }
        public void Rebound(Vector3 away,float lift)
        {
            StopPlanarMotion();CancelSurge();planar=away;vertical=lift;
            Grounded=false;lastGrounded=jumpUntil=-100;ignoreGroundUntil=clock+.12f;
            JumpsUsed=1;jumpHeld=false;
        }
        CharacterController capsule;
        Vector3 planar,dashDirection,surge;
        float surgeFrom,surgeDuration;
        float vertical,clock,lastGrounded=-100,jumpUntil=-100,dashUntil=-100,nextDash,ignoreGroundUntil,airborneTime;
        bool jumpHeld,wasDashing;
        internal const float CapsuleSkinWidth=.035f;
        const int TerrainMask=~(1<<2);
        public void Initialize(MovementProfile profile)
        {
            Profile=profile;capsule=GetComponent<CharacterController>();
            capsule.slopeLimit=profile.SlopeLimit;capsule.stepOffset=Mathf.Min(profile.StepHeight,capsule.height-.05f);
            capsule.skinWidth=CapsuleSkinWidth;capsule.minMoveDistance=0;
        }
        public void ResetMotion()
        {
            planar=Velocity=Vector3.zero;vertical=airborneTime=0;Grounded=false;GroundNormal=Vector3.up;
            lastGrounded=jumpUntil=dashUntil=-100;ignoreGroundUntil=clock+.08f;JumpsUsed=0;wasDashing=false;surgeDuration=0;
        }
        public void Tick(MotorInput input,float moveSpeed,float sprintMultiplier,float jumpHeight,float dashSpeed,float dashCooldown,float deltaTime)
        {
            if(!Profile || !capsule || !capsule.enabled || deltaTime<=0) return;
            JumpedThisFrame=LandedThisFrame=false;LandingSpeed=0;
            float dt=Mathf.Min(.1f,deltaTime);
            if(input.Suspended)
            {
                clock+=dt;vertical=0;jumpUntil=-100;jumpHeld=input.JumpHeld;airborneTime=0;Velocity=Vector3.zero;
                ProbeGround();if(Grounded) { lastGrounded=clock;JumpsUsed=0; }
                return;
            }
            if(input.JumpPressed) jumpUntil=clock+Profile.JumpBuffer;
            if(jumpHeld && !input.JumpHeld && vertical>0) vertical*=Profile.JumpReleaseVelocity;
            jumpHeld=input.JumpHeld;
            input.Move.y=0;input.Move=Vector3.ClampMagnitude(input.Move,1);
            if(input.DashPressed && clock>=nextDash)
            {
                dashDirection=input.Move.sqrMagnitude>.01f ? input.Move.normalized : transform.forward;
                dashDirection.y=0;dashDirection.Normalize();dashUntil=clock+Profile.DashDuration;nextDash=clock+dashCooldown;
                vertical=Mathf.Clamp(vertical,-3,3);surgeDuration=0;Dashed?.Invoke();
            }
            int steps=Mathf.CeilToInt(dt/(1f/120));float step=dt/steps;
            Vector3 start=transform.position;
            for(int i=0;i<steps;i++) Simulate(input,moveSpeed,sprintMultiplier,jumpHeight,dashSpeed,step);
            Velocity=(transform.position-start)/dt;
        }
        void Simulate(MotorInput input,float moveSpeed,float sprintMultiplier,float jumpHeight,float dashSpeed,float dt)
        {
            clock+=dt;
            bool groundedBefore=Grounded;
            ProbeGround();
            if(Grounded)
            {
                lastGrounded=clock;JumpsUsed=0;
                if(!groundedBefore && vertical<-1.5f) ReportLanding(-vertical);
                if(vertical<0) vertical=-Profile.GroundSnapSpeed;
            }
            bool coyote=JumpsUsed==0 && clock-lastGrounded<=Profile.CoyoteTime;
            if(clock<=jumpUntil && (Grounded || coyote || JumpsUsed<2))
            {
                int jump=(Grounded || coyote) ? 1 : 2;
                JumpsUsed=jump;vertical=Mathf.Sqrt(2*Profile.Gravity*Mathf.Max(.1f,jumpHeight));
                Grounded=false;ignoreGroundUntil=clock+.11f;jumpUntil=-100;lastGrounded=-100;
                JumpedThisFrame=true;Jumped?.Invoke(jump);
            }
            float maxSpeed=moveSpeed*(input.Sprint ? sprintMultiplier : 1);
            Vector3 target=input.Move*maxSpeed;
            float acceleration=Grounded ? (input.Move.sqrMagnitude<.01f ? Profile.Braking : Vector3.Dot(planar,target)<0 ? Profile.TurnAcceleration : Profile.GroundAcceleration) : input.Move.sqrMagnitude<.01f ? Profile.AirBraking : Profile.AirAcceleration;
            if(wasDashing && !Dashing) planar=dashDirection*Mathf.Min(maxSpeed*Profile.DashExitSpeed,11);
            if(Dashing) planar=dashDirection*dashSpeed;
            else planar=Vector3.MoveTowards(planar,target,acceleration*dt);
            wasDashing=Dashing;
            Vector3 travel=planar+(Dashing ? Vector3.zero : SurgeVelocity()+Drift);
            if(Grounded && travel.sqrMagnitude>.001f) travel=Vector3.ProjectOnPlane(travel,GroundNormal).normalized*travel.magnitude;
            float gravity=Profile.Gravity;
            if(input.Hover) { if(vertical<0) { gravity*=.12f;vertical=Mathf.Max(vertical,-1.4f); } }
            else if(vertical<0) gravity*=Profile.FallMultiplier;
            else if(!input.JumpHeld) gravity*=Profile.LowJumpMultiplier;
            else if(Mathf.Abs(vertical)<1.8f) gravity*=.75f;
            if(Dashing) gravity*=Profile.DashGravity;
            float dy=vertical*dt-.5f*gravity*dt*dt;
            vertical=Mathf.Max(-Profile.TerminalSpeed,vertical-gravity*dt);
            float falling=vertical;
            CollisionFlags flags=capsule.Move(travel*dt+Vector3.up*dy);
            if((flags&CollisionFlags.Above)!=0 && vertical>0) vertical=0;
            if((flags&CollisionFlags.Sides)!=0 && Dashing) dashUntil=clock;
            if((flags&CollisionFlags.Below)!=0 && vertical<=0 && clock>=ignoreGroundUntil)
            {
                if(!Grounded && falling<-1.5f) ReportLanding(-falling);
                Grounded=true;lastGrounded=clock;JumpsUsed=0;vertical=-Profile.GroundSnapSpeed;
            }
            airborneTime=Grounded ? 0 : airborneTime+dt;
        }
        void ProbeGround()
        {
            Grounded=false;
            if(clock<ignoreGroundUntil || vertical>.1f) return;
            Vector3 bottom=transform.TransformPoint(capsule.center)-Vector3.up*(capsule.height*.5f);
            const float lift=.32f;float radius=capsule.radius*.86f;
            if(!Physics.SphereCast(bottom+Vector3.up*(lift+radius),radius,Vector3.down,out var hit,lift+Profile.GroundSnapDistance,TerrainMask,QueryTriggerInteraction.Ignore)) return;
            GroundNormal=hit.normal;GroundPoint=hit.point;
            if(Vector3.Angle(Vector3.up,hit.normal)>Profile.SlopeLimit) return;
            // Snap only while descending, so buffered jumps never get pulled back onto the floor.
            Grounded=true;
        }
        void ReportLanding(float speed)
        {
            if(LandedThisFrame || airborneTime<.08f) return;
            LandedThisFrame=true;LandingSpeed=speed;Landed?.Invoke(speed);
        }
    }
}
