using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Astral
{
    // Each articulated part shares one immutable mesh across the encounter.
    static class EncounterMeshes
    {
        static readonly Dictionary<string,Mesh> Parts=new Dictionary<string,Mesh>();
        static readonly Dictionary<(Mesh,Color),Mesh> TintedPrimitives=new Dictionary<(Mesh,Color),Mesh>();
        static Material material,serviceMetal,fungalHide;
        static Mesh scute,spindle,canopy,snout;
        static readonly Color Iron=new Color(.24f,.26f,.33f,.92f),Steel=new Color(.53f,.49f,.54f,.91f),Dark=new Color(.08f,.07f,.12f,.63f);
        static readonly Color Brass=new Color(.83f,.48f,.16f,.78f),Amber=new Color(1,.7f,.23f,.45f);
        static readonly Color Hide=new Color(.24f,.12f,.30f,.18f),Violet=new Color(.51f,.26f,.58f,.35f),Cap=new Color(.78f,.47f,.67f,.12f);
        static readonly Color Stem=new Color(.91f,.72f,.57f,.10f),Red=new Color(.78f,.15f,.16f,.56f),Wing=new Color(.63f,.53f,.69f,.36f);

        static readonly Color ScaleLip=new Color(.57f,.39f,.47f,.29f),SporeGlow=new Color(.73f,.32f,.96f,.03f);
        static readonly Color Chitin=new Color(.36f,.215f,.39f,.32f),Alloy=new Color(.44f,.401f,.46f,.77f);

        public static Transform Part(Transform parent,string name,Vector3 position)
        {
            if(!material) material=new Material(Resources.Load<Shader>("EncounterShell")){name="Biome carapace and metal"};
            Material finish=material;
            if(name=="Crowned head" || name=="Mycelium" || name=="Scales")
            {
                if(!fungalHide) {fungalHide=new Material(material){name="Mineral scales and mycelium"};fungalHide.SetFloat("_Finish",1);}
                finish=fungalHide;
            }
            else if(name=="Service chassis" || name=="Strut" || name=="Gripper" || name=="Broom arm" || name=="Brush")
            {
                if(!serviceMetal) {serviceMetal=new Material(material){name="Service robot panels and optics"};serviceMetal.SetFloat("_Finish",2);}
                finish=serviceMetal;
            }
            if(!Parts.TryGetValue(name,out var mesh))
            {
                var builder=new Builder();
                builder.Build(name);
                Parts[name]=mesh=builder.Finish(name);
            }
            var renderer=CemeteryPolishGeometry.Renderer(name,parent,mesh,finish,out var node);
            renderer.shadowCastingMode=ShadowCastingMode.On;renderer.receiveShadows=true;
            node.localPosition=position;return node;
        }
        sealed class Builder
        {
            readonly List<CombineInstance> pieces=new List<CombineInstance>();
            static Vector3 V(float x,float y,float z) => new Vector3(x,y,z);
            void Add(Mesh mesh,Vector3 at,Vector3 size,Color color,Quaternion orientation)
            {
                if(!TintedPrimitives.TryGetValue((mesh,color),out var tinted))
                {
                    tinted=Object.Instantiate(mesh);
                    var colors=new Color32[tinted.vertexCount];
                    for(int i=0;i<colors.Length;i++) colors[i]=color;
                    tinted.colors32=colors;TintedPrimitives.Add((mesh,color),tinted);
                }
                pieces.Add(new CombineInstance{mesh=tinted,transform=Matrix4x4.TRS(at,orientation,size)});
            }
            void Egg(Vector3 at,Vector3 radius,Color color,float pitch=0,float yaw=0,float roll=0)
                => Add(CemeteryPolishGeometry.Sphere,at,radius,color,Quaternion.Euler(pitch,yaw,roll));
            void Box(Vector3 at,Vector3 size,Color color,float pitch=0,float yaw=0,float roll=0)
                => Add(CemeteryPolishGeometry.Cube,at,size,color,Quaternion.Euler(pitch,yaw,roll));
            void Link(Vector3 a,Vector3 b,float width,Color color,bool hard=false)
            {
                Vector3 d=b-a;
                if(hard) Add(CemeteryPolishGeometry.Cube,(a+b)*.5f,V(width*2,width*1.6f,d.magnitude),color,Quaternion.LookRotation(d));
                else Add(CemeteryPolishGeometry.Sphere,(a+b)*.5f,V(width,width,d.magnitude*.56f),color,Quaternion.LookRotation(d));
            }
            void Mushroom(Vector3 foot,float size)
            {
                var top=foot+V(.03f,.20f,.015f)*size;
                Link(foot,top,.029f*size,Stem);
                Egg(top,V(.125f,.050f,.11f)*size,Cap,-8,0,-9);
                Egg(top+Vector3.up*(.024f*size),V(.086f,.044f,.075f)*size,Violet);
            }
            void Scute(Vector3 at,Vector3 size,Color color,float yaw,float roll=0,float pitch=8)
            {
                // The narrow forward tip overlaps the following shield. A raised dorsal keel
                // gives the infected worm a pointed face and overlapping scales in side light.
                if(!scute)
                {
                    scute=new Mesh{name="Keeled carapace scale"};
                    scute.vertices=new[]{V(0,0,1),V(-.82f,.14f,.2f),V(-1,.05f,-.54f),V(0,0,-1),V(1,.05f,-.54f),V(.82f,.14f,.2f),V(0,1,-.16f),V(0,-.38f,-.1f)};
                    var triangles=new List<int>(36);
                    for(int i=0;i<6;i++)
                    {
                        int j=(i+1)%6;
                        triangles.Add(i);triangles.Add(6);triangles.Add(j);
                        triangles.Add(i);triangles.Add(j);triangles.Add(7);
                    }
                    scute.SetTriangles(triangles,0);scute.RecalculateNormals();
                }
                Add(scute,at,size,color,Quaternion.Euler(pitch,yaw,roll));
            }
            void Bands()
            {
                Egg(Vector3.zero,V(.255f,.25f,.18f),Dark);
                for(int j=0;j<8;j++)
                {
                    float angle=j*45*Mathf.Deg2Rad;
                    Box(V(Mathf.Cos(angle)*.263f,Mathf.Sin(angle)*.263f,0),V(.075f,.21f,.146f),j%3==0 ? Steel : Iron,0,0,j*45);
                    if(j%2==0) Egg(V(Mathf.Cos(angle)*.298f,Mathf.Sin(angle)*.298f,.012f),V(.026f,.026f,.023f),Dark);
                }
                Egg(V(0,0,.087f),V(.264f,.264f,.024f),Brass);
            }
            void Strand(Vector3 a,Vector3 b,float width,Color color)
            {
                if(!spindle)
                {
                    const int sides=7;
                    var v=new List<Vector3>();var tris=new List<int>();
                    float[] zs={-.5f,-.31f,.23f,.5f},rs={.43f,1,.80f,.20f};
                    for(int k=0;k<zs.Length;k++) for(int i=0;i<sides;i++)
                    {
                        float q=i*Mathf.PI*2/sides;v.Add(V(rs[k]*Mathf.Cos(q),rs[k]*Mathf.Sin(q),zs[k]));
                        if(k==0) continue;
                        int lo=(k-1)*sides+i,hi=lo+sides,j=(k-1)*sides+(i+1)%sides;
                        tris.Add(lo);tris.Add(j);tris.Add(hi);tris.Add(j);tris.Add(j+sides);tris.Add(hi);
                    }
                    spindle=new Mesh{name="Tapered strand"};spindle.SetVertices(v);spindle.SetTriangles(tris,0);spindle.RecalculateNormals();
                }
                Vector3 d=b-a;Add(spindle,(a+b)*.5f,V(width,width,d.magnitude),color,Quaternion.LookRotation(d));
            }
            void CrownCap(Vector3 foot,float size)
            {
                if(!canopy)
                {
                    const int sides=48;
                    var v=new List<Vector3>();var tris=new List<int>();
                    float[] radii={.015f,.54f,.89f,1,.88f,.53f,.05f},heights={.59f,.49f,.25f,.035f,-.075f,-.15f,-.29f};
                    for(int k=0;k<radii.Length;k++) for(int i=0;i<sides;i++)
                    {
                        float a=i*Mathf.PI*2/sides,edge=1+(.04f*Mathf.Cos(a*8)+.026f*Mathf.Sin(a*5))*radii[k];
                        v.Add(V(Mathf.Cos(a)*radii[k]*edge,heights[k]+.04f*Mathf.Cos(a*8)*radii[k],Mathf.Sin(a)*radii[k]*edge));
                        if(k==0) continue;
                        int lo=(k-1)*sides+i,hi=lo+sides,j=(k-1)*sides+(i+1)%sides;
                        tris.Add(lo);tris.Add(j);tris.Add(hi);tris.Add(j);tris.Add(j+sides);tris.Add(hi);
                    }
                    canopy=new Mesh{name="Scalloped mushroom canopy"};canopy.SetVertices(v);canopy.SetTriangles(tris,0);canopy.RecalculateNormals();
                }
                var top=foot+V(.033f,.167f,-.024f)*size;
                Strand(foot-V(0,.025f*size,0),top,.045f*size,Stem);
                Add(canopy,top,V(.178f,.137f,.153f)*size,Cap,Quaternion.Euler(-6,13,-5));
                for(int j=0;j<8;j++)
                {
                    float a=j*Mathf.PI*.25f;var r=V(Mathf.Cos(a),0,Mathf.Sin(a));
                    var lip=top+V(r.x*.155f,.002f,r.z*.134f)*size;
                    var gill=top+V(r.x*.084f,-.024f,r.z*.067f)*size;
                    Strand(top+Vector3.down*.054f*size,gill,.013f*size,Stem);
                    Strand(gill,lip,.009f*size,Stem);
                }
            }
            void Mantle(int side,bool crown)
            {
                for(int j=0;j<3;j++)
                {
                    float z=-.20f+j*.13f;
                    Vector3 root=V(side*.067f,.252f,z),fork=V(side*.19f,.192f,z+.052f);
                    Vector3 hip=V(side*.269f,.056f,z),next=V(side*.252f,.092f,z+.134f);
                    Strand(root,fork,.020f,Stem);Strand(fork,hip,.017f,Stem);Strand(fork,next,.014f,Stem);
                    Strand(hip,V(side*.261f,-.035f,z+.066f),.014f,Cap);
                    if(j<2)
                    {
                        var knot=V(side*.212f,.163f,z+.108f);
                        Strand(fork,knot,.012f,Stem);Strand(knot,V(side*.190f,.192f,z+.182f),.014f,Stem);
                        Strand(knot,next,.011f,Cap);
                    }
                    if(crown && j!=1)
                    {
                        var bud=fork+V(side*.078f,.13f,-.057f);
                        Strand(fork,bud,.010f,Stem);Egg(bud,Vector3.one*.021f,Cap);
                    }
                }
            }
            void Shield(Vector3 at,Vector3 size,float yaw,float roll,float pitch=8)
            {
                Scute(at-Vector3.up*.009f,size+V(.004f,0,.010f),ScaleLip,yaw,roll,pitch);
                Scute(at,size,Violet,yaw,roll,pitch);
            }
            void ArmouredSnout()
            {
                if(!snout)
                {
                    // The brow narrows into the same jaw all the way to the tip.
                    float[] z={-.18f,0,.19f,.345f,.47f,.565f};
                    float[] w={.13f,.253f,.235f,.170f,.086f,.005f};
                    float[] h={.115f,.172f,.164f,.126f,.065f,.009f};
                    float[] y={.008f,.016f,.010f,-.012f,-.038f,-.064f};
                    const int sides=14;
                    var v=new List<Vector3>();var indices=new List<int>();
                    for(int k=0;k<z.Length;k++) for(int i=0;i<sides;i++)
                    {
                        float a=i*Mathf.PI*2/sides;
                        v.Add(V(w[k]*Mathf.Cos(a),y[k]+h[k]*Mathf.Sin(a),z[k]));
                        if(k==0) continue;
                        int lo=(k-1)*sides+i,hi=lo+sides,j=(k-1)*sides+(i+1)%sides;
                        indices.Add(lo);indices.Add(j);indices.Add(hi);indices.Add(j);indices.Add(j+sides);indices.Add(hi);
                    }
                    snout=new Mesh{name="Armoured fungal snout"};snout.SetVertices(v);snout.SetTriangles(indices,0);snout.RecalculateNormals();
                }
                Add(snout,Vector3.zero,Vector3.one,Chitin,Quaternion.identity);
                Shield(V(0,.099f,.276f),V(.161f,.070f,.283f),0,0,17);
                for(int side=-1;side<=1;side+=2)
                {
                    Shield(V(side*.199f,.008f,.105f),V(.124f,.069f,.195f),side*14,-side*63);
                    Scute(V(side*.157f,-.053f,.252f),V(.084f,.053f,.195f),ScaleLip,side*-10,-side*46,14);
                    var eye=V(side*.169f,.015f,.32f);
                    Egg(eye,V(.062f,.034f,.084f),Dark,13,-side*24,side*12);
                    Egg(eye+V(side*.027f,.006f,.026f),V(.030f,.017f,.053f),SporeGlow,13,-side*24,side*16);
                }
            }
            void Mycelium(bool crown)
            {
                Egg(Vector3.zero,V(.276f,.23f,crown ? .34f : .245f),Hide);
                Shield(V(0,.166f,.16f),V(.149f,.114f,crown ? .31f : .24f),0,0);
                for(int side=-1;side<=1;side+=2)
                {
                    Shield(V(side*.14f,.125f,.126f),V(.128f,.088f,crown ? .30f : .22f),side*15,-side*31);
                    Shield(V(side*.219f,-.018f,-.023f),V(.114f,.066f,.183f),side*19,-side*64);
                    Mantle(side,crown);
                }
                CrownCap(V(-.047f,.196f,-.062f),crown ? 1.30f : .90f);
                CrownCap(V(.109f,.153f,-.10f),crown ? .74f : .59f);
                if(crown) ArmouredSnout();
            }

            static Vector3 Ridge(float t) => V(Mathf.Cos(t*17)*.232f*(1-t),Mathf.Sin(t*17)*.232f*(1-t),t*.395f);
            public void Build(string name)
            {
                switch(name)
                {
                    case "Crowned head": Mycelium(true);break;
                    case "Mycelium": Mycelium(false);break;
                    case "Scales":
                        Egg(Vector3.zero,V(.26f,.22f,.245f),Hide);
                        for(int i=-1;i<=1;i++) Shield(V(i*.163f,.138f,.035f),V(.130f,.094f,.24f),i*19,-i*31);
                        for(int side=-1;side<=1;side+=2)
                        {
                            Shield(V(side*.222f,.016f,.004f),V(.107f,.065f,.178f),side*20,-side*59);
                            Scute(V(side*.200f,-.093f,-.022f),V(.090f,.057f,.155f),Chitin,side*11,-side*87);
                        }
                        break;
                    case "Gearbox":
                        Bands();Egg(V(0,0,.14f),V(.245f,.245f,.11f),Steel);break;
                    case "Drive sleeve": Bands();break;
                    case "Auger":
                        for(int i=0;i<8;i++)
                        {
                            float r=.235f*(1-i/8f);
                            Egg(V(0,0,i*.049f),V(r,r,.082f),i%2==0 ? Steel : Iron);
                        }
                        for(int i=0;i<39;i++) Link(Ridge(i/39f),Ridge((i+1)/39f),.018f*(1-i/39f)+.003f,Brass);
                        break;
                    case "Thorax":
                        Egg(Vector3.zero,V(.275f,.205f,.385f),Dark);
                        Egg(V(0,.01f,.31f),V(.17f,.135f,.17f),Hide);
                        for(int s=-1;s<=1;s+=2)
                        {
                            Egg(V(s*.132f,.075f,.377f),V(.067f,.06f,.075f),Dark);
                            Link(V(s*.10f,.08f,.40f),V(s*.23f,.215f,.55f),.017f,Hide);
                        }
                        break;
                    case "Clean elytron":
                    case "Infected elytron":
                        Egg(V(0,.015f,-.22f),V(.15f,.14f,.31f),Red);
                        for(int j=0;j<3;j++) Egg(V(.035f*Mathf.Cos(j*2),.141f-j*.006f,-.14f-j*.084f),V(.053f,.011f,.052f),Dark);
                        if(name=="Infected elytron")
                        {
                            Link(V(-.065f,.10f,-.39f),V(.055f,.17f,-.07f),.021f,Stem);
                            Mushroom(V(-.04f,.13f,-.3f),.92f);Mushroom(V(.04f,.14f,-.16f),.72f);
                        }
                        break;
                    case "Hindwing":
                        Egg(V(0,0,.25f),V(.115f,.014f,.325f),Wing);
                        Link(V(0,.009f,0),V(0,.009f,.555f),.011f,Stem);
                        for(int j=-1;j<=1;j+=2)
                            Link(V(0,.010f,.12f),V(j*.081f,.007f,.407f),.006f,Stem);
                        break;
                    case "Tarsus":
                    case "Strut":
                        bool strut=name=="Strut";float width=strut ? .055f : .026f;
                        Vector3 knee=V(.235f,.085f,.015f),ankle=V(.37f,-.23f,.01f),toe=V(.41f,-.34f,.06f);
                        Link(Vector3.zero,knee,width,strut ? Iron : Hide,strut);
                        Link(knee,ankle,width*.83f,strut ? Steel : Dark,strut);Link(ankle,toe,width*.52f,Dark,strut);
                        Egg(knee,Vector3.one*(width*1.28f),strut ? Brass : Violet);
                        if(strut)
                        {
                            Link(knee+V(.016f,-.043f,0),ankle+V(-.014f,.060f,0),.069f,Iron,true);
                            Link(knee+V(.024f,-.068f,.015f),knee+V(.045f,-.112f,.015f),.071f,Brass,true);
                            Egg(knee+V(0,0,.035f),V(.076f,.074f,.043f),Steel);
                            Egg(knee+V(0,0,.069f),V(.042f,.042f,.017f),Dark);
                            Strand(ankle,toe+V(.009f,-.014f,.018f),.042f,Steel);
                            for(int face=-1;face<=1;face+=2) for(int stripe=0;stripe<2;stripe++)
                            {
                                var mid=Vector3.Lerp(knee,ankle,.39f+stripe*.15f)+V(0,0,face*.071f);
                                Link(mid+V(-.039f,-.017f,0),mid+V(.039f,.016f,0),.010f,Brass,true);
                            }
                        }
                        break;
                    case "Service chassis":
                        Box(Vector3.zero,V(.59f,.25f,.67f),Dark);
                        Box(V(0,.115f,-.022f),V(.66f,.095f,.64f),Iron,5);
                        Box(V(0,.175f,-.04f),V(.245f,.082f,.54f),Dark);
                        Box(V(0,.222f,-.031f),V(.17f,.027f,.18f),Steel);
                        Box(V(0,.027f,.345f),V(.524f,.17f,.074f),Steel);
                        Box(V(0,.026f,.386f),V(.478f,.127f,.027f),Dark);
                        Box(V(0,-.035f,-.348f),V(.40f,.190f,.038f),Steel);
                        Box(V(0,-.034f,-.372f),V(.346f,.145f,.019f),Dark);
                        for(int slot=-1;slot<=1;slot++) Box(V(.034f,.003f+slot*.036f,-.387f),V(.16f,.012f,.012f),Iron);
                        for(int s=-1;s<=1;s+=2)
                        {
                            Egg(V(s*.152f,.027f,.400f),V(.074f,.071f,.030f),Brass);
                            Egg(V(s*.152f,.027f,.417f),V(.046f,.044f,.027f),Amber);
                            Egg(V(s*.151f,.036f,.438f),V(.014f,.013f,.009f),new Color(1,.92f,.61f,.40f));
                            Box(V(s*.205f,.096f,.281f),V(.212f,.082f,.12f),Steel,14,0,s*-6);
                            Box(V(s*.123f,.205f,-.033f),V(.044f,.058f,.56f),Steel,3,0,-s*6);
                            for(int panel=0;panel<2;panel++)
                            {
                                float z=panel==0 ? -.17f : .105f;
                                Box(V(s*.242f,.158f,z),V(.184f,.069f,.259f),Alloy,4,s*3,-s*13);
                                for(int bolt=-1;bolt<=1;bolt+=2) Egg(V(s*.277f,.188f,z+bolt*.089f),V(.015f,.009f,.015f),Brass);
                            }
                            Box(V(s*.324f,.018f,-.025f),V(.039f,.115f,.23f),Dark);
                            for(int slot=-1;slot<=1;slot++) Box(V(s*.346f,.025f,slot*.061f-.025f),V(.016f,.067f,.024f),Amber);
                        }
                        for(int j=-2;j<=2;j++) Box(V(j*.035f,.219f,.147f),V(.020f,.018f,.070f),Amber);
                        for(int j=-1;j<=1;j++) Box(V(j*.12f,-.098f,.321f),V(.065f,.03f,.055f),Brass,0,0,-22);
                        break;
                    case "Gripper":
                    case "Broom arm":
                        bool claw=name=="Gripper";float sign=claw ? -1 : 1;
                        Vector3 pivot=V(sign*.12f,.05f,.15f),hand=V(sign*.08f,-.22f,.39f);
                        Link(Vector3.zero,pivot,.064f,Iron,true);Link(pivot,hand,.047f,Steel,true);
                        Egg(pivot,V(.073f,.074f,.073f),Brass);
                        if(claw) for(int j=-1;j<=1;j+=2)
                        {
                            Vector3 tip=hand+V(j*.103f,.004f,.12f);
                            Link(hand,tip,.043f,Steel,true);Egg(tip,V(.047f,.032f,.048f),Dark);
                            Strand(tip,hand+V(j*.037f,-.04f,.224f),.037f,Brass);
                        }
                        break;
                    case "Brush":
                        Box(Vector3.zero,V(.34f,.08f,.115f),Steel);
                        for(int j=-5;j<=5;j++) for(int row=0;row<2;row++)
                        {
                            Vector3 root=V(j*.027f,-.022f,row*.035f);
                            Vector3 end=root+V(j*.004f,-.127f-.012f*Mathf.Cos(j*2),.032f+row*.021f);
                            Strand(root,end,.021f,row==0 ? Steel : Iron);
                        }
                        break;
                }
            }
            public Mesh Finish(string name)
            {
                var mesh=new Mesh{name=name,indexFormat=IndexFormat.UInt32};
                mesh.CombineMeshes(pieces.ToArray(),true,true);mesh.UploadMeshData(true);
                return mesh;
            }
        }
    }
}
