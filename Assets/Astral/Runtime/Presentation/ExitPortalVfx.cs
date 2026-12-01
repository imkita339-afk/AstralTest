using UnityEngine;
using UnityEngine.Rendering;

namespace Astral
{
    // The floor exit as a light source rather than bare debug lines: a soft ground glow, a
    // feathered column, and motes spiralling up (lift) or around the vertical ring (portal).
    // Manual particles, one system, no colliders or gameplay state; reduced effects is static.
    public sealed class ExitPortalVfx : MonoBehaviour
    {
        ParticleSystem motes,glow;
        readonly ParticleSystem.Particle[] points=new ParticleSystem.Particle[64];
        readonly ParticleSystem.Particle[] halo=new ParticleSystem.Particle[3];
        LineRenderer column;
        Color accent;
        bool vertical;
        float clock,appear,seal;
        Vector3 center;
        public static ExitPortalVfx Create(Transform parent,Vector3 center,Color accent,bool vertical)
        {
            var go=new GameObject("Exit light / "+(vertical ? "portal" : "lift")){layer=2};go.transform.SetParent(parent,false);
            var vfx=go.AddComponent<ExitPortalVfx>();vfx.center=center;vfx.accent=accent;vfx.vertical=vertical;vfx.Initialize();return vfx;
        }
        ParticleSystem System(string label,int count,ParticleSystemRenderMode mode)
        {
            var go=new GameObject(label){layer=2};go.transform.SetParent(transform,false);
            var ps=go.AddComponent<ParticleSystem>();ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=ps.main;main.loop=false;main.playOnAwake=false;main.startSpeed=0;main.maxParticles=count;
            main.simulationSpace=ParticleSystemSimulationSpace.World;
            var emission=ps.emission;emission.enabled=false;var shape=ps.shape;shape.enabled=false;
            var renderer=ps.GetComponent<ParticleSystemRenderer>();renderer.sharedMaterial=CosmicVisuals.Particles;renderer.renderMode=mode;
            renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;renderer.maxParticleSize=4;
            ps.Play();return ps;
        }
        void Initialize()
        {
            glow=System("Exit ground glow",halo.Length,vertical ? ParticleSystemRenderMode.Billboard : ParticleSystemRenderMode.HorizontalBillboard);
            motes=System("Exit motes",points.Length,ParticleSystemRenderMode.Billboard);
            var go=new GameObject("Exit light column"){layer=2};go.transform.SetParent(transform,false);
            column=go.AddComponent<LineRenderer>();column.sharedMaterial=CosmicVisuals.Particles;column.useWorldSpace=true;
            column.positionCount=2;column.textureMode=LineTextureMode.Stretch;column.shadowCastingMode=ShadowCastingMode.Off;column.receiveShadows=false;
            column.alignment=LineAlignment.View;
            var gradient=new Gradient();Color top=Color.Lerp(accent,Color.white,.35f);
            gradient.SetKeys(new[]{new GradientColorKey(Color.Lerp(accent,Color.white,.6f),0),new GradientColorKey(top,.4f),new GradientColorKey(accent,1)},
                new[]{new GradientAlphaKey(.0f,0),new GradientAlphaKey(.55f,.08f),new GradientAlphaKey(.22f,.5f),new GradientAlphaKey(0,1)});
            column.colorGradient=gradient;
            column.widthCurve=new AnimationCurve(new Keyframe(0,2.4f),new Keyframe(.25f,1.1f),new Keyframe(1,.35f));
            Tick(0);
        }
        void OnEnable() { appear=0; }
        void LateUpdate()
        {
            bool reduced=PlanetVfxStyle.Reduced;
            if(!reduced) clock+=Time.deltaTime;
            appear=Mathf.MoveTowards(appear,1,Time.deltaTime/(reduced ? .01f : .8f));
            // A pending weapon evolution seals the exit: the light dims and cools until it is chosen.
            seal=Mathf.MoveTowards(seal,AstralPlayer.AnyEvolutionPending ? 1 : 0,Time.deltaTime/(reduced ? .01f : .5f));
            Tick(clock);
        }
        void Tick(float time)
        {
            bool reduced=PlanetVfxStyle.Reduced;
            float a=appear*appear*(3-2*appear)*(1-.62f*seal);
            Color light=Color.Lerp(Color.Lerp(accent,Color.white,.3f),new Color(.46f,.42f,.6f),seal*.7f);
            // Column: a feathered beam that fades upward, wider at the base.
            float height=vertical ? 7.5f : 16;
            Vector3 baseCenter=vertical ? center+Vector3.up*2.5f : center;
            column.enabled=!vertical;
            if(!vertical)
            {
                column.SetPosition(0,center+Vector3.up*.1f);column.SetPosition(1,center+Vector3.up*height*a);
                column.widthMultiplier=reduced ? 1 : .9f+.1f*Mathf.Sin(time*1.4f);
            }
            for(int i=0;i<halo.Length;i++)
            {
                Color c=light;c.a=(i==0 ? .5f : i==1 ? .28f : .16f)*a*(reduced ? .8f : 1+.12f*Mathf.Sin(time*1.7f+i));
                float size=(vertical ? 4.6f : 5.4f)*(1+i*.55f)*(reduced ? 1 : 1+.04f*Mathf.Sin(time*.9f+i*2));
                Vector3 p=vertical ? baseCenter : center+Vector3.up*(.06f+i*.02f);
                halo[i]=new ParticleSystem.Particle{position=p,startColor=c,startSize=size,remainingLifetime=1000,startLifetime=1000,randomSeed=(uint)i+11,rotation=time*(i%2==0 ? 8 : -6)};
            }
            glow.SetParticles(halo,halo.Length);
            int count=reduced ? 16 : points.Length;
            for(int i=0;i<count;i++)
            {
                float seed=i*2.399963f,cycle=Mathf.Repeat(time*.22f+i*.618034f,1);
                Vector3 p;float size;
                if(vertical)
                {
                    // Motes orbit the vertical ring and drift inward through its plane.
                    float angle=seed+time*(.8f+(i%5)*.07f),radius=2.2f*(1-.55f*cycle)+.15f*Mathf.Sin(seed*3);
                    p=baseCenter+new Vector3(Mathf.Cos(angle)*radius,Mathf.Sin(angle)*radius,Mathf.Sin(seed+time*.5f)*.35f*(1-cycle));
                    size=.07f+.05f*Mathf.Sin(cycle*Mathf.PI);
                }
                else
                {
                    // A slow helix of light rising from the lift platform.
                    float angle=seed+time*.9f+cycle*4,radius=Mathf.Lerp(2.1f,.6f,cycle);
                    p=center+new Vector3(Mathf.Cos(angle)*radius,.2f+cycle*height*.75f,Mathf.Sin(angle)*radius);
                    size=.06f+.06f*Mathf.Sin(cycle*Mathf.PI);
                }
                Color c=Color.Lerp(light,Color.white,(i%4)*.12f);c.a=Mathf.Sin(cycle*Mathf.PI)*.8f*a;
                points[i]=new ParticleSystem.Particle{position=p,startColor=c,startSize=size,remainingLifetime=1000,startLifetime=1000,randomSeed=(uint)i+1};
            }
            motes.SetParticles(points,count);
        }
    }
}
