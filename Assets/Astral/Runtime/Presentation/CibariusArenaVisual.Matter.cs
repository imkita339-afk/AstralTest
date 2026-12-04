using System;
using System.Collections.Generic;
using UnityEngine;
using Random=UnityEngine.Random;

namespace Astral
{
    // What his strikes leave behind: growth that shoots up, holds and withers, stains of rot, walls of spores, and the
    // particles. Everything is pooled.
    public sealed partial class CibariusArenaVisual
    {
        sealed class Flash { public Mark M;public int Kind;public float Age,Life,Alpha;public Color Tint; }
        sealed class Growth { public Transform T;public MeshRenderer Renderer;public MeshFilter Filter;public Vector3 Size;public float Born,Life,Rise,Wither; }
        readonly List<Flash> flashes=new List<Flash>();
        readonly Dictionary<int,Stack<Mark>> spare=new Dictionary<int,Stack<Mark>>();
        readonly List<Growth> growing=new List<Growth>();readonly Stack<Growth> withered=new Stack<Growth>();
        readonly MaterialPropertyBlock block=new MaterialPropertyBlock();
        ParticleSystem puffs,motes,chips;

        void PrepareMatter() { puffs=Particles("Cibarius spores",420,-.02f,11);motes=Particles("Cibarius motes",900,0,12);chips=Particles("Cibarius chips",360,1.6f,13); }
        ParticleSystem Particles(string name,int max,float gravity,int kind)
        {
            var go=new GameObject(name){layer=2};go.transform.SetParent(root.transform,false);
            var ps=go.AddComponent<ParticleSystem>();ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=ps.main;main.loop=true;main.playOnAwake=false;main.simulationSpace=ParticleSystemSimulationSpace.World;main.maxParticles=max;main.startSpeed=0;main.gravityModifier=gravity;
            var emission=ps.emission;emission.rateOverTime=0;var shape=ps.shape;shape.enabled=false;
            var col=ps.colorOverLifetime;col.enabled=true;var g=new Gradient();
            g.SetKeys(new[]{new GradientColorKey(Color.white,0),new GradientColorKey(Color.white,1)},new[]{new GradientAlphaKey(0,0),new GradientAlphaKey(1,.12f),new GradientAlphaKey(.7f,.5f),new GradientAlphaKey(0,1)});col.color=g;
            if(kind==11)
            {
                var size=ps.sizeOverLifetime;size.enabled=true;size.size=new ParticleSystem.MinMaxCurve(1,new AnimationCurve(new Keyframe(0,.45f),new Keyframe(.3f,.9f),new Keyframe(1,1.35f)));
                var slow=ps.limitVelocityOverLifetime;slow.enabled=true;slow.limit=.5f;slow.dampen=.12f;
            }
            var m=Blight(kind,Color.white);materials.Add(m);
            var r=go.GetComponent<ParticleSystemRenderer>();r.sharedMaterial=m;r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;r.receiveShadows=false;r.maxParticleSize=1.5f;
            if(kind==13) { r.renderMode=ParticleSystemRenderMode.Stretch;r.lengthScale=1.8f;r.velocityScale=.04f; }
            ps.Play();return ps;
        }
        void Puff(Vector3 at,Vector3 velocity,Color color,float size,float life) =>
            puffs.Emit(new ParticleSystem.EmitParams{position=at,velocity=velocity,startColor=color,startSize=size,startLifetime=life,rotation=Random.value*360},1);
        void Mote(Vector3 at,Vector3 velocity,Color color,float size,float life) =>
            motes.Emit(new ParticleSystem.EmitParams{position=at,velocity=velocity,startColor=color,startSize=size,startLifetime=life},1);

        internal void Cloud(Vector3 at,int count,float speed,Color color,float size)
        {
            if(Reduced) count=Mathf.Min(count,3);
            for(int i=0;i<count;i++) { Vector3 d=Random.insideUnitSphere;d.y=Mathf.Abs(d.y)*.6f;Puff(at+d*.4f,d*speed,Color.Lerp(color,color*.7f,Random.value),size*Random.Range(.6f,1.3f),Random.Range(.8f,1.9f)); }
        }
        internal void Motes(Vector3 at,int count,float speed,Color color,float spread=.5f)
        {
            if(Reduced) count=Mathf.Min(count,8);
            for(int i=0;i<count;i++) Mote(at+Random.insideUnitSphere*spread,Random.insideUnitSphere*speed+Vector3.up*speed*.35f,Color.Lerp(color,Color.white,Random.value*.35f),Random.Range(.06f,.22f),Random.Range(.5f,1.6f));
        }
        internal void Chips(Vector3 at,int count,float speed,Color color)
        {
            if(Reduced) count=Mathf.Min(count,6);
            for(int i=0;i<count;i++)
                chips.Emit(new ParticleSystem.EmitParams{position=at+Random.insideUnitSphere*.35f,velocity=Random.onUnitSphere*speed*Random.Range(.4f,1)+Vector3.up*speed*.6f,
                    startColor=Color.Lerp(color,color*.6f,Random.value),startSize=Random.Range(.08f,.24f),startLifetime=Random.Range(.5f,1.1f)},1);
        }
        // Earth, splinters and old spores.
        internal void Dust(Vector3 at,int count,float speed)
        {
            Cloud(at+Vector3.up*.3f,count/3,speed*.5f,new Color(.24f,.22f,.13f,.55f),1.7f);Chips(at+Vector3.up*.2f,count,speed,new Color(.3f,.2f,.13f));Motes(at+Vector3.up*.4f,count/2,speed*.5f,Spore);
        }

        // Leaves a mark that lives on its own; `lay` gives it its place.
        void Leave(int kind,Color tint,float life,Action<Mark> lay,float alpha=1)
        {
            if(!spare.TryGetValue(kind,out var stack)) spare[kind]=stack=new Stack<Mark>();
            var m=stack.Count>0 ? stack.Pop() : Make(kind);m.Material.SetFloat(SeedId,Random.Range(0,60));lay(m);
            flashes.Add(new Flash{M=m,Kind=kind,Life=life,Tint=tint,Alpha=alpha});Paint(m,tint,alpha,0,0);
        }
        internal void Stain(Vector3 at,float radius,float life) => Leave(Splat,Spore,life,m=>Disc(m,at,radius,.07f));
        void Spray(Vector3 a,Vector3 b,float height,float life,Color tint) => Leave(Curtain,tint,life,m=>Wall(m,a,b,height));

        // Growth of `size` (x and z across, y up) that stands for `life` seconds.
        internal void Grow(CibariusFungi.Kind kind,Vector3 at,Vector3 size,float life,float delay=0,float rise=.15f,float yaw=-1)
        {
            Growth g;
            if(withered.Count>0) g=withered.Pop();
            else
            {
                var go=new GameObject("Cibarius growth"){layer=2};go.transform.SetParent(root.transform,false);
                g=new Growth{T=go.transform,Filter=go.AddComponent<MeshFilter>(),Renderer=go.AddComponent<MeshRenderer>()};g.Renderer.sharedMaterial=CibariusFungi.Material;
            }
            g.Filter.sharedMesh=CibariusFungi.Shape(kind,Random.Range(0,3));g.T.SetPositionAndRotation(OnFloor(at),Quaternion.Euler(0,yaw<0 ? Random.value*360 : yaw,0));
            g.Size=size;g.Born=Time.time+delay;g.Life=life;g.Rise=rise;g.Wither=Mathf.Min(.9f,life*.5f);g.T.localScale=Vector3.one*.001f;g.Renderer.enabled=false;growing.Add(g);
        }
        void TickMatter(float dt)
        {
            for(int i=flashes.Count-1;i>=0;i--)
            {
                var f=flashes[i];f.Age+=dt;float t=f.Age/f.Life;
                if(t>=1) { f.M.Renderer.enabled=false;spare[f.Kind].Push(f.M);flashes.RemoveAt(i);continue; }
                Paint(f.M,f.Tint,f.Alpha*Mathf.Clamp01((1-t)*3),t,0);
            }
            for(int i=growing.Count-1;i>=0;i--)
            {
                var g=growing[i];float age=Time.time-g.Born;
                if(age>=g.Life) { g.Renderer.enabled=false;withered.Push(g);growing.RemoveAt(i);continue; }
                g.Renderer.enabled=age>0;if(age<=0) continue;
                // It shoots up past its size, settles, and at the end blackens and sinks.
                float u=age/g.Rise,up=u<1 ? 1-Mathf.Pow(1-u,3) : 1+.22f*Mathf.Exp(-(u-1)*1.6f)*Mathf.Sin((u-1)*3.2f),wide=u<1 ? Mathf.Sqrt(Mathf.Max(.02f,up)) : 2-Mathf.Min(1.2f,up);
                float rot=Mathf.Clamp01((age-(g.Life-g.Wither))/g.Wither);
                g.T.localScale=new Vector3(g.Size.x*wide,g.Size.y*Mathf.Max(.01f,up)*(1-.35f*rot*rot),g.Size.z*wide);
                g.Renderer.GetPropertyBlock(block);block.SetFloat(RotId,rot);g.Renderer.SetPropertyBlock(block);
            }
        }
        static bool Once(ref double seen,double at,double now)
        {
            if(at<=0 || now<at || seen==at) return false;
            seen=at;return now-at<.5;
        }
    }
}
