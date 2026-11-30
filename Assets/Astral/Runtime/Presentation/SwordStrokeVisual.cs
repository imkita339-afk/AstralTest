using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Astral
{
    // A stroke owns one reusable mesh. Samples come from network time, so a late frame
    // still shows a complete crescent or blink seam, even on its first observed frame.
    internal sealed class SwordStrokeVisual : MonoBehaviour
    {
        static readonly Color Steel=new Color(.44f,.70f,.95f), Opal=new Color(.78f,.98f,1);
        static readonly Color Ink=new Color(.44f,.22f,.71f), Lilac=new Color(.92f,.76f,1);
        static readonly Vector2 WhiteTexel=new Vector2(.5f,.5f);
        readonly List<Vector3> vertices=new List<Vector3>(1024);
        readonly List<Color32> colors=new List<Color32>(1024);
        readonly List<Vector2> uv=new List<Vector2>(1024);
        readonly List<int> triangles=new List<int>(4096);
        Mesh mesh;
        MeshRenderer surface;
        Color baseTint,edgeTint;
        float opacity;
        const float Afterglow=.66f,ReducedAfterglow=.095f;
        // At the fastest supported cadence five slots cover the live cut and all fading cuts.
        readonly Trace[] traces=new Trace[5];
        int nextTrace;
        Matrix4x4 strokeToMesh;
        Trace drawing;

        sealed class Trace
        {
            public SwordStroke Stroke;
            public Quaternion Facing;
            public Vector3 Origin;
            public int Tier;
            readonly Vector3[] offsets=new Vector3[33];
            int filled;
            float previousPhase;
            Vector3 previousOffset;

            public void Begin(SwordStroke stroke,Vector3 origin,Quaternion facing,int tier)
            {
                Stroke=stroke;Origin=stroke.Action==SwordAction.Slash ? stroke.Origin : origin;
                Facing=facing;Tier=tier;filled=0;previousPhase=0;previousOffset=offsets[0]=Vector3.zero;
            }
            public void TrackSlash(float phase,Vector3 origin)
            {
                Vector3 offset=Quaternion.Inverse(Facing)*(origin-Origin);
                int last=Mathf.Min(32,Mathf.FloorToInt(phase*32));
                for(int i=filled+1;i<=last;i++)
                    offsets[i]=Vector3.Lerp(previousOffset,offset,Mathf.InverseLerp(previousPhase,phase,i/32f));
                filled=last;previousPhase=phase;previousOffset=offset;
            }
            public Vector3 SlashOffset(float phase)
            {
                int i=Mathf.Min(Mathf.FloorToInt(phase*32),filled);
                return i<filled ? Vector3.Lerp(offsets[i],offsets[i+1],phase*32-i) :
                    Vector3.Lerp(offsets[i],previousOffset,Mathf.InverseLerp(i/32f,previousPhase,phase));
            }
        }

        internal static SwordStrokeVisual Create(Transform parent)
        {
            var go=new GameObject("Blade sweep and starlight"){layer=2};
            go.transform.SetParent(parent,false);
            var effect=go.AddComponent<SwordStrokeVisual>();
            effect.mesh=new Mesh{name="Swept cutting edge"};
            effect.mesh.MarkDynamic();
            go.AddComponent<MeshFilter>().sharedMesh=effect.mesh;
            effect.surface=go.AddComponent<MeshRenderer>();
            effect.surface.sharedMaterial=CosmicVisuals.Particles;
            effect.surface.shadowCastingMode=ShadowCastingMode.Off;
            effect.surface.receiveShadows=false;
            effect.surface.enabled=false;
            return effect;
        }

        internal bool Draw(SwordStroke stroke,double now,int tier,float length,float arc,
            Vector3 origin,Quaternion facing,bool echo,bool reduced,float visibility)
        {
            if(visibility<=0)
            {
                surface.enabled=false;
                return false;
            }
            vertices.Clear();colors.Clear();uv.Clear();triangles.Clear();
            opacity=visibility*(echo ? .82f : 1)*(reduced ? .62f : 1);
            Matrix4x4 toMesh=transform.worldToLocalMatrix;
            float phase=stroke.Phase(now);
            if(stroke.Action==SwordAction.Slash || stroke.Action==SwordAction.Thrust)
            {
                var trace=traces[(nextTrace+traces.Length-1)%traces.Length];
                if(trace==null || trace.Stroke.Sequence!=stroke.Sequence)
                {
                    trace=traces[nextTrace] ?? (traces[nextTrace]=new Trace());
                    nextTrace=(nextTrace+1)%traces.Length;
                    trace.Begin(stroke,origin,facing,tier);
                }
                trace.Stroke=stroke;
                if(stroke.Action==SwordAction.Slash) trace.TrackSlash(phase,origin);
                else trace.Origin=origin; // The authority can revise the departure on the blink frame.
            }
            if(stroke.Action==SwordAction.Charge && !reduced && tier>=2)
            {
                edgeTint=tier==3 ? Lilac : Opal;
                strokeToMesh=toMesh*Matrix4x4.TRS(origin,facing,Vector3.one);
                float glint=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.58f,.96f,phase));
                Star(SwordMotion.Mouth+Vector3.up*.06f,.105f*glint,1);
            }
            foreach(var trace in traces)
            {
                if(trace==null || trace.Stroke.Action==SwordAction.Idle) continue;
                var cut=trace.Stroke;
                bool slash=cut.Action==SwordAction.Slash;
                float start=slash ? SwordMotion.SlashStart : cut.Blink ? SwordMotion.BlinkPhase : SwordMotion.ThrustStart;
                float end=slash ? SwordMotion.SlashEnd : SwordMotion.ThrustEnd;
                if(!slash && !cut.Blink && cut.Hit) end=Mathf.Clamp(cut.ContactPhase,start,end);
                float age=(float)(now-cut.Began)/cut.Duration;
                float memory=(reduced ? ReducedAfterglow : Afterglow)/cut.Duration;
                if(age>end+memory) continue;
                drawing=trace;
                strokeToMesh=toMesh*Matrix4x4.TRS(trace.Origin,trace.Facing,Vector3.one);
                baseTint=trace.Tier==3 ? Ink : Steel;
                edgeTint=trace.Tier==3 ? Lilac : Opal;
                if(cut.Blink) Blink(cut,age,trace.Tier,length,arc,reduced);
                Sweep(cut,age,trace.Tier,length,arc,start,end,memory,reduced);
            }

            surface.enabled=triangles.Count>0;
            if(!surface.enabled) return false;
            // Never upload a broken mesh: one non-finite vertex corrupts the bounds of the whole stroke.
            for(int i=0;i<vertices.Count;i++)
            {
                var v=vertices[i];
                if(float.IsFinite(v.x) && float.IsFinite(v.y) && float.IsFinite(v.z)) continue;
                surface.enabled=false;return false;
            }
            mesh.Clear();
            mesh.SetVertices(vertices);mesh.SetColors(colors);mesh.SetUVs(0,uv);
            mesh.SetTriangles(triangles,0,true);
            return true;
        }

        void Sweep(SwordStroke stroke,float phase,int tier,float length,float arc,float start,float end,float memory,bool reduced)
        {
            float head=Mathf.Min(phase,end),tail=Mathf.Max(start,phase-memory);
            if(head-tail<.001f) return;
            float fade=Mathf.Clamp01((end+memory-phase)/memory);
            bool cut=stroke.Action==SwordAction.Slash || stroke.Blink;
            Vector3 exit=stroke.Blink ? Quaternion.Inverse(drawing.Facing)*(stroke.BlinkDestination-stroke.Origin) : Vector3.zero;
            int steps=reduced ? 5 : 28;
            Color savedBase=baseTint,savedEdge=edgeTint;
            // Layer 0 is a wide, faint haze of displaced starlight behind the crisp edge (layer 1).
            for(int layer=reduced ? 1 : 0;layer<2;layer++)
            {
                bool haze=layer==0;
                if(haze) { baseTint=Color.Lerp(savedBase,savedEdge,.35f);edgeTint=Color.Lerp(savedEdge,Color.white,.15f); }
                else { baseTint=savedBase;edgeTint=savedEdge; }
                float hazeTail=haze ? Mathf.Max(start,phase-memory*1.35f) : tail;
                if(head-hazeTail<.001f) continue;
                for(int i=0;i<=steps;i++)
                {
                    float t=(float)i/steps;
                    float sample=Mathf.Lerp(hazeTail,head,t);
                    BladePose pose=SwordAttackAnimation.Pose(stroke,sample,tier>=2,length,arc);
                    Vector3 axis=pose.Axis;
                    Vector3 foot=stroke.Blink ? exit : cut ? drawing.SlashOffset(sample) : Vector3.forward*SwordMotion.Advance(stroke,sample);
                    float belly=Mathf.Sin(t*Mathf.PI);
                    // A slightly sharper leading end: most of the light sits just behind the blade.
                    // sin(pi) is a tiny negative float; a fractional power of it is NaN.
                    float lead=Mathf.Pow(Mathf.Max(0,belly),.75f)*(.55f+.45f*t);
                    if(cut)
                    {
                        bool overhead=!stroke.Blink && stroke.Combo==2;
                        Vector3 normal=Vector3.ProjectOnPlane(overhead ? Vector3.right : Vector3.up,axis).normalized;
                        Vector3 center=foot+pose.Grip+axis*(length*(haze ? .70f+.18f*t : .78f+.16f*t));
                        float width=length*(reduced ? .068f : haze ? .52f : .33f)*lead;
                        Section(center,axis*width,normal*(lead*(haze ? .16f : .085f)),fade*(haze ? .30f : 1)*(.37f+.63f*t),i);
                    }
                    else
                    {
                        Vector3 tip=foot+pose.Grip+axis*(length*.98f);
                        float spread=haze ? .30f : reduced ? .047f : .13f;
                        Section(tip,Vector3.right*(lead*spread),Vector3.up*((haze ? .16f : .06f)*lead),fade*(haze ? .34f : 1)*(.22f+.78f*t),i);
                    }
                }
            }
            baseTint=savedBase;edgeTint=savedEdge;
            if(reduced || stroke.Blink || !cut) return;
            // Stars peel away from specific points on the cutting edge and drift a few centimetres.
            for(int i=0;i<10;i++)
            {
                float birth=Mathf.Lerp(start,end,(i+.5f)/10);
                float age=(phase-birth)/.23f;
                if(age<0 || age>=1) continue;
                var pose=SwordAttackAnimation.Pose(stroke,birth,tier>=2,length,arc);
                var star=drawing.SlashOffset(birth)+pose.Grip+pose.Axis*(length*(.74f+.19f*Noise(i,stroke.Combo)));
                star.y+=.13f*age;
                Star(star,(.064f+.045f*Noise(i,4))*(1-age),fade);
            }
        }

        void Blink(SwordStroke stroke,float phase,int tier,float length,float arc,bool reduced)
        {
            float blink=SwordMotion.BlinkPhase;
            Vector3 travel=Vector3.forward*stroke.StopAt;
            if(phase<blink)
            {
                if(!reduced)
                    Star(SwordMotion.Mouth+Vector3.up*.06f,.115f*Mathf.SmoothStep(.4f,1,phase/blink),.9f);
                return;
            }
            float age=Mathf.Clamp01((phase-blink)*stroke.Duration/(reduced ? ReducedAfterglow : Afterglow));
            if(age>=1) return;
            // The stroke, including its wall-clipped endpoint, stays in the recorded attack frame.
            // The tail retracts into the exit as the narrow cut in space closes.
            float tail=age*age*.86f;
            for(int i=0;i<=8;i++)
            {
                float t=i/8f;
                float u=Mathf.Lerp(tail,1,t);
                float belly=Mathf.Sin(Mathf.PI*t);
                Vector3 center=travel*u+new Vector3(Mathf.Sin(u*Mathf.PI)*.042f,.81f+.15f*u,0);
                float width=(reduced ? .12f : .35f)*belly*(1-age)*Mathf.Clamp01(travel.magnitude/.28f);
                Section(center,Vector3.right*width,Vector3.up*(width*.74f),(1-age)*(.42f+.58f*t),i);
            }
            var exitPose=SwordAttackAnimation.Pose(stroke,phase,true,length,arc);
            Vector3 edge=travel+Quaternion.Inverse(drawing.Facing)*Vector3.up*stroke.Rise+exitPose.Grip+exitPose.Axis*(length*.83f);
            if(!reduced) Star(edge,.14f*(1-age),1);
            if(reduced || travel.sqrMagnitude<.01f) return;
            for(int side=-1;side<=1;side+=2)
            {
                for(int i=0;i<=16;i++)
                {
                    float t=i/16f,u=Mathf.Lerp(tail,1,t),bow=Mathf.Sin(Mathf.PI*t);
                    Vector3 center=travel*u+new Vector3(side*SwordMotion.BlinkCutRadius*bow*(1-age*.55f),.87f+side*.22f*bow,0);
                    Section(center,Vector3.right*.12f*bow,Vector3.up*.04f*bow,(1-age)*bow,i);
                }
            }
            for(int i=0;i<9;i++)
            {
                float u=(i+.5f)/9;
                float scatter=.10f+.27f*age;
                var point=travel*u+new Vector3((Noise(i,1)-.5f)*2*scatter,.88f+(Noise(i,2)-.5f)*.52f+age*.13f,0);
                Star(point,(.045f+.058f*Noise(i,3))*(1-age),1-age);
            }
        }

        static float Noise(int i,int seed) => Mathf.Repeat(Mathf.Sin((i+1)*17.37f+seed*9.43f)*179.21f,1);

        // The narrow bright lip stays distinct from the two coloured bevels in an oblique view.
        void Section(Vector3 center,Vector3 width,Vector3 ridge,float alpha,int index)
        {
            const int sides=6;
            int next=vertices.Count;
            Vertex(center-width,baseTint,.05f*alpha);
            Vertex(center+ridge,baseTint,.68f*alpha);
            Vertex(center+width*.83f+ridge*.30f,edgeTint,.58f*alpha);
            Vertex(center+width,Color.Lerp(edgeTint,Color.white,.64f),alpha);
            Vertex(center+width*.83f-ridge*.30f,edgeTint,.52f*alpha);
            Vertex(center-ridge,edgeTint,.34f*alpha);
            if(index==0) return;
            for(int i=0;i<sides;i++)
            {
                int a=next+i,b=next+(i+1)%sides;
                Triangle(a-sides,b-sides,a);
                Triangle(b-sides,b,a);
            }
        }

        void Star(Vector3 center,float radius,float alpha)
        {
            if(radius<.004f) return;
            int first=vertices.Count;
            Vertex(center+Vector3.forward*(radius*.36f),Color.white,alpha);
            Vertex(center-Vector3.forward*(radius*.36f),edgeTint,alpha);
            // Two shallow pyramids meet at a four-pointed rim; the glint reads in oblique views.
            for(int i=0;i<8;i++)
            {
                float angle=i*Mathf.PI*.25f,r=(i%2==0 ? 1 : .23f)*radius;
                Vertex(center+new Vector3(Mathf.Cos(angle)*r,Mathf.Sin(angle)*r*1.22f,0),edgeTint,(i%2==0 ? .22f : .86f)*alpha);
            }
            for(int i=0;i<8;i++)
            {
                int a=first+2+i,b=first+2+(i+1)%8;
                Triangle(first,a,b);Triangle(first+1,b,a);
            }
        }

        void Vertex(Vector3 position,Color tint,float alpha)
        {
            tint.a=alpha*opacity;
            vertices.Add(strokeToMesh.MultiplyPoint3x4(position));colors.Add(tint);uv.Add(WhiteTexel);
        }

        void Triangle(int a,int b,int c)
        {
            triangles.Add(a);triangles.Add(b);triangles.Add(c);
        }

        void OnDisable()
        {
            foreach(var trace in traces) if(trace!=null) trace.Stroke=default;
        }
        void OnDestroy()
        {
            if(Application.isPlaying) Destroy(mesh);
            else DestroyImmediate(mesh);
        }
    }
}
