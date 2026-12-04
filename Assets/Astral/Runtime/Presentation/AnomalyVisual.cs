using Astral.Core;
using UnityEngine;

namespace Astral
{
    // Short lines about the anomalies' fight for the HUD (what just happened).
    internal static class AnomalyFeed
    {
        public static string Line;public static float At=-100;public static Color Color=Color.white;
        public static void Post(string line,Color color) { Line=line;At=Time.unscaledTime;Color=color; }
    }

    // One of the three anomalies on every client: its pose, light, shadow and voice, read from the Watcher's replicated
    // state, and its death. The Watcher's visual also draws the floor (AnomalyArenaVisual). Nothing here decides the fight.
    public sealed class AnomalyVisual : MonoBehaviour
    {
        static readonly Color Bone=new Color(1f,.95f,.86f),Dusk=new Color(.66f,.68f,1f),Ice=new Color(.5f,.86f,1f),Warm=new Color(1f,.78f,.5f);

        AstralEnemy enemy;
        int kind;
        AnomalyRig rig;
        AnomalyArenaVisual arena;
        readonly AnomalyVisual[] bodies=new AnomalyVisual[3];
        AudioSource voice;
        Light glow;
        CrabGait gait;
        AnomalyVoid abyss;
        TrailRenderer glyph;Material glyphMaterial;
        Vector3 lastPosition,velocity,tip;bool hasLast,hasTip;
        float lastHealth=-1,flash,yaw,turnRate;
        // Smoothed pose values.
        float bare,guard,shade,eyes=1,jaw,drop,lean,armUp,armOut,coil,sag,twist,rise=1,rim=.5f,point,sweep,armWide;
        // Death.
        bool dying;float deathTime;Vector3 deathBlow;bool fell;

        internal SkinnedMeshRenderer Skin => rig?.Skin;
        internal Vector3 Weak => rig==null ? transform.position+Vector3.up*2 : rig.Point(kind==0 ? "Flank" : kind==1 ? "Core" : "Throat");
        internal Vector3 Fingertip => rig==null ? transform.position+Vector3.up*3 : rig.Point("Finger_0_Tip");
        internal Vector3 Chest => rig==null ? transform.position+Vector3.up*2 : rig.Point(kind==2 ? "Body" : "Chest");

        public void Bind(AstralEnemy owner)
        {
            enemy=owner;
            if(rig!=null && kind!=owner.AnomalyIndex) { rig.Destroy();rig=null; }
            kind=owner.AnomalyIndex;
            rig??=AnomalyRig.Create(owner.transform,kind);
            if(!voice)
            {
                voice=new GameObject("Anomaly voice").AddComponent<AudioSource>();voice.transform.SetParent(transform,false);
                voice.playOnAwake=false;voice.spatialBlend=.7f;voice.rolloffMode=AudioRolloffMode.Linear;voice.minDistance=12;voice.maxDistance=90;voice.dopplerLevel=0;
            }
            if(!glow)
            {
                glow=new GameObject("Anomaly glow").AddComponent<Light>();glow.transform.SetParent(transform,false);
                glow.type=LightType.Point;glow.shadows=LightShadows.None;glow.range=7;glow.intensity=0;
            }
            if(kind==2) abyss??=rig==null ? null : new AnomalyVoid(rig);
            if(kind==0 && !glyph)
            {
                // The stroke his finger leaves in the air.
                glyphMaterial=AnomalyArenaVisual.Ground(12,Color.white);
                glyph=new GameObject("Anomaly glyph"){layer=2}.AddComponent<TrailRenderer>();glyph.transform.SetParent(transform,false);
                glyph.time=1.3f;glyph.minVertexDistance=.03f;glyph.sharedMaterial=glyphMaterial;glyph.emitting=false;glyph.numCapVertices=3;
                glyph.widthCurve=new AnimationCurve(new Keyframe(0,.05f),new Keyframe(.2f,.3f),new Keyframe(1,.08f));glyph.startColor=Bone;glyph.endColor=new Color(.6f,.62f,1f,0);
                glyph.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;glyph.receiveShadows=false;
            }
            if(kind==0 && gait==null)
                gait=new CrabGait(2){Lift=.75f,Duration=.36f,Threshold=.95f,Lead=.28f,MaxStepping=1,Landed=(i,p)=>{ if(hasLast && velocity.magnitude>.6f) Play(AnomalyAudio.Step,.9f+.2f*i,.35f); }};
            lastHealth=owner.Health.Value;
        }

        void OnDestroy()
        {
            if(glyphMaterial) Destroy(glyphMaterial);
            if(dying) return;
            abyss?.Destroy();abyss=null;
            rig?.Destroy();rig=null;
            arena?.Destroy();arena=null;
        }

        void LateUpdate()
        {
            float dt=Time.deltaTime;
            if(dying) { TickDeath(dt);return; }
            if(!enemy || rig==null || dt<=0) return;
            var lead=AstralEnemy.AnomalyLead;
            var s=lead ? lead.Anomaly.Value : default;
            double now=enemy.ServerNow;
            Track(dt);
            rig.Reset();
            Surface(s,now,dt);
            if(s.Phase>0)
                switch(kind)
                {
                    case 0: PoseBent(s,now,dt);break;
                    case 1: PoseWatcher(s,now,dt);break;
                    default: PoseMaw(s,now,dt);break;
                }
            Shade(s,now,dt);
            abyss?.Tick(velocity,Mathf.Max(coil,s.Mode==AnomalyMode.Charge && now>=s.RushAt || s.MawAct.Kind==AnomalyAct.Pull ? 1 : 0),AnomalyActs.Under(s.MawAct,now)>.6f ? 0 : 1,dt);
            if(kind!=1 || s.Phase==0) return;
            if(arena==null && SectorWorld.Instance) arena=new AnomalyArenaVisual();
            for(int i=0;i<3;i++)
                if(!bodies[i]) { var e=i==1 ? enemy : AstralEnemy.AnomalyOf((AnomalyKind)i);bodies[i]=e ? e.GetComponent<AnomalyVisual>() : null; }
            arena?.Draw(s,now,dt,bodies);
        }

        void Track(float dt)
        {
            Vector3 p=transform.position;
            if(!hasLast) { lastPosition=p;yaw=transform.eulerAngles.y;hasLast=true; }
            Vector3 v=(p-lastPosition)/dt;v.y=0;if(v.magnitude>45) v=Vector3.zero;
            velocity=Vector3.Lerp(velocity,v,1-Mathf.Exp(-9*dt));lastPosition=p;
            float turned=Mathf.DeltaAngle(yaw,transform.eulerAngles.y)/dt;yaw=transform.eulerAngles.y;
            turnRate=Mathf.Lerp(turnRate,Mathf.Clamp(turned,-240,240),1-Mathf.Exp(-6*dt));
            if(lastHealth>=0 && enemy.Health.Value<lastHealth-.01f) flash=1;
            lastHealth=enemy.Health.Value;flash=Mathf.MoveTowards(flash,0,dt*4.5f);
        }
        static void To(ref float v,float target,float rate,float dt) { v=Mathf.Lerp(v,target,1-Mathf.Exp(-rate*dt)); }
        static float Ease(float x) { x=Mathf.Clamp01(x);return x*x*(3-2*x); }
        static Vector3 OnFloor(Vector3 p,float lift=0) => SectorWorld.Instance ? SectorWorld.Instance.SurfacePoint(p,lift) : p;
        static Vector3 Flat(Vector3 v) { v.y=0;return v; }
        Vector3 LookAt()
        {
            AstralPlayer best=null;float d=float.MaxValue;
            foreach(var p in RunDirector.Players) if(p && p.Health.Value>0) { float k=(p.transform.position-transform.position).sqrMagnitude;if(k<d) { d=k;best=p; } }
            return best ? best.transform.position+Vector3.up*1.3f : transform.position+transform.forward*8+Vector3.up*2;
        }

        // ------------------------------------------------------------------ light and shadow on the body
        void Surface(in AnomalyState s,double now,float dt)
        {
            int open=s.Phase>0 ? AnomalyArena.Bare(s) : 0;
            To(ref bare,(open&(1<<kind))!=0 ? 1 : 0,7,dt);
            To(ref guard,s.Linked!=0 && (s.GuardMask&(1<<kind))!=0 ? 1 : 0,5,dt);
            bool covered=kind==0 && s.Phase>0 && s.Mode!=AnomalyMode.Charge && s.Mode!=AnomalyMode.Open && s.Mode!=AnomalyMode.Turn && s.Mode!=AnomalyMode.Finale && bare<.5f;
            To(ref shade,covered ? .95f : 0,s.Mode==AnomalyMode.Charge ? 9 : 2.5f,dt);
        }
        void Shade(in AnomalyState s,double now,float dt)
        {
            Vector3 weak=Weak;
            float size=kind==0 ? .95f : kind==1 ? .8f : 1.3f;
            rig.Set("_Weak",new Vector4(weak.x,weak.y,weak.z,size));
            rig.Set("_WeakAmount",bare*(kind==0 ? .5f : kind==1 ? 1.1f : .8f));rig.Set("_WeakColor",kind==2 ? new Color(1,.6f,.45f) : Warm);
            rig.Set("_Shade",new Vector4(weak.x,weak.y,weak.z,1.75f));rig.Set("_ShadeAmount",shade);
            rig.Set("_Flash",flash);rig.Set("_Guard",guard);
            rig.Set("_RimColor",kind==0 ? Bone : kind==1 ? Dusk : Ice);
            // The Watcher holds together, with a bright contour, only while it keeps the double.
            To(ref rim,kind==1 ? .3f+.75f*bare : kind==0 ? .18f+.12f*bare : .3f+.25f*bare,6,dt);
            rig.Set("_Rim",rim);rig.Set("_RimPower",kind==1 ? 3.6f : 3.2f);
            // Shut before the look, then wide open.
            bool look=kind==1 && (AnomalyActs.Looks(s.WatcherAct.Kind) || s.WatcherAct.Kind==AnomalyAct.Eclipse),opened=look && now>=s.WatcherAct.At;
            bool dark=kind==1 && s.Mode==AnomalyMode.Charge || look && !opened;
            float flare=kind==1 && s.Lines>0 ? 4.5f*Mathf.Clamp01((float)(s.LineAt-now)/AnomalyArena.LineWindup+.15f) : kind==1 && s.AimAt>0 ? .8f : 0;
            float target=dark ? 0 : opened ? 8 : kind==1 ? 1.5f+flare+(s.Mode==AnomalyMode.Mark ? 2+Mathf.Sin(Time.time*14) : 0) :
                kind==2 ? 1.3f+(s.Mode==AnomalyMode.Charge ? 2.2f : 0)+.25f*Mathf.Sin(Time.time*2.2f) : 1;
            To(ref eyes,target,dark || opened ? 30 : 12,dt);rig.Set("_Glow",eyes);
            glow.color=kind==0 ? Warm : kind==1 ? Dusk : Ice;
            glow.transform.position=weak+transform.forward*.8f;
            glow.intensity=(kind==2 ? .5f : kind==1 ? .35f : 0)+bare*.8f+flare*.4f;
        }

        // ------------------------------------------------------------------ the Bent: walks crooked, cuts with one arm
        void PoseBent(in AnomalyState s,double now,float dt)
        {
            Transform m=rig.Model;Vector3 fwd=transform.forward,right=transform.right,up=Vector3.up;float t=Time.time;
            float speed=velocity.magnitude;
            bool open=s.Mode==AnomalyMode.Open,turn=s.Mode==AnomalyMode.Turn,intro=s.Mode==AnomalyMode.Intro;
            // Entrance: unbends from behind the rail.
            float unbend=intro ? Ease((float)(now-s.ModeAt-.3)/2) : 1;
            // He draws with one finger: the arm only holds it up, the fingertip runs from one side to the other.
            bool drawing=s.Mode==AnomalyMode.Carve && s.SlamAt>0,slash=s.Slashes>0,hold=s.Hand!=0 && !open;
            // His own attacks: the open hand thrown across for every flying cut, the finger round the cage, a frenzy in the circle.
            var act=s.BentAct;bool wave=act.Kind==AnomalyAct.Wave,storm=act.Kind==AnomalyAct.Storm,cage=act.Kind==AnomalyAct.Cage,throwing=wave || storm;
            // He draws the line that cuts the floor in two, then throws his hand over each half; he drags the long hand round himself.
            bool halves=act.Kind==AnomalyAct.Halves,ruling=halves && now<act.At-.25,dial=act.Kind==AnomalyAct.Dial;
            bool windup=drawing && now<s.SlamAt || storm && now<act.At,pointing=drawing || slash || hold && !dial && !halves || cage || ruling;
            int i=Mathf.Clamp(s.Carving,0,1);
            Vector3 aimA=slash ? s.SlashA0 : s.A(i),aimB=slash ? s.SlashB0 : s.B(i);
            if(cage) { Vector3 off=Quaternion.AngleAxis(AnomalyActs.Warned(act,now)*360+90,up)*right*3;aimA=act.From+off;aimB=act.From-off; }
            if(ruling) { Vector3 off=AnomalyActs.Ahead(act.Turn+90)*9;aimA=act.From-off;aimB=act.From+off; }
            Vector3 aim=(aimA+aimB)*.5f,way=Flat(aim-transform.position);
            way=way.sqrMagnitude>.1f ? way.normalized : fwd;Vector3 across=Vector3.Cross(up,way);
            float side=Vector3.Dot(aimA-aim,across)>0 ? 1 : -1;
            float done=slash ? Ease(1-(float)(s.SlashAt-now)/.24f) : drawing ? Ease((float)(now-s.SlamAt)/AnomalyArena.CarveDraw) : ruling ? Ease(AnomalyActs.Warned(act,now)*1.3f) : .5f;
            To(ref point,pointing ? 1 : 0,8,dt);To(ref sweep,pointing ? side*(1-2*done) : 0,drawing || slash || ruling ? 26 : 5,dt);
            To(ref drop,open ? .85f : intro ? 1.6f*(1-unbend) : pointing ? .2f : 0,open ? 4 : 8,dt);
            To(ref lean,open ? slash ? 4 : 14 : intro ? 42*(1-unbend) : pointing ? 5 : turn ? -14+Mathf.Sin(t*21)*3 : speed*2.4f,open ? 4 : 9,dt);
            To(ref twist,pointing ? -14-sweep*5 : 0,7,dt);
            rig.Move("Pelvis",-up*drop+right*Mathf.Sin(t*2.1f)*.05f+up*Mathf.Abs(Mathf.Sin(t*(1.2f+speed)))*.06f*Mathf.Min(1,speed));
            rig.Turn("Pelvis",right,lean*.25f);
            rig.Turn("Spine",right,lean*.35f+Mathf.Sin(t*1.3f)*1.5f);rig.Turn("Spine",up,twist*.4f);
            rig.Turn("Back",right,lean*.3f);rig.Turn("Back",up,twist*.35f);rig.Turn("Back",fwd,Mathf.Sin(t*.9f)*2.5f);
            rig.Turn("Chest",right,lean*.1f);
            rig.Aim("Head","Face",pointing ? aim+up : LookAt(),.55f,38);
            rig.Turn("Head",fwd,Mathf.Sin(t*.7f)*7+(Mathf.PerlinNoise(t*1.7f,3)>.72f ? Mathf.Sin(t*38)*4 : 0));
            rig.Turn("Crest",right,Mathf.Sin(t*1.6f)*5-speed*2);rig.Turn("Veil",fwd,Mathf.Sin(t*1.9f+1)*6);
            float curl=Mathf.Sin(t*1.1f)*7;
            rig.Turn("Curl_Upper",fwd,curl+(turn || windup || open ? -25 : 0));rig.Turn("Curl_Lower",fwd,-curl*1.4f);rig.Turn("Curl_Hand",right,Mathf.Sin(t*2.3f)*14);
            // Feet stay where they stand.
            gait.Tick(i=>m.TransformPoint(i==0 ? new Vector3(.62f,0,.12f) : new Vector3(-.62f,0,.12f)),velocity,dt,5);
            float ankle=.43f;
            rig.Leg("R",gait.Feet[0]+up*ankle-fwd*.2f,fwd+right*.35f);rig.Leg("L",gait.Feet[1]+up*ankle-fwd*.2f,fwd-right*.35f);
            // The long arm drags behind, rises over him and sweeps the strip; the hand stays in the seam.
            Vector3 idle=OnFloor(transform.position+right*1.35f+fwd*(.9f+Mathf.Sin(t*1.2f)*.25f),.15f+.1f*Mathf.Max(0,Mathf.Sin(t*1.7f)));
            Vector3 goal=idle;float rate=5,press=.75f;
            if(pointing)
            {
                // Held out at the height of his face; the arm barely follows the finger.
                goal=transform.position+up*(4.5f+(drawing ? Mathf.Sin(done*Mathf.PI)*.3f : 0)+Mathf.Sin(t*1.7f)*.05f)+way*3.7f+across*(.25f+sweep*.6f);
                rate=drawing || slash ? 14 : 7;press=0;
            }
            else if(wave)
            {
                int k=Mathf.Clamp(Mathf.FloorToInt((float)(now-act.At+AnomalyActs.WaveStep*.75f)/AnomalyActs.WaveStep),0,2);
                float since=(float)(now-AnomalyActs.WaveAt(act,k)),cast=Ease((since+.13f)/.2f),hand=k%2==0 ? 1 : -1;
                goal=transform.position+up*(4.3f-1.5f*cast+Mathf.Sin(cast*Mathf.PI)*.7f)+fwd*(1.6f+2.9f*Mathf.Sin(cast*Mathf.PI)+.8f*cast)+right*hand*Mathf.Lerp(3.4f,-3,cast);
                rate=34;press=0;
            }
            else if(halves)
            {
                // The palm comes down on one half, then is torn across to the other.
                double flip=act.At+AnomalyActs.HalvesFlip;bool other=now>act.At+.45;float since=(float)(now-(other ? flip : act.At)),blow=Ease((since+.16f)/.2f);
                Vector3 n=AnomalyActs.Ahead(act.Turn)*(other ? -act.Side : act.Side);
                goal=transform.position+up*Mathf.Lerp(7,1.1f,blow)+n*Mathf.Lerp(1,4.8f,blow)+fwd*1.2f;rate=since>-.2f ? 34 : 9;press=blow;
            }
            else if(dial) { goal=OnFloor(transform.position+AnomalyActs.Ahead(AnomalyActs.DialYaw(act,now))*(now<act.At ? 3.6f : 5.4f),.25f);rate=now<act.At ? 8 : 30;press=.15f; }
            else if(storm)
            {
                float f=now<act.At ? 0 : t*27;
                goal=transform.position+(now<act.At ? up*7.2f+fwd*.6f : up*(3.6f+1.8f*Mathf.Sin(f*.71f))+fwd*3+right*3.4f*Mathf.Sin(f));rate=now<act.At ? 7 : 40;press=0;
            }
            else if(open) { goal=OnFloor(transform.position+fwd*2.6f+right*1.1f,.1f);rate=4; }
            else if(turn) { goal=transform.position+up*(6.5f+Mathf.Sin(t*17)*.4f)+right*2.5f;rate=5;press=0; }
            if(!hasTip || (tip-transform.position).sqrMagnitude>500) { tip=idle;hasTip=true; }
            tip=Vector3.Lerp(tip,goal,1-Mathf.Exp(-rate*dt));
            rig.StretchArm(tip,right*.8f+up*(.7f-1.3f*point)-fwd*.2f,press);
            // Fingers never rest.
            if(point<.5f && !throwing && !halves && !dial) for(int k=0;k<4;k++) rig.Curl(k,Mathf.Sin(t*2.1f+k*.9f)*7,Mathf.Sin(t*2.1f+k*.9f-.6f)*11,rig.Point("Finger_3_A")-rig.Point("Finger_0_A"));
            rig.PointFinger(point,up,sweep*34+(hold && !drawing ? Mathf.Sin(t*11)*2 : 0));
            if(glyph) { glyph.transform.position=Fingertip;glyph.emitting=drawing && now>s.SlamAt-.05 && now<s.SlamAt+AnomalyArena.CarveDraw || slash && now>s.SlashAt-.26 || throwing && now>act.At-.2 || cage && now<act.At || ruling || dial && now>=act.At || halves && !ruling; }
        }

        // ------------------------------------------------------------------ the Watcher: stands, points, sinks
        void PoseWatcher(in AnomalyState s,double now,float dt)
        {
            Vector3 fwd=transform.forward,right=transform.right,up=Vector3.up;float t=Time.time;
            float sunk=AnomalyArena.Sunk(s,now);
            rig.Model.localPosition=-up*sunk*(rig.Height+.4f);
            bool open=s.Mode==AnomalyMode.Open,hold=s.Mode==AnomalyMode.Charge,mark=s.Mode==AnomalyMode.Mark;
            bool stroke=s.Lines>0,look=s.AimAt>0;
            // Its own attacks: it gathers itself before the look and throws its arms wide; it lifts them for the copies.
            var act=s.WatcherAct;bool gaze=AnomalyActs.Looks(act.Kind),eclipse=act.Kind==AnomalyAct.Eclipse,lift=act.Kind==AnomalyAct.Copies || eclipse && now<act.At,flung=(gaze || eclipse) && now>=act.At-.04;
            To(ref armWide,lift || flung ? 1 : gaze ? -.6f : 0,flung ? 26 : 6,dt);
            float wind=stroke ? Ease(1-(float)(s.LineAt-now)/AnomalyArena.LineWindup) : 0;
            float thrust=stroke ? Ease((float)(now-s.LineAt+.1)/.12f) : 0;
            Vector3 focus=s.Mark;
            if(look) foreach(var p in RunDirector.Players) if(p && p.NetworkObjectId==s.Aim) focus=p.transform.position;
            To(ref lean,hold ? 9 : stroke ? Mathf.Lerp(-13*wind,16,thrust) : s.Mode==AnomalyMode.Turn ? -16 : open ? 11+Mathf.Sin(t*6)*2 : Mathf.Sin(t*.8f)*1.6f,open ? 5 : 10,dt);
            To(ref armOut,mark || look ? 1 : 0,6,dt);To(ref armUp,hold ? 1 : stroke ? wind : s.Mode==AnomalyMode.Turn ? .8f : 0,9,dt);
            rig.Turn("Pelvis",fwd,Mathf.Sin(t*.6f)*1.5f);
            rig.Turn("Spine",right,lean*.5f);rig.Turn("Chest",right,lean*.5f);rig.Turn("Chest",up,Mathf.Sin(t*.5f)*3-turnRate*.06f);
            rig.Aim("Head","Face",mark || hold || look ? focus+up*1.2f : LookAt(),.7f,34);rig.Turn("Head",fwd,Mathf.Sin(t*.45f)*9+(open ? Mathf.Sin(t*23)*2 : 0));
            // Arms: one follows the ring; both hold the double; they hang long otherwise.
            Vector3 aim=focus+up*1.2f;
            rig.Aim("Arm_R_Upper","Tip_R",aim,armOut*.95f+armUp*(hold ? .85f : 0));
            rig.Aim("Arm_L_Upper","Tip_L",aim,hold ? armUp*.85f : 0);
            if(stroke || s.Mode==AnomalyMode.Turn)
            {
                Vector3 to=transform.position+(s.Mode==AnomalyMode.Turn ? up*9+right*0 : up*Mathf.Lerp(8,2.2f,thrust)+fwd*Mathf.Lerp(1,7,thrust));
                rig.Aim("Arm_R_Upper","Tip_R",to+right*1.6f,armUp*.9f);rig.Aim("Arm_L_Upper","Tip_L",to-right*1.6f,armUp*.9f);
            }
            if(Mathf.Abs(armWide)>.02f && !stroke)
            {
                Vector3 to=transform.position+(armWide>0 ? up*(lift ? 6.4f : 4.6f)+fwd*1.5f : up*3.6f+fwd*2.2f);float w=Mathf.Abs(armWide)*.9f,wide=armWide>0 ? 5.5f : .1f;
                rig.Aim("Arm_R_Upper","Tip_R",to+right*wide,w);rig.Aim("Arm_L_Upper","Tip_L",to-right*wide,w);
                rig.Turn("Chest",right,armWide*-9);
            }
            float hang=1-Mathf.Max(Mathf.Max(armOut,armUp),Mathf.Abs(armWide));
            rig.Turn("Arm_R_Upper",right,Mathf.Sin(t*.9f)*5*hang+(open ? -18 : 0));rig.Turn("Arm_L_Upper",right,Mathf.Sin(t*.9f+2)*5*hang+(open ? -18 : 0));
            rig.Turn("Hand_R",right,Mathf.Sin(t*3.1f)*8);rig.Turn("Hand_L",right,Mathf.Sin(t*2.7f+1)*8);
            rig.Turn("Hem_R",fwd,Mathf.Sin(t*1.7f)*6+turnRate*.05f);rig.Turn("Hem_L",fwd,Mathf.Sin(t*1.5f+2)*6+turnRate*.05f);
            rig.Set("_Dissolve",Mathf.Clamp01(sunk*1.2f)*.55f);
        }

        // ------------------------------------------------------------------ the Maw: swims over the grating, gapes, rushes
        void PoseMaw(in AnomalyState s,double now,float dt)
        {
            Vector3 fwd=transform.forward,right=transform.right,up=Vector3.up;float t=Time.time;
            float speed=velocity.magnitude;
            bool rest=s.Mode==AnomalyMode.Rest,open=s.Mode==AnomalyMode.Open;
            bool warn=s.Mode==AnomalyMode.Charge && now<s.RushAt,rush=s.Mode==AnomalyMode.Charge && now>=s.RushAt;
            bool lunge=s.Lunge!=0,bite=s.Bite!=0;float snap=s.BiteAt>0 ? (float)(now-s.BiteAt) : 9;bool snapping=snap>=-.05f && snap<.28f;
            bool coiling=warn || bite && !snapping || lunge && now<s.LungeAt,leaping=rush || lunge && now>=s.LungeAt;
            float k=warn ? Ease(1-(float)(s.RushAt-now)/AnomalyArena.RushWarn(s)) : coiling && lunge ? Ease(1-(float)(s.LungeAt-now)/AnomalyArena.LungeWindup) : coiling ? Ease(1-(float)(s.BiteAt-now)/AnomalyArena.BiteWindup) : 0;
            // Its own attacks: it gapes and draws everyone in, sinks and bursts out, breathes fire as it turns.
            var act=s.MawAct;bool pull=act.Kind==AnomalyAct.Pull && now<act.At,shut=act.Kind==AnomalyAct.Pull && !pull,dive=act.Kind==AnomalyAct.Dive,breath=act.Kind==AnomalyAct.Breath,fire=breath && now>=act.At;
            // It throws its head back and howls the stars down; it holds the thread in its teeth and pulls.
            bool shower=act.Kind==AnomalyAct.Shower,bond=act.Kind==AnomalyAct.Bond && now<act.At;
            if(pull || breath && !fire) { coiling=true;k=Ease(AnomalyActs.Warned(act,now)); }
            if(bond) { coiling=true;k=.35f+.65f*Ease(AnomalyActs.Warned(act,now)); }
            snapping|=shut || act.Kind==AnomalyAct.Bond && !bond;leaping|=dive && now>=act.At;
            float under=AnomalyActs.Under(act,now),burst=dive && now>=act.At ? (float)(now-act.At)/AnomalyActs.Lasts(act.Kind) : 0;
            To(ref rise,rest ? -.1f : open ? .4f+.3f*k : leaping ? AnomalyArena.MawHover*.55f : AnomalyArena.MawHover+.3f*k,rest ? 5 : 7,dt);
            To(ref coil,coiling ? k : snapping ? -1.6f : 0,leaping || snapping ? 24 : 8,dt);
            To(ref jaw,snapping ? 0 : leaping ? 44 : pull ? 34+16*k+Mathf.Sin(t*19)*3 : shower ? 40+Mathf.Sin(t*23)*4 : bond ? 9+Mathf.Sin(t*27)*2.5f : fire ? 46+Mathf.Sin(t*31)*3 : coiling ? 14+30*k : open ? 28+Mathf.Sin(t*3)*4 : rest ? 27+Mathf.Sin(t*4)*5 : s.Mode==AnomalyMode.Turn ? 46 : 5+Mathf.Max(0,Mathf.Sin(t*1.1f))*7,leaping || snapping ? 30 : 8,dt);
            To(ref sag,rest ? 1 : open ? .25f : 0,5,dt);
            To(ref lean,leaping ? 7 : coiling ? -16*k : shower ? -42 : s.Mode==AnomalyMode.Turn ? -30 : -speed*.5f,9,dt);
            float bob=Mathf.Sin(t*1.6f)*.16f*(1-sag);
            rig.Model.localPosition=up*(rise+bob-under*5.5f+Mathf.Sin(Mathf.Clamp01(burst*1.15f)*Mathf.PI)*3.4f)-fwdLocal*coil*(pull ? -.4f : 1.1f);
            float tremble=coiling ? Mathf.Sin(t*47)*k*1.6f : 0;
            rig.Turn("Body",right,lean+tremble+(dive ? burst>0 ? Mathf.Lerp(-64,24,Ease(burst*1.2f)) : under*55 : 0));rig.Turn("Body",fwd,Mathf.Clamp(-turnRate*.11f,-22,22)+sag*13);
            rig.Turn("Head",up,Mathf.Clamp(turnRate*.07f,-14,14)+(warn ? Mathf.Sin(t*5)*5*(1-k) : Mathf.Sin(t*.9f)*4));
            rig.Turn("Head",right,-jaw*.22f+sag*5);
            rig.Turn("Jaw",right,jaw);
            // The tail swims: a wave runs down it, drags in turns, coils before a rush and streams out in it.
            float wave=(4+speed*.55f)*(1-sag*.75f)*(leaping ? .35f : 1),rate=2.2f+speed*.45f;
            phase+=rate*dt;
            rig.Turn("Rear",up,Mathf.Sin(phase)*wave*.5f-turnRate*.05f);rig.Turn("Rear",right,coil*-9+sag*7);
            for(int i=0;i<5;i++)
            {
                rig.Turn("Tail_"+i,up,Mathf.Sin(phase-(i+1)*.75f)*wave-turnRate*.045f);
                rig.Turn("Tail_"+i,right,coil*-19+sag*(i<2 ? 9 : 3)+(leaping ? 7 : 0)+Mathf.Sin(phase*.6f-i*.6f)*2.5f);
            }
            for(int i=0;i<3;i++) { rig.Turn("Whip_"+i,up,Mathf.Sin(t*2.6f-i*.8f)*8);rig.Turn("Whip_"+i,right,Mathf.Sin(t*1.9f-i)*6+(leaping ? 8 : 0)-coil*10); }
        }
        float phase;
        static readonly Vector3 fwdLocal=Vector3.forward;

        // ------------------------------------------------------------------ events
        internal void OnEvent(AnomalyEvent what,byte value,Vector3 point)
        {
            if(!enemy) return;
            var s=enemy.Anomaly.Value;
            switch(what)
            {
                case AnomalyEvent.Seam:
                    PlayAt(AnomalyAudio.Rip,point,1,.9f);PlayAt(AnomalyAudio.Thread,point,.7f,.6f);Shake(.07f,.5f,point,22);
                    break;
                case AnomalyEvent.Eyes:
                    PlayAt(AnomalyAudio.Eyes,point,1,1);
                    if(s.Phase==1 && s.Charge==0) AnomalyFeed.Post("Двойник остался за швом · Vorat бросится на него",Dusk);
                    break;
                case AnomalyEvent.Rush: PlayAt(AnomalyAudio.Howl,point,1,1.15f);Shake(.08f,.5f,point,26);break;
                case AnomalyEvent.Lunge: PlayAt(AnomalyAudio.Howl,point,.55f,1.7f);break;
                case AnomalyEvent.Line: PlayAt(AnomalyAudio.Stroke,point,.9f,value>1 ? .85f : 1);arena?.Burst(transform.position+Vector3.up*2.4f+transform.forward,Dusk,14,5);break;
                case AnomalyEvent.Lit:
                    PlayAt(AnomalyAudio.Break,point,.7f,1.35f);PlayAt(AnomalyAudio.Rip,point,.7f,1.3f);
                    arena?.AlongSeam(s,value,12,5);Shake(.08f,.3f,point,24);
                    AnomalyFeed.Post("Шов горит · теперь Vorat может его прорвать",Bone);
                    break;
                case AnomalyEvent.Dark: AnomalyFeed.Post("Шов остался тёмным · Vorat пройдёт сквозь него",new Color(1,.62f,.5f));break;
                case AnomalyEvent.Slash:
                    PlayAt(AnomalyAudio.Rip,point,.8f,1.25f);arena?.Burst(point+Vector3.up*.3f,Bone,18,5);Shake(.06f,.2f,point,14);break;
                case AnomalyEvent.Bite:
                    PlayAt(AnomalyAudio.Slam,point,.8f,1.35f);arena?.Burst(point+Vector3.up*.6f,Ice,22,5);arena?.Smoke(point+Vector3.up*.4f,8,new Color(.05f,.03f,.12f,.7f));Shake(.1f,.25f,point,14);break;
                case AnomalyEvent.Tear:
                    PlayAt(AnomalyAudio.Rip,point,1,.65f);PlayAt(AnomalyAudio.Slam,point,.8f,.8f);
                    arena?.AlongSeam(s,value,12,8);Shake(.2f,.5f,point,28);
                    break;
                case AnomalyEvent.Miss:
                    AnomalyFeed.Post(value==3 ? "Шов уцелел · связка начнётся заново" : value==4 ? "Нужны оба шва одним рывком" : "Шов не прорван · он остался на месте",new Color(1,.62f,.5f));
                    break;
                case AnomalyEvent.Open:
                    PlayAt(AnomalyAudio.Break,point,1,1);
                    AnomalyFeed.Post("Защита разорвана · все трое открыты",Warm);
                    break;
                case AnomalyEvent.Link:
                    PlayAt(AnomalyAudio.Thread,point,.9f,1);
                    AnomalyFeed.Post(Names(value)+" отдаёт защиту раненому · бей "+(Single(value) ? "его" : "их"),new Color(1,.74f,.45f));
                    break;
                case AnomalyEvent.Release: PlayAt(AnomalyAudio.Thread,point,.5f,1.5f);AnomalyFeed.Post("Здоровье выровнялось · защита вернулась",new Color(.78f,.82f,1f));break;
                case AnomalyEvent.Phase:
                    PlayAt(AnomalyAudio.Howl,point,1,.6f);Shake(.14f,1,point,40);
                    AnomalyFeed.Post(value==2 ? RunDirector.Players.Length>1 ? "Intuetur метит двоих сразу · действуйте вместе" : "Теперь и кольцо идёт за героем · встань за шов" :
                        value==3 ? "Два шва в соседних проходах · один шов долго не горит" : "Два шва в одном проходе · один рывок",Dusk);
                    break;
                case AnomalyEvent.Floor: PlayAt(AnomalyAudio.Thread,point,.5f,.7f);break;
                case AnomalyEvent.Restore: AnomalyFeed.Post("Delin чертит оба шва снова",Bone);break;
                case AnomalyEvent.Finale:
                    PlayAt(AnomalyAudio.Break,point,1,.6f);PlayAt(AnomalyAudio.Howl,point,1,.5f);Shake(.3f,1.4f,point,60);
                    AnomalyFeed.Post("Связь оборвана",Warm);
                    break;
                case AnomalyEvent.Act:
                    var act=(AnomalyAct)value;
                    int who=AnomalyRules.Owner(act);
                    PlayAt(act==AnomalyAct.Eclipse ? AnomalyAudio.Toll : act==AnomalyAct.Bond ? AnomalyAudio.Bond : act==AnomalyAct.Dial ? AnomalyAudio.Sweep : who==0 ? AnomalyAudio.Thread : who==1 ? AnomalyAudio.Eyes : AnomalyAudio.Howl,point,.8f,
                        act==AnomalyAct.Run ? 1.45f : act==AnomalyAct.Away ? 1.2f : act==AnomalyAct.Pull ? .55f : act==AnomalyAct.Breath ? .85f : act==AnomalyAct.Shower ? 1.35f : act==AnomalyAct.Halves ? .7f : 1);
                    break;
                case AnomalyEvent.Judged: arena?.Judge(point,(AnomalyAct)value);break;
                case AnomalyEvent.Half:
                    PlayAt(AnomalyAudio.Thread,point,.7f,1.3f);AnomalyFeed.Post("Одной линии мало · проведите через шов обе сразу",new Color(1,.8f,.5f));break;
                case AnomalyEvent.Cooled: PlayAt(AnomalyAudio.Eyes,point,.7f,1.4f);AnomalyFeed.Post("Шов погас · зажгите оба, пока горит первый",new Color(1,.62f,.5f));break;
                case AnomalyEvent.Return: PlayAt(AnomalyAudio.Howl,point,.9f,1.35f);AnomalyFeed.Post("Vorat разворачивается",Ice);break;
                case AnomalyEvent.Star: arena?.Fall(point);break;
                case AnomalyEvent.Bond: arena?.Untie(point,value!=0);break;
                case AnomalyEvent.Sting: PlayAt(AnomalyAudio.Rip,point,.4f,1.8f);arena?.Burst(point+Vector3.up*.4f,Bone,8,3);break;
            }
        }
        static bool Single(int mask) => (mask&(mask-1))==0;
        static string Names(int mask)
        {
            for(int i=0;i<3;i++) if(mask==1<<i) return AnomalyArena.Names[i];
            return "Здоровые";
        }
        void Play(AudioClip clip,float pitch,float gain) { if(voice && clip) { voice.pitch=pitch;voice.PlayOneShot(clip,gain); } }
        internal static void PlayAt(AudioClip clip,Vector3 at,float gain,float pitch)
        {
            if(!clip) return;
            var go=new GameObject("Anomaly sound");go.transform.position=at;
            var a=go.AddComponent<AudioSource>();a.spatialBlend=.65f;a.minDistance=8;a.maxDistance=75;a.rolloffMode=AudioRolloffMode.Linear;a.dopplerLevel=0;
            a.pitch=pitch;a.PlayOneShot(clip,gain);Destroy(go,clip.length/Mathf.Max(.2f,pitch)+.2f);
        }
        internal static void Shake(float strength,float time,Vector3 from,float range)
        {
            var local=AstralPlayer.Local;var view=Camera.main ? Camera.main.GetComponent<OrbitCamera>() : null;
            if(local && view && view.Target==local.transform && Vector3.Distance(local.transform.position,from)<range) view.Shake(strength,time,local.transform.position-from);
        }

        // ------------------------------------------------------------------ death, all three at one moment
        const float DeathLength=6.2f;
        public void Die(Vector3 blow)
        {
            if(rig==null) { Destroy(this);return; }
            var go=new GameObject("Anomaly remains "+kind);
            if(SectorWorld.Instance && SectorWorld.Instance.EffectsRoot) go.transform.SetParent(SectorWorld.Instance.EffectsRoot,true);
            go.transform.SetPositionAndRotation(transform.position,transform.rotation);
            var left=go.AddComponent<AnomalyVisual>();
            left.kind=kind;left.rig=rig;left.arena=arena;left.abyss=abyss;abyss=null;left.gait=gait;left.tip=tip;left.hasTip=hasTip;left.drop=drop;left.lean=lean;left.jaw=jaw;left.rise=rise;left.rim=rim;left.eyes=eyes;left.phase=phase;
            left.dying=true;left.deathBlow=blow.sqrMagnitude>1e-4f ? blow.normalized : -transform.forward;
            rig.Detach(go.transform);
            rig=null;arena=null;
            Destroy(this);
        }

        void TickDeath(float dt)
        {
            deathTime+=dt;
            if(rig==null || deathTime>DeathLength) { abyss?.Destroy();rig?.Destroy();arena?.Destroy();abyss=null;rig=null;arena=null;Destroy(gameObject);return; }
            Vector3 fwd=transform.forward,right=transform.right,up=Vector3.up;float t=deathTime,now=Time.time;
            float fall=Ease((t-.5f)/1.3f),gone=Mathf.Clamp01((t-2.6f)/3f);
            rig.Reset();
            switch(kind)
            {
                case 0:
                    // He falls on his arm.
                    rig.Move("Pelvis",-up*Mathf.Lerp(drop,1.9f,fall)+fwd*fall*.8f);
                    float shake=(1-fall)*Mathf.Sin(now*41)*5;
                    rig.Turn("Pelvis",right,fall*24);rig.Turn("Spine",right,fall*26+shake);rig.Turn("Back",right,fall*22);rig.Turn("Spine",fwd,fall*-18);rig.Turn("Head",right,fall*30+shake);
                    rig.Turn("Curl_Upper",fwd,fall*40);
                    rig.Leg("R",gait.Feet[0]+up*.43f-fwd*(.2f+fall*.6f),fwd+right*.5f);rig.Leg("L",gait.Feet[1]+up*.43f-fwd*(.2f+fall*.6f),fwd-right*.5f);
                    tip=Vector3.Lerp(tip,OnFloor(transform.position+fwd*3+right*.9f,.1f),1-Mathf.Exp(-5*dt));
                    rig.StretchArm(tip,right+up*.5f,.8f);
                    break;
                case 1:
                    // Its eyes go out and it thins into the floor.
                    rig.Turn("Spine",right,fall*20);rig.Turn("Head",right,fall*34+(1-fall)*Mathf.Sin(now*53)*6);
                    rig.Turn("Arm_R_Upper",right,-fall*15);rig.Turn("Arm_L_Upper",right,-fall*15);
                    rig.Model.localPosition=-up*Ease((t-2.4f)/3)*3;
                    break;
                default:
                    // It loses its shape over the grating.
                    rig.Model.localPosition=up*Mathf.Lerp(rise,-.25f,fall);
                    rig.Turn("Body",fwd,fall*38);rig.Turn("Jaw",right,Mathf.Lerp(jaw,48,fall)+(1-fall)*Mathf.Sin(now*31)*8);rig.Turn("Head",right,-8*fall);
                    for(int i=0;i<5;i++) { rig.Turn("Tail_"+i,right,fall*9);rig.Turn("Tail_"+i,up,Mathf.Sin(now*9-i)*16*(1-fall)); }
                    float spread=1+gone*.5f;rig.Model.localScale=new Vector3(spread,1-gone*.6f,spread);
                    break;
            }
            To(ref eyes,t<.45f ? 6 : 0,t<.45f ? 20 : 7,dt);
            rig.Set("_Glow",eyes);rig.Set("_Flash",Mathf.Clamp01(1-t/.5f)*2);rig.Set("_WeakAmount",Mathf.Clamp01(1-t/1.5f)*1.6f);rig.Set("_ShadeAmount",0f);rig.Set("_Guard",0f);
            rig.Set("_Rim",Mathf.Lerp(1.6f,.1f,fall));rig.Set("_Dissolve",gone);
            if(!fell && fall>.9f) { fell=true;if(kind!=1) PlayAt(AnomalyAudio.Slam,transform.position,1,kind==0 ? .7f : .55f);if(kind==0) Shake(.15f,.5f,transform.position,30); }
            abyss?.Tick(Vector3.zero,Mathf.Clamp01(1-t/.6f),1-gone,dt);
            arena?.Close(1-t/2.5f);
        }
    }
}
