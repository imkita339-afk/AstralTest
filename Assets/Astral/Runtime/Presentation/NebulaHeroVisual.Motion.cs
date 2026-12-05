using UnityEngine;

namespace Astral
{
    // The hero's body language. Everything is procedural and layered on top of the root motion:
    //  - calm: breathing, a floating bob, hands hanging loosely at the robe and idle gestures;
    //  - walk/run: a bounce per step, hip twist, counter-swinging gloves that pump higher with speed;
    //  - air: arms rise on the way up and open on the way down, the body stretches with the climb;
    //  - landing and stops: the head and the lean overshoot on springs, the robe squashes, the gloves dip.
    public sealed partial class NebulaHeroVisual
    {
        // A critically-tunable damped spring, stepped in fixed slices so it behaves the same at any frame rate.
        struct Spring
        {
            public float Value,Velocity;
            public void Step(float target,float frequency,float damping,float dt)
            {
                float w=2*Mathf.PI*frequency;
                for(float left=dt;left>0;left-=1f/240)
                {
                    float h=Mathf.Min(left,1f/240);
                    Velocity+=(-w*w*(Value-target)-2*damping*w*Velocity)*h;
                    Value+=Velocity*h;
                }
            }
        }

        Spring headLift,headLag,lean;
        Vector3 headHome;
        readonly Vector3[] handPose=new Vector3[2];
        readonly Quaternion[] glovePose={Quaternion.identity,Quaternion.identity};
        float previousLift,previousForward,airBlend,dashBlend;
        bool posePrimed;

        // Inputs shared by the body, the head, the robe and the gloves for one frame.
        struct Pose
        {
            public float Time,Dt,Run,Walk,Gait,Calm,Breath,Rise,Fall,Air,Dash,Landing,Step;
        }

        Pose ReadPose(float time,float dt,float run,float walk,float gait,bool airborne,bool dashing,float landing,float step)
        {
            airBlend=Mathf.Lerp(airBlend,airborne ? 1 : 0,dt>0 ? 1-Mathf.Exp((airborne ? 16 : 9)*-dt) : 1);
            dashBlend=Mathf.Lerp(dashBlend,dashing ? 1 : 0,dt>0 ? 1-Mathf.Exp(-16*dt) : 1);
            return new Pose
            {
                Time=time,Dt=dt,Run=run,Walk=walk,Gait=gait,
                Calm=airborne ? 0 : 1-Mathf.Clamp01(speed/2.5f),
                Breath=Mathf.Sin(time*1.85f),
                Rise=Mathf.Clamp01(measuredVelocity.y/6),Fall=Mathf.Clamp01(-measuredVelocity.y/8),Air=airBlend,
                Dash=dashBlend,Landing=landing,Step=step
            };
        }

        // Root of the silhouette: float and breathe at rest, bounce per step, lean into speed with an overshoot.
        void PoseBody(ref Pose p)
        {
            float bob=Mathf.Sin(p.Time*2.1f)*Appearance.BobHeight*(.35f+.65f*p.Calm)+p.Breath*.008f*p.Calm;
            float bounce=Mathf.Cos(p.Gait*2)*p.Walk*(.022f+.03f*p.Run);
            bodyRoot.localPosition=Vector3.up*(bob+bounce-.04f*p.Step);
            // Starts and stops kick the lean spring: the body tips into a start and rocks over a sudden stop.
            float forward=Vector3.Dot(measuredVelocity,transform.forward);
            if(posePrimed && p.Dt>0) lean.Velocity+=Mathf.Min(Mathf.Abs(forward-previousForward),6)*7;
            lean.Step(p.Run*10+p.Dash*6,2.1f,.42f,p.Dt);
            bodyRoot.localRotation=Quaternion.Euler(
                lean.Value+characterMotion.Hands*5-p.Rise*p.Air*4+p.Fall*p.Air*5,
                Mathf.Sin(p.Gait)*p.Walk*3+characterMotion.Gaze*5,
                Mathf.Sin(p.Time*1.4f)*1.2f*p.Calm+Mathf.Cos(p.Gait)*p.Walk*3.5f+characterMotion.Balance*6);
        }

        // The head rides the collar on springs: it sinks after a landing, nods after a stop and looks around when idle.
        void PoseHead(ref Pose p)
        {
            float lift=bodyRoot.position.y,forward=Vector3.Dot(measuredVelocity,transform.forward);
            if(posePrimed && p.Dt>0)
            {
                float vertical=(lift-previousLift)/p.Dt;
                headLift.Velocity-=Mathf.Clamp(vertical-headVertical,-12,12)*.16f;headVertical=vertical;
                headLag.Velocity-=Mathf.Clamp(forward-previousForward,-6,6)*.09f;
            }
            previousLift=lift;previousForward=forward;posePrimed=p.Dt>0;
            headLift.Step(p.Breath*.006f*p.Calm+p.Rise*p.Air*.02f,3.2f,.38f,p.Dt);
            headLag.Step(0,2.6f,.45f,p.Dt);
            headLift.Value=Mathf.Clamp(headLift.Value,-.09f,.06f);headLag.Value=Mathf.Clamp(headLag.Value,-.07f,.07f);
            head.localPosition=headHome+new Vector3(0,headLift.Value,headLag.Value);
            head.localRotation=Quaternion.Euler(
                characterMotion.Hands*15-p.Run*6+headLag.Value*110-headLift.Value*60-p.Rise*p.Air*6,
                characterMotion.Gaze*18-Mathf.Sin(p.Gait)*p.Walk*3,
                -characterMotion.Balance*5+Mathf.Sin(p.Time*.9f)*1.4f*p.Calm);
        }
        float headVertical;

        // Gloves: loose at the robe at rest, pumping against the steps, raised in the air, dipping on landing.
        void PoseHands(ref Pose p,float flinch)
        {
            float blend=p.Dt>0 ? 1-Mathf.Exp(-20*p.Dt) : 1,turn=p.Dt>0 ? 1-Mathf.Exp(-14*p.Dt) : 1;
            for(int i=0;i<2;i++)
            {
                float side=i==0 ? -1 : 1;
                float swing=side*Mathf.Cos(p.Gait-.3f)*p.Walk;
                Vector3 rest=new Vector3(side*HandSpread,HandHeight,.05f);
                Vector3 target=rest;
                target+=new Vector3(side*Mathf.Sin(p.Time*1.3f+i)*.01f,Mathf.Sin(p.Time*1.9f+i*1.7f)*.02f+p.Breath*.012f,0)*p.Calm;
                target+=new Vector3(-side*.07f*p.Run,Mathf.Abs(swing)*(.03f+.06f*p.Run)+p.Run*.07f,swing*(.14f+.14f*p.Run)-p.Run*.05f);
                target+=(new Vector3(side*.2f,-.04f,.36f)-rest)*characterMotion.Hands;
                target+=new Vector3(side*.12f,.1f,0)*Mathf.Abs(characterMotion.Balance);
                // The whole flight keeps the gloves up and apart; the climb lifts them higher, the fall spreads them.
                target+=(new Vector3(side*.12f,.26f,0)+new Vector3(0,.18f,-.04f)*p.Rise+new Vector3(side*.08f,-.04f,.06f)*p.Fall)*p.Air;
                target+=new Vector3(side*.1f,-.16f,.06f)*p.Landing;
                target+=new Vector3(-side*.04f,-.08f,-.26f)*p.Dash;
                target+=new Vector3(-side*.18f,.12f,.06f)*flinch;
                handPose[i]=posePrimed ? Vector3.Lerp(handPose[i],target,blend) : target;
                hands[i].localPosition=handPose[i];
                // Fingers droop toward the ground at rest, point forward when running, open upward in the air.
                float droop=Mathf.Lerp(62,30,p.Run);
                droop=Mathf.Lerp(droop,-20,p.Rise*p.Air);droop=Mathf.Lerp(droop,15,p.Fall*p.Air);
                droop=Mathf.Lerp(droop,10,characterMotion.Hands);droop=Mathf.Lerp(droop,75,p.Dash);
                float ahead=Mathf.Lerp(18,68,p.Run);ahead=Mathf.Lerp(ahead,8,p.Air);ahead=Mathf.Lerp(ahead,82,characterMotion.Hands);
                var goal=Quaternion.Euler(-swing*22,0,0)*Quaternion.Euler(0,-side*ahead,0)*Quaternion.Euler(0,0,-side*droop);
                glovePose[i]=posePrimed ? Quaternion.Slerp(glovePose[i],goal,turn) : goal;
                hands[i].localRotation=glovePose[i];
            }
        }

        // The robe breathes, twists with the hips, stretches on the climb and squashes on landing.
        void PoseRobe(ref Pose p,float flinch)
        {
            if(!robe) return;
            float squash=p.Landing*.85f+p.Step*.3f+flinch*.5f;
            float stretch=jumpStretch*.06f+p.Rise*p.Air*.04f;
            robe.localScale=Vector3.Scale(Vector3.one*OutfitScale,new Vector3(
                1+.08f*squash-stretch*.4f,
                1-.13f*squash+stretch+p.Breath*.012f*p.Calm,
                1+.08f*squash+p.Run*.03f-stretch*.4f));
            robe.localPosition=robeHome+Vector3.down*(.045f*squash);
            robe.localRotation=Quaternion.Euler(
                -p.Run*4-p.Fall*p.Air*5,
                Mathf.Sin(p.Gait)*p.Walk*(4+4*p.Run),
                Mathf.Sin(p.Time*1.4f+.6f)*.8f*p.Calm+Mathf.Cos(p.Gait)*p.Walk*2);
        }
    }
}
