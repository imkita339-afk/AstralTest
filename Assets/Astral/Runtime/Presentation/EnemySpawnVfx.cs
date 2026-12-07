using Astral.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace Astral
{
    // Entrance: a rift opens where the enemy will stand (or a knot of light gathers in the air
    // for flyers), motes spiral into it, then the body appears with a flash and a settling glow.
    // Timed from the replicated BornAt, so every peer sees the same moment and a late joiner
    // sees nothing. The server keeps the enemy passive for the same window (AstralEnemy.SpawnGrace).
    public sealed class EnemySpawnVfx : MonoBehaviour
    {
        public const float Reveal=.5f,Duration=1.05f;
        AstralEnemy enemy;
        ParticleSystem motes,glow,sparks;
        readonly ParticleSystem.Particle[] points=new ParticleSystem.Particle[48];
        readonly ParticleSystem.Particle[] halo=new ParticleSystem.Particle[3];
        bool revealed,reduced,airborne;
        Vector3 ground,heart;
        Color tint;
        float size;
        public bool Hidden => !revealed;

        public static void Attach(AstralEnemy enemy)
        {
            if(enemy.GetComponent<EnemySpawnVfx>()) return;
            enemy.gameObject.AddComponent<EnemySpawnVfx>().enemy=enemy;
        }
        float Age => enemy && enemy.IsSpawned ? (float)(enemy.NetworkManager.ServerTime.Time-enemy.BornAt.Value) : Duration+1;

        void Start()
        {
            if(!enemy || enemy.TrainingTarget.Value || Age>Reveal) { Finish(false);return; }
            reduced=AstralSession.Instance && AstralSession.Instance.ReducedEffects;
            var spec=enemy.Spec;
            airborne=spec.Archetype==EnemyArchetype.FlyingStar;
            size=spec.BodySize*(enemy.Boss.Value ? 1.5f : 1);
            tint=Color.Lerp(spec.Tint,new Color(.75f,.6f,1),.35f);
            Vector3 p=transform.position;
            ground=SectorWorld.Instance ? SectorWorld.Instance.SurfacePoint(p,.06f) : p;
            heart=airborne ? p+Vector3.up*(size*.5f+spec.HoverHeight+AstralEnemy.StarPreferredClearance) : ground+Vector3.up*size*.5f;
            motes=System("Spawn motes",points.Length,ParticleSystemRenderMode.Billboard);
            glow=System("Spawn rift",halo.Length,airborne ? ParticleSystemRenderMode.Billboard : ParticleSystemRenderMode.HorizontalBillboard);
            sparks=System("Spawn flash",24,ParticleSystemRenderMode.Billboard);
            Hide(true);
        }
        ParticleSystem System(string label,int count,ParticleSystemRenderMode mode)
        {
            var go=new GameObject(label){layer=2};go.transform.SetParent(SectorWorld.Instance ? SectorWorld.Instance.EffectsRoot : null,false);
            var ps=go.AddComponent<ParticleSystem>();ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=ps.main;main.loop=false;main.playOnAwake=false;main.startSpeed=0;main.maxParticles=count+24;main.simulationSpace=ParticleSystemSimulationSpace.World;
            var emission=ps.emission;emission.enabled=false;var shape=ps.shape;shape.enabled=false;
            var renderer=ps.GetComponent<ParticleSystemRenderer>();renderer.sharedMaterial=CosmicVisuals.Particles;renderer.renderMode=mode;
            renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;renderer.maxParticleSize=3;
            ps.Play();return ps;
        }
        // Presentation drivers re-enable renderers every frame; forceRenderingOff is untouched by them.
        void Hide(bool hidden)
        {
            foreach(var r in GetComponentsInChildren<Renderer>(true))
                if(!(r is LineRenderer)) r.forceRenderingOff=hidden;
        }
        void LateUpdate()
        {
            // The floor owns these particles and may unload before the client despawns the enemy.
            if(!enemy || !enemy.IsSpawned || !motes || !glow || !sparks) { Finish(false);return; }
            float age=Age;
            if(!revealed)
            {
                Hide(true);
                if(age>=Reveal) { revealed=true;Hide(false);Burst(); }
            }
            if(age>=Duration) { Finish(true);return; }
            Draw(age);
        }
        void Burst()
        {
            Color white=Color.Lerp(tint,Color.white,.75f);
            sparks.Emit(new ParticleSystem.EmitParams{position=heart,startLifetime=.18f,startSize=size*2.6f,startColor=white},1);
            int count=reduced ? 4 : 14;
            for(int i=0;i<count;i++)
            {
                Vector3 dir=Random.onUnitSphere;if(!airborne) dir.y=Mathf.Abs(dir.y)*.6f+.2f;
                sparks.Emit(new ParticleSystem.EmitParams{position=heart,velocity=dir*Random.Range(2.5f,5f),startLifetime=Random.Range(.25f,.45f),startSize=Random.Range(.05f,.1f),startColor=white},1);
            }
            if(!airborne) CemeteryImpactVfx.Emit(ground,Vector3.up,enemy.Spec.Archetype==EnemyArchetype.DrillWorm ? 3 : 1,size*.9f);
        }
        void Draw(float age)
        {
            float open=Mathf.SmoothStep(0,1,age/.3f),close=1-Mathf.SmoothStep(0,1,(age-Reveal)/(Duration-Reveal));
            float strength=open*close;
            for(int i=0;i<halo.Length;i++)
            {
                Color c=Color.Lerp(tint,Color.white,i*.25f);c.a=(i==0 ? .85f : i==1 ? .5f : .75f)*strength;
                float s=(airborne ? 1.6f : 2.4f)*size*(1+i*.45f)*(i==2 ? .35f : 1)*(.6f+.4f*open);
                halo[i]=new ParticleSystem.Particle{position=airborne ? heart : ground+Vector3.up*(.02f*i),startColor=c,startSize=s,
                    remainingLifetime=10,startLifetime=10,randomSeed=(uint)i+3,rotation=age*(i%2==0 ? 90 : -70)};
            }
            glow.SetParticles(halo,halo.Length);
            int count=reduced ? 14 : points.Length;
            for(int i=0;i<count;i++)
            {
                float seed=i*2.399963f,delay=(i%8)*.04f,u=Mathf.Clamp01((age-delay)/(Reveal+.05f));
                float ease=u*u;float angle=seed+u*3.2f;float radius=Mathf.Lerp(size*1.7f,size*.15f,ease);
                Vector3 p=airborne ? heart+new Vector3(Mathf.Cos(angle),Mathf.Sin(seed*1.7f)*.6f,Mathf.Sin(angle))*radius
                    : ground+new Vector3(Mathf.Cos(angle)*radius,Mathf.Lerp(.05f,size*.8f,ease),Mathf.Sin(angle)*radius);
                Color c=Color.Lerp(tint,Color.white,(i%3)*.25f);c.a=Mathf.Sin(Mathf.Clamp01(u)*Mathf.PI)*.85f*(age<Reveal+.1f ? 1 : 0);
                points[i]=new ParticleSystem.Particle{position=p,startColor=c,startSize=.07f+.05f*(i%3),remainingLifetime=10,startLifetime=10,randomSeed=(uint)i+1};
            }
            motes.SetParticles(points,count);
        }
        // Death during the entrance: give every renderer back before the body is detached.
        public void Cancel() => Finish(false);
        void Finish(bool natural)
        {
            enabled=false;
            Hide(false);
            Destroy(this);
        }
        void OnDestroy()
        {
            if(motes) Destroy(motes.gameObject);
            if(glow) Destroy(glow.gameObject);
            if(sparks) Destroy(sparks.gameObject);
        }
    }
}
