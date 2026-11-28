using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Astral
{
    // One bounded dynamic mesh per floor, not a ParticleSystem of shapeless points.
    public sealed class WorldCrystalHabitat : MonoBehaviour
    {
        struct Anchor { public Vector3 point; public float radius; public int seed; }
        const int MaxAnchors=64, VisibleAnchors=8, VerticesPerMoth=96;
        public const int MaximumMoths=32;
        public const float DrawDistance=26;
        readonly List<Anchor> anchors=new List<Anchor>(MaxAnchors);
        readonly int[] closest=new int[VisibleAnchors];
        readonly float[] distances=new float[VisibleAnchors];
        readonly Vector3[] vertices=new Vector3[MaximumMoths*VerticesPerMoth], normals=new Vector3[MaximumMoths*VerticesPerMoth];
        readonly Color[] colors=new Color[MaximumMoths*VerticesPerMoth];
        readonly int[] indices=new int[MaximumMoths*VerticesPerMoth];
        Mesh mesh;Material material;MeshRenderer visual;Transform view;
        float clock,nextTick;int write;
        public int AnchorCount=>anchors.Count;
        public int ActiveMoths { get; private set; }
        public void Register(Vector3 point,float radius,int seed)
        {
            if(anchors.Count<MaxAnchors)anchors.Add(new Anchor{point=point,radius=Mathf.Clamp(radius,.35f,.85f),seed=seed});
        }
        void Awake()=>EnsureMesh();
        void EnsureMesh()
        {
            if(mesh)return;
            mesh=new Mesh{name="Winged cemetery moths",indexFormat=IndexFormat.UInt32};mesh.MarkDynamic();
            gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;visual=gameObject.AddComponent<MeshRenderer>();
            material=new Material(Resources.Load<Shader>("WorldPolish/Moth")){name="env_polish_Moths"};visual.sharedMaterial=material;
            visual.shadowCastingMode=ShadowCastingMode.Off;visual.receiveShadows=true;visual.enabled=false;
            for(int i=0;i<indices.Length;i++)indices[i]=i;
        }
        void LateUpdate()
        {
            bool reduced=AstralSession.Instance && AstralSession.Instance.ReducedEffects;
            if(!reduced)clock+=Mathf.Min(Time.deltaTime,.1f);
            if(Time.unscaledTime<nextTick)return;nextTick=Time.unscaledTime+.05f;
            if(!view && Camera.main)view=Camera.main.transform;
            if(!view) { visual.enabled=false;ActiveMoths=0;return; }
            TickForReview(clock,view.position,reduced);
        }
        public void TickForReview(float time,Vector3 cameraPosition,bool reduced)
        {
            // Explicit review calls also work before Unity dispatches Awake.
            EnsureMesh();
            for(int i=0;i<VisibleAnchors;i++) { closest[i]=-1;distances[i]=float.MaxValue; }
            for(int a=0;a<anchors.Count;a++)
            {
                float d=(transform.TransformPoint(anchors[a].point)-cameraPosition).sqrMagnitude;
                if(d>DrawDistance*DrawDistance)continue;
                for(int j=0;j<VisibleAnchors;j++)if(d<distances[j])
                {
                    for(int k=VisibleAnchors-1;k>j;k--) { closest[k]=closest[k-1];distances[k]=distances[k-1]; }
                    closest[j]=a;distances[j]=d;break;
                }
            }
            write=0;ActiveMoths=0;
            for(int a=0;a<VisibleAnchors;a++)
            {
                if(closest[a]<0)break;var anchor=anchors[closest[a]];
                int count=reduced || distances[a]>14*14 ? 2 : 4;
                for(int m=0;m<count && ActiveMoths<MaximumMoths;m++)
                {
                    float phase=((uint)anchor.seed%997)*.031f+m*2.399963f;
                    float t=time*(.65f+m*.055f)+phase,r=anchor.radius*(.67f+m*.10f);
                    Vector3 offset=new Vector3(Mathf.Sin(t)*r,Mathf.Sin(t*.83f+phase)*.20f,Mathf.Cos(t*.73f+phase)*r);
                    Vector3 velocity=new Vector3(Mathf.Cos(t)*r,.166f*Mathf.Cos(t*.83f+phase),-.73f*Mathf.Sin(t*.73f+phase)*r);
                    Quaternion heading=Quaternion.LookRotation(velocity.normalized,Vector3.up)*Quaternion.Euler(0,0,Mathf.Sin(t*.7f)*12);
                    float flap=reduced ? 24 : 30+Mathf.Sin(time*37+phase)*43;
                    Moth(anchor.point+offset,heading,flap);ActiveMoths++;
                }
            }
            visual.enabled=ActiveMoths>0;
            if(write==0)return;
            // Keep vertex capacity fixed when near/far moth counts change. This
            // avoids transient old indices referring beyond a shrunk vertex buffer.
            mesh.SetVertices(vertices);mesh.SetNormals(normals);mesh.SetColors(colors);
            mesh.SetIndices(indices,0,write,MeshTopology.Triangles,0,false);
            var bounds=new Bounds(vertices[0],Vector3.zero);
            for(int i=1;i<write;i++)bounds.Encapsulate(vertices[i]);bounds.Expand(.03f);mesh.bounds=bounds;
        }
        void Triangle(Vector3 a,Vector3 b,Vector3 c,Vector3 outward,Color color)
        {
            if(Vector3.Dot(Vector3.Cross(b-a,c-a),outward)<0) { var t=b;b=c;c=t; }
            Vector3 n=Vector3.Cross(b-a,c-a).normalized;
            vertices[write]=a;vertices[write+1]=b;vertices[write+2]=c;
            for(int i=0;i<3;i++) { normals[write+i]=n;colors[write+i]=color; }write+=3;
        }
        void Moth(Vector3 point,Quaternion heading,float flap)
        {
            Color top=new Color(.81f,.76f,.93f),bottom=new Color(.48f,.41f,.61f),body=new Color(.87f,.86f,.93f);
            for(int side=-1;side<=1;side+=2)
            {
                Quaternion q=heading*Quaternion.AngleAxis(side*flap,Vector3.forward);
                Vector3 a=new Vector3(side*.008f,0,-.018f),b=new Vector3(side*.092f,0,-.058f),c=new Vector3(side*.145f,0,.035f),d=new Vector3(side*.014f,0,.053f);
                Vector3 y=Vector3.up*.0018f;
                Triangle(point+q*(a+y),point+q*(b+y),point+q*(c+y),q*Vector3.up,top);
                Triangle(point+q*(a+y),point+q*(c+y),point+q*(d+y),q*Vector3.up,top);
                Triangle(point+q*(a-y),point+q*(c-y),point+q*(b-y),q*Vector3.down,bottom);
                Triangle(point+q*(a-y),point+q*(d-y),point+q*(c-y),q*Vector3.down,bottom);
                WingEdge(point,q,a,b,y,bottom);WingEdge(point,q,b,c,y,bottom);WingEdge(point,q,c,d,y,bottom);WingEdge(point,q,d,a,y,bottom);
            }
            Vector3 front=new Vector3(0,0,.065f),rear=new Vector3(0,0,-.052f);
            Vector3 left=new Vector3(-.012f,0,0),up=new Vector3(0,.012f,0),right=new Vector3(.012f,0,0),down=new Vector3(0,-.012f,0);
            BodyFace(point,heading,front,left,up,body);BodyFace(point,heading,front,up,right,body);BodyFace(point,heading,front,right,down,body);BodyFace(point,heading,front,down,left,body);
            BodyFace(point,heading,rear,up,left,body);BodyFace(point,heading,rear,right,up,body);BodyFace(point,heading,rear,down,right,body);BodyFace(point,heading,rear,left,down,body);
        }
        void WingEdge(Vector3 p,Quaternion q,Vector3 a,Vector3 b,Vector3 y,Color color)
        {
            Vector3 centre=(a+b)*.5f-new Vector3(Mathf.Sign(a.x+b.x)*.06475f,0,.003f);
            Triangle(p+q*(a+y),p+q*(a-y),p+q*(b-y),q*centre.normalized,color);
            Triangle(p+q*(a+y),p+q*(b-y),p+q*(b+y),q*centre.normalized,color);
        }
        void BodyFace(Vector3 p,Quaternion q,Vector3 a,Vector3 b,Vector3 c,Color color) => Triangle(p+q*a,p+q*b,p+q*c,q*((a+b+c)/3).normalized,color);
        void OnDestroy() { anchors.Clear();WorldPolishLifetime.Release(mesh);WorldPolishLifetime.Release(material); }
    }
}
