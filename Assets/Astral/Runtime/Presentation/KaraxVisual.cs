using Astral.Core;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Astral
{
    // Short lines about Karax's fight for the HUD (what just happened, for the local hero first).
    internal static class KaraxFeed
    {
        public static string Line;public static float At=-100;public static Color Color=Color.white;
        public static void Post(string line,Color color) { Line=line;At=Time.unscaledTime;Color=color; }
    }

    // Draws Karax from the replicated fight state on every client: the pose of the authored rig (KaraxRig) with a
    // sideways crab gait on ten planted feet, the core's light, his reactions, the arena (KaraxArenaVisual: planets,
    // projections, the melody, waves, the dash strip, beams, particles) and his death. Nothing here decides the fight.
    public sealed class KaraxVisual : MonoBehaviour
    {
        static readonly Color Violet=new Color(.72f,.5f,1f),Core=new Color(.62f,.42f,1f),Hot=new Color(1f,.86f,1f);

        AstralEnemy enemy;
        KaraxRig rig;
        readonly KaraxPose pose=new KaraxPose(),target=new KaraxPose();
        internal KaraxArenaVisual Arena;
        AudioSource voice,melody;
        Light coreLight;
        Transform[] flankGlow;
        Material flankMaterial;
        Vector3 lastPosition,velocity;bool hasLast;
        // Heard events.
        double heardWave=-1,heardSnap=-1,heardDash=-1,heardExposed=-1;
        float lastHealth=-1,hitFlash;
        // Death.
        bool dying,retired;float deathTime;Vector3 deathBlow;KaraxDeath death;

        public void Bind(AstralEnemy owner)
        {
            enemy=owner;
            if(rig==null) rig=KaraxRig.Create(owner.transform);
            if(!voice) voice=Source("Karax voice",.75f,14,90);
            if(!melody) melody=Source("Karax melody",.25f,30,140);
            if(!coreLight)
            {
                var go=new GameObject("Karax core light");go.transform.SetParent(transform,false);
                coreLight=go.AddComponent<Light>();coreLight.type=LightType.Point;coreLight.color=Core;coreLight.range=9;coreLight.intensity=1.2f;coreLight.shadows=LightShadows.None;
            }
            if(flankGlow==null)
            {
                flankMaterial=KaraxArenaVisual.GroundMaterial(Core,Hot,0,1.3f);flankMaterial.SetFloat("_Ring",0);
                flankGlow=new Transform[2];
                for(int i=0;i<2;i++) flankGlow[i]=KaraxArenaVisual.Quad("Karax flank glow",transform,flankMaterial).transform;
            }
            lastHealth=owner.Health.Value;
        }

        AudioSource Source(string name,float blend,float min,float max)
        {
            var go=new GameObject(name);go.transform.SetParent(transform,false);
            var a=go.AddComponent<AudioSource>();
            a.playOnAwake=false;a.spatialBlend=blend;a.rolloffMode=AudioRolloffMode.Linear;a.minDistance=min;a.maxDistance=max;a.dopplerLevel=0;
            return a;
        }

        void OnDestroy()
        {
            if(dying || retired) return;
            rig?.Destroy();rig=null;
            Arena?.Destroy();Arena=null;
            if(flankMaterial) Destroy(flankMaterial);
        }

        void LateUpdate()
        {
            if(retired) return;
            if(dying) { TickDeath();return; }
            if(!enemy || rig==null) return;
            var s=enemy.Karax.Value;
            double now=enemy.ServerNow;
            float dt=Time.deltaTime;
            if(Arena==null && s.Phase>0 && SectorWorld.Instance) Arena=new KaraxArenaVisual(this);
            Track(dt);
            Events(s,now);
            Clear(target);
            PoseFight(s,now);
            Smooth(dt);
            Gait(s,now,dt);
            rig.Apply(pose);
            Lights(s,now);
            Arena?.Draw(enemy,s,now,dt,melody);
            hitFlash=Mathf.MoveTowards(hitFlash,0,dt*3);
        }

        void Track(float dt)
        {
            Vector3 p=transform.position;
            if(!hasLast) { lastPosition=p;hasLast=true; }
            Vector3 v=(p-lastPosition)/Mathf.Max(1e-4f,dt);v.y=0;
            if(v.magnitude>40) v=Vector3.zero;
            velocity=Vector3.Lerp(velocity,v,1-Mathf.Exp(-8*dt));
            lastPosition=p;
        }

        // ------------------------------------------------------------------ reactions
        void Events(in KaraxState s,double now)
        {
            if(lastHealth>=0 && enemy.Health.Value<lastHealth-.01f)
            {
                hitFlash=1;
                var hero=AstralPlayer.Local;
                int side=hero && Vector3.Dot(hero.transform.position-transform.position,transform.right)<0 ? 0 : 1;
                flinch=1;flinchDir=-transform.right*(side==0 ? -1 : 1);
                if(s.Mode==KaraxMode.Exposed && Arena!=null) Arena.Sparks(rig.Flank(side),Hot,10);
            }
            lastHealth=enemy.Health.Value;
            if(s.WaveAt>0 && now>=s.WaveAt && heardWave!=s.WaveAt)
            {
                heardWave=s.WaveAt;
                Play(voice,KaraxAudio.Slam,1,1.1f);
                Arena?.Dust(rig.ClawTip(1),40,3);
                Shake(.14f,.45f,s.WaveFrom,24);
            }
            if(s.SnapAt>0 && now>=s.SnapAt && heardSnap!=s.SnapAt)
            {
                heardSnap=s.SnapAt;
                Play(voice,KaraxAudio.Slam,1.5f,.6f);
                Arena?.Dust(s.SnapPoint,16,1.5f);
            }
            if(s.Mode==KaraxMode.Dash && heardDash!=s.DashAt) { heardDash=s.DashAt;Play(voice,KaraxAudio.Roar,1.25f,.8f); }
            if(s.Mode==KaraxMode.Exposed && heardExposed!=s.ModeAt)
            {
                heardExposed=s.ModeAt;
                Play(voice,KaraxAudio.Slam,.8f,1);
                Arena?.Dust(transform.position+transform.forward*4.5f,50,3.5f);
                Arena?.Sparks(rig.Flank(0),Hot,24);Arena?.Sparks(rig.Flank(1),Hot,24);
                Shake(.16f,.5f,transform.position,26);
            }
        }

        internal void OnEvent(KaraxEvent kind,byte a,byte b,Vector3 point,ulong hero)
        {
            var local=AstralPlayer.Local;
            bool mine=local && local.NetworkObjectId==hero;
            var rune=(KaraxRune)Mathf.Clamp(a,0,3);
            switch(kind)
            {
                case KaraxEvent.Pickup:
                    PlayAt(KaraxAudio.Pickup(b),point,mine ? .9f : .45f,1);
                    Arena?.Sparks(point+Vector3.up*.5f,KaraxArena.RuneColors[(int)rune],8);
                    break;
                case KaraxEvent.Activator:
                    PlayAt(KaraxAudio.Activator,point,mine ? 1 : .5f,1);
                    Arena?.Sparks(point+Vector3.up*1.2f,KaraxArena.RuneColors[(int)rune],26);
                    if(mine) KaraxFeed.Post("Активатор "+KaraxArena.RuneNames[(int)rune]+" собран · неси его в проекцию нужной планеты",KaraxArena.RuneColors[(int)rune]);
                    break;
                case KaraxEvent.Lit:
                    melody.PlayOneShot(KaraxAudio.Chord(a),1);KaraxMusic.Duck=1;
                    Arena?.LitFlash(a);
                    KaraxFeed.Post(KaraxArena.PlanetNames[a]+" отвечает · "+KaraxRules.NoteNames[a]+" · "+b+"/"+enemy.Karax.Value.Count,KaraxArena.PlanetColors[a]);
                    break;
                case KaraxEvent.Wrong:
                    PlayAt(KaraxAudio.Error,point,1,1);
                    Arena?.Wrong(a);
                    if(mine) KaraxFeed.Post(b==(byte)KaraxDeposit.WrongRune ? "Руна не та · нужен другой активатор" : "Не та планета · слушай порядок мелодии",new Color(1,.45f,.4f));
                    break;
                case KaraxEvent.Scatter:
                    PlayAt(KaraxAudio.Scatter,point,mine ? .9f : .5f,1);
                    Arena?.Sparks(point,KaraxArena.RuneColors[(int)rune],30);
                    break;
                case KaraxEvent.Pulse:
                    melody.PlayOneShot(KaraxAudio.Pulse,1);
                    Arena?.PulseFlash(a);
                    KaraxFeed.Post(KaraxArena.PlanetNames[a]+" даёт импульс · ядро откроется дольше",KaraxArena.PlanetColors[a]);
                    break;
                case KaraxEvent.Phase:
                    Play(voice,KaraxAudio.Roar,.9f,1);
                    KaraxFeed.Post("Панцирь закрылся · новая мелодия: "+KaraxRules.PlanetsIn(a)+" планет",Violet);
                    break;
                case KaraxEvent.Retry:
                    Play(voice,KaraxAudio.Roar,1.1f,.7f);
                    KaraxFeed.Post("Панцирь закрылся · повторите ту же мелодию",Violet);
                    break;
                case KaraxEvent.Window:
                    Play(voice,KaraxAudio.Roar,.8f,1);
                    KaraxFeed.Post("Все планеты горят · уклонись от рывка и бей ядро с боков",Hot);
                    break;
                case KaraxEvent.Reveal:
                    KaraxFeed.Post("Планеты поют мелодию · запомни порядок",new Color(.8f,.9f,1));
                    break;
            }
        }

        void Play(AudioSource source,AudioClip clip,float pitch,float gain) { if(!source || !clip) return;source.pitch=pitch;source.PlayOneShot(clip,gain); }
        void PlayAt(AudioClip clip,Vector3 at,float gain,float pitch)
        {
            if(!clip) return;
            var go=new GameObject("Karax sound");go.transform.position=at;
            var a=go.AddComponent<AudioSource>();a.spatialBlend=.7f;a.minDistance=6;a.maxDistance=60;a.rolloffMode=AudioRolloffMode.Linear;a.dopplerLevel=0;
            a.pitch=pitch;a.PlayOneShot(clip,gain);Destroy(go,clip.length+.2f);
        }
        void Shake(float strength,float time,Vector3 from,float range)
        {
            var local=AstralPlayer.Local;var view=Camera.main ? Camera.main.GetComponent<OrbitCamera>() : null;
            if(local && view && view.Target==local.transform && Vector3.Distance(local.transform.position,from)<range) view.Shake(strength,time,local.transform.position-from);
        }

        // ------------------------------------------------------------------ pose
        static void Clear(KaraxPose p)
        {
            p.Lean=Vector3.zero;p.Drop=p.Rise=p.ShellOpen=p.Tremble=p.EyeDroop=p.EyeRetract=0;p.Glow=1;
            for(int i=0;i<2;i++) { p.ClawLift[i]=0;p.ClawWrist[i]=0;p.ClawSpread[i]=0;p.ClawAimWeight[i]=0; }
        }
        static float Ease(float x) { x=Mathf.Clamp01(x);return x*x*(3-2*x); }
        static float Snap(float x) { x=Mathf.Clamp01(x);return 1-(1-x)*(1-x)*(1-x); }
        static Vector3 Flat(Vector3 v) { v.y=0;return v; }
        static Vector3 Ground(Vector3 p) => SectorWorld.Instance ? SectorWorld.Instance.SurfacePoint(p) : p;

        // Per-leg offsets on top of the gait (front legs raised in his roar, splayed when he sinks open).
        readonly Vector3[] footOffset=new Vector3[10],footOffsetTarget=new Vector3[10];
        float flinch;Vector3 flinchDir;double nextFidget;int fidgetSide;float fidget,clack;

        void PoseFight(in KaraxState s,double now)
        {
            Vector3 fwd=transform.forward,right=transform.right;
            var local=AstralPlayer.Local;
            float t=Time.time;
            for(int i=0;i<10;i++) footOffsetTarget[i]=Vector3.zero;
            target.Look=local ? local.transform.position+Vector3.up*1.4f : transform.position+fwd*10;
            // Walking sideways: he leans into the step and rolls with it; at rest he breathes.
            Vector3 v=Flat(velocity);float speed=v.magnitude;
            target.Lean=Vector3.ClampMagnitude(v*1.4f,7)+right*Mathf.Sin(t*5.2f)*Mathf.Clamp01(speed/2)*2.2f;
            target.Rise=.07f*Mathf.Sin(t*1.7f)+.05f*Mathf.Clamp01(speed/2)*Mathf.Abs(Mathf.Sin(t*5.2f));
            // Idle claws: now and then one claw lifts a little and clacks its hand.
            if(now>=nextFidget) { nextFidget=now+2.5+((int)(now*7)%5)*.6;fidgetSide=1-fidgetSide;fidget=1; }
            fidget=Mathf.MoveTowards(fidget,0,Time.deltaTime*.9f);
            float f=Mathf.Sin(fidget*Mathf.PI);
            target.ClawLift[fidgetSide]+=6*f;target.ClawWrist[fidgetSide]+=16*Mathf.Max(0,Mathf.Sin(fidget*Mathf.PI*3))*f;
            target.ClawSpread[0]=target.ClawSpread[1]=4*Mathf.Sin(t*.9f);
            Vector3 dashDir=Flat(s.DashTo-s.DashFrom);dashDir=dashDir.sqrMagnitude>.01f ? dashDir.normalized : fwd;
            switch(s.Mode)
            {
                case KaraxMode.Gather:
                {
                    if(s.WaveAt>0 && now<s.WaveAt+.6)
                    {
                        if(now<s.WaveAt)
                        {
                            // The claw goes up and back, the hand cocked open; he rears.
                            float k=Ease(1-(float)(s.WaveAt-now)/KaraxArena.WaveWindup);
                            target.ClawLift[1]=Mathf.Lerp(4,24,k);target.ClawWrist[1]=Mathf.Lerp(0,32,k);target.ClawSpread[1]=16*k;
                            target.Lean=-fwd*8*k+right*3*k;target.Rise=.4f*k;target.Glow=1+.8f*k;
                            target.ClawLift[0]=6+8*k;
                            for(int i=0;i<10;i++) if(rig.Frontness(i)>.3f) footOffsetTarget[i]=Vector3.up*.25f*k*rig.Frontness(i);
                        }
                        else
                        {
                            // Slam: the hand drives into the floor ahead, the body follows down, then recovers.
                            float after=(float)(now-s.WaveAt)/.6f;
                            float hit=Snap(after*3);
                            target.ClawAim[1]=Ground(transform.position+s.WaveDir*5.2f);target.ClawAimWeight[1]=hit*(1-Ease((after-.5f)*2));
                            target.ClawLift[1]=-8;target.ClawWrist[1]=-15*hit;
                            target.Lean=s.WaveDir*10*(1-after);target.Drop=.35f*(1-after);
                        }
                    }
                    if(s.SnapAt>0 && now>=s.SnapFrom && now<s.SnapAt+.5)
                    {
                        if(now<s.SnapAt)
                        {
                            // Cocks the claw back, hand open.
                            float k=Ease((float)(now-s.SnapFrom)/KaraxArena.SnapWindup);
                            target.ClawLift[0]=Mathf.Lerp(0,18,k);target.ClawWrist[0]=30*k;target.ClawSpread[0]=-16*k;
                            target.Lean=-Flat(s.SnapPoint-transform.position).normalized*4*k;
                        }
                        else
                        {
                            float after=(float)(now-s.SnapAt)/.5f;
                            target.ClawAim[0]=s.SnapPoint+Vector3.up*.3f;target.ClawAimWeight[0]=Snap(after*4)*(1-Ease((after-.4f)*1.7f));
                            target.ClawWrist[0]=-20*(1-after);
                            target.Lean=Flat(s.SnapPoint-transform.position).normalized*6*(1-after);
                        }
                    }
                    break;
                }
                case KaraxMode.Rally:
                {
                    // Rears onto his back legs with the claws thrown wide and the front legs pawing the air.
                    float k=Ease((float)(now-s.ModeAt)/.8f);
                    target.Rise=.8f*k;target.Lean=-fwd*12*k;
                    target.ClawLift[0]=target.ClawLift[1]=20*k;target.ClawWrist[0]=target.ClawWrist[1]=28*k;
                    target.ClawSpread[0]=target.ClawSpread[1]=34*k;
                    target.Glow=2+1.5f*Mathf.Sin((float)now*9);target.Tremble=1.2f*k;target.Look=transform.position+Vector3.up*30+fwd*10;
                    for(int i=0;i<10;i++)
                    {
                        float front=rig.Frontness(i);
                        if(front>.2f) footOffsetTarget[i]=(Vector3.up*(.8f+.4f*Mathf.Sin(t*9+i))+fwd*.4f)*front*k;
                    }
                    break;
                }
                case KaraxMode.Swing:
                {
                    // Turns on the hero, claws up and open, hunkered on wide-planted feet.
                    float k=Ease((float)(now-s.ModeAt)/KaraxArena.SwingLength(s.Phase));
                    target.ClawLift[0]=target.ClawLift[1]=Mathf.Lerp(4,22,k);target.ClawWrist[0]=target.ClawWrist[1]=30*k;
                    target.ClawSpread[0]=target.ClawSpread[1]=26*k;
                    target.Lean=-dashDir*8*k;target.Drop=.25f*k;target.Glow=1.4f+.8f*k;
                    target.Tremble=k>.85f ? 1.2f : 0;
                    for(int i=0;i<10;i++) footOffsetTarget[i]=Flat(rig.Model.TransformDirection(rig.RestFootLocal(i))).normalized*.5f*k;
                    break;
                }
                case KaraxMode.Dash:
                {
                    if(now<s.DashAt+KaraxArena.DashTime)
                    {
                        // Low and fast, claws held forward like a ram.
                        target.Lean=dashDir*14;target.Drop=.2f;target.Glow=1.8f;
                        target.ClawLift[0]=target.ClawLift[1]=-6;target.ClawWrist[0]=target.ClawWrist[1]=-10;
                        target.ClawAim[0]=transform.position+dashDir*7-right*2.5f+Vector3.up*1.2f;target.ClawAim[1]=transform.position+dashDir*7+right*2.5f+Vector3.up*1.2f;
                        target.ClawAimWeight[0]=target.ClawAimWeight[1]=.6f;
                    }
                    else
                    {
                        // Brakes on a claw dug into the floor and sinks onto his front legs.
                        float b=Ease((float)(now-s.DashAt-KaraxArena.DashTime)/KaraxArena.BrakeTime);
                        target.ClawAim[1]=Ground(transform.position+dashDir*5);target.ClawAimWeight[1]=1;
                        target.ClawAim[0]=Ground(transform.position+dashDir*4.5f-right*2);target.ClawAimWeight[0]=.7f*b;
                        target.ClawWrist[1]=-25;
                        target.Lean=dashDir*Mathf.Lerp(14,16,b);target.Drop=.85f*b;target.Glow=1.8f;target.Tremble=2*(1-b);
                        for(int i=0;i<10;i++) if(rig.Frontness(i)>0) footOffsetTarget[i]=dashDir*.6f*b*rig.Frontness(i);
                    }
                    break;
                }
                case KaraxMode.Exposed:
                {
                    // Sunk on splayed front legs, the shell open low on both sides; he pants and trembles.
                    float k=Ease((float)(now-s.ModeAt)/.45f);
                    float left=(float)(s.ExposedUntil-now);
                    target.ShellOpen=k*(left<.4f ? Mathf.Clamp01(left/.4f) : 1);
                    target.Lean=fwd*14;target.Drop=.9f+.08f*Mathf.Sin(t*6);target.Tremble=.7f+(left<1.2f ? 1.4f : 0);
                    target.Rise=0;
                    target.Glow=2.4f+.6f*Mathf.Sin((float)now*6);target.EyeDroop=28;
                    target.ClawAim[0]=Ground(transform.position+fwd*4.6f-right*2.2f);target.ClawAimWeight[0]=.85f;
                    target.ClawAim[1]=Ground(transform.position+fwd*4.6f+right*2.2f);target.ClawAimWeight[1]=.85f;
                    target.ClawWrist[0]=target.ClawWrist[1]=-20;
                    for(int i=0;i<10;i++)
                    {
                        Vector3 outward=Flat(rig.Model.TransformDirection(rig.RestFootLocal(i))).normalized;
                        footOffsetTarget[i]=outward*(.7f+.3f*Mathf.Max(0,rig.Frontness(i)))*k;
                    }
                    break;
                }
                case KaraxMode.Recover:
                {
                    float k=Ease((float)(now-s.ModeAt)/KaraxArena.RecoverTime);
                    target.Lean=fwd*14*(1-k);target.Drop=.9f*(1-k);target.Glow=1.6f;
                    target.ClawLift[0]=target.ClawLift[1]=6+10*Mathf.Sin(k*Mathf.PI);
                    break;
                }
                case KaraxMode.Closing:
                    target.Glow=1.2f;
                    break;
            }
            // Hit: a jerk away from the blow, the eyes pull in, the cracks flare.
            if(flinch>0)
            {
                target.Lean+=flinchDir*9*flinch;target.EyeRetract=Mathf.Max(target.EyeRetract,flinch);target.Tremble+=2*flinch;
            }
            target.Glow+=hitFlash*2.2f;
        }

        void Smooth(float dt)
        {
            float k=1-Mathf.Exp(-9*dt),fast=1-Mathf.Exp(-16*dt);
            pose.Lean=Vector3.Lerp(pose.Lean,target.Lean,k);
            pose.Drop=Mathf.Lerp(pose.Drop,target.Drop,k);pose.Rise=Mathf.Lerp(pose.Rise,target.Rise,k);
            pose.ShellOpen=Mathf.Lerp(pose.ShellOpen,target.ShellOpen,fast);
            pose.Tremble=Mathf.Lerp(pose.Tremble,target.Tremble,k);
            pose.EyeDroop=Mathf.Lerp(pose.EyeDroop,target.EyeDroop,k);
            pose.EyeRetract=Mathf.Lerp(pose.EyeRetract,target.EyeRetract,fast);
            pose.Glow=Mathf.Lerp(pose.Glow,target.Glow,fast);
            pose.Look=Vector3.Lerp(pose.Look==Vector3.zero ? target.Look : pose.Look,target.Look,k);
            for(int i=0;i<2;i++)
            {
                pose.ClawLift[i]=Mathf.Lerp(pose.ClawLift[i],target.ClawLift[i],fast);
                pose.ClawWrist[i]=Mathf.Lerp(pose.ClawWrist[i],target.ClawWrist[i],fast);
                pose.ClawSpread[i]=Mathf.Lerp(pose.ClawSpread[i],target.ClawSpread[i],fast);
                pose.ClawAimWeight[i]=Mathf.Lerp(pose.ClawAimWeight[i],target.ClawAimWeight[i],fast);
                if(target.ClawAimWeight[i]>.001f) pose.ClawAim[i]=target.ClawAim[i];
            }
            for(int i=0;i<10;i++) footOffset[i]=Vector3.Lerp(footOffset[i],footOffsetTarget[i],k);
            flinch=Mathf.MoveTowards(flinch,0,dt*3.5f);
        }

        // Ten feet planted on the floor (CrabGait); quicker, shorter steps in the dash; a dust puff on landing.
        CrabGait gait;
        void Gait(in KaraxState s,double now,float dt)
        {
            if(gait==null)
            {
                gait=new CrabGait(10){Lift=.7f,Duration=.28f,Threshold=1.1f};
                gait.Landed=(i,at)=>{ if(Arena!=null && velocity.sqrMagnitude>.5f && i%2==0) Arena.Dust(at,3,.6f); };
            }
            bool dashing=s.Mode==KaraxMode.Dash && now<s.DashAt+KaraxArena.DashTime;
            float speed=velocity.magnitude;
            gait.Threshold=dashing ? .5f : Mathf.Lerp(1.1f,.7f,Mathf.Clamp01(speed/4));
            gait.Duration=dashing ? .11f : .28f;gait.Lift=dashing ? .35f : .7f;gait.MaxStepping=dashing ? 6 : 4;
            gait.Lead=dashing ? .08f : .22f;
            var model=rig.Model;
            gait.Tick(i=>model.TransformPoint(rig.RestFootLocal(i)),velocity,dt);
            for(int i=0;i<10;i++) pose.Feet[i]=gait.Feet[i]+footOffset[i];
        }

        void Lights(in KaraxState s,double now)
        {
            if(coreLight)
            {
                coreLight.transform.position=rig.Core;
                float open=pose.ShellOpen;
                coreLight.intensity=1.1f+pose.Glow*.6f+open*4.5f+hitFlash*2;
                coreLight.range=8+open*6;
            }
            if(flankGlow!=null)
            {
                var cam=Camera.main;
                for(int i=0;i<2;i++)
                {
                    float open=pose.ShellOpen;
                    flankGlow[i].gameObject.SetActive(open>.02f);
                    if(open<=.02f) continue;
                    flankGlow[i].position=rig.Flank(i);
                    if(cam) flankGlow[i].rotation=Quaternion.LookRotation(flankGlow[i].position-cam.transform.position);
                    flankGlow[i].localScale=Vector3.one*(1.3f+.35f*open+.15f*Mathf.Sin(Time.time*7+i))*open;
                }
                flankMaterial.SetFloat("_Flash",hitFlash*.8f+.15f);flankMaterial.SetFloat("_Lit",.6f);
                flankMaterial.SetFloat("_Glow",1.2f+pose.ShellOpen);
            }
        }

        // ------------------------------------------------------------------ death
        public void Die(Vector3 blow)
        {
            if(rig==null) { Destroy(this);return; }
            var go=new GameObject("Karax remains");
            if(SectorWorld.Instance && SectorWorld.Instance.EffectsRoot) go.transform.SetParent(SectorWorld.Instance.EffectsRoot,true);
            go.transform.SetPositionAndRotation(transform.position,transform.rotation);
            var remains=go.AddComponent<KaraxVisual>();
            rig.Detach(go.transform);
            remains.rig=rig;remains.Arena=Arena;remains.enemy=null;
            Arena?.Freeze();
            remains.pose.Lean=pose.Lean;remains.pose.Drop=pose.Drop;remains.pose.ShellOpen=pose.ShellOpen;remains.pose.Glow=pose.Glow;
            for(int i=0;i<10;i++) remains.pose.Feet[i]=pose.Feet[i];
            for(int i=0;i<2;i++) { remains.pose.ClawLift[i]=pose.ClawLift[i];remains.pose.ClawSpread[i]=pose.ClawSpread[i]; }
            remains.pose.Look=pose.Look;
            blow.y=0;remains.deathBlow=blow.sqrMagnitude>1e-4f ? blow.normalized : -go.transform.forward;
            remains.dying=true;
            remains.voice=remains.Source("Karax death voice",.5f,20,120);
            remains.melody=remains.Source("Karax death melody",.2f,30,160);
            remains.Play(remains.voice,KaraxAudio.Roar,.7f,1.2f);
            if(flankMaterial) Destroy(flankMaterial);
            rig=null;Arena=null;
            retired=true;   // this component goes with the despawned body; the remains play the death
            Destroy(this);
        }

        // The death, as the devourer devours himself: the cracks blaze and he convulses, the core tears out of the
        // shell and swells, the planets' light streams into it as it collapses into a black hole with a burning
        // disc, his body is pulled apart into it, and it implodes in a flash that leaves the planets dark.
        void TickDeath()
        {
            deathTime+=Time.deltaTime;
            if(rig==null || deathTime>KaraxDeath.Length) { death?.Destroy();rig?.Destroy();Arena?.Destroy();death=null;rig=null;Arena=null;Destroy(gameObject);return; }
            death??=new KaraxDeath(transform,rig);
            death.Tick(deathTime,pose,Arena,this);
        }

        internal void DeathSound(AudioClip clip,float pitch,float gain) => Play(voice,clip,pitch,gain);
        internal void DeathMelody(AudioClip clip,float gain) { if(melody && clip) melody.PlayOneShot(clip,gain); }
        internal void DeathShake(float strength,float time) => Shake(strength,time,transform.position,40);
        internal Vector3 DeathBlow => deathBlow;
    }

    // The black-hole death of Karax on his remains.
    internal sealed class KaraxDeath
    {
        public const float Convulse=2.2f,Collapse=4.4f,Implode=5.6f,Length=8.2f;
        readonly Transform root;
        readonly KaraxRig rig;
        readonly Transform hole,disc,halo;
        readonly Material holeMaterial,discMaterial,haloMaterial;
        readonly LineRenderer[] streams=new LineRenderer[8];
        readonly Material streamMaterial;
        readonly Vector3 start;
        bool imploded,noted;
        readonly bool[] sang=new bool[8];
        Vector3 holeAt;

        public KaraxDeath(Transform root,KaraxRig rig)
        {
            this.root=root;this.rig=rig;
            start=rig.Model.position;
            holeAt=rig.Core+Vector3.up*2.5f;
            var sphere=GameObject.CreatePrimitive(PrimitiveType.Sphere);sphere.name="Karax black hole";
            Object.Destroy(sphere.GetComponent<Collider>());
            sphere.transform.SetParent(root,true);hole=sphere.transform;
            holeMaterial=new Material(Resources.Load<Shader>("Karax/KaraxPlanet") ?? Shader.Find("Astral/Karax/Planet"));
            var black=new Texture2D(2,2);black.SetPixels(new[]{Color.black,Color.black,Color.black,Color.black});black.Apply();
            holeMaterial.mainTexture=black;holeMaterial.SetColor("_Tint",new Color(.75f,.45f,1));holeMaterial.SetFloat("_Glow",0);
            sphere.GetComponent<Renderer>().sharedMaterial=holeMaterial;
            hole.localScale=Vector3.zero;
            disc=KaraxArenaVisual.Quad("Karax accretion disc",root,discMaterial=KaraxArenaVisual.GroundMaterial(new Color(1,.6f,.35f),new Color(1,.9f,.7f),0,2.2f)).transform;
            halo=KaraxArenaVisual.Quad("Karax core halo",root,haloMaterial=KaraxArenaVisual.GroundMaterial(new Color(.7f,.45f,1),Color.white,0,1.5f)).transform;
            disc.localScale=halo.localScale=Vector3.zero;
            streamMaterial=KaraxArenaVisual.EnergyMaterial(Color.white,1.4f,3,false);
            for(int i=0;i<8;i++)
            {
                var l=new GameObject("Karax devoured light").AddComponent<LineRenderer>();
                l.transform.SetParent(root,false);l.useWorldSpace=true;l.sharedMaterial=streamMaterial;l.positionCount=2;
                l.startWidth=.5f;l.endWidth=.12f;l.enabled=false;
                var c=KaraxArena.PlanetColors[i];l.startColor=c;l.endColor=Color.Lerp(c,Color.white,.5f);
                streams[i]=l;
            }
        }

        public void Tick(float t,KaraxPose pose,KaraxArenaVisual arena,KaraxVisual owner)
        {
            var cam=Camera.main;
            float convulse=Mathf.Clamp01(t/Convulse);
            if(t<Collapse)
            {
                // The cracks blaze, the plates rattle open, legs buckle; it gets worse.
                float shake=3+10*convulse*convulse;
                pose.Lean=owner.DeathBlow*(2+5*convulse)+new Vector3(Mathf.PerlinNoise(t*17,1)-.5f,0,Mathf.PerlinNoise(t*19,5)-.5f)*shake;
                pose.Drop=.4f+.8f*convulse+.12f*Mathf.Sin(t*35)*convulse;
                pose.ShellOpen=.4f+.6f*convulse*(.7f+.3f*Mathf.Sin(t*23));
                pose.Tremble=2+5*convulse;
                pose.Glow=(2+7*convulse)*(Mathf.PerlinNoise(t*21,2)>.4f ? 1 : .4f);
                for(int i=0;i<2;i++) { pose.ClawLift[i]=18+18*Mathf.Sin(t*(9+i*2));pose.ClawWrist[i]=35*Mathf.Sin(t*(13+i*3));pose.ClawSpread[i]=25*Mathf.Sin(t*7+i);pose.ClawAimWeight[i]=0; }
                for(int i=0;i<10;i++) pose.Feet[i]=Vector3.Lerp(pose.Feet[i],root.position,Time.deltaTime*.15f*convulse)+Vector3.up*(Mathf.Max(0,Mathf.Sin(t*14+i))*.15f*convulse);
                pose.EyeDroop=40*convulse;
                // The body is pulled into the hole once it forms.
                float pull=Mathf.Clamp01((t-Convulse)/(Collapse-Convulse));
                if(pull>0)
                {
                    rig.Model.position=Vector3.Lerp(start,holeAt-Vector3.up*KaraxArena.BodyHeight,pull*pull);
                    rig.Model.localScale=Vector3.one*Mathf.Lerp(1,.02f,pull*pull);
                    rig.Model.rotation=Quaternion.AngleAxis(pull*pull*540,Vector3.up)*rig.Model.rotation;
                }
                rig.Apply(pose);
                if(arena!=null && Random.value<.5f) arena.Sparks(rig.Core+Random.insideUnitSphere*2.5f,new Color(.8f,.6f,1),3);
            }
            else if(rig.Model.gameObject.activeSelf) rig.Model.gameObject.SetActive(false);
            // The hole: grows out of the core, swallows, then implodes.
            float grow=Mathf.Clamp01((t-Convulse*.6f)/1.4f);
            float size=t<Implode ? Mathf.Lerp(0,2.6f,grow*grow)+.15f*Mathf.Sin(t*13)*grow : Mathf.Max(0,2.6f*(1-(t-Implode)/.25f));
            hole.position=holeAt;hole.localScale=Vector3.one*size;
            holeMaterial.SetVector("_Sun",holeAt+Vector3.up*50);
            holeMaterial.SetFloat("_Glow",Mathf.Clamp01(grow)*.4f);
            if(cam)
            {
                disc.position=holeAt;disc.rotation=Quaternion.LookRotation(Vector3.up)*Quaternion.AngleAxis(t*220,Vector3.forward);
                Vector3 tilt=Vector3.Lerp(Vector3.up,(cam.transform.position-holeAt).normalized,.35f);
                disc.rotation=Quaternion.LookRotation(tilt)*Quaternion.AngleAxis(t*260,Vector3.forward);
                halo.position=holeAt;halo.rotation=Quaternion.LookRotation(holeAt-cam.transform.position);
            }
            disc.localScale=Vector3.one*size*2.8f*(t<Implode ? 1 : 0);
            halo.localScale=Vector3.one*(t<Implode ? size*2.2f+1.5f*grow : Mathf.Lerp(16,0,(t-Implode)/1.2f));
            haloMaterial.SetFloat("_Flash",t<Implode ? .3f*grow : Mathf.Clamp01(1-(t-Implode)/1.2f)*3);
            discMaterial.SetFloat("_Spin",t*3);
            // The planets' light streams into it; each planet sings its note once, then goes dark.
            for(int i=0;i<8;i++)
            {
                var l=streams[i];
                bool on=arena!=null && t>Convulse && t<Implode;
                l.enabled=on;
                if(!on) continue;
                Vector3 from=arena.PlanetPosition(i);
                float k=Mathf.Clamp01((t-Convulse-i*.18f)/.8f);
                l.SetPosition(0,from);l.SetPosition(1,Vector3.Lerp(from,holeAt,k));
                l.widthMultiplier=(.4f+.6f*Mathf.Sin(t*9+i))*(1-Mathf.Clamp01((t-Collapse)/(Implode-Collapse))*.5f);
                if(k>0 && !sang[i]) { sang[i]=true;owner.DeathMelody(KaraxAudio.Note(i),.55f); }
            }
            arena?.Fade(t<Convulse ? 1 : t<Implode ? 1-.75f*Mathf.Clamp01((t-Convulse)/(Implode-Convulse)) : Mathf.Max(0,.25f*(1-(t-Implode)/1.5f)));
            if(!noted && t>Convulse) { noted=true;owner.DeathSound(KaraxAudio.Pulse,.5f,1.2f); }
            if(!imploded && t>=Implode)
            {
                imploded=true;
                owner.DeathSound(KaraxAudio.Slam,.45f,1.3f);owner.DeathSound(KaraxAudio.Roar,.5f,.8f);
                AttackImpactVfx.Shock(root.position,14,new Color(.75f,.5f,1));
                arena?.Sparks(holeAt,Color.white,120);
                owner.DeathShake(.3f,1);
            }
        }

        public void Destroy()
        {
            if(hole) Object.Destroy(hole.gameObject);
            if(disc) Object.Destroy(disc.gameObject);
            if(halo) Object.Destroy(halo.gameObject);
            foreach(var l in streams) if(l) Object.Destroy(l.gameObject);
            Object.Destroy(holeMaterial);Object.Destroy(discMaterial);Object.Destroy(haloMaterial);Object.Destroy(streamMaterial);
        }
    }
}
