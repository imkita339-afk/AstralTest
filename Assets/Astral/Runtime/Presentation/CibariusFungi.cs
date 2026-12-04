using System.Collections.Generic;
using UnityEngine;

namespace Astral
{
    // Procedural growth of Cibarius's fight: fairy rings, thorns, big caps to shelter under, puffballs. Each kind is
    // built once in a few shapes and shared; its colour is in the vertices (alpha: its own light).
    internal static class CibariusFungi
    {
        public enum Kind { Ring, Burst, Thorns, Shelter, Patch, Pod, Crown, Tuft }
        const int Shapes=3;
        static readonly Mesh[,] meshes=new Mesh[8,Shapes];
        static Material material;
        public static Material Material
        {
            get
            {
                if(material) return material;
                var shader=Resources.Load<Shader>("Cibarius/CibariusFungus");
                return material=new Material(shader ? shader : Shader.Find("Standard")){name="Cibarius fungus",hideFlags=HideFlags.HideAndDontSave};
            }
        }
        static readonly Color Stalk=new Color(.78f,.73f,.6f,.02f),Violet=new Color(.42f,.2f,.5f,.22f),Green=new Color(.42f,.52f,.14f,.35f),
            Pale=new Color(.7f,.62f,.82f,.14f),Root=new Color(.24f,.15f,.11f,.02f),Tip=new Color(.72f,.6f,.5f,.12f),Gill=new Color(.62f,.8f,.3f,.7f),Spot=new Color(.95f,.95f,.8f,.5f);

        sealed class Build
        {
            public readonly List<Vector3> V=new List<Vector3>();public readonly List<Color> C=new List<Color>();public readonly List<int> T=new List<int>();
            public System.Random R;
            public float Next(float a,float b) => a+(float)R.NextDouble()*(b-a);
            // A tube round a path: centres, radii and colours from one end to the other.
            public void Tube(Vector3[] at,Vector3[] up,float[] radius,Color[] color,int sides)
            {
                int first=V.Count;
                for(int i=0;i<at.Length;i++)
                {
                    Quaternion turn=Quaternion.FromToRotation(Vector3.up,up[i]);
                    for(int s=0;s<sides;s++)
                    {
                        float a=s*Mathf.PI*2/sides;
                        V.Add(at[i]+turn*new Vector3(Mathf.Cos(a),0,Mathf.Sin(a))*radius[i]);C.Add(color[i]);
                    }
                }
                for(int i=0;i<at.Length-1;i++) for(int s=0;s<sides;s++)
                {
                    int a=first+i*sides+s,b=first+i*sides+(s+1)%sides,c=a+sides,d=b+sides;
                    T.Add(a);T.Add(c);T.Add(b);T.Add(b);T.Add(c);T.Add(d);
                }
            }
            public Mesh Done(string name)
            {
                var m=new Mesh{name=name,hideFlags=HideFlags.HideAndDontSave};
                m.SetVertices(V);m.SetColors(C);m.SetTriangles(T,0);m.RecalculateNormals();m.RecalculateBounds();return m;
            }
        }

        // A mushroom: a bent stalk, a cap with spots and a lit underside.
        static void Mushroom(Build b,Vector3 at,Vector3 lean,float height,float cap,Color top,int sides=9)
        {
            Vector3 up=(Vector3.up+lean).normalized,bend=at+up*height*.55f+lean*height*.1f,head=at+up*height+lean*height*.25f;
            float w=cap*b.Next(.16f,.24f);
            b.Tube(new[]{at-Vector3.up*.05f,Vector3.Lerp(at,bend,.5f),bend,head},new[]{Vector3.up,up,up,up},new[]{w*1.5f,w,w*.85f,w},new[]{Stalk*.8f,Stalk,Stalk,Stalk},Mathf.Max(5,sides-3));
            float tall=cap*b.Next(.55f,.8f);Color dark=top*.62f;dark.a=top.a;
            b.Tube(new[]{head+up*tall*.02f,head-up*tall*.14f,head-up*tall*.1f,head+up*tall*.18f,head+up*tall*.5f,head+up*tall*.74f,head+up*tall*.84f},
                new[]{up,up,up,up,up,up,up},new[]{w,cap*.96f,cap*1.02f,cap*.97f,cap*.72f,cap*.36f,.001f},new[]{Gill,Gill*.9f,dark,top,top,top*1.15f,top*1.2f},sides);
            // Spots.
            int spots=cap>.25f ? 5 : 2;Quaternion turn=Quaternion.FromToRotation(Vector3.up,up);
            for(int i=0;i<spots;i++)
            {
                float a=(i+b.Next(0,.6f))*Mathf.PI*2/spots,u=b.Next(.35f,.8f);Vector3 d=turn*new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                Vector3 p=head+d*cap*u*.94f+up*tall*(.84f-.62f*u*u),n=(up+d*u).normalized;float s=cap*b.Next(.08f,.15f);
                b.Tube(new[]{p-n*s*.4f,p+n*s*.25f,p+n*s*.5f},new[]{n,n,n},new[]{s,s*.8f,.001f},new[]{Spot,Spot,Spot},5);
            }
        }
        // A woody thorn, bent toward `lean`.
        static void Thorn(Build b,Vector3 at,Vector3 lean,float height,float width)
        {
            const int n=5;var p=new Vector3[n];var up=new Vector3[n];var r=new float[n];var c=new Color[n];
            for(int i=0;i<n;i++)
            {
                float t=i/(float)(n-1);p[i]=at+Vector3.up*(height*t-.08f)+lean*(height*t*t);
                up[i]=(Vector3.up+lean*2*t).normalized;r[i]=width*(1-t)*(1+.25f*Mathf.Sin(i*2.4f))+.002f;c[i]=Color.Lerp(Root,Tip,t*t);
            }
            b.Tube(p,up,r,c,5);
        }

        public static Mesh Shape(Kind kind,int variant)
        {
            variant=Mathf.Abs(variant)%Shapes;int k=(int)kind;
            if(meshes[k,variant]) return meshes[k,variant];
            var b=new Build{R=new System.Random(k*31+variant*7+5)};
            Color Cap() => b.R.NextDouble()<.6 ? Violet : b.R.NextDouble()<.5 ? Green : Pale;
            Vector3 Around(float angle) => new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle));
            switch(kind)
            {
                case Kind.Ring:
                    // Small ones standing in a circle of radius 1.
                    for(int i=0;i<15;i++)
                    {
                        Vector3 d=Around((i+b.Next(-.3f,.3f))*Mathf.PI*2/15);
                        Mushroom(b,d*b.Next(.93f,1.04f),d*b.Next(-.1f,.35f),b.Next(.1f,.22f),b.Next(.045f,.09f),Cap(),10);
                    }
                    break;
                case Kind.Burst:
                    // Thorns thrown outward with mushrooms between them.
                    for(int i=0;i<13;i++) { Vector3 d=Around((i+b.Next(0,.7f))*Mathf.PI*2/13);Thorn(b,d*b.Next(.3f,.85f),d*b.Next(.15f,.5f),b.Next(.5f,1),b.Next(.06f,.12f)); }
                    for(int i=0;i<6;i++) { Vector3 d=Around(b.Next(0,6.28f));Mushroom(b,d*b.Next(.1f,.8f),d*.2f,b.Next(.2f,.5f),b.Next(.1f,.2f),Cap(),11); }
                    break;
                case Kind.Thorns:
                    // A stretch of a root line: 2 long, half-width 1 across.
                    for(int i=0;i<11;i++)
                    {
                        float x=b.Next(-.8f,.8f);
                        Thorn(b,new Vector3(x,0,b.Next(-1f,1f)),new Vector3(x*.3f+b.Next(-.2f,.2f),0,b.Next(-.1f,.45f)),b.Next(.5f,1),b.Next(.08f,.16f));
                    }
                    for(int i=0;i<3;i++) Mushroom(b,new Vector3(b.Next(-.8f,.8f),0,b.Next(-1f,1f)),Vector3.zero,b.Next(.15f,.3f),b.Next(.08f,.14f),Cap(),6);
                    break;
                case Kind.Shelter:
                    // One big cap to stand under (cap radius 1), small ones at its foot.
                    Mushroom(b,Vector3.zero,new Vector3(b.Next(-.05f,.05f),0,b.Next(-.05f,.05f)),1.45f,1,Pale,18);
                    for(int i=0;i<5;i++) { Vector3 d=Around(i*1.256f+b.Next(0,.6f));Mushroom(b,d*b.Next(.25f,.4f),d*.3f,b.Next(.15f,.3f),b.Next(.06f,.12f),Pale,7); }
                    break;
                case Kind.Patch:
                    for(int i=0;i<6;i++) { Vector3 d=Around(i*1.05f+b.Next(0,.6f));Mushroom(b,d*b.Next(0,1f),d*b.Next(0,.4f),b.Next(.3f,.9f),b.Next(.15f,.42f),Cap(),11); }
                    break;
                case Kind.Tuft:
                    // Grows on him: close together, so that it never hangs over an edge.
                    for(int i=0;i<4;i++) { Vector3 d=Around(i*1.57f+b.Next(0,.8f));Mushroom(b,d*b.Next(.05f,.3f),d*b.Next(.1f,.5f),b.Next(.3f,.95f),b.Next(.16f,.38f),Cap(),11); }
                    break;
                case Kind.Pod:
                    // A puffball: a wrinkled ball of radius 1 with warts.
                    var at=new Vector3[7];var up=new Vector3[7];var r=new float[7];var c=new Color[7];
                    for(int i=0;i<7;i++) { float a=i/6f*Mathf.PI;at[i]=-Vector3.up*Mathf.Cos(a);up[i]=Vector3.up;r[i]=Mathf.Max(.001f,Mathf.Sin(a));c[i]=Color.Lerp(Green,new Color(.56f,.68f,.2f,.3f),i/6f); }
                    b.Tube(at,up,r,c,18);
                    for(int i=0;i<14;i++) { Vector3 d=new Vector3(b.Next(-1,1),b.Next(-1,1),b.Next(-1,1)).normalized;b.Tube(new[]{d*.9f,d*1.15f,d*1.3f},new[]{d,d,d},new[]{.18f,.12f,.001f},new[]{Green,Spot,Spot},5); }
                    break;
                default:
                    // A crater's edge: a crown of thorns and caps at radius 1.
                    for(int i=0;i<22;i++)
                    {
                        Vector3 d=Around((i+b.Next(0,.7f))*Mathf.PI*2/22);
                        Thorn(b,d*b.Next(.82f,1.02f),d*b.Next(.25f,.75f),b.Next(.25f,.55f),b.Next(.03f,.07f));
                        if(i%3==0) Mushroom(b,d*b.Next(.6f,1.05f),d*.3f,b.Next(.12f,.3f),b.Next(.06f,.13f),Cap(),16);
                    }
                    break;
            }
            return meshes[k,variant]=b.Done("Cibarius "+kind+" "+variant);
        }
        public static void Warm() { for(int k=0;k<8;k++) for(int i=0;i<Shapes;i++) Shape((Kind)k,i); }
    }
}
