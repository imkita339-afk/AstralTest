using System.Collections.Generic;
using Astral.Core;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Astral
{
    // Karax's minions and crystals on every client: the authored crabs (KaraxMinionRig) walking on their many legs,
    // crouching and lunging (hound), raising and sweeping the shield claw and showing an open side (shield bearer),
    // channelling a crystal into the floor (crystal bearer); and the crystals themselves, glowing with the particles
    // they hold. Presentation only.
    public sealed class KaraxMinionVisual : MonoBehaviour
    {
        AstralEnemy enemy;
        KaraxMinionRig rig;
        float flash,flinch,lastHealth=-1;Vector3 flinchDir;
        readonly float[] claw=new float[4],clawSpread=new float[4];
        readonly MinionPose pose=new MinionPose();CrabGait gait;
        Spring high,pitchS,rollS,yawS,shieldS,liftS,swell;readonly Spring[] clawS=new Spring[4],spreadS=new Spring[4];
        Vector3 lastPosition,velocity;bool hasLast;
        // Crystal.
        Transform crystal;Material crystalMaterial;Light crystalLight;
        ParticleSystem inner;ParticleSystem.Particle[] innerBuffer;
        // Side glow of an open shield bearer.
        Transform sideGlow;Material sideMaterial;

        public void Bind(AstralEnemy owner)
        {
            enemy=owner;
            var kind=owner.Spec.Archetype;
            if(kind==EnemyArchetype.KaraxCrystal) { if(!crystal) BuildCrystal();return; }
            if(rig!=null) return;
            string name=kind==EnemyArchetype.KaraxHound ? "KaraxHound" : kind==EnemyArchetype.KaraxShield ? "KaraxShield" : "KaraxCrystal";
            float width=kind==EnemyArchetype.KaraxHound ? 1.8f : kind==EnemyArchetype.KaraxShield ? 2.5f : 1.75f;
            rig=KaraxMinionRig.Create(owner.transform,name,width);
            if(kind==EnemyArchetype.KaraxShield)
            {
                sideMaterial=KaraxArenaVisual.GroundMaterial(new Color(1,.78f,.32f),Color.white,0,1.4f);
                sideGlow=KaraxArenaVisual.Quad("Shield bearer open side",transform,sideMaterial).transform;sideGlow.gameObject.SetActive(false);
            }
            lastHealth=owner.Health.Value;
        }

        void OnDestroy()
        {
            rig?.Destroy();rig=null;
            if(crystal) Destroy(crystal.gameObject);
            if(crystalMaterial) Destroy(crystalMaterial);
            if(sideMaterial) Destroy(sideMaterial);
        }

        void LateUpdate()
        {
            if(!enemy || !enemy.IsSpawned) return;
            float dt=Time.deltaTime;
            if(lastHealth>=0 && enemy.Health.Value<lastHealth-.01f)
            {
                flash=1;flinch=1;
                var hero=AstralPlayer.Local;
                Vector3 away=hero ? transform.position-hero.transform.position : -transform.forward;away.y=0;
                flinchDir=away.sqrMagnitude>.01f ? away.normalized : -transform.forward;
            }
            lastHealth=enemy.Health.Value;
            flash=Mathf.MoveTowards(flash,0,dt*4);flinch=Mathf.MoveTowards(flinch,0,dt*4);
            if(crystal) { TickCrystal(dt);return; }
            if(rig==null) return;
            Vector3 p=transform.position;
            if(!hasLast) { lastPosition=p;hasLast=true; }
            Vector3 v=(p-lastPosition)/Mathf.Max(1e-4f,dt);v.y=0;lastPosition=p;
            if(v.magnitude>25) v=Vector3.zero;
            velocity=Vector3.Lerp(velocity,v,1-Mathf.Exp(-10*dt));
            float speed=velocity.magnitude;
            var kind=enemy.Spec.Archetype;
            float s=rig.Scale*.25f;   // metres per model unit, roughly the body's size
            float t=Time.time+enemy.NetworkObjectId*.7f;
            // Defaults: a breathing body that leans into its run and bobs with its steps.
            float height=.02f*Mathf.Sin(t*2.4f)*rig.Height,pitchW=Mathf.Clamp(speed*2.2f,0,10),rollW=0,yawW=0,shieldW=0,shieldLift=0,crystalW=1,glowW=1;
            Vector3 local=transform.InverseTransformDirection(velocity);
            rollW=Mathf.Clamp(local.x*3,-10,10);pitchW=Mathf.Clamp(local.z*2.5f,-8,10);
            for(int i=0;i<4;i++) { claw[i]=.12f*Mathf.Sin(t*1.7f+i*1.3f);clawSpread[i]=0; }
            var st=enemy.Attack.Value;double now=enemy.ServerNow;
            bool fast=false;
            switch(kind)
            {
                case EnemyArchetype.KaraxHound:
                    if(st.Phase==EnemyAttackPhase.Windup)
                    {
                        // Coils back on its hind legs, claws raised, quivering; the second bite of a row coils shorter.
                        float k=Snap(1-Mathf.Clamp01((float)(st.At-now)/(st.Variant==1 ? .42f : .5f))),hold=Mathf.Clamp01(k*4-3);
                        height-=.3f*k*rig.Height;pitchW=-20*k;yawW=(st.Variant==1 ? -12 : 0)*k;for(int i=0;i<4;i++) { claw[i]=1.1f*k;clawSpread[i]=(i%2==0 ? -1 : 1)*26*k; }
                        rollW+=Mathf.Sin(Time.time*44)*3*hold;glowW=1+k;
                    }
                    else if(st.Phase==EnemyAttackPhase.Executing)
                    {
                        // Springs: stretched in the air, then down on its claws.
                        float k=Mathf.Clamp01((float)(now-st.At)/AstralEnemy.HoundLunge);
                        height+=Mathf.Sin(k*Mathf.PI)*.55f*rig.Height;pitchW=Mathf.Lerp(-22,32,k);for(int i=0;i<4;i++) claw[i]=Mathf.Lerp(1.3f,-.4f,k);glowW=2;fast=true;
                    }
                    else if(st.Phase==EnemyAttackPhase.Recovery && now<st.At)
                    {
                        // Skids, shakes its head, gathers itself.
                        float k=Mathf.Clamp01((float)(st.At-now)/.95f);
                        pitchW=9*k;height-=.2f*k*rig.Height;yawW=14*k*Mathf.Sin(Time.time*17)*k;rollW+=6*k*Mathf.Sin(Time.time*11);
                    }
                    else if(speed>2)
                    {
                        // A bounding run.
                        float b=Mathf.Sin(t*14);height+=.1f*b*rig.Height;pitchW+=7*Mathf.Cos(t*14);for(int i=0;i<4;i++) claw[i]+=.3f*b;
                    }
                    break;
                case EnemyArchetype.KaraxShield:
                {
                    bool open=st.Phase==EnemyAttackPhase.Recovery && now<st.At;
                    // Guarding: the shield claw held up before the face.
                    shieldW=-12;shieldLift=14;
                    if(st.Variant==1 && (st.Phase==EnemyAttackPhase.Windup || st.Phase==EnemyAttackPhase.Executing))
                    {
                        // Charges behind the shield: paws the floor low, then runs with it lowered like a ram.
                        bool runs=st.Phase==EnemyAttackPhase.Executing;float k=runs ? 1 : Snap(1-Mathf.Clamp01((float)(st.At-now)/1));
                        shieldW=-8;shieldLift=runs ? -6 : Mathf.Lerp(14,26,k);pitchW=runs ? 17 : -13*k;height-=(runs ? .12f : .26f*k)*rig.Height;glowW=1+k;fast=runs;
                        if(!runs) { rollW+=Mathf.Sin(Time.time*38)*2.4f*k;for(int i=0;i<4;i++) claw[i]=.5f*k*Mathf.Max(0,Mathf.Sin(Time.time*12+i*3)); }
                    }
                    else if(st.Phase==EnemyAttackPhase.Windup)
                    {
                        float k=Snap(1-Mathf.Clamp01((float)(st.At-now)/.85f));
                        shieldW=Mathf.Lerp(-12,-62,k);shieldLift=Mathf.Lerp(14,38,k);yawW=-26*k;rollW=10*k;pitchW=-8*k;glowW=1+k;
                    }
                    else if(open)
                    {
                        // The sweep carries through, then the shield hangs out to the side: its flank is open.
                        float since=(st.Variant==1 ? 2.2f : 1.8f)-(float)(st.At-now);
                        float sweep=Snap(since/.22f);
                        shieldW=Mathf.Lerp(-55,60,sweep);shieldLift=Mathf.Lerp(34,0,sweep);yawW=Mathf.Lerp(-18,22,sweep);
                        rollW=-10*sweep;height-=.06f*rig.Height*sweep;pitchW=4*sweep;
                        if(since>1.4f) { float back=Ease((since-1.4f)/.4f);shieldW=Mathf.Lerp(60,-12,back);shieldLift=Mathf.Lerp(0,14,back);yawW*=1-back;rollW*=1-back; }
                    }
                    if(sideGlow)
                    {
                        sideGlow.gameObject.SetActive(open);
                        if(open && Camera.main)
                        {
                            sideGlow.position=transform.position+Vector3.up*.8f+transform.right*1.1f;
                            sideGlow.rotation=Quaternion.LookRotation(sideGlow.position-Camera.main.transform.position);
                            sideGlow.localScale=Vector3.one*(.55f+.1f*Mathf.Sin(Time.time*9));
                        }
                    }
                    break;
                }
                default:
                    if(st.Phase==EnemyAttackPhase.Windup && st.Variant==1)
                    {
                        // Plants a crystal: settles low, the crystal on its back swells and pulses.
                        float k=Ease(1-Mathf.Clamp01((float)(st.At-now)/1.1f));
                        height-=.25f*k*rig.Height;pitchW=8*k;crystalW=1+.25f*k+.08f*Mathf.Sin(Time.time*22)*k;glowW=2.2f+Mathf.Sin(Time.time*14);
                        rollW+=Mathf.Sin(Time.time*30)*2*k;
                    }
                    else if(st.Phase==EnemyAttackPhase.Windup)
                    {
                        float k=Ease(1-Mathf.Clamp01((float)(st.At-now)/.6f));
                        pitchW=-20*k;crystalW=1+.22f*k;glowW=1+1.5f*k;height+=.1f*k*rig.Height;rollW+=Mathf.Sin(Time.time*36)*2*k;
                    }
                    else if(st.Phase==EnemyAttackPhase.Recovery && now<st.At)
                    {
                        // Recoil of the spit.
                        float k=Mathf.Clamp01((float)(st.At-now)/.7f);
                        pitchW=26*k*k-8*k;crystalW=1-.15f*k*k;height-=.14f*k*k*rig.Height;
                    }
                    break;
            }
            if(flinch>0)
            {
                Vector3 f=transform.InverseTransformDirection(flinchDir);
                pitchW+=f.z*12*flinch;rollW+=-f.x*12*flinch;height-=.05f*flinch*rig.Height;
            }
            // The body leads on stiff springs; claws, shield and crystal come after it and settle.
            float q=fast || st.Phase==EnemyAttackPhase.Recovery && now>st.At-.3 ? 1.5f : 1;
            pose.Height=high.To(height,17*q,.6f,dt);pose.Pitch=pitchS.To(pitchW,16*q,.5f,dt);pose.Roll=rollS.To(rollW,15*q,.5f,dt);pose.Yaw=yawS.To(yawW,17*q,.55f,dt);
            pose.Shield=shieldS.To(shieldW,23,.5f,dt);pose.ShieldLift=liftS.To(shieldLift,15,.45f,dt);
            pose.Crystal=swell.X==0 ? swell.X=1 : swell.To(crystalW,15,.3f,dt);pose.Glow=Mathf.Lerp(pose.Glow,glowW,1-Mathf.Exp(-14*dt));pose.Flash=flash*1.5f;
            for(int i=0;i<4;i++) { pose.Claw[i]=clawS[i].To(claw[i],15*q,.42f,dt);pose.ClawSpread[i]=spreadS[i].To(clawSpread[i],13*q,.42f,dt); }
            // Legs: planted feet on IK, short quick steps.
            if(gait==null)
            {
                gait=new CrabGait(rig.Legs);
                pose.Feet=new Vector3[rig.Legs];
            }
            float stride=rig.Height*.55f;
            gait.Lift=rig.Height*.35f;gait.Threshold=Mathf.Max(.12f,stride*(fast ? .5f : .7f));
            gait.Duration=fast ? .08f : Mathf.Lerp(.16f,.11f,Mathf.Clamp01(speed/6));gait.MaxStepping=Mathf.Max(2,rig.Legs/2);gait.Lead=.12f;
            var model=rig.Model;
            gait.Tick(i=>model.TransformPoint(rig.RestFootLocal(i)),velocity,dt,3);
            for(int i=0;i<rig.Legs;i++) pose.Feet[i]=gait.Feet[i];
            rig.Apply(pose);
        }

        static float Ease(float x) { x=Mathf.Clamp01(x);return x*x*(3-2*x); }
        static float Snap(float x) { x=Mathf.Clamp01(x);return 1-(1-x)*(1-x)*(1-x); }

        // ------------------------------------------------------------------ crystal
        void BuildCrystal()
        {
            var root=new GameObject("Karax crystal"){layer=2}.transform;root.SetParent(transform,false);
            crystal=root;
            var shader=Resources.Load<Shader>("Karax/KaraxPlanet");
            crystalMaterial=new Material(shader ? shader : Shader.Find("Standard"));
            var tex=new Texture2D(2,2);tex.SetPixels(new[]{new Color(.3f,.12f,.55f),new Color(.45f,.2f,.75f),new Color(.25f,.1f,.5f),new Color(.5f,.3f,.85f)});tex.Apply();
            crystalMaterial.mainTexture=tex;crystalMaterial.SetColor("_Tint",new Color(.75f,.4f,1));
            var mesh=CrystalMesh();
            var rng=new System.Random((int)enemy.NetworkObjectId);
            for(int i=0;i<5;i++)
            {
                var go=new GameObject("Shard"){layer=2};go.transform.SetParent(root,false);
                go.AddComponent<MeshFilter>().sharedMesh=mesh;
                var r=go.AddComponent<MeshRenderer>();r.sharedMaterial=crystalMaterial;r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                float a=i*72+(float)rng.NextDouble()*30;
                float tilt=i==0 ? 0 : 18+(float)rng.NextDouble()*20;
                go.transform.localRotation=Quaternion.Euler(0,a,0)*Quaternion.Euler(tilt,0,0);
                go.transform.localPosition=i==0 ? Vector3.zero : Quaternion.Euler(0,a,0)*Vector3.forward*.25f;
                float h=i==0 ? 1.9f : 0.9f+(float)rng.NextDouble()*.6f;
                go.transform.localScale=new Vector3(i==0 ? .45f : .28f,h,i==0 ? .45f : .28f);
            }
            var lg=new GameObject("Crystal light");lg.transform.SetParent(root,false);lg.transform.localPosition=Vector3.up*1.1f;
            crystalLight=lg.AddComponent<Light>();crystalLight.type=LightType.Point;crystalLight.color=new Color(.7f,.4f,1);crystalLight.range=4;crystalLight.intensity=.8f;crystalLight.shadows=LightShadows.None;
            var ps=new GameObject("Crystal held particles").AddComponent<ParticleSystem>();ps.transform.SetParent(root,false);
            ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=ps.main;main.loop=true;main.playOnAwake=false;main.simulationSpace=ParticleSystemSimulationSpace.World;main.maxParticles=64;main.startSpeed=0;
            var em=ps.emission;em.rateOverTime=0;var sh=ps.shape;sh.enabled=false;
            ps.GetComponent<ParticleSystemRenderer>().sharedMaterial=CosmicVisuals.Particles;ps.Play();
            inner=ps;innerBuffer=new ParticleSystem.Particle[64];
        }

        static Mesh crystalMesh;
        static Mesh CrystalMesh()
        {
            if(crystalMesh) return crystalMesh;
            // A hexagonal prism with a pointed tip, standing on its base (height 1).
            var v=new List<Vector3>();var tri=new List<int>();var uv=new List<Vector2>();
            for(int i=0;i<6;i++)
            {
                float a0=i*60*Mathf.Deg2Rad,a1=(i+1)*60*Mathf.Deg2Rad;
                Vector3 b0=new Vector3(Mathf.Cos(a0),0,Mathf.Sin(a0)),b1=new Vector3(Mathf.Cos(a1),0,Mathf.Sin(a1));
                Vector3 t0=b0*.85f+Vector3.up*.72f,t1=b1*.85f+Vector3.up*.72f,tip=Vector3.up;
                int k=v.Count;v.AddRange(new[]{b0,b1,t1,t0});uv.AddRange(new[]{new Vector2(0,0),new Vector2(1,0),new Vector2(1,1),new Vector2(0,1)});
                tri.AddRange(new[]{k,k+2,k+1,k,k+3,k+2});
                k=v.Count;v.AddRange(new[]{t0,t1,tip});uv.AddRange(new[]{new Vector2(0,0),new Vector2(1,0),new Vector2(.5f,1)});
                tri.AddRange(new[]{k,k+2,k+1});
            }
            crystalMesh=new Mesh{name="Karax crystal"};crystalMesh.SetVertices(v);crystalMesh.SetUVs(0,uv);crystalMesh.SetTriangles(tri,0);
            crystalMesh.RecalculateNormals();crystalMesh.RecalculateBounds();
            return crystalMesh;
        }

        void TickCrystal(float dt)
        {
            var boss=AstralEnemy.KaraxBoss;
            int held=0;
            float t=Time.time;
            int count=0;
            Vector3 center=crystal.position+Vector3.up*1.1f;
            if(boss && boss.KaraxMotes!=null)
                foreach(var m in boss.KaraxMotes)
                {
                    if(m.Holder!=enemy.NetworkObjectId || m.State!=KaraxMote.Held) continue;
                    held++;
                    if(count>=innerBuffer.Length) continue;
                    float a=t*1.6f+m.Id*2.4f;
                    Vector3 p=center+new Vector3(Mathf.Cos(a)*.22f,Mathf.Sin(a*1.3f)*.45f,Mathf.Sin(a)*.22f);
                    var c=KaraxArena.RuneColors[(int)m.Rune];
                    innerBuffer[count++]=new ParticleSystem.Particle{position=p,startColor=Color.Lerp(c,Color.white,.4f),startSize=.22f,remainingLifetime=10,startLifetime=10};
                }
            inner.SetParticles(innerBuffer,count);
            float grow=Mathf.Clamp01((float)(enemy.ServerNow-enemy.BornAt.Value)/.6f);
            crystal.localScale=Vector3.one*Mathf.SmoothStep(0,1,grow)*(1+.04f*Mathf.Sin(t*3));
            crystal.localRotation=Quaternion.Euler(0,t*8,0);
            var ripe=enemy.Attack.Value;
            if(ripe.Phase==EnemyAttackPhase.Windup)
            {
                float k=1-Mathf.Clamp01((float)(ripe.At-enemy.ServerNow)/AstralEnemy.CrystalWarn);
                crystal.localScale*=1+.35f*k+.09f*k*Mathf.Sin(t*(18+30*k));crystal.localRotation=Quaternion.Euler(3*k*Mathf.Sin(t*41),t*(8+90*k),3*k*Mathf.Cos(t*37));flash=Mathf.Max(flash,k*(.5f+.5f*Mathf.Sin(t*(10+26*k))));
            }
            crystalMaterial.SetFloat("_Glow",.6f+held*.35f+flash*2+.2f*Mathf.Sin(t*4));
            crystalMaterial.SetVector("_Sun",crystal.position+Vector3.up*20);
            crystalLight.intensity=.8f+held*.35f+flash*2;
        }

        // ------------------------------------------------------------------ death
        public void Die(Vector3 blow)
        {
            var parts=new List<Transform>();var owned=new List<Object>();
            Vector3 center=transform.position+Vector3.up*.6f;
            if(rig!=null) { var model=rig.Model;model.SetParent(SectorWorld.Instance ? SectorWorld.Instance.EffectsRoot : null,true);parts.Add(model);rig=null; }
            if(crystal) { crystal.SetParent(SectorWorld.Instance ? SectorWorld.Instance.EffectsRoot : null,true);parts.Add(crystal);owned.Add(crystalMaterial);crystal=null;crystalMaterial=null; }
            var spec=enemy ? enemy.Spec : null;
            Color tint=spec ? spec.Tint : new Color(.7f,.5f,1);
            if(parts.Count>0) EnemyDeathVfx.Play(parts,EnemyDeathVfx.Style.Shatter,tint,spec ? spec.BodySize : 1.2f,center,2,0,center,owned,blow);
            var arena=AstralEnemy.KaraxBoss ? AstralEnemy.KaraxBoss.GetComponent<KaraxVisual>() : null;
            arena?.Arena?.Sparks(center,tint,18);
            Destroy(this);
        }
    }
}
