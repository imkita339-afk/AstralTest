using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Astral
{
    // A real realtime spot, received by the existing Standard terrain ForwardAdd pass.
    // Its world point is immutable; parent/player motion cannot drag the pool of light.
    [DefaultExecutionOrder(500)]
    public sealed class MoonSurfaceLight : MonoBehaviour
    {
        public Vector3 ActivationPoint { get; private set; }
        public float Radius { get; private set; }
        public float Duration { get; private set; }
        public Light Spot { get; private set; }
        ParticleSystem motes;
        ParticleSystemRenderer moteRenderer;
        readonly ParticleSystem.Particle[] particleBuffer=new ParticleSystem.Particle[48];
        readonly HashSet<uint> emittedSeeds=new HashSet<uint>();
        MaterialPropertyBlock particleTint;
        static RenderTexture cookie;
        static Material cookieMaterial,moteMaterial;
        float age,opacity;
        const float Height=6,Intensity=3;
        bool initialized;
        public static MoonSurfaceLight Create(Transform parent,Vector3 point,float radius,float duration,float opacity)
        {
            var go=new GameObject("Moon / fixed surface spotlight"){layer=2};go.transform.SetParent(parent,false);
            var effect=go.AddComponent<MoonSurfaceLight>();effect.ActivationPoint=point;effect.Radius=Mathf.Max(.1f,radius);effect.Duration=Mathf.Max(.01f,duration);effect.opacity=Mathf.Clamp01(opacity);
            var source=new GameObject("Moon / real white spot"){layer=2};source.transform.SetParent(go.transform,false);
            // Runtime-created lights are realtime; lightmapBakeType is Editor-only in the player API.
            effect.Spot=source.AddComponent<Light>();effect.Spot.type=LightType.Spot;
            effect.Spot.renderMode=LightRenderMode.ForcePixel;effect.Spot.shadows=LightShadows.None;effect.Spot.color=Color.white;
            effect.Spot.range=Height+effect.Radius*2+1;
            effect.Spot.spotAngle=Mathf.Atan(effect.Radius/Height)*2*Mathf.Rad2Deg;effect.Spot.innerSpotAngle=effect.Spot.spotAngle*.76f;
            effect.Spot.cullingMask=~(1<<2);effect.Spot.cookie=Cookie();
            effect.CreateMotes();effect.initialized=true;effect.SetAge(0);effect.Anchor();return effect;
        }
        public void SetAge(float seconds)
        {
            age=Mathf.Max(0,seconds);
            float fadeIn=.25f+.75f*Mathf.Clamp01(age/.12f),fadeOut=Mathf.Clamp01((Duration-age)/.23f);
            float fade=age>=Duration ? 0 : fadeIn*fadeOut;
            if(Spot) { Spot.cookie=Cookie();Spot.intensity=Intensity*opacity*fade;Spot.enabled=Spot.intensity>.001f; }
            if(motes)
            {
                bool reduced=PlanetVfxStyle.Reduced;
                var emission=motes.emission;emission.rateOverTime=reduced ? 4 : 14;emission.enabled=age<Duration-.2f;
                var velocity=motes.velocityOverLifetime;velocity.y=new ParticleSystem.MinMaxCurve(reduced ? .08f : .18f,reduced ? .12f : .30f);
                particleTint.SetColor("_Color",new Color(1,1,1,fade));moteRenderer.SetPropertyBlock(particleTint);
            }
        }
        void LateUpdate() { if(initialized) { Anchor();ConformNewMotes(); } }
        void Anchor()
        {
            transform.SetPositionAndRotation(ActivationPoint,Quaternion.identity);
            Spot.transform.SetPositionAndRotation(ActivationPoint+Vector3.up*Height,Quaternion.LookRotation(Vector3.down,Vector3.forward));
            motes.transform.SetPositionAndRotation(ActivationPoint+Vector3.up*.055f,Quaternion.identity);
        }
        void CreateMotes()
        {
            particleTint = new MaterialPropertyBlock();
            var go=new GameObject("Moon / slow white rising motes"){layer=2};go.transform.SetParent(transform,false);
            motes=go.AddComponent<ParticleSystem>();motes.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=motes.main;main.loop=true;main.duration=2;main.startLifetime=new ParticleSystem.MinMaxCurve(1.3f,1.9f);main.startSpeed=0;
            main.startSize=new ParticleSystem.MinMaxCurve(.045f,.08f);main.startColor=new Color(1,1,1,.74f*opacity);main.maxParticles=48;main.simulationSpace=ParticleSystemSimulationSpace.World;
            var emission=motes.emission;emission.rateOverTime=PlanetVfxStyle.Reduced ? 4 : 14;
            var shape=motes.shape;shape.shapeType=ParticleSystemShapeType.Circle;shape.radius=Radius*.9f;shape.rotation=new Vector3(90,0,0);
            var velocity = motes.velocityOverLifetime;
            velocity.space = ParticleSystemSimulationSpace.World;
            // Unity requires the same curve mode on all three axes.
            var zeroVelocity = new ParticleSystem.MinMaxCurve(0f, 0f);
            bool reduced = PlanetVfxStyle.Reduced;
            velocity.x = zeroVelocity;
            velocity.y = new ParticleSystem.MinMaxCurve(reduced ? .08f : .18f, reduced ? .12f : .30f);
            velocity.z = zeroVelocity;
            velocity.enabled = true;
            var color=motes.colorOverLifetime;color.enabled=true;
            var gradient=new Gradient();gradient.SetKeys(new[]{new GradientColorKey(Color.white,0),new GradientColorKey(Color.white,1)},
                new[]{new GradientAlphaKey(0,0),new GradientAlphaKey(.8f,.16f),new GradientAlphaKey(.7f,.65f),new GradientAlphaKey(0,1)});color.color=gradient;
            var size=motes.sizeOverLifetime;size.enabled=true;size.size=new ParticleSystem.MinMaxCurve(1,new AnimationCurve(new Keyframe(0,.45f),new Keyframe(.25f,1),new Keyframe(1,.25f)));
            if(!moteMaterial) moteMaterial=Material("PlanetPolish/MoonMote");
            moteRenderer=go.GetComponent<ParticleSystemRenderer>();moteRenderer.sharedMaterial=moteMaterial;moteRenderer.shadowCastingMode=ShadowCastingMode.Off;moteRenderer.receiveShadows=false;
            AnchorMotesBeforePlay();motes.Play();motes.Emit(PlanetVfxStyle.Reduced ? 4 : 10);
        }
        void AnchorMotesBeforePlay() { motes.transform.SetPositionAndRotation(ActivationPoint+Vector3.up*.055f,Quaternion.identity); }
        void ConformNewMotes()
        {
            if(!SectorWorld.Instance) return;
            int count=motes.GetParticles(particleBuffer);bool changed=false;
            for(int i=0;i<count;i++)
            {
                var particle=particleBuffer[i];if(!emittedSeeds.Add(particle.randomSeed)) continue;
                // Birth follows the actual height field, then world-space particles rise
                // freely. Do not pull existing particles back onto the surface each frame.
                float elapsed=Mathf.Max(0,particle.startLifetime-particle.remainingLifetime);
                particle.position=SectorWorld.Instance.SurfacePoint(particle.position,.055f)+Vector3.up*particle.velocity.y*elapsed;
                particleBuffer[i]=particle;changed=true;
            }
            if(changed) motes.SetParticles(particleBuffer,count);
        }
        static RenderTexture Cookie()
        {
            if(cookie && cookie.IsCreated()) return cookie;
            if(!cookieMaterial) cookieMaterial=Material("PlanetPolish/MoonSoftCookie");
            if(!cookie)
                cookie=new RenderTexture(128,128,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear)
                { name="Moon / analytic GPU spot mask",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear,useMipMap=false,autoGenerateMips=false,hideFlags=HideFlags.HideAndDontSave };
            if(!cookie.Create()) throw new System.InvalidOperationException("Moon analytic spot render target could not be created.");
            // Analytic shader output stays entirely on the GPU. No Texture2D, CPU
            // pixels, readback or exported raster. Restore the caller's render state.
            var previous=RenderTexture.active;bool previousSrgb=GL.sRGBWrite;
            try { GL.sRGBWrite=false;Graphics.Blit(null,cookie,cookieMaterial,0); }
            finally { GL.sRGBWrite=previousSrgb;RenderTexture.active=previous; }
            Application.quitting-=ReleaseMaterials;Application.quitting+=ReleaseMaterials;return cookie;
        }
        static Material Material(string resource)
        {
            var shader=Resources.Load<Shader>(resource);
            if(!shader || !shader.isSupported)
                throw new System.InvalidOperationException("Moon shader is missing or unsupported: "+resource);
            return new Material(shader){name="Moon / "+resource,hideFlags=HideFlags.HideAndDontSave};
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ReleaseMaterials()
        {
            Application.quitting-=ReleaseMaterials;
            if(cookie) { cookie.Release();Destroy(cookie); }
            if(cookieMaterial) Destroy(cookieMaterial);
            if(moteMaterial) Destroy(moteMaterial);
            cookie=null;cookieMaterial=null;moteMaterial=null;
        }
    }
}
