using UnityEngine;
using UnityEngine.Rendering;

namespace Astral
{
    // Localized emissions make the scenery's sources legible: tomb souls, cap spores, tank vapour.
    public sealed class EnvironmentFlux : MonoBehaviour
    {
        public enum Source { Soul, Spores, Vent }
        ParticleSystem motes;
        readonly ParticleSystem.Particle[] points=new ParticleSystem.Particle[36];
        readonly LineRenderer[] streams=new LineRenderer[2];
        static readonly Material[] sourceMaterials=new Material[3];
        Color tint;
        Source kind;
        float clock,phase;
        bool hidden;
        const float FarVisible=80,NearUpdate=38;
        public static void FromProp(Transform parent,Transform prop,Source source)
        {
            if(!prop) return;
            // Local meters on the authored lid fracture, radial gill and valve spindle.
            Vector3 port;Color color;
            switch(source)
            {
                case Source.Soul: port=new Vector3(-.035f,1.11f,.33f);color=new Color(.78f,.59f,1);break;
                case Source.Spores: port=new Vector3(1.68f,4.78f,.20f);color=new Color(.99f,.73f,.34f);break;
                default: port=new Vector3(0,2.64f,0);color=new Color(.56f,.73f,.54f);break;
            }
            Create(parent,prop.TransformPoint(port),color,source);
        }
        public static void Create(Transform parent,Vector3 position,Color tint,bool falling=false)
            => Create(parent,position,tint,falling ? Source.Spores : Source.Soul);
        public static void Create(Transform parent,Vector3 position,Color tint,Source kind)
        {
            var go=new GameObject(kind==Source.Spores ? "Luminous cap spores" : kind==Source.Vent ? "Tank vent" : "Rising environmental current");
            go.transform.SetParent(parent,false);go.transform.position=position;
            var source=go.AddComponent<EnvironmentFlux>();source.tint=tint;source.kind=kind;
            source.phase=Mathf.Repeat(position.x*.63f+position.z*.41f,6.28f);source.Initialize();
        }
        static Material SourceMaterial(Source source)
        {
            int index=(int)source;
            if(!sourceMaterials[index])
            {
                sourceMaterials[index]=new Material(Resources.Load<Shader>("PropEmission"));
                sourceMaterials[index].SetFloat("_Shape",index);
            }
            return sourceMaterials[index];
        }
        void Initialize()
        {
            motes=gameObject.AddComponent<ParticleSystem>();motes.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=motes.main;main.loop=false;main.playOnAwake=false;main.startSpeed=0;main.maxParticles=36;main.simulationSpace=ParticleSystemSimulationSpace.Local;main.cullingMode=ParticleSystemCullingMode.AlwaysSimulate;
            var emission=motes.emission;emission.enabled=false;var shape=motes.shape;shape.enabled=false;
            var renderer=motes.GetComponent<ParticleSystemRenderer>();renderer.sharedMaterial=kind==Source.Soul ? CosmicVisuals.Particles : SourceMaterial(kind);renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;motes.Play();
            for(int i=0;kind==Source.Soul && i<streams.Length;i++)
            {
                var go=new GameObject("Curling luminous gas");go.transform.SetParent(transform,false);
                var line=go.AddComponent<LineRenderer>();line.sharedMaterial=SourceMaterial(Source.Soul);line.useWorldSpace=false;line.positionCount=18;
                line.startWidth=i==0 ? .24f : .085f;line.endWidth=.024f;line.shadowCastingMode=ShadowCastingMode.Off;
                var gradient=new Gradient();gradient.SetKeys(new[]{new GradientColorKey(tint,0),new GradientColorKey(Color.Lerp(tint,Color.white,.48f),.56f),new GradientColorKey(tint,1)},new[]{new GradientAlphaKey(0,0),new GradientAlphaKey(.58f,.18f),new GradientAlphaKey(.42f,.59f),new GradientAlphaKey(0,1)});line.colorGradient=gradient;streams[i]=line;
            }
            Tick();
        }
        void LateUpdate()
        {
            if(!AstralSession.Instance || !AstralSession.Instance.ReducedEffects) clock+=Time.deltaTime;
            var view=Camera.main;
            if(view)
            {
                // Small sources: hidden beyond reading distance, half-rate in the middle ground.
                float distance=Vector3.Distance(view.transform.position,transform.position);
                bool far=distance>FarVisible;
                if(far!=hidden)
                {
                    hidden=far;motes.GetComponent<ParticleSystemRenderer>().enabled=!far;
                    foreach(var line in streams) if(line) line.enabled=!far;
                }
                if(far || distance>NearUpdate && ((Time.frameCount+(int)(phase*100))&1)==1) return;
            }
            Tick();
        }
        Vector3 SoulSpine(float h)
        {
            float bend=h*3.9f+phase+clock*.34f;
            return new Vector3(Mathf.Sin(bend)*h*.56f,h*3.15f,Mathf.Sin(bend*.83f)*h*.34f);
        }
        void Tick()
        {
            bool reduced=PlanetVfxStyle.Reduced;
            int count=reduced ? 6 : kind==Source.Vent ? 15 : kind==Source.Soul ? 19 : points.Length;
            float rate=kind==Source.Vent ? .42f : kind==Source.Spores ? .14f : .20f;
            for(int i=0;i<count;i++)
            {
                float cycle=Mathf.Repeat(clock*rate+i*.618034f+phase,1),angle=i*2.399963f+phase;
                Vector3 radial=new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle));
                float size,alpha;Vector3 p;
                if(kind==Source.Spores)
                {
                    p=radial*(.34f+.18f*(i%5))+Vector3.down*cycle*2.6f;
                    p+=Vector3.right*(cycle*.53f)+radial*Mathf.Sin(cycle*5+angle)*.17f;
                    size=.10f+.022f*(i%4);alpha=.70f;
                }
                else if(kind==Source.Vent)
                {
                    p=Vector3.up*(cycle*1.7f)+radial*(.04f+cycle*.43f)+Vector3.right*(cycle*cycle*.90f);
                    size=.24f+1.03f*cycle;alpha=.45f;
                }
                else
                {
                    p=SoulSpine(cycle)+radial*(.04f+.14f*cycle);
                    size=.10f+.09f*Mathf.Sin(Mathf.PI*cycle);alpha=.33f;
                }
                var color=tint;color.a=Mathf.Sin(cycle*Mathf.PI)*alpha*(reduced ? .55f : 1);
                points[i]=new ParticleSystem.Particle{position=p,startColor=color,startSize=size,remainingLifetime=1000,startLifetime=1000,randomSeed=(uint)i+1};
            }
            motes.SetParticles(points,count);
            if(kind!=Source.Soul) return;
            for(int k=0;k<streams.Length;k++)
            {
                streams[k].enabled=!hidden && (!reduced || k==0);if(!streams[k].enabled) continue;
                for(int j=0;j<18;j++)
                {
                    float h=j/17f;
                    streams[k].SetPosition(j,SoulSpine(h)+Vector3.right*(k*.18f*Mathf.Sin(h*8+phase)));
                }
            }
        }
    }
}
