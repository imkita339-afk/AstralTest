using System.Collections.Generic;
using UnityEngine;

namespace Astral
{
    // Client-side death presentation. The server despawns the enemy immediately; every client
    // receives the same death RPC (with the killing blow's direction) and animates the detached
    // visual locally: a hit flash, a physical reaction to the blow, then the body dissolves into
    // stardust. No colliders or gameplay state; bounded particles; cleaned up with the floor.
    public sealed class EnemyDeathVfx : MonoBehaviour
    {
        // Collapse: thrown back and tipped over. Fall: loses hover and crashes. Shatter: comes
        // apart into rigid plates/limbs. Unravel: segments slump tail first. Melt: liquid seeps away.
        public enum Style { Collapse, Melt, Fall, Unravel, Shatter }
        sealed class Piece
        {
            public Transform Transform;
            public Vector3 Scale,Origin,Velocity,Spin;
            public float Delay,Lift,Radius,Dissolve;
            public bool Landed;
            public Bounds Bounds;
        }
        readonly List<Piece> pieces=new List<Piece>();
        readonly List<Object> owned=new List<Object>();
        ParticleSystem dust;
        Style style;
        Color tint;
        Vector3 knock;
        float age,duration,size,emitCarry;
        bool reduced,finished;
        int impactStyle;
        public static int ActiveCount { get; private set; }
        public Style Kind => style;
        public int PieceCount => pieces.Count;
        public float Progress => duration>0 ? Mathf.Clamp01(age/duration) : 1;
        public Vector3 PieceOrigin(int index) => pieces[index].Origin;
        const float Gravity=17;

        public static EnemyDeathVfx Play(IList<Transform> parts,Style style,Color tint,float size,Vector3 center,int impactStyle,float stagger,Vector3 staggerFrom,IList<Object> ownedObjects=null,Vector3 knock=default)
        {
            var go=new GameObject("Enemy death / "+style){layer=2};
            go.transform.position=center;
            if(SectorWorld.Instance && SectorWorld.Instance.EffectsRoot) go.transform.SetParent(SectorWorld.Instance.EffectsRoot,true);
            var vfx=go.AddComponent<EnemyDeathVfx>();
            vfx.Begin(parts,style,tint,size,center,impactStyle,stagger,staggerFrom,ownedObjects,knock);
            return vfx;
        }

        static float Ground(Vector3 p) => SectorWorld.Instance ? SectorWorld.Instance.HeightAt(p) : p.y-1;
        static float Hash(int i,float salt) { float h=Mathf.Sin(i*12.9898f+salt*78.233f)*43758.5453f;return h-Mathf.Floor(h); }

        void Begin(IList<Transform> parts,Style kind,Color color,float bodySize,Vector3 middle,int impact,float stagger,Vector3 staggerFrom,IList<Object> ownedObjects,Vector3 blow)
        {
            style=kind;tint=color;size=Mathf.Max(.4f,bodySize);impactStyle=impact;
            knock=new Vector3(blow.x,0,blow.z);if(knock.sqrMagnitude<.01f) knock=Vector3.forward;knock.Normalize();
            reduced=AstralSession.Instance && AstralSession.Instance.ReducedEffects;
            float scale=Mathf.Lerp(1,1.35f,Mathf.InverseLerp(1.2f,3,size));
            duration=(kind==Style.Unravel ? 1.35f : kind==Style.Fall ? 1.25f : kind==Style.Melt ? 1.05f : kind==Style.Shatter ? 1.2f : 1.05f)*scale;
            if(ownedObjects!=null) owned.AddRange(ownedObjects);
            var list=new List<Transform>();
            foreach(var part in parts) if(part) list.Add(part);
            if(kind==Style.Shatter) list=SplitIntoRenderers(list);
            float farthest=.001f;
            foreach(var part in list) farthest=Mathf.Max(farthest,Vector3.Distance(part.position,staggerFrom));
            Vector3 side=Vector3.Cross(Vector3.up,knock);
            for(int index=0;index<list.Count;index++)
            {
                var part=list[index];
                part.SetParent(transform,true);
                // Freeze every presentation driver; the remnant owns the pose from here.
                foreach(var behaviour in part.GetComponentsInChildren<MonoBehaviour>(true)) behaviour.enabled=false;
                foreach(var collider in part.GetComponentsInChildren<Collider>(true)) Destroy(collider);
                foreach(var line in part.GetComponentsInChildren<LineRenderer>(true)) line.enabled=false;
                foreach(var r in part.GetComponentsInChildren<Renderer>(true)) r.forceRenderingOff=false;
                var bounds=new Bounds(part.position,Vector3.zero);bool any=false;
                foreach(var renderer in part.GetComponentsInChildren<Renderer>())
                {
                    if(!renderer.enabled || renderer is LineRenderer || renderer is TrailRenderer || renderer is ParticleSystemRenderer) continue;
                    if(any) bounds.Encapsulate(renderer.bounds);else { bounds=renderer.bounds;any=true; }
                }
                if(!any) bounds=new Bounds(part.position+Vector3.up*size*.4f,Vector3.one*size*.6f);
                float h1=Hash(index,1),h2=Hash(index,2),h3=Hash(index,3);
                var piece=new Piece{Transform=part,Scale=part.localScale,Origin=part.position,Bounds=bounds,
                    Radius=Mathf.Max(.05f,bounds.extents.y),Lift=Mathf.Max(0,part.position.y-bounds.min.y)};
                switch(kind)
                {
                    case Style.Shatter:
                    {
                        Vector3 outward=bounds.center-middle;outward.y=0;
                        if(outward.sqrMagnitude<.0004f) outward=new Vector3(h1-.5f,0,h2-.5f);
                        outward.Normalize();
                        piece.Velocity=outward*(2.2f+2.6f*h1)+Vector3.up*(3+2.5f*h2)+knock*2.2f;
                        piece.Spin=new Vector3(h1-.5f,h2-.5f,h3-.5f)*900;
                        piece.Dissolve=.45f+.3f*h3;
                        break;
                    }
                    case Style.Unravel:
                        piece.Delay=stagger*(1-Vector3.Distance(part.position,staggerFrom)/farthest);
                        piece.Velocity=knock*(1+h1)+side*(h2-.5f)*1.6f+Vector3.up*(1.2f+h3);
                        piece.Spin=side*(140+120*h1);piece.Dissolve=.5f+.15f*h2;
                        break;
                    case Style.Melt:
                        piece.Delay=stagger*index;piece.Dissolve=.55f;
                        break;
                    case Style.Fall:
                        piece.Velocity=knock*2.6f+Vector3.up*1.5f;
                        piece.Spin=side*220+Vector3.up*(h1-.5f)*120;piece.Dissolve=.62f;
                        break;
                    default:
                        // Thrown back by the blow and tipped over its far edge.
                        piece.Velocity=knock*3.4f+Vector3.up*2.6f;
                        piece.Spin=side*(260+80*h1);piece.Dissolve=.5f;
                        break;
                }
                pieces.Add(piece);
            }
            ActiveCount++;
            CreateDust();
            Flash(middle+Vector3.up*size*.45f);
            if(kind==Style.Melt) Splash();
            Draw(0);
        }

        // Rigid sub-parts (cube plates, crab limbs) each become an independent piece of debris.
        List<Transform> SplitIntoRenderers(List<Transform> roots)
        {
            var result=new List<Transform>();
            foreach(var root in roots)
            {
                // Descend through single-child wrappers to the level where the body branches.
                Transform node=root;
                while(node.childCount==1 && !node.GetComponent<Renderer>()) node=node.GetChild(0);
                var pieces=new List<Transform>();
                foreach(Transform child in node) if(child.gameObject.activeInHierarchy && child.GetComponentInChildren<Renderer>()) pieces.Add(child);
                bool ownBody=node.GetComponent<Renderer>();
                if(pieces.Count+(ownBody ? 1 : 0)<2 || pieces.Count>24) { result.Add(root);continue; }
                foreach(var piece in pieces) { piece.SetParent(null,true);result.Add(piece); }
                if(ownBody) { node.SetParent(null,true);result.Add(node); }
                // The emptied hierarchy (and its owning components) is cleaned up with the remnant.
                if(root!=node || !ownBody) { root.SetParent(transform,true);root.gameObject.SetActive(false); }
            }
            return result;
        }

        void CreateDust()
        {
            dust=gameObject.AddComponent<ParticleSystem>();dust.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=dust.main;main.loop=false;main.playOnAwake=false;main.duration=3;main.simulationSpace=ParticleSystemSimulationSpace.World;
            main.maxParticles=reduced ? 70 : 240;main.startLifetime=1;main.startSpeed=0;main.startSize=.1f;
            var emission=dust.emission;emission.enabled=false;
            var shape=dust.shape;shape.enabled=false;
            var colors=dust.colorOverLifetime;colors.enabled=true;
            var gradient=new Gradient();
            gradient.SetKeys(new[]{new GradientColorKey(Color.white,0),new GradientColorKey(Color.white,1)},
                new[]{new GradientAlphaKey(1,0),new GradientAlphaKey(.7f,.35f),new GradientAlphaKey(0,1)});
            colors.color=gradient;
            var sizes=dust.sizeOverLifetime;sizes.enabled=true;sizes.size=new ParticleSystem.MinMaxCurve(1,AnimationCurve.EaseInOut(0,1,1,.2f));
            var renderer=GetComponent<ParticleSystemRenderer>();renderer.sharedMaterial=CosmicVisuals.Particles;
            renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;renderer.receiveShadows=false;
            dust.Play();
        }
        Color DustColor(float whiteness,float alpha) { Color c=Color.Lerp(tint,Color.white,whiteness);c.a=alpha;return c; }

        // The kill frame: a short white-hot bloom and sparks thrown along the blow.
        void Flash(Vector3 point)
        {
            dust.Emit(new ParticleSystem.EmitParams{position=point,startLifetime=.14f,startSize=size*2.2f,startColor=DustColor(.85f,.9f)},1);
            dust.Emit(new ParticleSystem.EmitParams{position=point,startLifetime=.3f,startSize=size*1.3f,startColor=DustColor(.4f,.7f)},1);
            int sparks=reduced ? 4 : 12;
            for(int i=0;i<sparks;i++)
            {
                Vector3 dir=(knock*1.2f+Random.insideUnitSphere+Vector3.up*.4f).normalized;
                dust.Emit(new ParticleSystem.EmitParams{position=point,velocity=dir*Random.Range(3f,7f),startLifetime=Random.Range(.2f,.4f),
                    startSize=Random.Range(.05f,.1f),startColor=DustColor(.7f,1)},1);
            }
        }
        void Splash()
        {
            int drops=reduced ? 6 : 18,per=Mathf.Max(2,drops/Mathf.Max(1,pieces.Count));
            foreach(var piece in pieces)
            for(int i=0;i<per;i++)
            {
                Vector3 dir=(Random.insideUnitSphere+Vector3.up*1.2f).normalized;dir.y=Mathf.Abs(dir.y);
                dust.Emit(new ParticleSystem.EmitParams{position=piece.Bounds.center,velocity=dir*Random.Range(1.5f,3.5f),startLifetime=Random.Range(.35f,.6f),
                    startSize=Random.Range(.08f,.16f)*Mathf.Lerp(1,1.4f,size/3),startColor=DustColor(.2f,.85f)},1);
            }
        }
        void GroundPuff(Vector3 point,float radius,int count)
        {
            if(reduced) count=Mathf.Max(3,count/3);
            for(int i=0;i<count;i++)
            {
                float a=i*Mathf.PI*2/count+Random.value*.3f;Vector3 radial=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                dust.Emit(new ParticleSystem.EmitParams{position=point+radial*radius*.3f+Vector3.up*.08f,velocity=radial*(1.2f+radius*1.6f)+Vector3.up*.35f,
                    startLifetime=.5f,startSize=.12f+radius*.06f,startColor=DustColor(.5f,.5f)},1);
            }
        }

        void Update()
        {
            if(finished) { age+=Time.deltaTime;if(age>duration+1.3f) Destroy(gameObject);return; }
            float dt=Mathf.Min(Time.deltaTime,.05f);age+=dt;
            Simulate(dt);
            Draw(dt);
            if(age>=duration) Finish();
        }

        void Simulate(float dt)
        {
            foreach(var piece in pieces)
            {
                if(!piece.Transform || age<piece.Delay || style==Style.Melt) continue;
                var t=piece.Transform;
                piece.Velocity+=Vector3.down*Gravity*(style==Style.Unravel ? .8f : 1)*dt;
                Vector3 p=t.position+piece.Velocity*dt;
                float floor=Ground(p)+piece.Lift*.6f;
                if(p.y<floor)
                {
                    p.y=floor;
                    if(!piece.Landed || piece.Velocity.y<-2.5f)
                    {
                        float impact=Mathf.Clamp01(-piece.Velocity.y/8);
                        if(impact>.15f) GroundPuff(p,Mathf.Max(.3f,piece.Radius)*(.6f+impact),style==Style.Shatter ? 4 : 10);
                        if(style==Style.Fall && !piece.Landed) CemeteryImpactVfx.Emit(new Vector3(p.x,floor,p.z),Vector3.up,impactStyle,size*.9f);
                    }
                    piece.Landed=true;
                    // Bounce a little, then slide to rest with friction.
                    piece.Velocity=new Vector3(piece.Velocity.x*.55f,Mathf.Max(0,-piece.Velocity.y*(style==Style.Shatter ? .32f : .18f)),piece.Velocity.z*.55f);
                    piece.Spin*=.6f;
                }
                t.position=p;
                if(piece.Spin.sqrMagnitude>.01f) t.rotation=Quaternion.AngleAxis(piece.Spin.magnitude*dt,piece.Spin.normalized)*t.rotation;
                piece.Spin*=Mathf.Exp(-(piece.Landed ? 6 : .8f)*dt);
            }
        }

        static float Smooth(float x) { x=Mathf.Clamp01(x);return x*x*(3-2*x); }

        void Draw(float dt)
        {
            for(int i=0;i<pieces.Count;i++)
            {
                var piece=pieces[i];var tr=piece.Transform;if(!tr) continue;
                float local=Mathf.Clamp01((age-piece.Delay)/Mathf.Max(.05f,duration-piece.Delay));
                float dissolve=Smooth((local-piece.Dissolve)/(1-piece.Dissolve));
                if(style==Style.Melt)
                {
                    // A liquid body loses cohesion: it slumps, spreads thin and seeps into the ground.
                    float slump=Smooth(local/.5f);
                    tr.localScale=Vector3.Scale(piece.Scale,new Vector3(1+.45f*slump,Mathf.Lerp(1,.16f,slump),1+.45f*slump))*(1-dissolve*.85f);
                    Vector3 p=piece.Origin;p.y=Mathf.Lerp(piece.Origin.y,Ground(piece.Origin),slump)-.12f*dissolve*size;tr.position=p;
                }
                // Uniform shrink only while dissolving: no swelling or squashing of a solid body.
                else tr.localScale=piece.Scale*Mathf.Lerp(1,.04f,dissolve*dissolve);
                if(dt>0 && dissolve>0 && dissolve<1) EmitFrom(piece,(reduced ? 25 : 75)*Mathf.Sin(dissolve*Mathf.PI)*Mathf.Lerp(.6f,1.5f,size/3)/Mathf.Sqrt(pieces.Count),dt);
            }
        }

        // Stardust rises from the dissolving body.
        void EmitFrom(Piece piece,float rate,float dt)
        {
            emitCarry+=rate*dt;int count=Mathf.FloorToInt(emitCarry);emitCarry-=count;
            if(count<=0 || !piece.Transform) return;
            Vector3 c=piece.Transform.position+(piece.Bounds.center-piece.Origin);
            Vector3 extent=Vector3.Scale(piece.Bounds.extents,new Vector3(1,.6f,1))*Mathf.Clamp01(piece.Transform.localScale.magnitude/Mathf.Max(.0001f,piece.Scale.magnitude));
            for(int n=0;n<count;n++)
            {
                Vector3 p=c+Vector3.Scale(extent,new Vector3(Random.Range(-1f,1f),Random.Range(-1f,1f),Random.Range(-1f,1f)));
                dust.Emit(new ParticleSystem.EmitParams{position=p,velocity=new Vector3(Random.Range(-.3f,.3f),Random.Range(.8f,2f),Random.Range(-.3f,.3f)),
                    startLifetime=Random.Range(.5f,1f),startSize=Random.Range(.04f,.11f)*Mathf.Lerp(1,1.6f,size/3),
                    startColor=DustColor(Random.Range(.2f,.65f),Random.Range(.6f,.95f))},1);
            }
        }

        void Finish()
        {
            finished=true;
            foreach(var piece in pieces)
            {
                if(!piece.Transform) continue;
                if(pieces.Count<=3) dust.Emit(new ParticleSystem.EmitParams{position=piece.Transform.position+Vector3.up*.1f,startLifetime=.25f,
                    startSize=Mathf.Max(.3f,piece.Radius*1.2f),startColor=DustColor(.6f,.5f)},1);
                piece.Transform.gameObject.SetActive(false);
            }
        }

        void OnDestroy()
        {
            ActiveCount=Mathf.Max(0,ActiveCount-1);
            foreach(var o in owned) if(o) Destroy(o);
        }
    }
}
