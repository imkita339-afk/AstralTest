using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Astral
{
    // Shared, lazily created emitters for combat contacts: enemy attack landings (a ground
    // shockwave filling the exact damage radius) and weapon hits on enemies (a flash and sparks
    // thrown along the blow). One ParticleSystem each per floor, recreated with the floor.
    public static class AttackImpactVfx
    {
        static ParticleSystem shock,sparks,flash;
        struct Pending { public Vector3 Point,Direction;public Color Tint;public float Strength;public double At; }
        static readonly List<Pending> pending=new List<Pending>();
        static ParticleSystem System(ref ParticleSystem field,string label,ParticleSystemRenderMode mode,int capacity)
        {
            if(field) return field;
            var go=new GameObject(label){layer=2};
            if(SectorWorld.Instance && SectorWorld.Instance.EffectsRoot) go.transform.SetParent(SectorWorld.Instance.EffectsRoot,false);
            var ps=go.AddComponent<ParticleSystem>();ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=ps.main;main.loop=false;main.playOnAwake=false;main.duration=1;main.simulationSpace=ParticleSystemSimulationSpace.World;
            main.maxParticles=capacity;main.startSpeed=0;
            if(mode==ParticleSystemRenderMode.Stretch) main.gravityModifier=1.1f;
            var emission=ps.emission;emission.enabled=false;var shape=ps.shape;shape.enabled=false;
            var colors=ps.colorOverLifetime;colors.enabled=true;var gradient=new Gradient();
            gradient.SetKeys(new[]{new GradientColorKey(Color.white,0),new GradientColorKey(Color.white,1)},new[]{new GradientAlphaKey(1,0),new GradientAlphaKey(.6f,.4f),new GradientAlphaKey(0,1)});
            colors.color=gradient;
            var renderer=ps.GetComponent<ParticleSystemRenderer>();renderer.sharedMaterial=CosmicVisuals.Particles;renderer.renderMode=mode;
            renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;renderer.maxParticleSize=4;
            if(mode==ParticleSystemRenderMode.Stretch) { renderer.velocityScale=.05f;renderer.lengthScale=1.6f; }
            ps.Play();field=ps;return ps;
        }
        static bool Reduced => PlanetVfxStyle.Reduced;
        public static Color WeaponTint(Core.WeaponForm form) => form switch
        {
            Core.WeaponForm.Heavy => new Color(.72f,.56f,1),
            Core.WeaponForm.Sword => new Color(.6f,.92f,1),
            Core.WeaponForm.Twin => new Color(1,.7f,.42f),
            Core.WeaponForm.Emitter => new Color(.55f,1,.82f),
            Core.WeaponForm.Aegis => new Color(1,.86f,.5f),
            Core.WeaponForm.Imprint => new Color(.74f,.5f,1),
            Core.WeaponForm.Bow => new Color(.7f,.6f,1),
            _ => new Color(.92f,.68f,.42f)
        };

        // Enemy attack landing: the full damage radius flashes once, then a ring of dust runs outward.
        public static void Shock(Vector3 point,float radius,Color tint)
        {
            var ps=System(ref shock,"Enemy attack shockwaves",ParticleSystemRenderMode.HorizontalBillboard,160);
            var ground=SectorWorld.Instance ? SectorWorld.Instance.SurfacePoint(point,.08f) : point;
            Color core=Color.Lerp(tint,Color.white,.35f);core.a=.75f;
            ps.Emit(new ParticleSystem.EmitParams{position=ground,startLifetime=.22f,startSize=radius*2.1f,startColor=core},1);
            Color ring=tint;ring.a=.55f;
            ps.Emit(new ParticleSystem.EmitParams{position=ground,startLifetime=.35f,startSize=radius*2.5f,startColor=ring},1);
            int count=Reduced ? 8 : 22;
            var dust=System(ref sparks,"Combat sparks",ParticleSystemRenderMode.Stretch,260);
            for(int i=0;i<count;i++)
            {
                float a=i*Mathf.PI*2/count;Vector3 radial=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                Color c=Color.Lerp(tint,new Color(1,.85f,.6f),Random.value*.5f);c.a=.85f;
                dust.Emit(new ParticleSystem.EmitParams{position=ground+radial*radius*.35f,velocity=radial*(radius*2.6f)+Vector3.up*Random.Range(1f,2.5f),
                    startLifetime=Random.Range(.25f,.4f),startSize=Random.Range(.06f,.11f),startColor=c},1);
            }
        }

        // Weapon contact on an enemy. Scheduled when the contact frame lies in the future (hammer).
        public static void Hit(Vector3 point,Vector3 direction,Color tint,float strength,float startsIn=0)
        {
            if(startsIn>.005f) { pending.Add(new Pending{Point=point,Direction=direction,Tint=tint,Strength=strength,At=Time.timeAsDouble+startsIn});Driver.Ensure();return; }
            var f=System(ref flash,"Combat hit flashes",ParticleSystemRenderMode.Billboard,48);
            Color white=Color.Lerp(tint,Color.white,.7f);white.a=.95f;
            f.Emit(new ParticleSystem.EmitParams{position=point,startLifetime=.09f,startSize=.9f*strength,startColor=white},1);
            Color halo=tint;halo.a=.6f;
            f.Emit(new ParticleSystem.EmitParams{position=point,startLifetime=.2f,startSize=1.5f*strength,startColor=halo},1);
            var s=System(ref sparks,"Combat sparks",ParticleSystemRenderMode.Stretch,260);
            Vector3 d=direction.sqrMagnitude>.001f ? direction.normalized : Vector3.forward;
            int count=Mathf.RoundToInt((Reduced ? 3 : 9)*Mathf.Lerp(1,1.8f,strength-1));
            for(int i=0;i<count;i++)
            {
                Vector3 v=(d*1.3f+Random.insideUnitSphere*.9f+Vector3.up*.35f).normalized*Random.Range(4f,9f)*Mathf.Sqrt(strength);
                Color c=Color.Lerp(white,tint,Random.value*.6f);c.a=1;
                s.Emit(new ParticleSystem.EmitParams{position=point,velocity=v,startLifetime=Random.Range(.12f,.26f),startSize=Random.Range(.035f,.07f)*strength,startColor=c},1);
            }
        }

        sealed class Driver : MonoBehaviour
        {
            static Driver instance;
            public static void Ensure()
            {
                if(instance) return;
                var go=new GameObject("Combat impact scheduler"){hideFlags=HideFlags.HideInHierarchy};
                Object.DontDestroyOnLoad(go);instance=go.AddComponent<Driver>();
            }
            void Update()
            {
                for(int i=pending.Count-1;i>=0;i--)
                {
                    if(Time.timeAsDouble<pending[i].At) continue;
                    var p=pending[i];pending.RemoveAt(i);
                    if(Time.timeAsDouble-p.At<.3f) Hit(p.Point,p.Direction,p.Tint,p.Strength);
                }
            }
        }
    }
}
