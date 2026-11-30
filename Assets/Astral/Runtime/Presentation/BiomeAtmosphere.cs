using System;
using Astral.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace Astral
{
    // Persistent local fog banks and motes. No colliders, lights, random frame allocations or network objects.
    public sealed class BiomeAtmosphere : MonoBehaviour
    {
        ParticleSystem fog,motes;
        ParticleSystem.Particle[] fogParticles,moteParticles;
        Vector3[] anchors;
        Material fogMaterial;
        BiomeId biome;
        bool boundary;
        float clock;
        float visualOpacity=1;
        Bounds extent;
        int frameOffset;
        bool hidden;
        Vector3 viewer;
        // Beyond this the fog banks are hidden; between Near and Far they update at a lower rate.
        const float NearUpdate=55,FarVisible=135;
        public void SetVisualOpacity(float value)
        {
            value=Mathf.Clamp01(value);if(Mathf.Abs(value-visualOpacity)<.00001f)return;
            visualOpacity=value;if(fog && fogParticles!=null)Tick(clock);
        }
        public static BiomeAtmosphere Create(Transform parent,Vector3[] points,BiomeId biome,bool boundary)
        {
            var go=new GameObject(boundary ? "Drifting contact and upper fog" : "Biome drifting atmosphere");go.transform.SetParent(parent,false);
            var effect=go.AddComponent<BiomeAtmosphere>();effect.anchors=points;effect.biome=biome;effect.boundary=boundary;effect.Initialize();return effect;
        }
        ParticleSystem System(string label,Material material,int count)
        {
            var go=new GameObject(label);go.transform.SetParent(transform,false);
            var ps=go.AddComponent<ParticleSystem>();ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=ps.main;main.loop=false;main.playOnAwake=false;main.startSpeed=0;main.maxParticles=count;
            main.simulationSpace=ParticleSystemSimulationSpace.World;main.cullingMode=ParticleSystemCullingMode.AlwaysSimulate;
            var emission=ps.emission;emission.enabled=false;var shape=ps.shape;shape.enabled=false;
            var renderer=ps.GetComponent<ParticleSystemRenderer>();renderer.sharedMaterial=material;renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;
            renderer.maxParticleSize=.8f;ps.Play();return ps;
        }
        void Initialize()
        {
            fogMaterial=new Material(Resources.Load<Shader>("AstralMist"));
            fogParticles=new ParticleSystem.Particle[anchors.Length*(boundary ? 2 : 10)];
            fog=System("Soft volume fog",fogMaterial,fogParticles.Length);
            if(!boundary) { moteParticles=new ParticleSystem.Particle[80];motes=System("Moving spores, souls and embers",CosmicVisuals.Particles,80); }
            if(Camera.main) Camera.main.depthTextureMode|=DepthTextureMode.Depth;
            extent=new Bounds(anchors.Length>0 ? anchors[0] : transform.position,Vector3.zero);
            foreach(var a in anchors) extent.Encapsulate(a);
            extent.Expand(new Vector3(24,28,24));
            frameOffset=(GetInstanceID()&0x7fffffff)%3;
            Tick(0);
        }
        void LateUpdate()
        {
            if(!AstralSession.Instance || !AstralSession.Instance.ReducedEffects) clock+=Time.deltaTime;
            var view=Camera.main;
            if(view)
            {
                float distance=Mathf.Sqrt(extent.SqrDistance(view.transform.position));
                bool far=distance>FarVisible;
                if(far!=hidden)
                {
                    hidden=far;
                    foreach(var r in GetComponentsInChildren<ParticleSystemRenderer>()) r.enabled=!far;
                }
                if(far) return;
                // Slow drift: distant banks look identical at a third of the update rate.
                if(distance>NearUpdate && (Time.frameCount+frameOffset)%3!=0) return;
            }
            Tick(clock);
        }
        void Tick(float time)
        {
            bool fungus=biome==BiomeId.Mycelium,waste=biome==BiomeId.WasteChute;
            bool reduced=PlanetVfxStyle.Reduced;
            var player=AstralPlayer.Local;
            Vector3 focus=player ? player.transform.position : Vector3.zero;
            viewer=Camera.main ? Camera.main.transform.position : focus+Vector3.up*1000;
            Color tint=waste ? new Color(.28f,.36f,.35f,.26f) : fungus ? new Color(.4f,.34f,.5f,.26f) : new Color(.44f,.34f,.59f,.3f);
            for(int i=0;i<fogParticles.Length;i++)
            {
                float seed=i*2.399963f;
                Vector3 point=anchors[boundary ? i/2 : i/10];
                bool upper=boundary && i%2==1;
                Vector3 drift=new Vector3(Mathf.Sin(seed+time*.15f),0,Mathf.Cos(seed*.7f+time*.12f));
                if(!boundary) point+=new Vector3(Mathf.Cos(seed)*9,0,Mathf.Sin(seed)*9);
                point+=drift*(upper ? 1.5f : .8f)+Vector3.up*(upper ? 10+Mathf.Sin(seed)*4 : .65f+Mathf.Sin(seed+time*.21f)*.18f);
                float size=upper ? 14 : boundary ? 5 : 5.5f;
                var color=tint;color.a=(boundary ? upper ? .13f : .19f : .075f)*(reduced ? .45f : 1)*visualOpacity;
                if(player && !boundary) color.a*=NearPlayerFade(point,focus);
                // A camera inside a fog sprite sees a flat sheet: thin the bank as it is approached.
                color.a*=Mathf.Clamp01((Vector3.Distance(point,viewer)-size*.3f)/(size*.6f));
                fogParticles[i]=new ParticleSystem.Particle{position=point,startColor=color,startSize=size,remainingLifetime=1000,startLifetime=1000,randomSeed=(uint)i+1};
            }
            fog.SetParticles(fogParticles,fogParticles.Length);
            if(!motes) return;
            int count=reduced ? moteParticles.Length/4 : moteParticles.Length;
            for(int i=0;i<count;i++)
            {
                float seed=i*2.399963f,cycle=Mathf.Repeat(time*(waste ? .16f : .065f)+i*.618034f,1);
                Vector3 center=anchors[0];float r=2+(i%13)*.8f;
                Vector3 p=center+new Vector3(Mathf.Cos(seed)*r+Mathf.Sin(time*.4f+seed)*.5f,waste ? 9*(1-cycle) : .3f+cycle*6,Mathf.Sin(seed)*r+Mathf.Cos(time*.35f+seed)*.5f);
                var color=waste ? new Color(1,.58f,.16f,1) : fungus ? new Color(.72f,.87f,.44f,1) : new Color(.77f,.6f,1,1);
                color.a=Mathf.Sin(cycle*Mathf.PI)*.32f*visualOpacity*(player ? NearPlayerFade(p,focus) : 1);
                moteParticles[i]=new ParticleSystem.Particle{position=p,startColor=color,startSize=waste ? .045f : .06f+Mathf.Sin(seed)*.025f,remainingLifetime=1000,startLifetime=1000,randomSeed=(uint)i+1};
            }
            motes.SetParticles(moteParticles,count);
        }
        // Keep airborne dust behind the fight. Gate mist still communicates its traversal state.
        static float NearPlayerFade(Vector3 point,Vector3 focus)
        {
            float x=point.x-focus.x,z=point.z-focus.z;
            return Mathf.Lerp(.24f,1,Mathf.SmoothStep(0,1,Mathf.InverseLerp(9,64,x*x+z*z)));
        }
        void OnDestroy() { if(fogMaterial) Destroy(fogMaterial); }
    }
}
