using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Astral
{
    // Shared building blocks for enemy movement and projectile effects (EnemyMotionVfx, EnemyLobVfx,
    // CemeteryLaserVisual). Particles go into a handful of world-space systems that live under the
    // floor's effects root, so a floor change clears them. Presentation only: nothing here touches gameplay.
    internal static class EnemyVfxKit
    {
        internal enum Fx { Mote, Spark, Dust, Debris, Flash }

        static Material glow,soft,streak,wing,glob;
        static Mesh quad;
        static ParticleSystem motes,sparks,dust,debris,flashes;
        static readonly int TintId=Shader.PropertyToID("_Tint"),IntensityId=Shader.PropertyToID("_Intensity");

        internal static bool Reduced => PlanetVfxStyle.Reduced;
        // Emission budget: the reduced-effects setting keeps roughly a third of the particles.
        internal static float Budget => Reduced ? .35f : 1;

        static Material Load(ref Material field,string name)
        {
            if(field) return field;
            var shader=Resources.Load<Shader>("EnemyVfx/"+name);
            if(!shader || !shader.isSupported) { Debug.LogWarning("Enemy VFX shader unavailable: "+name);return field=CosmicVisuals.Particles; }
            return field=new Material(shader){name="Enemy VFX / "+name,hideFlags=HideFlags.HideAndDontSave};
        }
        internal static Material Glow => Load(ref glow,"Glow");
        internal static Material Soft => Load(ref soft,"Soft");
        internal static Material Streak => Load(ref streak,"Streak");
        internal static Material Wing => Load(ref wing,"WingBlur");
        internal static Material Glob => Load(ref glob,"Glob");

        internal static Mesh Quad
        {
            get
            {
                if(quad) return quad;
                quad=new Mesh{name="Enemy VFX quad",hideFlags=HideFlags.HideAndDontSave};
                quad.vertices=new[]{new Vector3(-.5f,-.5f,0),new Vector3(.5f,-.5f,0),new Vector3(.5f,.5f,0),new Vector3(-.5f,.5f,0)};
                quad.uv=new[]{Vector2.zero,Vector2.right,Vector2.one,Vector2.up};
                quad.triangles=new[]{0,2,1,0,3,2};
                quad.RecalculateNormals();quad.RecalculateBounds();
                return quad;
            }
        }

        // Only effects near the camera are worth their particles.
        internal static bool Near(Vector3 point,float range=48)
        {
            var view=Camera.main;
            return view && (view.transform.position-point).sqrMagnitude<range*range;
        }

        internal static float Ground(Vector3 point) => SectorWorld.Instance ? SectorWorld.Instance.HeightAt(point) : 0;
        internal static Vector3 Surface(Vector3 point,float lift=.04f) => SectorWorld.Instance ? SectorWorld.Instance.SurfacePoint(point,lift) : new Vector3(point.x,lift,point.z);

        internal static void Emit(Fx fx,Vector3 position,Vector3 velocity,float life,float size,Color color)
        {
            var system=fx switch { Fx.Mote => Motes, Fx.Spark => Sparks, Fx.Dust => Dusts, Fx.Debris => Debris, _ => Flashes };
            system.Emit(new ParticleSystem.EmitParams{position=position,velocity=velocity,startLifetime=Mathf.Max(.02f,life),startSize=size,startColor=color,
                rotation=Random.Range(0,360f),angularVelocity=fx==Fx.Debris ? Random.Range(-540,540f) : fx==Fx.Dust ? Random.Range(-40,40f) : 0},1);
        }

        // A short burst of n particles in a cone/sphere around a direction (zero direction: any way).
        internal static void Burst(Fx fx,int count,Vector3 position,Vector3 direction,float spread,Vector2 speed,Vector2 life,Vector2 size,Color a,Color b,float jitter=0)
        {
            count=Mathf.Max(1,Mathf.RoundToInt(count*Budget));
            for(int i=0;i<count;i++)
            {
                Vector3 way=direction.sqrMagnitude>1e-4f ? (direction.normalized+Random.insideUnitSphere*spread).normalized : Random.onUnitSphere;
                Emit(fx,position+Random.insideUnitSphere*jitter,way*Random.Range(speed.x,speed.y),Random.Range(life.x,life.y),Random.Range(size.x,size.y),Color.Lerp(a,b,Random.value));
            }
        }

        static ParticleSystem Motes => System(ref motes,"Enemy VFX motes",Glow,false,1400,0,new AnimationCurve(new Keyframe(0,1),new Keyframe(1,.15f)),Fade(.2f,1,.65f,0),.6f);
        static ParticleSystem Sparks => System(ref sparks,"Enemy VFX sparks",Glow,true,1100,1.15f,new AnimationCurve(new Keyframe(0,1),new Keyframe(1,.35f)),Fade(1,1,.6f,0),.2f);
        static ParticleSystem Dusts => System(ref dust,"Enemy VFX dust",Soft,false,1100,-.035f,new AnimationCurve(new Keyframe(0,.45f),new Keyframe(.35f,1.05f),new Keyframe(1,1.6f)),Fade(0,1,.6f,0),1.6f);
        static ParticleSystem Debris => System(ref debris,"Enemy VFX debris",Soft,false,700,1.7f,new AnimationCurve(new Keyframe(0,1),new Keyframe(1,.7f)),Fade(1,1,.85f,0),.1f);
        static ParticleSystem Flashes => System(ref flashes,"Enemy VFX flashes",Glow,false,160,0,new AnimationCurve(new Keyframe(0,.55f),new Keyframe(.25f,1),new Keyframe(1,1.35f)),Fade(1,1,.35f,0),0);

        // Alpha over lifetime, keyed at birth, 12%, 55% and death.
        static Gradient Fade(float start,float peak,float middle,float end)
        {
            var g=new Gradient();
            g.SetKeys(new[]{new GradientColorKey(Color.white,0),new GradientColorKey(Color.white,1)},
                new[]{new GradientAlphaKey(start,0),new GradientAlphaKey(peak,.12f),new GradientAlphaKey(middle,.55f),new GradientAlphaKey(end,1)});
            return g;
        }

        static ParticleSystem System(ref ParticleSystem field,string label,Material material,bool stretch,int capacity,float gravity,AnimationCurve size,Gradient fade,float drag)
        {
            if(field) return field;
            var go=new GameObject(label){layer=2};
            if(SectorWorld.Instance && SectorWorld.Instance.EffectsRoot) go.transform.SetParent(SectorWorld.Instance.EffectsRoot,false);
            var ps=go.AddComponent<ParticleSystem>();ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=ps.main;main.loop=false;main.playOnAwake=false;main.duration=1;main.simulationSpace=ParticleSystemSimulationSpace.World;
            main.maxParticles=capacity;main.startSpeed=0;main.gravityModifier=gravity;main.scalingMode=ParticleSystemScalingMode.Hierarchy;
            var emission=ps.emission;emission.enabled=false;var shape=ps.shape;shape.enabled=false;
            var colors=ps.colorOverLifetime;colors.enabled=true;colors.color=fade;
            var sizes=ps.sizeOverLifetime;sizes.enabled=true;sizes.size=new ParticleSystem.MinMaxCurve(1,size);
            if(drag>0) { var limit=ps.limitVelocityOverLifetime;limit.enabled=true;limit.limit=1000;limit.dampen=0;limit.drag=drag;limit.multiplyDragByParticleSize=false;limit.multiplyDragByParticleVelocity=false; }
            var renderer=ps.GetComponent<ParticleSystemRenderer>();renderer.sharedMaterial=material;
            renderer.renderMode=stretch ? ParticleSystemRenderMode.Stretch : ParticleSystemRenderMode.Billboard;
            if(stretch) { renderer.velocityScale=.045f;renderer.lengthScale=1.2f; }
            renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;renderer.maxParticleSize=3;
            renderer.sortingFudge=material==Soft ? 2 : 0;
            ps.Play();field=ps;return ps;
        }

        // A camera-facing light (projectile cores, drill heat, charge glows) owned by one effect.
        internal sealed class Halo
        {
            readonly Transform node;
            readonly MeshRenderer renderer;
            readonly MaterialPropertyBlock block=new MaterialPropertyBlock();
            internal Halo(string name,Transform parent)
            {
                var go=new GameObject(name){layer=2};node=go.transform;node.SetParent(parent,false);
                go.AddComponent<MeshFilter>().sharedMesh=Quad;
                renderer=go.AddComponent<MeshRenderer>();renderer.sharedMaterial=Glow;
                renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;
                renderer.lightProbeUsage=LightProbeUsage.Off;renderer.reflectionProbeUsage=ReflectionProbeUsage.Off;
                go.SetActive(false);
            }
            internal void Show(Vector3 position,float size,Color color,float intensity=1)
            {
                if(!node) return;
                if(size<=.001f || intensity<=.001f) { Hide();return; }
                if(!node.gameObject.activeSelf) node.gameObject.SetActive(true);
                var view=Camera.main;
                node.position=position;
                if(view) node.rotation=Quaternion.LookRotation(position-view.transform.position,view.transform.up);
                Vector3 parentScale=node.parent ? node.parent.lossyScale : Vector3.one;
                node.localScale=new Vector3(size/Mathf.Max(1e-4f,parentScale.x),size/Mathf.Max(1e-4f,parentScale.y),1);
                block.SetColor(TintId,color);block.SetFloat(IntensityId,intensity);renderer.SetPropertyBlock(block);
            }
            internal void Hide() { if(node && node.gameObject.activeSelf) node.gameObject.SetActive(false); }
            internal void Destroy() { if(node) Object.Destroy(node.gameObject); }
        }

        internal static LineRenderer Ribbon(string name,Transform parent,int points)
        {
            var go=new GameObject(name){layer=2};go.transform.SetParent(parent,false);
            var line=go.AddComponent<LineRenderer>();line.sharedMaterial=Streak;line.useWorldSpace=true;
            line.positionCount=points;line.numCapVertices=2;line.textureMode=LineTextureMode.Stretch;line.alignment=LineAlignment.View;
            line.shadowCastingMode=ShadowCastingMode.Off;line.receiveShadows=false;line.enabled=false;
            return line;
        }

        internal static Gradient Gradient(params (float at,Color color)[] keys)
        {
            var g=new Gradient();
            var c=new GradientColorKey[keys.Length];var a=new GradientAlphaKey[keys.Length];
            for(int i=0;i<keys.Length;i++) { c[i]=new GradientColorKey(keys[i].color,keys[i].at);a[i]=new GradientAlphaKey(keys[i].color.a,keys[i].at); }
            g.SetKeys(c,a);return g;
        }

        // Fading light pools left on the ground (acid, spores). Pooled quads lying on the surface.
        struct Pool { public Transform Node;public MeshRenderer Renderer;public Color Color;public float Born,Life,Radius;public bool Busy; }
        static readonly List<Pool> pools=new List<Pool>();
        static readonly MaterialPropertyBlock poolBlock=new MaterialPropertyBlock();
        internal static void GroundGlow(Vector3 point,float radius,Color color,float life)
        {
            if(Reduced) life*=.6f;
            int slot=-1;
            for(int i=0;i<pools.Count;i++) if(!pools[i].Busy || !pools[i].Node) { slot=i;break; }
            if(slot<0) { if(pools.Count>=14) slot=0; else { pools.Add(default);slot=pools.Count-1; } }
            var p=pools[slot];
            if(!p.Node)
            {
                var go=new GameObject("Enemy VFX ground glow"){layer=2};
                if(SectorWorld.Instance && SectorWorld.Instance.EffectsRoot) go.transform.SetParent(SectorWorld.Instance.EffectsRoot,false);
                go.AddComponent<MeshFilter>().sharedMesh=Quad;
                p.Renderer=go.AddComponent<MeshRenderer>();p.Renderer.sharedMaterial=Glow;
                p.Renderer.shadowCastingMode=ShadowCastingMode.Off;p.Renderer.receiveShadows=false;
                p.Node=go.transform;
            }
            Vector3 surface=Surface(point,.05f);
            p.Node.gameObject.SetActive(true);
            p.Node.SetPositionAndRotation(surface,Quaternion.Euler(90,Random.Range(0,360f),0));
            p.Node.localScale=Vector3.one*radius*2;
            p.Color=color;p.Born=Time.time;p.Life=life;p.Radius=radius;p.Busy=true;
            pools[slot]=p;
            Driver.Ensure();
        }

        sealed class Driver : MonoBehaviour
        {
            static Driver instance;
            internal static void Ensure()
            {
                if(instance) return;
                var go=new GameObject("Enemy VFX driver"){hideFlags=HideFlags.HideInHierarchy};
                Object.DontDestroyOnLoad(go);instance=go.AddComponent<Driver>();
            }
            void LateUpdate()
            {
                float now=Time.time;
                for(int i=0;i<pools.Count;i++)
                {
                    var p=pools[i];
                    if(!p.Busy || !p.Node) continue;
                    float age=(now-p.Born)/Mathf.Max(.01f,p.Life);
                    if(age>=1) { p.Busy=false;p.Node.gameObject.SetActive(false);pools[i]=p;continue; }
                    // Spreads fast, then shrinks a little as it soaks away; a slow simmer flickers the light.
                    float spread=1-Mathf.Pow(1-Mathf.Clamp01(age*6),3);
                    p.Node.localScale=Vector3.one*p.Radius*2*Mathf.Lerp(.35f,1,spread)*Mathf.Lerp(1,.82f,age);
                    float alpha=(1-age)*(1-age)*(.85f+.15f*Mathf.Sin(now*13+i*1.7f));
                    poolBlock.SetColor(TintId,p.Color);poolBlock.SetFloat(IntensityId,alpha);p.Renderer.SetPropertyBlock(poolBlock);
                }
            }
        }
    }
}
