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
        float gait,stride,crouch,pitch,roll,claw,shield,glow=1,flash,lastHealth=-1;
        Vector3 lastPosition;bool hasLast;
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
            if(lastHealth>=0 && enemy.Health.Value<lastHealth-.01f) flash=1;
            lastHealth=enemy.Health.Value;
            flash=Mathf.MoveTowards(flash,0,dt*4);
            if(crystal) { TickCrystal(dt);return; }
            if(rig==null) return;
            Vector3 p=transform.position;
            if(!hasLast) { lastPosition=p;hasLast=true; }
            Vector3 v=(p-lastPosition)/Mathf.Max(1e-4f,dt);v.y=0;lastPosition=p;
            float speed=Mathf.Min(v.magnitude,12);
            var kind=enemy.Spec.Archetype;
            float cadence=kind==EnemyArchetype.KaraxHound ? 3.2f : kind==EnemyArchetype.KaraxShield ? 2.2f : 2.6f;
            gait+=speed*cadence*dt;
            float wantStride=Mathf.Clamp01(speed/3),wantCrouch=0,wantPitch=0,wantRoll=0,wantClaw=0,wantShield=0,wantGlow=1;
            var st=enemy.Attack.Value;double now=enemy.ServerNow;
            switch(kind)
            {
                case EnemyArchetype.KaraxHound:
                    if(st.Phase==EnemyAttackPhase.Windup) { float k=1-Mathf.Clamp01((float)(st.At-now)/.5f);wantCrouch=.18f*k;wantPitch=-12*k;wantClaw=.6f*k;wantGlow=1+k; }
                    else if(st.Phase==EnemyAttackPhase.Executing) { wantPitch=18;wantClaw=1;wantStride=1;gait+=dt*20;wantGlow=2; }
                    break;
                case EnemyArchetype.KaraxShield:
                {
                    bool open=st.Phase==EnemyAttackPhase.Recovery && now<st.At;
                    if(st.Phase==EnemyAttackPhase.Windup) { float k=1-Mathf.Clamp01((float)(st.At-now)/.85f);wantShield=-35*k;wantPitch=-6*k;wantRoll=6*k;wantGlow=1+k; }
                    else if(open) { float k=Mathf.Clamp01((float)(st.At-now)/1.8f);wantShield=55*Mathf.Min(1,k*3);wantRoll=-8;wantCrouch=.08f; }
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
                    if(st.Phase==EnemyAttackPhase.Windup && st.Variant==1) { wantCrouch=.15f;wantPitch=10;wantGlow=2.5f+Mathf.Sin(Time.time*14);wantStride=0; }
                    else if(st.Phase==EnemyAttackPhase.Windup) { float k=1-Mathf.Clamp01((float)(st.At-now)/.6f);wantPitch=-10*k;wantGlow=1+1.5f*k; }
                    break;
            }
            float s=1-Mathf.Exp(-12*dt);
            stride=Mathf.Lerp(stride,wantStride,s);crouch=Mathf.Lerp(crouch,wantCrouch,s);pitch=Mathf.Lerp(pitch,wantPitch,s);roll=Mathf.Lerp(roll,wantRoll,s);
            claw=Mathf.Lerp(claw,wantClaw,s);shield=Mathf.Lerp(shield,wantShield,s);glow=Mathf.Lerp(glow,wantGlow,s);
            rig.Apply(gait,stride,crouch,pitch,roll,claw,shield,glow,flash*1.5f);
        }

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
