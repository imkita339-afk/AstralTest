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
        // Final pass: a light at the head, two strands twisting around a long glowing wake, shed sparkles,
        // a muzzle flash when a bolt leaves and a burst of sparks where it ends.
        EnemyVfxKit.Halo glow;
        LineRenderer wake;
        LineRenderer[] strands;
        bool wasActive;
        uint flashed;
        Vector3 lastHead,lastDirection;
        float sparkleDebt,twist;
        static readonly Color Violet=new Color(.62f,.32f,1,1),Hot=new Color(1,.9f,1,1);
        public void Initialize(Transform networkRoot)
        {
            block=new MaterialPropertyBlock();
            glow=new EnemyVfxKit.Halo("Laser head light",networkRoot);
            wake=EnemyVfxKit.Ribbon("Laser long wake",networkRoot,12);
            wake.widthCurve=new AnimationCurve(new Keyframe(0,1),new Keyframe(.25f,.55f),new Keyframe(1,0));
            strands=new LineRenderer[2];
            for(int i=0;i<strands.Length;i++)
            {
                strands[i]=EnemyVfxKit.Ribbon("Laser twisting strand",networkRoot,16);
                strands[i].widthCurve=new AnimationCurve(new Keyframe(0,1),new Keyframe(1,.1f));
            }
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
            if(!active)
            {
                // The bolt just ended: sparks scatter off what it met (or where it gave out).
                if(wasActive && shot.Sequence==Sequence && EnemyVfxKit.Near(shot.Position,60))
                {
                    Vector3 at=shot.Hit ? shot.Position : lastHead;
                    EnemyVfxKit.Emit(EnemyVfxKit.Fx.Flash,at,Vector3.zero,.22f,shot.Hit ? 1.1f : .6f,Violet);
                    EnemyVfxKit.Burst(EnemyVfxKit.Fx.Spark,shot.Hit ? 18 : 8,at,-lastDirection,1.1f,new Vector2(2.5f,6.5f),new Vector2(.18f,.4f),new Vector2(.025f,.05f),Violet,Hot);
                    EnemyVfxKit.Burst(EnemyVfxKit.Fx.Mote,shot.Hit ? 14 : 6,at,Vector3.zero,1,new Vector2(.6f,2.2f),new Vector2(.35f,.7f),new Vector2(.04f,.08f),Violet,Hot);
                }
                wasActive=false;HideExtras();return;
            }
            Sequence=shot.Sequence;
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
            Extras(shot,direction,along,reduced);
        }
        void Extras(CemeteryLaserState shot,Vector3 direction,float along,bool reduced)
        {
            float dt=Mathf.Max(Time.deltaTime,1e-4f);
            if(flashed!=shot.Sequence)
            {
                flashed=shot.Sequence;
                // Muzzle flash at the star: the bolt tears out of it.
                EnemyVfxKit.Emit(EnemyVfxKit.Fx.Flash,shot.Origin,Vector3.zero,.2f,.85f,Violet);
                EnemyVfxKit.Burst(EnemyVfxKit.Fx.Mote,10,shot.Origin,direction,.5f,new Vector2(2,5),new Vector2(.15f,.3f),new Vector2(.04f,.07f),Violet,Hot);
            }
            wasActive=true;lastHead=HeadPosition;lastDirection=direction;
            float flicker=.9f+.1f*Mathf.Sin(Time.time*61)+.08f*Mathf.Sin(Time.time*37);
            glow.Show(HeadPosition,reduced ? .7f : 1.05f,Violet,1.25f*flicker);
            // Long glowing wake behind the travelling head.
            float length=Mathf.Min(along,reduced ? 1.1f : 2.6f);
            wake.enabled=length>.05f;
            if(wake.enabled)
            {
                for(int i=0;i<wake.positionCount;i++) wake.SetPosition(i,HeadPosition-direction*(length*i/(wake.positionCount-1)));
                wake.widthMultiplier=.24f;
                wake.colorGradient=EnemyVfxKit.Gradient((0,new Color(1,.85f,1,.95f)),(.3f,new Color(.7f,.4f,1,.55f)),(1,new Color(.3f,.1f,.7f,0)));
            }
            // Two strands of plasma twisting around the wake.
            twist+=dt*26;
            Vector3 x=Vector3.Cross(direction,Mathf.Abs(direction.y)<.95f ? Vector3.up : Vector3.right).normalized,y=Vector3.Cross(direction,x);
            for(int s=0;s<strands.Length;s++)
            {
                var line=strands[s];
                line.enabled=!reduced && length>.1f;
                if(!line.enabled) continue;
                int n=line.positionCount;
                for(int k=0;k<n;k++)
                {
                    float u=k/(n-1f);
                    float a=twist+u*10+s*Mathf.PI;
                    float r=.1f*Mathf.Sqrt(u)*(1-u*.35f)+.015f;
                    line.SetPosition(k,HeadPosition-direction*(length*.85f*u)+(x*Mathf.Cos(a)+y*Mathf.Sin(a))*r);
                }
                line.widthMultiplier=.045f;
                line.colorGradient=EnemyVfxKit.Gradient((0,new Color(1,.92f,1,.9f)),(.5f,new Color(.75f,.45f,1,.5f)),(1,new Color(.4f,.15f,.9f,0)));
            }
            // Sparkles shed into the air behind it.
            sparkleDebt+=(reduced ? 12 : 34)*dt;
            while(sparkleDebt>=1)
            {
                sparkleDebt--;
                Vector3 at=HeadPosition-direction*Random.Range(0,length*.5f)+Random.insideUnitSphere*.08f;
                EnemyVfxKit.Emit(EnemyVfxKit.Fx.Mote,at,Random.insideUnitSphere*.6f+direction*.8f,Random.Range(.25f,.5f),Random.Range(.03f,.06f),Color.Lerp(Violet,Hot,Random.value));
            }
        }
        void HideExtras()
        {
            glow?.Hide();
            if(wake) wake.enabled=false;
            if(strands!=null) foreach(var line in strands) if(line) line.enabled=false;
        }
        void OnDisable() {if(bolt) bolt.gameObject.SetActive(false);if(trail) trail.enabled=false;HideExtras();wasActive=false;}
        void OnDestroy()
        {
            if(bolt) Destroy(bolt.gameObject);if(trail) Destroy(trail.gameObject);
            glow?.Destroy();if(wake) Destroy(wake.gameObject);
            if(strands!=null) foreach(var line in strands) if(line) Destroy(line.gameObject);
        }
    }
}
