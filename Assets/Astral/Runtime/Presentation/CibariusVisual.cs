using System.Collections.Generic;
using UnityEngine;

namespace Astral
{
    // Cibarius's body on every client, posed from the replicated fight: planted feet (CibariusGait), a trunk, cap and
    // rims on springs, and a bell that swings as he moves. His attacks are in CibariusVisual.Acts, the floor is
    // CibariusArenaVisual, his end CibariusDeath. Presentation only: nothing here decides the fight.
    public sealed partial class CibariusVisual : MonoBehaviour
    {
        AstralEnemy enemy;
        CibariusRig rig;
        CibariusArenaVisual arena;
        readonly CibariusPose pose=new CibariusPose();
        readonly CibariusGait gait=new CibariusGait();
        // What the pose is heading for this frame. trunk: twist and plates; cap: lift and swell, in hundredths.
        Vector3 lean,skew,shift,rim,bulge,trunk,cap;
        readonly float[] glow=new float[5];
        CibariusSpring leaning,skewing,shifting,rims,knees,turning,capping;
        // The bell: its way out of rest, and an attack that holds it there or throws it (lower).
        Vector3 bell,bellSpeed,bellHeld,pivotAt,pivotSpeed,lowTop;Quaternion lowTilt=Quaternion.identity;
        float bellHold,rattle,lower;bool lying;
        Vector3 lastPosition,travel;bool placed;
        float lastHealth=-1,hitFlash,phaseFlash,heat,height,steamDebt;int seenPhase;byte seenCracked;double seenHome;
        readonly float[] supportFlash=new float[3];
        // What grows on him, more with every phase.
        readonly List<Transform> growth=new List<Transform>();readonly System.Random random=new System.Random(23);

        internal CibariusArenaVisual Floor => arena;
        internal CibariusRig Rig => rig;
        internal CibariusGait Gait => gait;

        public void Bind(AstralEnemy owner)
        {
            enemy=owner;
            if(rig==null) { rig=CibariusRig.Create(owner.transform);CibariusFungi.Warm();CibariusAudio.Warm(); }
            if(arena==null && SectorWorld.Instance) arena=new CibariusArenaVisual();
            gait.Footfall=Footfall;lastHealth=owner.Health.Value;
        }
        void OnDestroy()
        {
            rig?.Destroy();rig=null;
            arena?.Destroy();arena=null;
        }

        void LateUpdate()
        {
            if(!enemy || rig==null) return;
            if(arena==null && SectorWorld.Instance) arena=new CibariusArenaVisual();
            var s=enemy.Cibarius.Value;var acts=enemy.CibariusActing.Value;
            double now=enemy.CibariusNow;float dt=Time.deltaTime;
            Events(s,now);
            Travel(dt);
            lean=skew=shift=rim=bulge=trunk=cap=Vector3.zero;rattle=bellHold=0;
            gait.Begin();
            Idle(s);
            PoseRing(s,now);
            PoseActs(acts,now);
            gait.Tick(rig.Rest,travel,dt,s.Rage!=0);
            Walk();
            PoseWindow(s,now);
            Settle(s,dt);
            rig.Apply(pose);
            Grow(s);
            arena?.Draw(enemy,s,acts,enemy.CibariusArmed.Value,now,dt,rig);
            for(int i=0;i<3;i++) supportFlash[i]=Mathf.MoveTowards(supportFlash[i],0,dt*1.4f);
            hitFlash=Mathf.MoveTowards(hitFlash,0,dt*3.5f);phaseFlash=Mathf.MoveTowards(phaseFlash,0,dt*.7f);
        }
        static float Ease(float x) { x=Mathf.Clamp01(x);return x*x*(3-2*x); }
        static Vector3 Flat(Vector3 v) { v.y=0;return v; }
        Vector3 Toward(Vector3 p) { Vector3 d=Flat(p-enemy.transform.position);return d.sqrMagnitude>.01f ? d.normalized : enemy.transform.forward; }

        // ------------------------------------------------------------------ what just happened
        void Events(in CibariusState s,double now)
        {
            if(s.Phase>seenPhase)
            {
                if(seenPhase!=0)
                {
                    // A quarter is gone: the blight comes through him.
                    phaseFlash=1;Jolt(1.6f,Vector3.zero);Vector3 p=enemy.transform.position;
                    CibariusAudio.At(CibariusAudio.Bell,p+Vector3.up*4,1,.5f);CibariusAudio.At(CibariusAudio.Roots,p+Vector3.up*3,1,.6f);CibariusAudio.Shake(.16f,.6f,p,30);
                    if(arena!=null)
                    {
                        arena.Cloud(p+Vector3.up*6,30,7,new Color(.4f,.5f,.14f,.5f),3);arena.Motes(p+Vector3.up*6,90,9,CibariusArenaVisual.Spore,2);arena.Stain(p,7,4);
                        arena.Grow(CibariusFungi.Kind.Crown,p,new Vector3(4.2f,2.6f,4.2f),2.6f,0,.3f);arena.Grow(CibariusFungi.Kind.Crown,p,new Vector3(6.4f,2,6.4f),2.2f,.18f,.3f);
                    }
                }
                seenPhase=s.Phase;
            }
            // The wave came home: a support gives way.
            if(s.Hop==CibariusState.Homeward && s.HopDue>0 && now>=s.HopDue && seenHome!=s.HopDue)
            {
                seenHome=s.HopDue;int leg=s.Third!=CibariusState.NoSector ? s.Third : s.Second;
                if(leg<3)
                {
                    supportFlash[leg]=1;Jolt(1.3f,rig.SectorDirection(leg));Vector3 p=gait.Foot[leg];arena?.Dust(p,30,7);
                    CibariusAudio.At(CibariusAudio.Thud,p+Vector3.up,1,.7f);CibariusAudio.At(CibariusAudio.Roots,p+Vector3.up,.8f,1.2f);CibariusAudio.Shake(.14f,.35f,p,24);
                }
            }
            if(s.Cracked!=0 && seenCracked==0) { arena?.Chips(rig.BellCenter,60,8,CibariusArenaVisual.Amber);CibariusAudio.At(CibariusAudio.Crash,rig.BellCenter,.9f,1.1f); }
            seenCracked=s.Cracked;
            float health=enemy.Health.Value;
            if(lastHealth>=0 && health<lastHealth-.01f)
            {
                hitFlash=1;var hero=AstralPlayer.Local;Vector3 away=hero ? -Toward(hero.transform.position) : Vector3.zero;
                skewing.V+=away*16;bellSpeed+=away*.8f;rims.V+=new Vector3(random.Next(-9,10),random.Next(-9,10),random.Next(-9,10))*3;
            }
            lastHealth=health;
        }
        // Weight landing: the trunk drops, the cap and its rims follow late, the bell swings out.
        void Jolt(float power,Vector3 way)
        {
            shifting.V+=Vector3.down*power*2.2f;leaning.V+=way*power*30;skewing.V+=way*power*45;rims.V+=Vector3.one*power*70;bellSpeed+=way*power*1.4f;capping.V+=Vector3.left*power*90;
        }
        void Footfall(Vector3 at,float speed)
        {
            bool raging=enemy.Cibarius.Value.Rage!=0;float weight=Mathf.Clamp01(speed/5);
            Jolt(.22f+.25f*weight,Vector3.zero);
            CibariusAudio.At(CibariusAudio.Thud,at+Vector3.up*.5f,.22f+.2f*weight,raging ? 1.2f : 1.4f);
            arena?.Dust(at,raging ? 14 : 8,2.5f+2*weight);
            if(raging) arena?.Stain(at,1.5f,2.4f);
            CibariusAudio.Shake(.03f+.04f*weight,.18f,at,12);
        }

        // ------------------------------------------------------------------ standing and walking
        void Travel(float dt)
        {
            Vector3 position=enemy.transform.position,step=Flat(position-lastPosition);lastPosition=position;
            if(!placed || step.magnitude>3) { step=Vector3.zero;travel=Vector3.zero;gait.Place(rig.Rest);pivotAt=rig.Pivot;placed=true; }
            travel=Vector3.Lerp(travel,step/Mathf.Max(dt,1e-4f),1-Mathf.Exp(-dt*9));
        }
        void Idle(in CibariusState s)
        {
            float t=Time.time,breath=Mathf.Sin(t*1.1f);
            shift.y+=.07f*breath;trunk.y=4+3*Mathf.Sin(t*1.1f+.7f);cap.x=4*Mathf.Sin(t*1.1f-.6f);
            rim=new Vector3(Mathf.Sin(t*.7f),Mathf.Sin(t*.7f+2.1f),Mathf.Sin(t*.7f+4.2f))*2.5f;
            lean=new Vector3(Mathf.Sin(t*.37f),0,Mathf.Cos(t*.29f))*1.4f;
            for(int i=0;i<3;i++) glow[i+1]=1.1f+supportFlash[i]*4;
            glow[0]=1+phaseFlash*3+Mathf.Max(0,s.Phase-1)*.15f;glow[4]=1.2f+hitFlash*2;
            if(s.Rage==0) return;
            lean+=new Vector3(Mathf.Sin(t*13),0,Mathf.Cos(t*11))*1.6f;skew=new Vector3(Mathf.Sin(t*17),0,Mathf.Cos(t*15))*2;shift.y-=.2f;
            float pulse=.5f+.5f*Mathf.Sin(t*9);glow[0]+=1+pulse;for(int i=1;i<4;i++) glow[i]+=.8f*pulse;
        }
        void Walk()
        {
            // The weight goes over whatever he stands on; the cap trails behind.
            Vector3 at=enemy.transform.position;
            shift+=Vector3.ClampMagnitude(Flat(gait.Balance(at)-at)*.32f,.75f);
            float speed=travel.magnitude,go=Mathf.Clamp01(speed/2);
            if(gait.Leg>=0) { lean-=rig.SectorDirection(gait.Leg)*(4.5f*gait.Lifted);rim[gait.Leg]-=6*gait.Lifted;bulge[gait.Leg]+=.22f*gait.Lifted; }
            if(go<.01f) return;
            Vector3 heading=travel/speed;lean+=heading*(3+1.4f*Mathf.Min(speed,5))*go;skew-=heading*4*go;shift.y+=(.16f*gait.Lifted-.2f)*go;
        }

        // ------------------------------------------------------------------ springs
        void Settle(in CibariusState s,float dt)
        {
            pose.Lean=leaning.To(lean,2.6f,.55f,dt);pose.CapSkew=skewing.To(skew,1.9f,.3f,dt);
            Vector3 at=shifting.To(shift,3.1f,.55f,dt);at.y=Mathf.Max(at.y,-1.75f);pose.Shift=at+Vector3.up*height;
            pose.Rim=rims.To(rim,3.2f,.26f,dt);pose.Bulge=knees.To(bulge,4,.6f,dt);
            Vector3 k=turning.To(trunk,2.7f,.5f,dt),c=capping.To(cap,3.4f,.34f,dt);
            pose.Twist=k.x;pose.PlateOpen=Mathf.Clamp(k.y,-2,70);pose.PlateTwitch=hitFlash*7*Mathf.Sin(Time.time*40)+(s.Rage!=0 ? 4*Mathf.Sin(Time.time*31) : 0);
            pose.CapLift=Mathf.Clamp(c.x*.01f,-.6f,.8f);pose.CapSwell=Mathf.Clamp(c.y*.01f,-.14f,.2f);
            for(int i=0;i<3;i++) { pose.Foot[i]=gait.Foot[i];pose.Planted[i]=gait.Planted[i]; }
            // The bell hangs on what he does with its hook.
            Vector3 pivot=rig.Pivot,speed=Vector3.ClampMagnitude((pivot-pivotAt)/Mathf.Max(dt,1e-3f),14);
            Vector3 push=Vector3.ClampMagnitude(Flat(speed-pivotSpeed)/Mathf.Max(dt,1e-3f),40);pivotAt=pivot;pivotSpeed=speed;
            float h=Mathf.Min(dt,.05f);
            if(bellHold>0) { Vector3 before=bell;bell=Vector3.Lerp(bell,bellHeld,1-Mathf.Exp(-dt*22));bellSpeed=Vector3.ClampMagnitude((bell-before)/Mathf.Max(dt,1e-3f),4); }
            else { bellSpeed+=(-bell*9-bellSpeed*1.1f-push*.32f)*h;bell=Vector3.ClampMagnitude(bell+bellSpeed*h,.9f); }
            pose.Swing=bell;pose.BellLower=lower;pose.BellLowTop=lowTop;pose.BellLowTilt=lowTilt;pose.BellRattle=rattle+hitFlash*3;
            pose.BellSway=s.Mode==CibariusMode.Window ? Vector3.Cross(Vector3.up,Toward(lowTop))*(Mathf.Sin(Time.time*1.4f)*3) : Vector3.zero;
            heat=Mathf.MoveTowards(heat,s.Rage!=0 ? 1 : 0,dt*1.5f);pose.Heat=heat;
            for(int i=0;i<5;i++) pose.Glow[i]=Mathf.Lerp(pose.Glow[i],glow[i],1-Mathf.Exp(-dt*13));
            // Enraged he steams.
            if(heat<.2f || arena==null) return;
            steamDebt+=dt*(CibariusArenaVisual.Reduced ? 4 : 26)*heat;
            for(;steamDebt>=1;steamDebt--)
            {
                rig.Skin(random,random.NextDouble()<.6,out var p,out _);
                if(random.NextDouble()<.4) arena.Cloud(p,1,1.2f,new Color(.5f,.2f,.1f,.35f),1.2f);else arena.Motes(p,1,1.6f,CibariusArenaVisual.Rust,.1f);
            }
        }

        // Every quarter he loses, more of the blight grows through him.
        void Grow(in CibariusState s)
        {
            while(growth.Count<(s.Phase-1)*8)
            {
                var bone=rig.Skin(random,growth.Count%3!=0,out var at,out var up);
                var go=new GameObject("Cibarius own growth"){layer=2};go.transform.SetPositionAndRotation(at-up*.07f,Quaternion.FromToRotation(Vector3.up,(up+Vector3.up*.7f).normalized));
                go.transform.localScale=Vector3.one*(.35f+.4f*(float)random.NextDouble());go.transform.SetParent(bone,true);
                go.AddComponent<MeshFilter>().sharedMesh=CibariusFungi.Shape(CibariusFungi.Kind.Tuft,growth.Count);go.AddComponent<MeshRenderer>().sharedMaterial=CibariusFungi.Material;
                growth.Add(go.transform);
            }
        }

        // The remains leave the despawning enemy and play out on their own object.
        public void Die(Vector3 blow)
        {
            if(rig==null) { Destroy(this);return; }
            var go=new GameObject("Cibarius remains");
            if(SectorWorld.Instance && SectorWorld.Instance.EffectsRoot) go.transform.SetParent(SectorWorld.Instance.EffectsRoot,true);
            go.transform.position=enemy ? CibariusArenaVisual.OnFloor(enemy.transform.position) : rig.Model.position;
            rig.Detach(go.transform);
            go.AddComponent<CibariusDeath>().Begin(rig,arena,pose,blow);
            rig=null;arena=null;
            Destroy(this);
        }
    }
}
