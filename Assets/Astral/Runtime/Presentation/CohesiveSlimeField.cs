using UnityEngine;

namespace Astral
{
    // Overlapping density lobes in a ground-aligned frame, in units of the body's size.
    public sealed class CohesiveSlimeField
    {
        public const int ParticleCount=12;
        public const float Iso=.24f;
        public static readonly Vector3 Minimum=new Vector3(-.78f,-.035f,-.78f);
        public static readonly Vector3 Maximum=new Vector3(.78f,.87f,.78f);
        readonly Vector3[] positions=new Vector3[ParticleCount];
        readonly Vector3[] velocities=new Vector3[ParticleCount];
        readonly Vector3[] radii=new Vector3[ParticleCount];
        Vector3 flow,bellyFlow,tailFlow;
        Vector3 fusionA,fusionB,fusionC;
        float fusionWeight;
        float clock,stride,pace;
        public Vector3 Core => positions[0];
        public Vector3 Flow => flow;
        public Vector3 Particle(int i) => positions[i];
        public int Steps { get; private set; }

        public CohesiveSlimeField(float seed=0)
        {
            clock=seed;
            ResetMotion();
        }
        public void ResetMotion()
        {
            flow=bellyFlow=tailFlow=Vector3.zero;
            stride=pace=0;
            for(int i=0;i<ParticleCount;i++)
            {
                positions[i]=Anchor(i,0,0);
                velocities[i]=Vector3.zero;
                radii[i]=Radius(i,0,0,0);
            }
        }
        Vector3 Anchor(int i,float charge,float impact)
        {
            float fold=Mathf.Sin(stride-1.15f);
            Vector3 bellyShift=bellyFlow*(.035f+fold*.115f)-tailFlow*.034f;
            if(i==0)
                return new Vector3(-.027f,.247f+fold*pace*.045f-charge*.065f-impact*.075f,-.038f)+bellyShift;
            if(i<=7)
            {
                float a=(i-1)*Mathf.PI*2/7+.13f+.056f*Mathf.Sin(i*2.31f);
                Vector3 direction=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                float front=Mathf.Max(0,Vector3.Dot(direction,flow));
                float rear=Mathf.Max(0,-Vector3.Dot(direction,tailFlow));
                // The leading edge reaches low, the belly rolls over it, and the rear
                // still stretches along the old path while the front takes a turn.
                float reach=.5f+.5f*Mathf.Sin(stride+.85f);
                float release=.5f+.5f*Mathf.Sin(stride-2.35f);
                float shoulder=Shoulder(i);
                float radius=.330f+shoulder*.018f+.010f*Mathf.Sin(i*1.73f)+.008f*Mathf.Sin(clock*1.6f+i)
                    +front*(.032f+.112f*reach)+rear*(.024f+.092f*release)
                    -.042f*Mathf.Max(0,pace-front-rear)+impact*.025f;
                float lift=.109f+shoulder*.016f-front*reach*.048f+rear*(1-release)*.027f;
                return direction*radius+Vector3.up*lift+bellyFlow*.022f;
            }
            float angle=(i-8)*Mathf.PI*.5f+.4f;
            Vector3 crown=new Vector3(-.054f,.31f,-.082f);
            float heave=.070f*pace*fold+.010f*Mathf.Sin(clock*1.8f);
            return crown+new Vector3(Mathf.Cos(angle)*.15f,.046f*(1-Mathf.Sin(angle))+heave-charge*.105f-impact*.14f,Mathf.Sin(angle)*.13f)
                +bellyShift*1.2f;
        }
        // Two side banks and a forward shoulder feed the thinner, resting meniscus.
        static float Shoulder(int i) => i==1 || i==3 || i==5 ? 1 : 0;
        Vector3 Radius(int i,float charge,float impact,float stretch)
        {
            if(i==0) return new Vector3(.578f+stretch*.022f+charge*.035f+impact*.045f,
                .348f-stretch*.045f-charge*.045f-impact*.055f,.578f+stretch*.022f+charge*.025f+impact*.04f);
            if(i<=7)
            {
                float shoulder=Shoulder(i);
                return new Vector3(.304f+shoulder*.012f,.152f+shoulder*.026f,.304f+shoulder*.012f);
            }
            return new Vector3(.28f,.29f,.27f);
        }
        public void Step(float dt,Vector3 localVelocity,float charge,float impact)
        {
            dt=Mathf.Clamp(dt,0,.08f);
            Vector3 travel=Vector3.ClampMagnitude(new Vector3(localVelocity.x,0,localVelocity.z)/2.65f,1);
            float speed=travel.magnitude;
            int substeps=Mathf.Max(1,Mathf.CeilToInt(dt*60));
            float h=dt/substeps;
            float frontResponse=1-Mathf.Exp(-18*h),bellyResponse=1-Mathf.Exp(-9*h),rearResponse=1-Mathf.Exp(-4*h);
            for(int s=0;s<substeps;s++)
            {
                flow=Vector3.Lerp(flow,travel,frontResponse);
                bellyFlow=Vector3.Lerp(bellyFlow,travel,bellyResponse);
                tailFlow=Vector3.Lerp(tailFlow,travel,rearResponse);
                pace+=(speed-pace)*bellyResponse;
                clock+=h;
                stride+=h*pace*10;
                if(stride>=2*Mathf.PI) stride-=2*Mathf.PI;
                float stretch=pace*Mathf.Cos(stride-1.15f);
                for(int i=0;i<ParticleCount;i++)
                {
                    Vector3 anchor=Anchor(i,charge,impact);
                    velocities[i]+=((anchor-positions[i])*(i<=7 ? 195 : 130)-velocities[i]*(i<=7 ? 22 : 20))*h;
                    positions[i]+=velocities[i]*h;
                    if(i>0)
                    {
                        Vector3 delta=positions[i]-positions[0];
                        Vector3 footprint=Vector3.ClampMagnitude(new Vector3(delta.x,0,delta.z),.49f);
                        footprint.y=Mathf.Clamp(delta.y,-.23f,i<=7 ? .18f : .29f);
                        positions[i]=positions[0]+footprint;
                        positions[i].y=Mathf.Max(.072f,positions[i].y);
                    }
                    radii[i]=Radius(i,charge,impact,stretch);
                }
                Steps++;
            }
        }
        public float Sample(Vector3 p)
        {
            float density=0;
            for(int i=0;i<ParticleCount;i++)
            {
                Vector3 d=p-positions[i],r=radii[i];
                float q=1-d.x*d.x/(r.x*r.x)-d.y*d.y/(r.y*r.y)-d.z*d.z/(r.z*r.z);
                if(q>0) density+=q*q*q*(i==0 ? 1.28f : .85f);
            }
            if(fusionWeight>0)
                density=density*(1-fusionWeight)+(Fusion(p,fusionA)+Fusion(p,fusionB)+Fusion(p,fusionC))*fusionWeight;
            // A small meniscus above the terrain, without chopping off a visible old mesh.
            return Mathf.Min(density-Iso,(p.y-.012f)*4);
        }
        public Vector3 Normal(Vector3 p)
        {
            Vector3 gradient=Vector3.zero;float density=0;
            for(int i=0;i<ParticleCount;i++)
            {
                Vector3 d=p-positions[i],r=radii[i];
                float x=d.x/(r.x*r.x),y=d.y/(r.y*r.y),z=d.z/(r.z*r.z);
                float q=1-d.x*x-d.y*y-d.z*z;
                if(q<=0) continue;
                float weight=i==0 ? 1.28f : .85f;
                density+=q*q*q*weight;gradient+=new Vector3(x,y,z)*(6*q*q*weight);
            }
            if(fusionWeight>0)
            {
                Vector3 sum=FusionGradient(p,fusionA)+FusionGradient(p,fusionB)+FusionGradient(p,fusionC);
                gradient=gradient*(1-fusionWeight)+sum*fusionWeight;
                density=density*(1-fusionWeight)+(Fusion(p,fusionA)+Fusion(p,fusionB)+Fusion(p,fusionC))*fusionWeight;
            }
            if((p.y-.012f)*4<density-Iso+.0005f) return Vector3.down;
            return gradient.sqrMagnitude>.000001f ? gradient.normalized : Vector3.up;
        }
        public void SetFusion(Vector3 a,Vector3 b,Vector3 c,float progress)
        {fusionA=a;fusionB=b;fusionC=c;float t=Mathf.Clamp01(progress);fusionWeight=1-t*t*(3-2*t);}
        static float Fusion(Vector3 p,Vector3 foot)
        {
            Vector3 d=p-foot-Vector3.up*.135f;
            float q=1-d.x*d.x/.1296f-d.y*d.y/.0729f-d.z*d.z/.1296f;
            return q>0 ? q*q*q*1.3f : 0;
        }
        static Vector3 FusionGradient(Vector3 p,Vector3 foot)
        {
            Vector3 d=p-foot-Vector3.up*.135f;
            Vector3 v=new Vector3(d.x/.1296f,d.y/.0729f,d.z/.1296f);float q=1-Vector3.Dot(d,v);
            return q>0 ? v*(6*q*q*1.3f) : Vector3.zero;
        }
    }

    // A consistent six-tetrahedra decomposition avoids the ambiguous saddle cells of
    // surface nets. Shared grid-edge vertices make one closed welded isosurface, not triangle soup.
    public sealed class CohesiveSlimeSurface
    {
        public const int MaximumX=24,MaximumY=16,MaximumZ=24;
        const int MaximumCells=MaximumX*MaximumY*MaximumZ;
        readonly float[] samples=new float[(MaximumX+1)*(MaximumY+1)*(MaximumZ+1)];
        readonly int[] cornerIds=new int[8],inside=new int[4],outside=new int[4];
        readonly Vector3[] points=new Vector3[8];
        readonly System.Collections.Generic.Dictionary<long,int> edgeVertices=new System.Collections.Generic.Dictionary<long,int>(MaximumCells);
        static readonly int[] Tetrahedra={0,1,3,7, 0,3,2,7, 0,2,6,7, 0,6,4,7, 0,4,5,7, 0,5,1,7};
        public readonly Vector3[] Vertices=new Vector3[MaximumCells];
        public readonly Vector3[] Normals=new Vector3[MaximumCells];
        public readonly Vector2[] UV=new Vector2[MaximumCells];
        public readonly int[] Indices=new int[MaximumCells*6];
        public int VertexCount { get; private set; }
        public int IndexCount { get; private set; }
        public int Resolution { get; private set; }
        public bool Overflowed { get; private set; }
        int nx,ny,nz;
        CohesiveSlimeField field;
        int S(int x,int y,int z) => (z*(ny+1)+y)*(nx+1)+x;
        public void Build(CohesiveSlimeField source,int quality)
        {
            field=source;nx=quality==0 ? 24 : quality==1 ? 18 : 12;
            ny=quality==0 ? 16 : quality==1 ? 12 : 8;nz=nx;Resolution=nx;
            VertexCount=IndexCount=0;Overflowed=false;edgeVertices.Clear();
            Vector3 lo=CohesiveSlimeField.Minimum,extent=CohesiveSlimeField.Maximum-lo;
            Vector3 step=new Vector3(extent.x/nx,extent.y/ny,extent.z/nz);
            for(int z=0;z<=nz;z++) for(int y=0;y<=ny;y++) for(int x=0;x<=nx;x++)
                samples[S(x,y,z)]=field.Sample(lo+new Vector3(x*step.x,y*step.y,z*step.z));
            for(int z=0;z<nz;z++) for(int y=0;y<ny;y++) for(int x=0;x<nx;x++)
            {
                int mask=0;
                for(int k=0;k<8;k++)
                {
                    int dx=k&1,dy=(k>>1)&1,dz=(k>>2)&1;
                    cornerIds[k]=S(x+dx,y+dy,z+dz);
                    points[k]=lo+new Vector3((x+dx)*step.x,(y+dy)*step.y,(z+dz)*step.z);
                    if(samples[cornerIds[k]]>0) mask|=1<<k;
                }
                if(mask==0 || mask==255) continue;
                // A hard memory limit, including pathological future parameter edits. The
                // presentation falls back to a coarser grid instead of growing buffers in combat.
                if(VertexCount+36>Vertices.Length || IndexCount+36>Indices.Length) {Overflowed=true;return;}
                for(int tet=0;tet<6;tet++)
                {
                    int ni=0,no=0;
                    for(int k=0;k<4;k++)
                    {
                        int corner=Tetrahedra[tet*4+k];
                        if(samples[cornerIds[corner]]>0) inside[ni++]=corner;else outside[no++]=corner;
                    }
                    if(ni==0 || ni==4) continue;
                    Vector3 solid=Vector3.zero,empty=Vector3.zero;
                    for(int k=0;k<ni;k++) solid+=points[inside[k]];
                    for(int k=0;k<no;k++) empty+=points[outside[k]];
                    Vector3 outward=empty/no-solid/ni;
                    if(ni==1) Triangle(Vertex(inside[0],outside[0]),Vertex(inside[0],outside[1]),Vertex(inside[0],outside[2]),outward);
                    else if(ni==3) Triangle(Vertex(outside[0],inside[0]),Vertex(outside[0],inside[1]),Vertex(outside[0],inside[2]),outward);
                    else
                    {
                        int a=Vertex(inside[0],outside[0]),b=Vertex(inside[0],outside[1]),c=Vertex(inside[1],outside[0]),d=Vertex(inside[1],outside[1]);
                        Triangle(a,b,c,outward);Triangle(b,d,c,outward);
                    }
                }
            }
            // Keep the smooth analytic gradient: averaging the thin tetrahedral triangles
            // creates jagged specular highlights. Only a rare saddle/meniscus corner needs
            // projection into its actual geometric face hemisphere. Winding stays topological.
            for(int pass=0;pass<12;pass++)
            {
                bool changed=false;
                for(int i=0;i<IndexCount;i+=3)
                {
                    int a=Indices[i],b=Indices[i+1],c=Indices[i+2];
                    Vector3 face=Vector3.Cross(Vertices[b]-Vertices[a],Vertices[c]-Vertices[a]);
                    float length=face.magnitude;if(length<1e-20f) continue;face/=length;
                    float agreement=Vector3.Dot(face,Normals[a]+Normals[b]+Normals[c]);
                    if(agreement>.04f) continue;
                    // Correct the interpolated normal as a group. At the lip a vertex can
                    // legitimately point past one face while its triangle still shades outwards.
                    Vector3 correction=face*((.18f-agreement)*.48f);
                    Normals[a]=(Normals[a]+correction).normalized;
                    Normals[b]=(Normals[b]+correction).normalized;
                    Normals[c]=(Normals[c]+correction).normalized;
                    changed=true;
                }
                if(!changed) break;
            }
        }
        int Vertex(int a,int b)
        {
            int ca=cornerIds[a],cb=cornerIds[b];
            long key=ca<cb ? ((long)ca<<32)|(uint)cb : ((long)cb<<32)|(uint)ca;
            if(edgeVertices.TryGetValue(key,out int existing)) return existing;
            float va=samples[ca],vb=samples[cb];
            Vector3 point=Vector3.LerpUnclamped(points[a],points[b],va/(va-vb));
            int v=VertexCount++;Vertices[v]=point;Normals[v]=field.Normal(point);UV[v]=new Vector2(point.x,point.z);edgeVertices.Add(key,v);return v;
        }
        void Triangle(int a,int b,int c,Vector3 outward)
        {
            Vector3 cross=Vector3.Cross(Vertices[b]-Vertices[a],Vertices[c]-Vertices[a]);
            if(Vector3.Dot(cross,outward)<0) {int temp=b;b=c;c=temp;}
            Indices[IndexCount++]=a;Indices[IndexCount++]=b;Indices[IndexCount++]=c;
        }
    }
}
