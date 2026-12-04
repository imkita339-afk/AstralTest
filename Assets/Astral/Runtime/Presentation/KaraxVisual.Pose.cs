using Astral.Core;
using UnityEngine;

namespace Astral
{
    // A damped spring: it overshoots a little and settles.
    internal struct Spring
    {
        public float X,V;
        public float To(float target,float speed,float damping,float dt)
        {
            for(int n=Mathf.Clamp(Mathf.CeilToInt(dt*120),1,8),i=0;i<n;i++) { float h=dt/n;V+=((target-X)*speed*speed-2*damping*speed*V)*h;X+=V*h; }
            return X;
        }
    }
    internal struct Spring3
    {
        public Vector3 X,V;
        public Vector3 To(Vector3 target,float speed,float damping,float dt)
        {
            for(int n=Mathf.Clamp(Mathf.CeilToInt(dt*120),1,8),i=0;i<n;i++) { float h=dt/n;V+=((target-X)*speed*speed-2*damping*speed*V)*h;X+=V*h; }
            return X;
        }
    }

    // How Karax moves. Every strike has a gathering, a blow that meets its own moment and a recovery; the body, the
    // claws, the shell and the eyes follow on springs, the lighter parts later than the heavy ones. His feet stay where
    // they stand: a stance moves the places the feet step to, and only a leg that is lifted leaves the floor.
    public sealed partial class KaraxVisual
    {
        Spring3 lean,look;Spring height,twist,shell,droop,retract,glow;
        readonly Spring[] lift=new Spring[2],wrist=new Spring[2],spread=new Spring[2],reach=new Spring[2];
        readonly Spring3[] aim=new Spring3[2];readonly bool[] aimed=new bool[2];
        // The stance: where feet stand off their rest spots (world), and how far a leg is lifted.
        readonly Vector3[] stance=new Vector3[10],raise=new Vector3[10],raised=new Vector3[10];
        float quick,flinch,turning,lastYaw;Vector3 flinchDir;double nextFidget;int fidgetSide;float fidget;
        CrabGait gait;

        static float Ease(float x) { x=Mathf.Clamp01(x);return x*x*(3-2*x); }
        static float Snap(float x) { x=Mathf.Clamp01(x);return 1-(1-x)*(1-x)*(1-x); }
        static Vector3 Flat(Vector3 v) { v.y=0;return v; }
        static Vector3 Ground(Vector3 p) => SectorWorld.Instance ? SectorWorld.Instance.SurfacePoint(p) : p;
        // Gathering: most of the way early, then held; the last moments go into the blow.
        static float Gather(float k) => Snap(Mathf.Clamp01(k/.72f));

        void Pose(in KaraxState s,double now,float dt)
        {
            var p=target;
            p.Lean=Vector3.zero;p.Drop=p.Rise=p.ShellOpen=p.Tremble=p.EyeDroop=p.EyeRetract=p.Twist=0;p.Glow=1;quick=0;
            for(int i=0;i<2;i++) p.ClawLift[i]=p.ClawWrist[i]=p.ClawSpread[i]=p.ClawAimWeight[i]=0;
            for(int i=0;i<10;i++) stance[i]=raise[i]=Vector3.zero;
            Idle(now,dt);
            if(s.Mode==KaraxMode.Gather || s.Mode==KaraxMode.Exposed && s.Phase==0) PoseStrikes(s,now);
            else PoseWindow(s,now);
            if(flinch>0)
            {
                // A blow: he jerks away from it, the eyes pull in.
                p.Lean+=flinchDir*10*flinch;p.Twist+=8*flinch*(Vector3.Dot(flinchDir,transform.right)>0 ? 1 : -1);p.EyeRetract=Mathf.Max(p.EyeRetract,flinch);p.Tremble+=2*flinch;
                flinch=Mathf.MoveTowards(flinch,0,dt*3.5f);
            }
            p.Glow+=hitFlash*1.4f;
            Follow(dt);
            Walk(s,now,dt);
        }

        // Breathing, watching the hero; walking he rolls over the legs that carry him and lags behind his own turns.
        void Idle(double now,float dt)
        {
            Vector3 fwd=transform.forward;var local=AstralPlayer.Local;float t=Time.time;
            target.Look=local ? local.transform.position+Vector3.up*1.4f : transform.position+fwd*10;
            float yaw=transform.eulerAngles.y;turning=Mathf.Lerp(turning,Mathf.DeltaAngle(lastYaw,yaw)/Mathf.Max(1e-4f,dt),1-Mathf.Exp(-8*dt));lastYaw=yaw;
            Vector3 v=Flat(velocity);float speed=v.magnitude,going=Mathf.Clamp01(speed/1.5f);
            Vector3 load=Vector3.zero;float air=0;
            if(gait!=null) for(int i=0;i<10;i++) if(gait.Stepping(i))
            {
                float up=Mathf.Sin(gait.StepPhase(i)*Mathf.PI);
                load-=Flat(rig.Model.TransformDirection(rig.RestFootLocal(i))).normalized*up;air+=up;
            }
            target.Lean=Vector3.ClampMagnitude(v*1.6f,8)+load*1.9f;
            target.Rise=.06f*Mathf.Sin(t*1.7f)-.05f*air*going;
            target.Twist=Mathf.Clamp(-turning*.07f,-9,9);
            // Now and then a claw lifts and clacks.
            if(now>=nextFidget) { nextFidget=now+2.5+((int)(now*7)%5)*.6;fidgetSide=1-fidgetSide;fidget=1; }
            fidget=Mathf.MoveTowards(fidget,0,dt*.9f);float f=Mathf.Sin(fidget*Mathf.PI);
            target.ClawLift[0]=4+3*Mathf.Sin(t*1.7f+.6f)+Vector3.Dot(load,-transform.right)*2;target.ClawLift[1]=4+3*Mathf.Sin(t*1.7f+1.1f)+Vector3.Dot(load,transform.right)*2;
            target.ClawLift[fidgetSide]+=9*f;target.ClawWrist[fidgetSide]+=22*Mathf.Max(0,Mathf.Sin(fidget*Mathf.PI*3))*f;
            target.ClawSpread[0]=target.ClawSpread[1]=4*Mathf.Sin(t*.9f)+6*going;
        }

        void Reach(int claw,Vector3 at,float weight) { target.ClawAim[claw]=at;target.ClawAimWeight[claw]=weight; }
        void Both(float liftTo,float wristTo,float spreadTo) { for(int i=0;i<2;i++) { target.ClawLift[i]=liftTo;target.ClawWrist[i]=wristTo;target.ClawSpread[i]=spreadTo; } }
        void Brace(float outward,Vector3 shift)
        {
            for(int i=0;i<10;i++) stance[i]=Flat(rig.Model.TransformDirection(rig.RestFootLocal(i))).normalized*outward+shift;
        }
        void Paw(float up,float ahead,float speed)
        {
            for(int i=0;i<10;i++)
            {
                float front=Mathf.Clamp01((rig.Frontness(i)-.25f)*1.6f);
                if(front>0) raise[i]=(Vector3.up*up*(1+.3f*Mathf.Sin(Time.time*speed+i*2))+transform.forward*ahead)*front;
            }
        }

        // ------------------------------------------------------------------ strikes
        void PoseStrikes(in KaraxState s,double now)
        {
            if(enemy.KaraxStrikeList==null) return;
            // The body makes one thing at a time: what lands next, else what has just landed.
            KaraxStrike best=default;double score=double.MaxValue;
            foreach(var k in enemy.KaraxStrikeList)
            {
                if(k.Kind==KaraxAct.Beam || now<k.Born) continue;
                double after=now-k.At,rest=k.Kind==KaraxAct.Hand ? k.Until-k.At : k.Kind==KaraxAct.Comet ? .1 : .65;
                if(after>rest) continue;
                double w=(after<0 ? -after : .35+after)+(k.Kind==KaraxAct.Comet || k.Kind==KaraxAct.Hand && after>0 ? 3 : k.Kind==KaraxAct.Devour ? 6 : 0);
                if(w<score) { score=w;best=k; }
            }
            if(best.Kind!=KaraxAct.None) PoseStrike(s,best,now);
        }

        void PoseStrike(in KaraxState s,in KaraxStrike k,double now)
        {
            Vector3 pos=transform.position,fwd=transform.forward,right=transform.right;float t=Time.time;
            const float lead=.15f;   // the blow starts this long before it lands
            float left=(float)(k.At-now),warn=Mathf.Max(.3f,(float)(k.At-k.Born)-lead);
            float g=Gather((float)(now-k.Born)/warn),hold=Mathf.Clamp01(((float)(now-k.Born)/warn-.75f)*4);
            float blow=Mathf.Clamp01(1-left/lead),after=Mathf.Clamp01((float)(now-k.At)/.6f),back=Ease((after-.35f)/.65f);
            bool strikes=left<lead;
            if(strikes) quick=1-after;
            switch(k.Kind)
            {
                case KaraxAct.Wave:
                {
                    int c=k.A;float side=c==0 ? -1 : 1;Vector3 outward=right*side;
                    if(!strikes)
                    {
                        // Winds up around his own middle, the claw far back and open, the other planted.
                        target.Twist=24*side*g;target.Lean=(-fwd*9+outward*9)*g;target.Rise=.35f*g;target.Glow=1+.5f*g;target.Tremble=hold;
                        target.ClawLift[c]=30*g;target.ClawWrist[c]=44*g;target.ClawSpread[c]=42*g;
                        Reach(1-c,Ground(pos+fwd*4-outward*2.6f),.75f*g);Brace(.45f*g,Vector3.zero);
                    }
                    else
                    {
                        // Tears it through the floor ahead; the shoulder follows, the body last.
                        target.Twist=-26*side*blow*(1-back);target.Lean=(k.To*17-outward*5)*blow*(1-back);target.Drop=.45f*blow*(1-back);
                        Reach(c,Ground(pos+k.To*5.6f-outward*2.2f*after*2),blow*(1-back));target.ClawWrist[c]=-24*(1-back);
                        Brace(.45f*(1-back),Vector3.zero);
                    }
                    break;
                }
                case KaraxAct.Snap:
                {
                    int c=k.A&1;Vector3 d=Flat(k.To-pos).normalized;float side=c==0 ? -1 : 1;
                    if(!strikes) { target.ClawLift[c]=24*g;target.ClawWrist[c]=40*g;target.ClawSpread[c]=14*g;target.Lean=-d*9*g;target.Twist=12*side*g;target.Drop=.2f*g; }
                    else { Reach(c,k.To+Vector3.up*.25f,blow*(1-Ease((after-.25f)*1.8f)));target.ClawWrist[c]=-26*(1-after);target.Lean=d*13*blow*(1-back);target.Twist=-14*side*blow*(1-back); }
                    break;
                }
                case KaraxAct.Ring:
                {
                    // Rears and comes down with the whole weight; the next of a row is a shorter hop.
                    float h=k.A==0 ? 1 : .7f;
                    if(!strikes)
                    {
                        target.Rise=1.05f*g*h;target.Lean=-fwd*19*g*h;Both(30*g,24*g,20*g);target.Glow=1+.6f*g;target.Tremble=hold;
                        target.Look=pos+Vector3.up*20+fwd*12;Paw(1.1f*g*h,.5f*g,11);
                    }
                    else
                    {
                        target.Drop=.95f*blow*(1-back);target.Lean=fwd*9*blow*(1-back);
                        for(int i=0;i<2;i++) { Reach(i,Ground(pos+fwd*3.6f+right*(i==0 ? -4 : 4)),blow*(1-back));target.ClawWrist[i]=-20; }
                        Brace(.75f*(1-back),Vector3.zero);
                    }
                    break;
                }
                case KaraxAct.Comet:
                {
                    // He calls them down: claws to the sky, a jerk of both with every one that falls.
                    float beat=Mathf.Exp(-Mathf.Max(0,(float)(now-k.Born))*5);
                    target.Lean=-fwd*(10-12*beat);target.Rise=.45f-.5f*beat;target.Look=pos+Vector3.up*30+fwd*8;target.Glow=1.5f+beat;
                    for(int i=0;i<2;i++) Reach(i,pos+Vector3.up*(6.4f-2.6f*beat)+fwd*1.5f+right*(i==0 ? -1 : 1)*(2.6f+.7f*Mathf.Sin(t*3+i*2)),.85f);
                    break;
                }
                case KaraxAct.Well:
                {
                    Vector3 d=Flat(k.To-pos).normalized,o=Vector3.Cross(Vector3.up,d);
                    if(!strikes)
                    {
                        // Claws dug in wide, he drags space toward him, shaking harder and harder.
                        float pull=Mathf.Clamp01((float)(now-k.Born)/warn);
                        target.Lean=-d*Mathf.Lerp(4,17,pull)*g;target.Drop=.55f*g;target.Tremble=2.4f*pull*pull;target.Glow=1+1.6f*pull;
                        for(int i=0;i<2;i++) { Reach(i,Ground(pos+d*Mathf.Lerp(6,3.9f,pull)+o*(i==0 ? -1 : 1)*3.1f),.9f*g);target.ClawWrist[i]=-18*g; }
                        Brace(.6f*g,d*.5f*g);
                    }
                    else
                    {
                        // ... and claps it shut.
                        for(int i=0;i<2;i++) Reach(i,pos+d*4.8f+Vector3.up*2+o*(i==0 ? -1 : 1)*Mathf.Lerp(3,.35f,blow),1-back);
                        target.Lean=d*15*blow*(1-back);target.Rise=.4f*blow*(1-back);
                    }
                    break;
                }
                case KaraxAct.Eclipse:
                {
                    if(!strikes)
                    {
                        // Closes around his own light: claws crossed before the face, the eyes drawn in, the cracks blazing.
                        float burn=Mathf.Clamp01((float)(now-k.Born)/warn);
                        target.Drop=.85f*g;target.Lean=fwd*8*g;target.Tremble=2.2f*burn*burn;target.Glow=1+3.4f*burn*burn;target.EyeRetract=g;target.EyeDroop=14*g;
                        for(int i=0;i<2;i++) { Reach(i,pos+fwd*3.5f+Vector3.up*(1.9f-.2f*i)+right*(i==0 ? 1.1f : -1.1f),.95f*g);target.ClawWrist[i]=20*g; }
                        Brace(-.35f*g,Vector3.zero);
                    }
                    else
                    {
                        // Flung open.
                        float open=blow*(1-back);
                        target.Rise=1*open;target.Lean=-fwd*13*open;Both(34*open,40*open,44*open);target.ShellOpen=.55f*open;target.Glow=1+3*open;
                        target.Look=pos+Vector3.up*25+fwd*9;Paw(.7f*open,.3f,14);Brace(.6f*open,Vector3.zero);
                    }
                    break;
                }
                case KaraxAct.Planet:
                {
                    int c=k.Id&1;Vector3 planet=Arena!=null ? Arena.PlanetPosition(k.A) : pos+Vector3.up*9,d=Flat(k.To-pos).normalized;
                    if(left>.5f)
                    {
                        // Takes hold of it up there and drags it over the place.
                        target.Lean=-d*13*g;target.Rise=.55f*g;target.Look=planet;target.Glow=1+.7f*g;target.Tremble=1.2f*g;
                        Reach(c,pos+(planet-pos).normalized*7,.95f*g);target.ClawWrist[c]=20*g+6*Mathf.Sin(t*12);target.ClawSpread[1-c]=26*g;target.ClawLift[1-c]=14*g;Paw(.5f*g,.2f,8);
                    }
                    else
                    {
                        // Throws it down with everything he has.
                        float throwDown=Snap((.5f-left)/.3f);
                        quick=1-after;target.Lean=d*18*throwDown*(1-back);target.Drop=.6f*throwDown*(1-back);target.Twist=(c==0 ? 1 : -1)*16*throwDown*(1-back);target.Look=k.To;
                        Reach(c,Vector3.Lerp(pos+Vector3.up*6.5f+d*2,Ground(pos+d*5.5f),throwDown),1-back);target.ClawWrist[c]=-22*throwDown;
                    }
                    break;
                }
                case KaraxAct.Hand:
                {
                    // A claw leads the turning line of stars like the hand of a clock.
                    float yaw=KaraxStrikes.HandYaw(k,0,now);Vector3 d=KaraxStrikes.Ahead(yaw);float w=left>0 ? g : Mathf.Clamp01((float)(k.Until-now));
                    int c=Vector3.Dot(d,right)<0 ? 0 : 1;
                    Reach(c,pos+Vector3.up*4.8f+d*4.5f,.85f*w);target.ClawWrist[c]=14*w;target.Lean+=d*6*w;target.Rise+=.25f*w;target.Glow=1+.6f*w;
                    break;
                }
                case KaraxAct.Devour:
                {
                    // Reaches up to the planet and gulps its light.
                    Vector3 planet=Arena!=null ? Arena.PlanetPosition(k.A) : pos+Vector3.up*9,d=(planet-pos).normalized;float gulp=Mathf.Max(0,Mathf.Sin(t*4.2f));gulp*=gulp;
                    target.Lean=Flat(d)*(8+6*gulp)*g;target.Rise=(.5f-.35f*gulp)*g;target.Look=planet;target.Glow=1+(.6f+1.2f*gulp)*g;target.EyeRetract=.3f*gulp;
                    Vector3 o=Vector3.Cross(Vector3.up,Flat(d).normalized);
                    for(int i=0;i<2;i++) Reach(i,pos+d*(6-1.2f*gulp)+o*(i==0 ? -1.7f : 1.7f),.75f*g);
                    break;
                }
            }
        }

        // ------------------------------------------------------------------ the window
        void PoseWindow(in KaraxState s,double now)
        {
            Vector3 pos=transform.position,fwd=transform.forward,right=transform.right;float t=Time.time;
            Vector3 d=Flat(s.DashTo-s.DashFrom);d=d.sqrMagnitude>.01f ? d.normalized : fwd;
            float since=(float)(now-s.ModeAt);
            switch(s.Mode)
            {
                case KaraxMode.Rally:
                {
                    // Every planet burns: he rears to his full height and roars at the sky.
                    float crouch=Ease(since/.3f)*(1-Ease((since-.3f)/.25f)),k=Ease((since-.28f)/.4f)*(1-Ease((since-1.45f)/.25f));
                    target.Drop=.8f*crouch;target.Rise=1.15f*k;target.Lean=-fwd*21*k+fwd*6*crouch;quick=.5f;
                    Both(38*k-8*crouch,(34+8*Mathf.Sin(t*23))*k,42*k);target.Glow=1.2f+1.9f*k;target.Tremble=1.8f*k;target.ShellOpen=.16f*k*(1+Mathf.Sin(t*31));
                    target.Look=pos+Vector3.up*30+fwd*8;Paw(1.25f*k,.5f*k,10);
                    break;
                }
                case KaraxMode.Swing:
                {
                    // Turns on the hero, sinks back on his hind legs like a drawn bow, the claws far behind.
                    float length=KaraxArena.SwingLength(s),k=Gather(since/(length-.1f)),hold=Mathf.Clamp01(since/length*4-3);
                    target.Lean=-d*16*k;target.Drop=.6f*k;target.Glow=1.2f+1*k;target.Tremble=1.6f*hold;target.Look=s.DashTo+Vector3.up;
                    Both(16*k,40*k,48*k);Brace(.5f*k,d*.4f*k);quick=s.Chained ? .7f : .2f;
                    for(int i=0;i<10;i++) if(rig.Frontness(i)>.5f) raise[i]=Vector3.up*.25f*Mathf.Max(0,Mathf.Sin(t*15+i*3))*k;
                    break;
                }
                case KaraxMode.Dash:
                    quick=1;
                    if(now<s.DashAt+KaraxArena.DashTime)
                    {
                        // A ram: low, the claws driven forward.
                        float k=KaraxArena.DashProgress(s,now);
                        target.Lean=d*Mathf.Lerp(24,14,k);target.Drop=.3f;target.Glow=2.1f;target.ClawWrist[0]=target.ClawWrist[1]=-16;
                        for(int i=0;i<2;i++) Reach(i,pos+d*7.2f+right*(i==0 ? -1.7f : 1.7f)+Vector3.up*1.3f,.95f);
                    }
                    else if(s.Chain+1<s.Dashes)
                    {
                        // Not the last one: he swings around on a dug-in claw.
                        target.Lean=-d*12;target.Drop=.35f;target.Twist=20;Reach(1,Ground(pos+d*4.6f+right*2),1);target.ClawLift[0]=24;target.ClawSpread[0]=34;Brace(.6f,Vector3.zero);
                    }
                    else
                    {
                        // Brakes against his claws, the weight runs on, the front legs give way.
                        float b=Mathf.Clamp01((float)(now-s.DashAt-KaraxArena.DashTime)/KaraxArena.BrakeTime),give=Ease((b-.35f)/.65f);
                        target.Lean=d*Mathf.Lerp(-9,20,give);target.Drop=Mathf.Lerp(.35f,1.1f,give);target.Glow=2;target.Tremble=2.5f*(1-b);target.ShellOpen=.35f*give;
                        for(int i=0;i<2;i++) { Reach(i,Ground(pos+d*5+right*(i==0 ? -2.4f : 2.4f)),1);target.ClawWrist[i]=-26; }
                        Brace(.7f,d*.4f*(1-give));
                    }
                    break;
                case KaraxMode.Exposed:
                {
                    // Down on his front legs, the shell burst open; he pants, once he tries to rise and falls back.
                    float all=(float)(s.ExposedUntil-s.ModeAt),left=(float)(s.ExposedUntil-now),tryUp=Mathf.Sin(Mathf.Clamp01((since/all-.42f)/.2f)*Mathf.PI),breath=Mathf.Sin(t*5);
                    float close=Ease(left/.45f);
                    target.ShellOpen=Ease(since/.18f)*close*(1+.07f*breath);target.Lean=fwd*(19-9*tryUp)+right*2*Mathf.Sin(t*1.9f);target.Drop=1.12f-.55f*tryUp+.07f*breath;
                    target.Tremble=.5f+1.6f*tryUp+(left<1.1f ? 1.6f : 0);target.Glow=1.9f+.4f*breath;target.EyeDroop=34-16*tryUp;
                    for(int i=0;i<2;i++) { Reach(i,Ground(pos+fwd*(4.9f-.5f*tryUp)+right*(i==0 ? -1 : 1)*(2.7f+.3f*Mathf.Sin(t*1.3f+i))),.9f);target.ClawWrist[i]=-18; }
                    Brace(.8f,fwd*.35f);if(since<.2f) quick=1;
                    break;
                }
                case KaraxMode.Recover:
                {
                    // Heaves himself up and shakes the dust off.
                    float k=since/KaraxArena.RecoverTime,shake=Mathf.Sin(Mathf.Clamp01((k-.25f)/.6f)*Mathf.PI);
                    target.Lean=fwd*13*(1-Ease(k*2.5f));target.Drop=.7f*(1-Ease(k*2.5f));target.Twist=13*shake*Mathf.Sin(t*27);target.Glow=1.4f;target.Rise=.3f*shake;
                    Both(10*shake,24*shake*Mathf.Sin(t*27+1),12*shake);quick=.6f;
                    break;
                }
                case KaraxMode.Closing:
                {
                    float slam=Mathf.Sin(Mathf.Clamp01(since/.5f)*Mathf.PI);
                    target.Glow=1.2f;target.Drop=.5f*slam;target.Tremble=2*slam;Both(8*slam,0,-14*slam);
                    break;
                }
            }
        }

        // ------------------------------------------------------------------ springs and feet
        void Follow(float dt)
        {
            float q=quick;
            pose.Lean=lean.To(target.Lean,Mathf.Lerp(9,20,q),.62f,dt);
            pose.Twist=twist.To(target.Twist,Mathf.Lerp(9,21,q),.55f,dt);
            pose.Drop=-height.To(target.Rise-target.Drop,Mathf.Lerp(10,23,q),.6f,dt);pose.Rise=0;
            pose.ShellOpen=Mathf.Max(0,shell.To(target.ShellOpen,21,.45f,dt));
            pose.EyeDroop=droop.To(target.EyeDroop,10,.3f,dt);pose.EyeRetract=Mathf.Clamp01(retract.To(target.EyeRetract,16,.7f,dt));
            pose.Glow=Mathf.Max(0,glow.To(target.Glow,14,1,dt));pose.Tremble=Mathf.Lerp(pose.Tremble,target.Tremble,1-Mathf.Exp(-12*dt));
            if(look.X==Vector3.zero) look.X=target.Look;
            pose.Look=look.To(target.Look,8,.7f,dt);
            for(int i=0;i<2;i++)
            {
                // The shoulder leads, the hand comes after.
                pose.ClawLift[i]=lift[i].To(target.ClawLift[i],Mathf.Lerp(11,25,q),.55f,dt);
                pose.ClawSpread[i]=spread[i].To(target.ClawSpread[i],Mathf.Lerp(10,23,q),.55f,dt);
                pose.ClawWrist[i]=wrist[i].To(target.ClawWrist[i],Mathf.Lerp(9,20,q),.38f,dt);
                pose.ClawAimWeight[i]=Mathf.Clamp01(reach[i].To(target.ClawAimWeight[i],Mathf.Lerp(12,30,q),.85f,dt));
                if(target.ClawAimWeight[i]<=.001f) { aimed[i]=pose.ClawAimWeight[i]>.05f && aimed[i];continue; }
                if(!aimed[i]) { aim[i].X=rig.ClawTip(i);aim[i].V=Vector3.zero;aimed[i]=true; }
                pose.ClawAim[i]=aim[i].To(target.ClawAim[i],Mathf.Lerp(13,32,q),.68f,dt);
            }
            for(int i=0;i<10;i++) raised[i]=Vector3.Lerp(raised[i],raise[i],1-Mathf.Exp(-Mathf.Lerp(11,26,q)*dt));
        }

        // Ten feet planted on the floor (CrabGait); quicker, shorter steps in the dash; a dust puff on landing.
        void Walk(in KaraxState s,double now,float dt)
        {
            gait??=new CrabGait(10){Landed=(i,at)=>{ if(Arena!=null && velocity.sqrMagnitude>.5f && i%2==0) Arena.Dust(at,3,.6f); }};
            bool dashing=s.Mode==KaraxMode.Dash && now<s.DashAt+KaraxArena.DashTime;
            float busy=Mathf.Clamp01(velocity.magnitude/4+Mathf.Abs(turning)/90);
            bool braced=stance[0].sqrMagnitude>.01f;
            gait.Threshold=dashing ? .5f : braced ? .42f : Mathf.Lerp(1,.62f,busy);
            gait.Duration=dashing ? .11f : Mathf.Lerp(braced ? .2f : .28f,.17f,busy);gait.Lift=dashing ? .35f : Mathf.Lerp(.55f,.8f,busy);gait.MaxStepping=dashing ? 6 : 4;
            gait.Lead=dashing ? .08f : .2f;
            var model=rig.Model;float spin=turning*Mathf.Deg2Rad*gait.Lead;Vector3 pos=transform.position;
            gait.Tick(i=>
            {
                Vector3 p=model.TransformPoint(rig.RestFootLocal(i)),r=p-pos;
                return p+stance[i]+new Vector3(r.z,0,-r.x)*spin;
            },velocity,dt);
            for(int i=0;i<10;i++) pose.Feet[i]=gait.Feet[i]+raised[i];
        }
    }
}
