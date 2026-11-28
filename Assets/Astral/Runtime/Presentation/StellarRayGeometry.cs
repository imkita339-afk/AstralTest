using System.Collections.Generic;
using UnityEngine;

namespace Astral
{
    internal static class StellarRayGeometry
    {
        const int PetalSteps=32,PetalSides=18;
        static Mesh petal,heart;
        static Vector3[] petalRest,petalAlong,petalAround;
        public static Mesh Heart => heart ? heart : heart=BuildHeart();

        internal sealed class AnimatedPetal
        {
            readonly Vector3[] vertices=new Vector3[(PetalSteps+1)*(PetalSides+1)];
            readonly Vector3[] normals=new Vector3[(PetalSteps+1)*(PetalSides+1)];
            public Mesh Mesh { get; }

            public AnimatedPetal()
            {
                if(!petal) petal=BuildPetal();
                Mesh=Object.Instantiate(petal);Mesh.MarkDynamic();
                Mesh.bounds=new Bounds(Vector3.up*.30f,new Vector3(.9f,.95f,1.15f));
            }

            public static Vector3 Bend(float t,float phase,float curl,float lean)
            {
                float wave=Mathf.Sin(phase-t*5.4f);
                return new Vector3(.094f*wave,-.18f*curl,.11f*wave+.29f*curl-.16f*lean)*(t*t);
            }

            public void Pose(float phase,float curl,float lean)
            {
                for(int k=0;k<=PetalSteps;k++)
                {
                    float t=k/(float)PetalSteps;
                    Vector3 offset=Bend(t,phase,curl,lean);
                    Vector3 tangent=Bend(Mathf.Min(1,t+.002f),phase,curl,lean)-Bend(Mathf.Max(0,t-.002f),phase,curl,lean);
                    int first=k*(PetalSides+1);
                    for(int index=first;index<=first+PetalSides;index++)
                    {
                        vertices[index]=petalRest[index]+offset;
                        normals[index]=Vector3.Cross((petalAlong[index]+tangent).normalized,petalAround[index]).normalized;
                    }
                }
                Mesh.SetVertices(vertices,0,vertices.Length,UnityEngine.Rendering.MeshUpdateFlags.DontRecalculateBounds);
                Mesh.SetNormals(normals);
            }
        }

        static readonly Vector3 A=new Vector3(.032f,.068f,.018f),B=new Vector3(.266f,.25f,.058f),
            C=new Vector3(.033f,.637f,-.055f),D=new Vector3(-.240f,.605f,.022f);
        public static Vector3 Surface(float t,float angle)
        {
            float s=1-t;
            Vector3 center=s*s*s*A+3*s*s*t*B+3*s*t*t*C+t*t*t*D;
            Vector3 tangent=s*s*(B-A)+2*s*t*(C-B)+t*t*(D-C);
            float hook=Mathf.Clamp01((t-.71f)/.29f);
            center.y-=.060f*hook*hook;
            tangent.y-=.060f*2*hook/(3*.29f);
            Vector3 side=new Vector3(tangent.y,-tangent.x,0).normalized;
            float belly=Mathf.Pow(Mathf.Max(0,Mathf.Sin(Mathf.PI*t)),.82f);
            float width=.073f*s*s+.151f*belly*(1-.31f*t)*(1-.37f*hook)+.0012f;
            float depth=.076f*s+.074f*belly*(1-.29f*hook)+.0008f;
            float ridge=1+.17f*Mathf.Cos(angle*3-t*8.2f)+.062f*Mathf.Sin(angle*5+t*5.6f);
            return center+(side*(Mathf.Cos(angle)*width)+Vector3.forward*(Mathf.Sin(angle)*depth))*ridge;
        }
        static Mesh BuildPetal()
        {
            var vertices=new List<Vector3>();var normals=new List<Vector3>();var uv=new List<Vector2>();var indices=new List<int>();
            petalAlong=new Vector3[(PetalSteps+1)*(PetalSides+1)];petalAround=new Vector3[petalAlong.Length];
            for(int k=0;k<=PetalSteps;k++) for(int j=0;j<=PetalSides;j++)
            {
                float t=k/(float)PetalSteps,a=j*Mathf.PI*2/PetalSides;
                Vector3 along=Surface(Mathf.Min(1,t+.002f),a)-Surface(Mathf.Max(0,t-.002f),a);
                Vector3 around=(Surface(t,a+.01f)-Surface(t,a-.01f)).normalized;
                // Near the tip the two small finite differences have a sub-epsilon cross product.
                petalAlong[vertices.Count]=along;petalAround[vertices.Count]=around;
                vertices.Add(Surface(t,a));normals.Add(Vector3.Cross(along.normalized,around).normalized);uv.Add(new Vector2(t,j/(float)PetalSides));
            }
            petalRest=vertices.ToArray();
            Connect(vertices,normals,indices,PetalSteps,PetalSides);
            return Make("Curled stellar petal",vertices,normals,uv,indices);
        }
        static Mesh BuildHeart()
        {
            // Profile turns inward behind the annular lip. The far hemisphere has its own closed pole.
            Vector2[] profile={new Vector2(.001f,-.167f),new Vector2(.110f,-.151f),new Vector2(.183f,-.092f),
                new Vector2(.213f,-.012f),new Vector2(.204f,.062f),new Vector2(.172f,.115f),new Vector2(.125f,.141f),
                new Vector2(.103f,.155f),new Vector2(.086f,.150f),new Vector2(.080f,.126f),new Vector2(.067f,.133f),
                new Vector2(.055f,.127f),new Vector2(.036f,.121f),new Vector2(.001f,.134f)};
            const int sides=45;
            var vertices=new List<Vector3>();var normals=new List<Vector3>();var uv=new List<Vector2>();var indices=new List<int>();
            Vector3 RingPoint(int k,float a)
            {
                float t=k/(float)(profile.Length-1);
                float folds=Mathf.Sin(Mathf.PI*Mathf.Clamp01(t/.76f))*Mathf.Cos(a*5+t*10);
                var xy=new Vector3(Mathf.Cos(a),Mathf.Sin(a),0);
                return xy*(profile[k].x*(1+.108f*folds))+Vector3.forward*(profile[k].y+.031f*folds);
            }
            for(int k=0;k<profile.Length;k++) for(int j=0;j<=sides;j++)
            {
                float a=j*Mathf.PI*2/sides;
                var along=RingPoint(Mathf.Min(k+1,profile.Length-1),a)-RingPoint(Mathf.Max(k-1,0),a);
                var around=RingPoint(k,a+.03f)-RingPoint(k,a-.03f);
                vertices.Add(RingPoint(k,a));normals.Add(Vector3.Cross(around.normalized,along.normalized).normalized);
                uv.Add(new Vector2(2+k/(float)(profile.Length-1),j/(float)sides));
            }
            Connect(vertices,normals,indices,profile.Length-1,sides);
            return Make("Stellar heart and recessed aperture",vertices,normals,uv,indices);
        }
        static void Connect(List<Vector3> v,List<Vector3> n,List<int> indices,int steps,int sides)
        {
            for(int i=0;i<steps;i++) for(int j=0;j<sides;j++)
            {
                int a=i*(sides+1)+j,b=a+sides+1,c=b+1,d=a+1;
                if(Vector3.Dot(Vector3.Cross(v[b]-v[a],v[d]-v[a]),n[a])<0) {int swap=b;b=d;d=swap;}
                indices.Add(a);indices.Add(b);indices.Add(c);indices.Add(a);indices.Add(c);indices.Add(d);
            }
        }
        static Mesh Make(string name,List<Vector3> v,List<Vector3> n,List<Vector2> uv,List<int> indices)
        {
            var mesh=new Mesh{name=name};mesh.SetVertices(v);mesh.SetNormals(n);mesh.SetUVs(0,uv);
            mesh.SetTriangles(indices,0);mesh.RecalculateBounds();return mesh;
        }
    }
}
