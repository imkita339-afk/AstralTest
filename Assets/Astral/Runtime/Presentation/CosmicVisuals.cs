using UnityEngine;

namespace Astral
{
    public static class CosmicVisuals
    {
        public static readonly Color Background = new Color(.025f,.04f,.075f);
        public static readonly Color Mint = new Color(.45f,.95f,.82f);
        public static readonly Color Danger = new Color(1,.36f,.27f);
        static Material stone, glow;
        static Material particle;
        public static Material Particles
        {
            get
            {
                if(particle) return particle;
                particle=AstralSession.Instance && AstralSession.Instance.ParticleMaterial ? new Material(AstralSession.Instance.ParticleMaterial) : new Material(Shader.Find("Sprites/Default"));
                var texture=new Texture2D(32,32,TextureFormat.RGBA32,false);
                texture.wrapMode=TextureWrapMode.Clamp;
                for(int y=0;y<32;y++) for(int x=0;x<32;x++)
                {
                    float d=Vector2.Distance(new Vector2(x,y),new Vector2(15.5f,15.5f))/15.5f;
                    texture.SetPixel(x,y,new Color(1,1,1,Mathf.Pow(Mathf.Clamp01(1-d),2)));
                }
                texture.Apply(); particle.mainTexture=texture; return particle;
            }
        }
        public static Material Material(Color color, bool luminous = false)
        {
            if (!stone) stone = new Material(Shader.Find("Standard"));
            if (!glow) glow = new Material(Shader.Find("Unlit/Color"));
            var m = new Material(luminous ? glow : stone) { color = color };
            if (!luminous) { m.SetFloat("_Glossiness",.25f); m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor",color*.13f); }
            return m;
        }
        public static GameObject Primitive(PrimitiveType type, string name, Transform parent, Vector3 position, Vector3 scale, Color color, bool solid=true, bool luminous=false)
        {
            var go = GameObject.CreatePrimitive(type); go.name=name;
            go.transform.SetParent(parent,false); go.transform.localPosition=position; go.transform.localScale=scale;
            go.GetComponent<Renderer>().sharedMaterial=Material(color,luminous);
            if (!solid) Object.DestroyImmediate(go.GetComponent<Collider>());
            return go;
        }
        public static LineRenderer Line(string name, Transform parent, Color color, float width)
        {
            var go = new GameObject(name); go.transform.SetParent(parent,false);
            var line=go.AddComponent<LineRenderer>(); line.sharedMaterial=Material(color,true);
            line.startColor=line.endColor=color; line.startWidth=line.endWidth=width;
            line.positionCount=2; return line;
        }
        public static void Ring(LineRenderer line, Vector3 center, float radius)
        {
            line.positionCount=49;
            for(int i=0;i<49;i++) { float a=i/48f*Mathf.PI*2; line.SetPosition(i,center+new Vector3(Mathf.Cos(a)*radius,0,Mathf.Sin(a)*radius)); }
        }
        public static void Burst(Vector3 position, Color color, float radius = 1)
        {
            if (AstralSession.Instance && AstralSession.Instance.ReducedEffects) return;
            var go=new GameObject("Star burst"); go.transform.position=position;
            if(SectorWorld.Instance && SectorWorld.Instance.EffectsRoot) go.transform.SetParent(SectorWorld.Instance.EffectsRoot,true);
            var ps=go.AddComponent<ParticleSystem>(); ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear); var main=ps.main;
            main.duration=.35f; main.loop=false; main.startLifetime=.35f; main.startSpeed=radius*4; main.startSize=.09f; main.startColor=color;
            main.maxParticles=24; main.simulationSpace=ParticleSystemSimulationSpace.World;
            var emission=ps.emission; emission.rateOverTime=0;
            var shape=ps.shape; shape.shapeType=ParticleSystemShapeType.Sphere; shape.radius=.15f;
            ps.GetComponent<ParticleSystemRenderer>().sharedMaterial=Particles;
            ps.Play(); ps.Emit(18); Object.Destroy(go,1);
        }
    }
}
