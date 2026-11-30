using System.Collections.Generic;
using Astral.Core;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Rendering;

namespace Astral
{
    // Blood for every enemy, shown on every client from confirmed hits (DamageFeed) and deaths.
    // A hit sprays from the struck body part along the blow; drops fly on a ballistic arc and
    // leave stains where they land. A death bursts and leaves pools under the body. Each creature
    // bleeds its own fluid: infected flesh a dark violet ichor with spores, machines black oil
    // with sparks, star creatures a luminous star-matter. Presentation only: no gameplay effect.
    public static class EnemyBloodVfx
    {
        public readonly struct Fluid
        {
            public readonly Color Body;
            public readonly float Glow;
            public readonly bool Spores,Sparks;
            public Fluid(Color body,float glow,bool spores=false,bool sparks=false) { Body=body;Glow=glow;Spores=spores;Sparks=sparks; }
            // Fully luminous fluids fly as glowing drops; the rest as dark liquid.
            public bool Luminous => Glow>=.75f;
        }

        public static Fluid For(EnemyArchetype kind) => kind switch
        {
            EnemyArchetype.FlyingStar => new Fluid(new Color(1,.72f,.3f),1),
            EnemyArchetype.EnergyCube => new Fluid(new Color(.42f,.8f,1),1),
            EnemyArchetype.StarSlime => new Fluid(new Color(.42f,.22f,.62f),.4f),
            EnemyArchetype.InfectedWyrm or EnemyArchetype.InfectedBeetle or EnemyArchetype.MushroomEye => new Fluid(new Color(.27f,.05f,.32f),0,spores:true),
            EnemyArchetype.DrillWorm or EnemyArchetype.CleanerCrab or EnemyArchetype.CoilRobot => new Fluid(new Color(.035f,.03f,.028f),0,sparks:true),
            _ => new Fluid(new Color(.46f,.02f,.03f),0)
        };

        struct Stain
        {
            public Vector3 Position,Normal;
            public Color Color;
            public float Radius,Angle,Glow,Seed,Born,Grow,Life;
        }
        struct Pending { public Vector3 Point;public Fluid Fluid;public float At,Radius,Grow,Life;public bool Pool; }

        const float StainFade=3;
        static readonly List<Stain> stains=new List<Stain>();
        static readonly List<Pending> pending=new List<Pending>();
        static readonly Dictionary<ulong,float> lastDrip=new Dictionary<ulong,float>();
        static readonly RaycastHit[] hits=new RaycastHit[8];
        static ParticleSystem drops,glowDrops,mist,sparks,spores;
        static Material dropMaterial;
        static GameObject stainObject;
        static Mesh stainMesh;
        static bool Reduced => PlanetVfxStyle.Reduced;
        static int MaxStains => Reduced ? 110 : 240;

        // A confirmed hit, from DamageFeed.Report. Damage over time only drips.
        internal static void Hit(AstralEnemy enemy,float dealt,ulong owner,DamageSource source,bool lethal)
        {
            if(!enemy || !enemy.IsSpawned || enemy.DeathPresented) return;
            Vector3 from=Attacker(owner,enemy);
            if(!enemy.NearestBody(from,out var center,out float radius)) return;   // e.g. a buried drill worm
            Vector3 blow=center-from;blow.y=0;
            if(blow.sqrMagnitude<.0001f) { var r=Random.insideUnitCircle.normalized;blow=new Vector3(r.x,0,r.y); }
            blow.Normalize();
            var fluid=For(enemy.Spec.Archetype);
            float size=enemy.Spec.BodySize*(enemy.Boss.Value ? 1.5f : 1);
            if(source.Move==DamageMove.Decay)
            {
                float now=Time.time;
                if(lastDrip.TryGetValue(enemy.NetworkObjectId,out float last) && now-last<.4f) return;
                if(lastDrip.Count>256) lastDrip.Clear();
                lastDrip[enemy.NetworkObjectId]=now;
                Spray(fluid,center+Random.onUnitSphere*radius*.7f,Random.insideUnitSphere*.3f,size*.6f,.3f,1);
                return;
            }
            float cap=Mathf.Max(1,enemy.HealthCap.Value);
            float intensity=Mathf.Clamp(.75f+dealt/cap*4,.75f,2.2f)*(lethal ? 1.25f : 1);
            // The exit spray carries most of the fluid along the blow; a little splashes back.
            Spray(fluid,center+blow*radius*.55f,blow,size,intensity,lethal ? 3 : 2);
            Spray(fluid,center-blow*radius*.75f,-blow,size,intensity*.35f,0);
        }

        // Death: a burst from along the body and pools spreading under it.
        internal static void Death(EnemyArchetype kind,IReadOnlyList<Vector3> body,float size,Vector3 blow)
        {
            if(body==null || body.Count==0) return;
            var fluid=For(kind);
            int pools=Mathf.Min(body.Count,5);
            float share=1f/pools;
            Vector3 along=blow.sqrMagnitude>.001f ? new Vector3(blow.x,0,blow.z).normalized : Vector3.forward;
            for(int k=0;k<pools;k++)
            {
                Vector3 p=body[pools==1 ? 0 : k*(body.Count-1)/(pools-1)];
                float burst=2.3f*Mathf.Sqrt(share);
                Spray(fluid,p,(along+Random.insideUnitSphere*.5f).normalized,size,burst,2);
                Spray(fluid,p,Vector3.up*.3f+Random.insideUnitSphere*.4f,size,burst*.6f,1);
                Vector3 ground=SectorWorld.Instance ? SectorWorld.Instance.SurfacePoint(p) : p;
                Queue(new Pending{Point=ground,Fluid=fluid,At=Time.time+.18f+k*.07f,Pool=true,
                    Radius=.62f*size*(pools>1 ? .72f : 1)*Random.Range(.85f,1.15f),Grow=1.5f,Life=24});
            }
        }

        static Vector3 Attacker(ulong owner,AstralEnemy enemy)
        {
            var network=NetworkManager.Singleton;
            if(owner!=ulong.MaxValue && network && network.SpawnManager!=null &&
               network.SpawnManager.SpawnedObjects.TryGetValue(owner,out var attacker) && attacker)
                return attacker.transform.position+Vector3.up;
            var view=Camera.main;
            return view ? view.transform.position : enemy.transform.position-enemy.transform.forward*3;
        }

        static void Spray(Fluid fluid,Vector3 origin,Vector3 direction,float size,float intensity,int stainDrops)
        {
            float scale=Mathf.Sqrt(Mathf.Max(.3f,size));
            float force=Mathf.Lerp(.85f,1.2f,Mathf.InverseLerp(.75f,2.2f,intensity));
            var liquid=fluid.Luminous ? System(ref glowDrops,"Blood glowing drops",Glowing,ParticleSystemRenderMode.Stretch,700,1,false)
                : System(ref drops,"Blood drops",Liquid,ParticleSystemRenderMode.Stretch,900,1,false);
            int count=Mathf.Max(2,Mathf.RoundToInt((Reduced ? 5 : 14)*intensity));
            for(int i=0;i<count;i++)
            {
                bool stainDrop=i<stainDrops;
                Vector3 v=(direction*1.1f+Vector3.up*Random.Range(.35f,1.1f)+Random.insideUnitSphere*.55f).normalized*Random.Range(2.2f,5.5f)*scale*force;
                float life=Landing(origin,v,out var land);
                liquid.Emit(new ParticleSystem.EmitParams{position=origin,velocity=v,startLifetime=life>0 ? life : 1.1f,
                    startSize=Random.Range(.04f,.1f)*scale*(stainDrop ? 1.4f : 1),startColor=Shade(fluid)},1);
                if(stainDrop && life>0)
                    Queue(new Pending{Point=land,Fluid=fluid,At=Time.time+life,Radius=Random.Range(.14f,.27f)*scale*Mathf.Sqrt(intensity),Grow=.12f,Life=14});
            }
            // A short puff of fine spray at the wound.
            var puff=fluid.Luminous ? System(ref glowDrops,"Blood glowing drops",Glowing,ParticleSystemRenderMode.Stretch,700,1,false)
                : System(ref mist,"Blood mist",Liquid,ParticleSystemRenderMode.Billboard,120,.15f,true);
            Color haze=Shade(fluid);haze.a=fluid.Luminous ? .7f : .5f;
            puff.Emit(new ParticleSystem.EmitParams{position=origin,velocity=direction*1.3f*scale+Vector3.up*.3f,startLifetime=.24f,
                startSize=.3f*scale*Mathf.Sqrt(intensity),startColor=haze},1);
            if(fluid.Sparks)
            {
                var s=System(ref sparks,"Blood sparks",Glowing,ParticleSystemRenderMode.Stretch,260,1.1f,true);
                int n=Mathf.RoundToInt((Reduced ? 2 : 6)*intensity);
                for(int i=0;i<n;i++)
                    s.Emit(new ParticleSystem.EmitParams{position=origin,velocity=(direction+Random.insideUnitSphere*.8f+Vector3.up*.3f).normalized*Random.Range(4f,9f)*scale,
                        startLifetime=Random.Range(.15f,.38f),startSize=Random.Range(.025f,.05f)*scale,startColor=Color.Lerp(new Color(1,.55f,.18f),new Color(1,.9f,.6f),Random.value)},1);
            }
            if(fluid.Spores)
            {
                var s=System(ref spores,"Blood spores",Glowing,ParticleSystemRenderMode.Billboard,260,-.02f,true);
                int n=Mathf.RoundToInt((Reduced ? 2 : 5)*intensity);
                for(int i=0;i<n;i++)
                    s.Emit(new ParticleSystem.EmitParams{position=origin+Random.insideUnitSphere*.15f*scale,velocity=Random.insideUnitSphere*.6f+Vector3.up*.35f,
                        startLifetime=Random.Range(1.1f,2.1f),startSize=Random.Range(.03f,.06f)*scale,startColor=new Color(.92f,.84f,.66f,.75f)},1);
            }
        }

        static Color Shade(Fluid fluid)
        {
            Color c=Color.Lerp(fluid.Body,fluid.Body*1.45f,Random.value*.5f);
            c.a=fluid.Luminous ? .9f : 1;
            return c;
        }

        // Time until a drop thrown from p with velocity v meets the ground, and where.
        // Solved against the ground height under the origin, then refined once at the landing.
        static float Landing(Vector3 p,Vector3 v,out Vector3 at)
        {
            at=p;
            var world=SectorWorld.Instance;
            float g=-Physics.gravity.y;
            if(!world || g<=.01f) return -1;
            float height=world.HeightAt(p),t=0;
            for(int pass=0;pass<2;pass++)
            {
                float drop=Mathf.Max(0,p.y-height);
                t=(v.y+Mathf.Sqrt(v.y*v.y+2*g*drop))/g;
                at=p+new Vector3(v.x,0,v.z)*t;
                height=world.HeightAt(at);
                at.y=height;
            }
            return t>2.2f ? -1 : Mathf.Max(.05f,t);
        }

        static void Queue(Pending p)
        {
            if(pending.Count>400) pending.RemoveAt(0);
            pending.Add(p);
            Driver.Ensure();
        }

        // Stains lie on real geometry: props and rocks as well as the relief, never on bodies or walls.
        static void Place(Pending p)
        {
            Vector3 point=p.Point,normal=Vector3.up;
            int count=Physics.RaycastNonAlloc(p.Point+Vector3.up*1.2f,Vector3.down,hits,3f,~(1<<2),QueryTriggerInteraction.Ignore);
            float nearest=float.PositiveInfinity;bool found=false;
            for(int i=0;i<count;i++)
            {
                var hit=hits[i];
                if(hit.collider is CharacterController || hit.distance>=nearest) continue;
                nearest=hit.distance;point=hit.point;normal=hit.normal;found=true;
            }
            if(found && normal.y<.5f) return;
            if(stains.Count>=MaxStains) stains.RemoveAt(0);
            stains.Add(new Stain{Position=point,Normal=normal,Color=p.Fluid.Body,Glow=p.Fluid.Glow*(p.Fluid.Luminous ? .9f : .35f),
                Radius=p.Radius,Angle=Random.Range(0,Mathf.PI*2),Seed=Random.Range(0,97f),Born=Time.time,Grow=p.Grow,Life=p.Life});
        }

        static Material Liquid
        {
            get
            {
                if(!dropMaterial)
                {
                    var shader=Resources.Load<Shader>("EnemyBlood/BloodDroplet");
                    dropMaterial=shader && shader.isSupported ? new Material(shader){name="Blood drops"} : CosmicVisuals.Particles;
                }
                return dropMaterial;
            }
        }
        static Material Glowing => CosmicVisuals.Particles;

        static ParticleSystem System(ref ParticleSystem field,string label,Material material,ParticleSystemRenderMode mode,int capacity,float gravity,bool fade)
        {
            if(field) return field;
            var go=new GameObject(label){layer=2};
            if(SectorWorld.Instance && SectorWorld.Instance.EffectsRoot) go.transform.SetParent(SectorWorld.Instance.EffectsRoot,false);
            var ps=go.AddComponent<ParticleSystem>();ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=ps.main;main.loop=false;main.playOnAwake=false;main.duration=1;main.simulationSpace=ParticleSystemSimulationSpace.World;
            main.maxParticles=capacity;main.startSpeed=0;main.gravityModifier=gravity;
            var emission=ps.emission;emission.enabled=false;var shape=ps.shape;shape.enabled=false;
            if(fade)
            {
                var colors=ps.colorOverLifetime;colors.enabled=true;var gradient=new Gradient();
                gradient.SetKeys(new[]{new GradientColorKey(Color.white,0),new GradientColorKey(Color.white,1)},
                    new[]{new GradientAlphaKey(1,0),new GradientAlphaKey(.7f,.5f),new GradientAlphaKey(0,1)});
                colors.color=gradient;
            }
            if(gravity<0) { var drag=ps.limitVelocityOverLifetime;drag.enabled=true;drag.limit=.25f;drag.dampen=.08f; }
            var renderer=ps.GetComponent<ParticleSystemRenderer>();renderer.sharedMaterial=material;renderer.renderMode=mode;
            renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;renderer.maxParticleSize=2;
            if(mode==ParticleSystemRenderMode.Stretch) { renderer.velocityScale=.03f;renderer.lengthScale=1.15f; }
            ps.Play();field=ps;return ps;
        }

        static void DrawStains()
        {
            float now=Time.time;
            for(int i=stains.Count-1;i>=0;i--) if(now-stains[i].Born>stains[i].Life) stains.RemoveAt(i);
            if(!stainObject)
            {
                if(stains.Count==0) return;
                stainObject=new GameObject("Blood stains"){layer=2};
                if(SectorWorld.Instance && SectorWorld.Instance.EffectsRoot) stainObject.transform.SetParent(SectorWorld.Instance.EffectsRoot,false);
                stainObject.transform.SetPositionAndRotation(Vector3.zero,Quaternion.identity);
                stainMesh=new Mesh{name="Blood stains",indexFormat=IndexFormat.UInt32};stainMesh.MarkDynamic();
                stainObject.AddComponent<MeshFilter>().sharedMesh=stainMesh;
                var renderer=stainObject.AddComponent<MeshRenderer>();
                var shader=Resources.Load<Shader>("EnemyBlood/BloodStain");
                renderer.sharedMaterial=shader && shader.isSupported ? new Material(shader){name="Blood stains"} : CosmicVisuals.Particles;
                renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;
            }
            int n=stains.Count;
            var vertices=new Vector3[n*4];var colors=new Color[n*4];var uv=new Vector2[n*4];var data=new Vector4[n*4];var triangles=new int[n*6];
            for(int i=0;i<n;i++)
            {
                var s=stains[i];
                float age=now-s.Born;
                float spread=Mathf.Clamp01(age/Mathf.Max(.01f,s.Grow));spread=1-(1-spread)*(1-spread);
                float alpha=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(s.Life-StainFade,s.Life,age));
                Vector3 across=Vector3.Cross(s.Normal,Mathf.Abs(s.Normal.z)<.9f ? Vector3.forward : Vector3.right).normalized;
                across=Quaternion.AngleAxis(s.Angle*Mathf.Rad2Deg,s.Normal)*across;
                Vector3 other=Vector3.Cross(s.Normal,across);
                Vector3 center=s.Position+s.Normal*.02f;
                Color c=s.Color;c.a=alpha;
                var info=new Vector4(s.Seed,s.Glow,spread,0);
                for(int k=0;k<4;k++)
                {
                    float x=k==0 || k==3 ? -1 : 1,y=k<2 ? -1 : 1;
                    vertices[i*4+k]=center+(across*x+other*y)*s.Radius;
                    colors[i*4+k]=c;uv[i*4+k]=new Vector2(x,y);data[i*4+k]=info;
                }
                triangles[i*6]=i*4;triangles[i*6+1]=i*4+2;triangles[i*6+2]=i*4+1;
                triangles[i*6+3]=i*4;triangles[i*6+4]=i*4+3;triangles[i*6+5]=i*4+2;
            }
            stainMesh.Clear();
            stainMesh.vertices=vertices;stainMesh.colors=colors;stainMesh.uv=uv;stainMesh.SetUVs(1,data);stainMesh.triangles=triangles;
            stainMesh.RecalculateBounds();
        }

        sealed class Driver : MonoBehaviour
        {
            static Driver instance;
            public static void Ensure()
            {
                if(instance) return;
                var go=new GameObject("Enemy blood"){hideFlags=HideFlags.HideInHierarchy};
                Object.DontDestroyOnLoad(go);instance=go.AddComponent<Driver>();
            }
            void LateUpdate()
            {
                // The floor's effects root was rebuilt: its stains went with it.
                if(!stainObject && stainMesh) { stains.Clear();Destroy(stainMesh);stainMesh=null; }
                float now=Time.time;
                for(int i=pending.Count-1;i>=0;i--)
                {
                    if(now<pending[i].At) continue;
                    var p=pending[i];pending.RemoveAt(i);
                    if(now-p.At<1) Place(p);
                }
                DrawStains();
            }
        }
    }
}
