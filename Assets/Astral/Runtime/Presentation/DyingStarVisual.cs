using System.Collections.Generic;
using UnityEngine;

namespace Astral
{
    // Entire body and nucleus are particles. The archived remnant model is never loaded here.
    public sealed class DyingStarVisual : MonoBehaviour
    {
        const int Arms=5,Grains=22,Loose=14;
        static readonly List<ParticleSystemVertexStream> MeshStreams=new List<ParticleSystemVertexStream>
            {ParticleSystemVertexStream.Position,ParticleSystemVertexStream.Normal,ParticleSystemVertexStream.Color,ParticleSystemVertexStream.UV};
        readonly ParticleSystem.Particle[] flecks=new ParticleSystem.Particle[Arms*Grains+Loose];
        readonly ParticleSystem.Particle[] petals=new ParticleSystem.Particle[Arms],nucleus=new ParticleSystem.Particle[1];
        readonly CemeteryLaserVisual[] lasers=new CemeteryLaserVisual[AstralEnemy.CemeteryBurstSize];
        ParticleSystem dust,rays,heart;
        AstralEnemy enemy;
        StellarRayGeometry.AnimatedPetal animatedPetal;
        float nextUpdate,seed,tension,swimPhase;
        public int ParticleCount { get; private set; }

        public void Initialize()
        {
            enemy=GetComponentInParent<AstralEnemy>();seed=enemy ? (enemy.NetworkObjectId%97)*.173f : 0;
            var matter=CemeteryPolishGeometry.Material("StellarRay");
            animatedPetal=new StellarRayGeometry.AnimatedPetal();
            rays=System("Five stellar petal particles",Arms,matter,animatedPetal.Mesh);
            heart=System("Stellar heart particle",1,matter,StellarRayGeometry.Heart);
            dust=System("Plasma following the crests",flecks.Length,CemeteryPolishGeometry.Material("StarParticles"),null);
            lasers[0]=CreateLaser();
        }
        CemeteryLaserVisual CreateLaser()
        {
            var laser=gameObject.AddComponent<CemeteryLaserVisual>();laser.Initialize(transform.parent);return laser;
        }
        ParticleSystem System(string label,int capacity,Material material,Mesh mesh)
        {
            var go=new GameObject(label){layer=2};go.transform.SetParent(transform,false);
            var ps=go.AddComponent<ParticleSystem>();ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=ps.main;main.loop=false;main.playOnAwake=false;main.duration=1000;main.startLifetime=10;main.startSpeed=0;
            main.startRotation3D=true;main.startSize3D=true;main.maxParticles=capacity;main.simulationSpace=ParticleSystemSimulationSpace.Local;
            main.scalingMode=ParticleSystemScalingMode.Hierarchy;
            var emission=ps.emission;emission.enabled=false;var shape=ps.shape;shape.enabled=false;
            var renderer=go.GetComponent<ParticleSystemRenderer>();renderer.sharedMaterial=material;
            renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;renderer.receiveShadows=false;
            if(mesh)
            {
                renderer.renderMode=ParticleSystemRenderMode.Mesh;renderer.mesh=mesh;
                renderer.alignment=ParticleSystemRenderSpace.Local;renderer.enableGPUInstancing=false;
                renderer.SetActiveVertexStreams(MeshStreams);
            }
            else { renderer.renderMode=ParticleSystemRenderMode.Billboard;renderer.sortMode=ParticleSystemSortMode.Distance; }
            renderer.localBounds=new Bounds(Vector3.up*.50f,Vector3.one*2.1f);
            ps.useAutoRandomSeed=false;ps.randomSeed=(uint)(seed*1000)+1;ps.Play();return ps;
        }
        static void Set(ref ParticleSystem.Particle particle,Vector3 loc,Vector3 rotation,float size,Color color,int index)
        {
            particle.position=loc;particle.rotation3D=rotation;particle.startSize3D=Vector3.one*size;particle.startColor=color;
            particle.startLifetime=particle.remainingLifetime=10;particle.velocity=Vector3.zero;particle.randomSeed=(uint)(index+1);
        }
        public void Present(float dt,Vector3 velocity,float charge,float kick,double now,CemeteryLaserState shot,bool reduced)
        {
            var latest=shot;
            for(int index=0;index<lasers.Length;index++)
            {
                var bolt=index==0 ? shot : enemy ? enemy.CemeteryShotAt(index+1) : default;
                if(!lasers[index] && bolt.Active) lasers[index]=CreateLaser();
                if(lasers[index]) lasers[index].Present(bolt,now,reduced);
                if(bolt.Sequence!=0 && bolt.FiredAt>latest.FiredAt) latest=bolt;
            }
            tension=Mathf.Lerp(tension,charge,1-Mathf.Exp(-17*dt));
            float moving=Mathf.InverseLerp(.2f,4.2f,velocity.magnitude);
            swimPhase=Mathf.Repeat(swimPhase+dt*Mathf.Lerp(.58f,1.08f,moving),1);
            if(Time.time>=nextUpdate)
            {
                nextUpdate=Time.time+(reduced ? .066f : .033f);
                float clock=(float)now+seed,wave=clock*3.8f,spin=clock*4.3f;
                float shotAge=Mathf.Max(0,(float)(now-latest.FiredAt));
                float recoil=latest.Sequence==0 ? 0 : Mathf.Exp(-shotAge*17);
                float pulse=Mathf.Sin(wave)*.035f;
                float swim=moving*(1-tension)*(1-recoil);
                float push=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.06f,.25f,swimPhase))*
                    (1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.25f,.67f,swimPhase)));
                Vector3 travel=velocity.normalized;
                float curl=.18f+tension*.96f-recoil*.64f-kick*.22f+.52f*swim*push;
                float lean=Mathf.Clamp(velocity.z*.17f,-1,1)*(1+swim*push);
                animatedPetal.Pose(wave,curl,lean);
                Vector3 firingDirection=transform.InverseTransformDirection((latest.End-latest.Origin).normalized);
                Vector3 center=Vector3.up*(.5f+pulse*(1-tension))-firingDirection*(.11f*recoil)+travel*(swim*(.19f*push-.05f));
                float pitch=Mathf.Clamp(velocity.z*2,-12,12),yaw=Mathf.Clamp(velocity.x*2,-14,14);
                float bodySize=1+pulse+tension*.10f+recoil*.095f;
                Set(ref nucleus[0],center,new Vector3(pitch,yaw,spin),bodySize,Color.white,0);
                float squeeze=swim*push;
                nucleus[0].startSize3D=new Vector3(1-.18f*squeeze,1-.18f*squeeze,1+.23f*squeeze)*bodySize;
                int count=0;
                for(int arm=0;arm<Arms;arm++)
                {
                    float armWave=wave-arm*.81f;
                    float bearing=spin+arm*72;
                    Vector3 tangent=Quaternion.Euler(0,0,bearing)*Vector3.left;
                    float drag=-Vector3.Dot(tangent,travel)*(5+12*push)*swim;
                    Vector3 angles=new Vector3(pitch+Mathf.Sin(armWave)*10+tension*15-recoil*14,
                        yaw+Mathf.Cos(armWave)*7,bearing+drag+Mathf.Sin(armWave-.7f)*4);
                    Quaternion pose=Quaternion.Euler(angles);
                    float size=1+Mathf.Sin(armWave-.9f)*.06f-tension*.14f+recoil*.11f-swim*(.13f*push-.035f);
                    Set(ref petals[arm],center,angles,size,new Color(arm*.25f,1,1,1),arm);
                    for(int j=0;j<Grains;j++)
                    {
                        float t=Mathf.Repeat(j*.618034f+clock*.055f+arm*.056f,1);
                        float a=j*2.39996f+clock*.105f;
                        Vector3 p=StellarRayGeometry.Surface(t,a)+StellarRayGeometry.AnimatedPetal.Bend(t,wave,curl,lean);
                        p+=new Vector3(0,0,Mathf.Sin(a))*.005f;
                        Color pigment=j%6==0 ? new Color(1,.66f,.32f,.72f) : new Color(.84f,.64f,1,.69f);
                        Set(ref flecks[count],center+pose*p*size,Vector3.zero,.009f+.008f*Mathf.Sin(Mathf.PI*t),pigment,count);count++;
                    }
                }
                if(!reduced) for(int i=0;i<Loose;i++)
                {
                    float age=Mathf.Repeat(clock*.24f+i*.618f,1);
                    var rotation=Quaternion.Euler(0,0,spin+(i%Arms)*72);
                    float t=.84f+.15f*age;
                    Vector3 p=rotation*(StellarRayGeometry.Surface(t,1.4f)+StellarRayGeometry.AnimatedPetal.Bend(t,wave,curl,lean)+Vector3.up*age*.067f);
                    Set(ref flecks[count],center+p,Vector3.zero,.012f*(1-age),new Color(.74f,.43f,1,(1-age)*.49f),count);count++;
                }
                rays.SetParticles(petals,petals.Length);heart.SetParticles(nucleus,1);dust.SetParticles(flecks,count);ParticleCount=count+Arms+1;
            }
        }

        void OnDestroy() { if(animatedPetal!=null && animatedPetal.Mesh) Destroy(animatedPetal.Mesh); }
    }
    public sealed class CemeteryLaserVisual : MonoBehaviour
    {
        Transform bolt,aura;
        Renderer head,auraRenderer;
        LineRenderer trail;
        MaterialPropertyBlock block;
        static readonly int ColorId=Shader.PropertyToID("_Color");
        public Vector3 HeadPosition { get; private set; }
        public uint Sequence { get; private set; }
        public bool Visible => bolt && bolt.gameObject.activeSelf;
        public void Initialize(Transform networkRoot)
        {
            block=new MaterialPropertyBlock();
            head=CemeteryPolishGeometry.Renderer("Travelling laser head",networkRoot,CemeteryPolishGeometry.Sphere,CemeteryPolishGeometry.Material("LaserEnergy"),out bolt);
            auraRenderer=CemeteryPolishGeometry.Renderer("Laser swept envelope",bolt,CemeteryPolishGeometry.Sphere,CemeteryPolishGeometry.Material("LaserEnergy"),out aura);
            var go=new GameObject("Short laser wake"){layer=2};go.transform.SetParent(networkRoot,false);
            trail=go.AddComponent<LineRenderer>();trail.sharedMaterial=CemeteryPolishGeometry.Material("LaserEnergy");trail.useWorldSpace=true;
            trail.positionCount=6;trail.generateLightingData=true;trail.numCapVertices=3;trail.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            trail.widthCurve=new AnimationCurve(new Keyframe(0,.11f),new Keyframe(1,.008f));
            trail.startColor=new Color(.85f,.65f,1,.75f);trail.endColor=new Color(.35f,.12f,.8f,0);
            bolt.gameObject.SetActive(false);trail.enabled=false;
        }
        public void Present(CemeteryLaserState shot,double serverNow,bool reduced)
        {
            if(!bolt) return;
            bool active=shot.Active && shot.Speed>0;bolt.gameObject.SetActive(active);trail.enabled=active;
            if(!active) return;Sequence=shot.Sequence;
            Vector3 path=shot.End-shot.Origin;float length=path.magnitude;
            Vector3 direction=length>.0001f ? path/length : Vector3.forward;
            // At most one 20 Hz network tick of extrapolation, always capped at the swept endpoint.
            float authorized=Vector3.Distance(shot.Origin,shot.Position);
            float along=CemeteryProjectileMath.VisualDistance(authorized,length,shot.SampleAt,serverNow,shot.Speed);
            HeadPosition=shot.Origin+direction*along;bolt.position=HeadPosition;bolt.rotation=Quaternion.LookRotation(direction);
            bolt.localScale=new Vector3(.105f,.105f,reduced ? .32f : .45f);
            float wake=Mathf.Min(along,reduced ? .6f : 1.25f);
            for(int i=0;i<6;i++) trail.SetPosition(i,HeadPosition-direction*(wake*i/5));
            block.SetColor(ColorId,new Color(1.2f,.95f,1.5f,.92f));head.SetPropertyBlock(block);
            aura.localScale=new Vector3(shot.Radius/.105f,shot.Radius/.105f,1.2f);
            block.SetColor(ColorId,new Color(.42f,.16f,.85f,.11f));auraRenderer.SetPropertyBlock(block);
        }
        void OnDisable() {if(bolt) bolt.gameObject.SetActive(false);if(trail) trail.enabled=false;}
        void OnDestroy() { if(bolt) Destroy(bolt.gameObject);if(trail) Destroy(trail.gameObject); }
    }
}
