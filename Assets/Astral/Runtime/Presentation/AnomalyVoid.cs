using UnityEngine;
using Object=UnityEngine.Object;

namespace Astral
{
    // What surrounds the Maw: smoke that comes off its body and stays behind, stars lost in that smoke, dust drawn into
    // its throat (harder before it leaps), and ribbons after its tail. The body itself is a window into a starry abyss
    // (AnomalyBody, _Void) in a torn shroud (AnomalyShroud). Presentation only.
    internal sealed class AnomalyVoid
    {
        static readonly string[] Bones={"Head","Body","Body","Rear","Tail_0","Tail_1","Tail_2","Tail_3"};
        static readonly string[] Ends={"Tail_Tip","Whip_2","Tail_2"};
        static readonly Color Ice=new Color(.55f,.88f,1f),Violet=new Color(.72f,.5f,1f);

        readonly AnomalyRig rig;
        readonly GameObject root;
        readonly ParticleSystem smoke,stars;
        readonly TrailRenderer[] trails=new TrailRenderer[3];
        readonly Material puff,spark,ribbon;
        float smokeDebt,starDebt,throatDebt;
        Vector3 drag;

        public AnomalyVoid(AnomalyRig rig)
        {
            this.rig=rig;
            root=new GameObject("Anomaly void");
            if(SectorWorld.Instance && SectorWorld.Instance.EffectsRoot) root.transform.SetParent(SectorWorld.Instance.EffectsRoot,false);
            puff=AnomalyArenaVisual.Ground(10,Color.white);spark=AnomalyArenaVisual.Ground(11,Color.white);ribbon=AnomalyArenaVisual.Ground(12,Color.white);
            smoke=Particles("Anomaly void smoke",puff,320);stars=Particles("Anomaly void stars",spark,420);
            for(int i=0;i<trails.Length;i++)
            {
                var t=new GameObject("Anomaly void ribbon"){layer=2}.AddComponent<TrailRenderer>();t.transform.SetParent(root.transform,false);
                t.transform.position=rig.Point(Ends[i]);t.time=i==2 ? .45f : .7f;t.minVertexDistance=.12f;t.sharedMaterial=ribbon;t.textureMode=LineTextureMode.Stretch;
                t.widthCurve=new AnimationCurve(new Keyframe(0,0),new Keyframe(.25f,i==2 ? .55f : .34f),new Keyframe(1,0));
                t.startColor=new Color(Ice.r,Ice.g,Ice.b,.5f);t.endColor=new Color(.3f,.12f,.6f,0);
                t.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;t.receiveShadows=false;trails[i]=t;
            }
        }
        ParticleSystem Particles(string name,Material material,int max)
        {
            var go=new GameObject(name){layer=2};go.transform.SetParent(root.transform,false);
            var ps=go.AddComponent<ParticleSystem>();ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=ps.main;main.loop=true;main.playOnAwake=false;main.simulationSpace=ParticleSystemSimulationSpace.World;main.maxParticles=max;main.startSpeed=0;
            var emission=ps.emission;emission.rateOverTime=0;var shape=ps.shape;shape.enabled=false;
            var col=ps.colorOverLifetime;col.enabled=true;var g=new Gradient();
            g.SetKeys(new[]{new GradientColorKey(Color.white,0),new GradientColorKey(Color.white,1)},new[]{new GradientAlphaKey(0,0),new GradientAlphaKey(1,.18f),new GradientAlphaKey(.7f,.5f),new GradientAlphaKey(0,1)});
            col.color=g;
            var r=go.GetComponent<ParticleSystemRenderer>();r.sharedMaterial=material;r.maxParticleSize=2;
            r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;r.receiveShadows=false;
            ps.Play();return ps;
        }

        // hunger: 0 calm .. 1 about to leap. life: 1 alive .. 0 gone.
        public void Tick(Vector3 velocity,float hunger,float life,float dt)
        {
            if(!root || dt<=0) return;
            bool reduced=AstralSession.Instance && AstralSession.Instance.ReducedEffects;
            float speed=velocity.magnitude;
            drag=Vector3.Lerp(drag,Vector3.ClampMagnitude(-velocity*.13f,2.4f),1-Mathf.Exp(-9*dt));
            rig.Set("_Drag",new Vector4(drag.x,drag.y,drag.z,0));rig.Set("_Hunger",hunger);
            rig.Set("_Void",(1+hunger*.9f)*life);
            for(int i=0;i<trails.Length;i++) { trails[i].transform.position=rig.Point(Ends[i]);trails[i].emitting=life>.5f; }
            float rate=reduced ? .35f : 1;
            smokeDebt+=dt*(34+speed*5)*rate*life;
            for(;smokeDebt>=1;smokeDebt--)
            {
                Vector3 at=rig.Point(Bones[Random.Range(0,Bones.Length)])+Random.insideUnitSphere*.9f;
                smoke.Emit(new ParticleSystem.EmitParams{position=at,velocity=velocity*.12f+Random.insideUnitSphere*.5f+Vector3.up*.35f,
                    startColor=new Color(.05f,.022f,.12f,.4f),startSize=Random.Range(.7f,1.7f),startLifetime=Random.Range(.7f,1.5f),rotation=Random.value*360},1);
            }
            starDebt+=dt*(16+speed*2.5f)*rate*life;
            for(;starDebt>=1;starDebt--)
            {
                Vector3 at=rig.Point(Bones[Random.Range(0,Bones.Length)])+Random.onUnitSphere*1.25f;
                stars.Emit(new ParticleSystem.EmitParams{position=at,velocity=velocity*.06f+Random.insideUnitSphere*.35f,
                    startColor=Color.Lerp(Ice,Random.value<.35f ? Violet : Color.white,Random.value),startSize=Random.Range(.1f,.3f),startLifetime=Random.Range(.8f,1.7f)},1);
            }
            // Dust falls into the throat from in front of it.
            throatDebt+=dt*(14+120*hunger)*rate*life;
            Vector3 throat=rig.Point("Throat"),ahead=rig.Model.forward;
            for(;throatDebt>=1;throatDebt--)
            {
                Vector3 off=ahead*Random.Range(1.8f,4.5f+hunger*2)+Random.insideUnitSphere*(1.5f+hunger*1.3f);
                float time=Random.Range(.4f,.75f);
                stars.Emit(new ParticleSystem.EmitParams{position=throat+off,velocity=velocity-off/time,
                    startColor=Color.Lerp(Ice,Color.white,Random.value*.5f),startSize=Random.Range(.08f,.2f),startLifetime=time},1);
            }
        }

        public void Destroy()
        {
            if(root) Object.Destroy(root);
            Object.Destroy(puff);Object.Destroy(spark);Object.Destroy(ribbon);
        }
    }
}
