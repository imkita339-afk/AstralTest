using System.Collections.Generic;
using Astral.Core;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Astral
{
    // The floor of Cibarius's fight on every client, drawn from the replicated state: mycelium strips, reflectors, the
    // wave on its way from one to the next, spores and the path through them. His attacks are in
    // CibariusArenaVisual.Acts. A mark is asked for anew every frame; whatever was not asked for is hidden.
    public sealed partial class CibariusArenaVisual
    {
        static Shader blight;
        static readonly int TintId=Shader.PropertyToID("_Tint"),KindId=Shader.PropertyToID("_Kind"),FillId=Shader.PropertyToID("_Fill"),LengthId=Shader.PropertyToID("_Length"),
            SeedId=Shader.PropertyToID("_Seed"),LitId=Shader.PropertyToID("_Lit"),PulseId=Shader.PropertyToID("_Pulse"),DirId=Shader.PropertyToID("_Dir"),
            HolesId=Shader.PropertyToID("_Holes"),Holes2Id=Shader.PropertyToID("_Holes2"),RotId=Shader.PropertyToID("_Rot");
        // Spores, mycelium, the bell, and his own weight coming down.
        internal static readonly Color Spore=new Color(.62f,.95f,.24f),Hypha=new Color(.8f,.68f,1f),Amber=new Color(1f,.62f,.2f),Rust=new Color(1f,.36f,.16f);
        internal const int Strand=0,Print=1,Ripple=2,Hoop=3,Roots=4,Sweep=5,Gills=6,Shelter=7,Rain=8,Shadow=9,Mould=10,Splat=14,Curtain=15,Thread=16,Bowl=17,Knot=18,Way=19,Orb=20;

        internal sealed class Mark
        {
            public Transform T;public MeshRenderer Renderer;public Mesh Mesh;public Material Material;
            public int Kind,Form,Frame;public Vector3 A,B;public float W;
        }
        readonly GameObject root;
        readonly Dictionary<int,List<Mark>> pool=new Dictionary<int,List<Mark>>();
        readonly Dictionary<int,int> used=new Dictionary<int,int>();
        readonly List<Material> materials=new List<Material>();
        readonly Light orbLight;
        int frame;
        float fade=1,presence=1;

        public CibariusArenaVisual()
        {
            root=new GameObject("Cibarius arena");
            if(SectorWorld.Instance && SectorWorld.Instance.EffectsRoot) root.transform.SetParent(SectorWorld.Instance.EffectsRoot,false);
            root.transform.SetPositionAndRotation(Vector3.zero,Quaternion.identity);
            orbLight=new GameObject("Cibarius wave light"){layer=2}.AddComponent<Light>();orbLight.transform.SetParent(root.transform,false);
            orbLight.type=LightType.Point;orbLight.color=Amber;orbLight.range=11;orbLight.intensity=0;orbLight.shadows=LightShadows.None;
            PrepareMatter();
        }
        internal static bool Reduced => AstralSession.Instance && AstralSession.Instance.ReducedEffects;
        internal static Material Blight(int kind,Color tint)
        {
            if(!blight) blight=Resources.Load<Shader>("Cibarius/CibariusBlight");
            var m=new Material(blight ? blight : Shader.Find("Sprites/Default"));
            m.SetFloat(KindId,kind);m.SetColor(TintId,tint);return m;
        }
        internal static Vector3 OnFloor(Vector3 p,float lift=0) => SectorWorld.Instance ? SectorWorld.Instance.SurfacePoint(p,lift) : p+Vector3.up*lift;
        internal static Vector3 Flat(Vector3 v) { v.y=0;return v; }

        // ------------------------------------------------------------------ marks
        Mark Make(int kind)
        {
            var go=new GameObject("Cibarius mark "+kind){layer=2};go.transform.SetParent(root.transform,false);
            var m=new Mark{T=go.transform,Mesh=new Mesh{name="Cibarius mark"},Material=Blight(kind,Color.white),Kind=kind};
            go.AddComponent<MeshFilter>().sharedMesh=m.Mesh;m.Renderer=go.AddComponent<MeshRenderer>();m.Renderer.sharedMaterial=m.Material;m.Renderer.enabled=false;
            m.Renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;m.Renderer.receiveShadows=false;m.Material.SetFloat(SeedId,Random.Range(0,60));
            materials.Add(m.Material);return m;
        }
        // The next mark of a kind this frame.
        Mark Use(int kind,Color tint,float alpha,float fill=1,float lit=0)
        {
            if(!pool.TryGetValue(kind,out var list)) pool[kind]=list=new List<Mark>();
            used.TryGetValue(kind,out int n);used[kind]=n+1;
            if(n>=list.Count) list.Add(Make(kind));
            var m=list[n];m.Frame=frame;Paint(m,tint,alpha,fill,lit);return m;
        }
        void Paint(Mark m,Color tint,float alpha,float fill,float lit)
        {
            m.Renderer.enabled=alpha*fade>.01f;tint.a=Mathf.Clamp01(alpha)*fade;
            m.Material.SetColor(TintId,tint);m.Material.SetFloat(FillId,fill);m.Material.SetFloat(LitId,lit);
        }
        // Reviews: how many marks of a kind are on screen.
        internal int Shown(int kind) { int n=0;if(pool.TryGetValue(kind,out var list)) foreach(var m in list) if(m.Renderer.enabled) n++;return n; }

        static bool Same(Mark m,int form,Vector3 a,Vector3 b,float w)
        {
            if(m.Form==form && m.A==a && m.B==b && Mathf.Abs(m.W-w)<.002f) return true;
            m.Form=form;m.A=a;m.B=b;m.W=w;return false;
        }
        sealed class Grid { public Vector2[] UV;public int[] Triangles;public Vector3[] Points; }
        static readonly Dictionary<int,Grid> grids=new Dictionary<int,Grid>();
        // A grid laid over the floor; uv -1..1.
        static Mark Disc(Mark m,Vector3 at,float radius,float lift)
        {
            int n=radius>9 ? 20 : radius>4 ? 12 : 8,before=m.Form;
            if(Same(m,n,at,Vector3.up*lift,radius)) return m;
            if(!grids.TryGetValue(n,out var g))
            {
                g=new Grid{UV=new Vector2[(n+1)*(n+1)],Triangles=new int[n*n*6],Points=new Vector3[(n+1)*(n+1)]};int k=0;
                for(int y=0;y<=n;y++) for(int x=0;x<=n;x++) g.UV[y*(n+1)+x]=new Vector2(x*2f/n-1,y*2f/n-1);
                for(int y=0;y<n;y++) for(int x=0;x<n;x++)
                { int o=y*(n+1)+x;g.Triangles[k++]=o;g.Triangles[k++]=o+n+1;g.Triangles[k++]=o+1;g.Triangles[k++]=o+1;g.Triangles[k++]=o+n+1;g.Triangles[k++]=o+n+2; }
                grids[n]=g;
            }
            for(int i=0;i<g.Points.Length;i++) g.Points[i]=OnFloor(at+new Vector3(g.UV[i].x,0,g.UV[i].y)*radius,lift);
            if(before!=n) { m.Mesh.Clear();m.Mesh.MarkDynamic();m.Mesh.vertices=g.Points;m.Mesh.uv=g.UV;m.Mesh.triangles=g.Triangles; } else m.Mesh.vertices=g.Points;
            m.Mesh.RecalculateBounds();return m;
        }
        // Points across and along a band: n rows of w+1; uv (metres along, 0..1 across).
        static void Band(Mark m,int n,int w,System.Func<int,int,Vector3> at,float length)
        {
            var v=new Vector3[n*(w+1)];var uv=new Vector2[v.Length];var tri=new int[(n-1)*w*6];int k=0;
            for(int i=0;i<n;i++) for(int j=0;j<=w;j++)
            {
                int o=i*(w+1)+j;v[o]=at(i,j);uv[o]=new Vector2(length*i/(n-1),j/(float)w);
                if(i<n-1 && j<w) { tri[k++]=o;tri[k++]=o+w+1;tri[k++]=o+1;tri[k++]=o+1;tri[k++]=o+w+1;tri[k++]=o+w+2; }
            }
            m.Mesh.Clear();m.Mesh.vertices=v;m.Mesh.uv=uv;m.Mesh.triangles=tri;m.Mesh.RecalculateBounds();m.Material.SetFloat(LengthId,length);
        }
        static Mark Strip(Mark m,Vector3 a,Vector3 b,float width,float lift)
        {
            if(Same(m,101,a,b,width)) return m;
            Vector3 d=Flat(b-a);float length=Mathf.Max(.05f,d.magnitude);d/=length;Vector3 side=Vector3.Cross(Vector3.up,d)*width;
            int n=Mathf.Clamp(Mathf.CeilToInt(length*1.5f)+1,2,60),w=Mathf.Clamp(Mathf.CeilToInt(width),1,5);
            Band(m,n,w,(i,j)=>OnFloor(a+d*(length*i/(n-1))+side*(j/(float)w-.5f),lift),length);return m;
        }
        // Along the rim, from direction a through `turn` degrees.
        static Mark Arc(Mark m,Vector3 center,Vector3 a,float turn,float radius,float width,float lift)
        {
            if(Same(m,102,center+a,center,turn)) return m;
            const int n=48;Band(m,n,2,(i,j)=>OnFloor(center+Quaternion.AngleAxis(turn*i/(n-1),Vector3.up)*a*(radius+(j*.5f-.5f)*width),lift),Mathf.Abs(turn)*Mathf.Deg2Rad*radius);return m;
        }
        // Standing between two points.
        static Mark Wall(Mark m,Vector3 a,Vector3 b,float height)
        {
            if(Same(m,103,a,b,height)) return m;
            const int n=12;Band(m,n,1,(i,j)=>OnFloor(Vector3.Lerp(a,b,i/(float)(n-1)),.02f+j*height),Flat(b-a).magnitude);return m;
        }
        // Standing in a circle, as high as it has to be jumped. Its points are set anew while it runs outward.
        const int HoopSides=72;
        static readonly Vector3[] hoop=new Vector3[(HoopSides+1)*2];
        static Mark Round(Mark m,Vector3 center,float radius,float height)
        {
            if(m.Form!=104) { m.Form=104;Band(m,HoopSides+1,1,(i,j)=>Vector3.zero,40);m.Mesh.MarkDynamic(); }
            for(int i=0;i<=HoopSides;i++)
            {
                float a=i*Mathf.PI*2/HoopSides;Vector3 p=OnFloor(center+new Vector3(Mathf.Sin(a),0,Mathf.Cos(a))*radius,.02f);
                hoop[i*2]=p;hoop[i*2+1]=p+Vector3.up*height;
            }
            m.Mesh.vertices=hoop;m.Mesh.RecalculateBounds();return m;
        }
        static Mark Fan(Mark m,Vector3 center,Vector3 dir,float inner,float outer,float half,float lift)
        {
            if(Same(m,105,center+dir,center,half)) return m;
            const int n=18,w=22;
            Band(m,n,w,(i,j)=>OnFloor(center+Quaternion.AngleAxis(Mathf.Lerp(-half,half,j/(float)w),Vector3.up)*dir*Mathf.Lerp(inner,outer,i/(float)(n-1)),lift),outer-inner);
            m.Material.SetVector(DirId,new Vector4(0,outer-inner,0,0));return m;
        }
        // A card facing the camera.
        static Mark Card(Mark m,Vector3 at,float size)
        {
            if(m.Form!=106)
            {
                m.Form=106;m.Mesh.Clear();m.Mesh.vertices=new[]{new Vector3(-.5f,-.5f),new Vector3(.5f,-.5f),new Vector3(-.5f,.5f),new Vector3(.5f,.5f)};
                m.Mesh.uv=new[]{Vector2.zero,Vector2.right,Vector2.up,Vector2.one};m.Mesh.triangles=new[]{0,2,1,1,2,3};m.Mesh.RecalculateBounds();
            }
            m.T.position=at;m.T.localScale=Vector3.one*size;if(Camera.main) m.T.rotation=Camera.main.transform.rotation;return m;
        }

        // ------------------------------------------------------------------ per frame
        public void Draw(AstralEnemy enemy,in CibariusState s,in CibariusMoves acts,byte armed,double now,float dt,CibariusRig rig)
        {
            if(!root || s.Phase==0) return;
            frame++;used.Clear();
            Vector3 bell=enemy.CibariusLowBell(s);bool lying=AstralEnemy.CibariusBellDown(s,now);
            DrawPuzzle(enemy.CibariusAnchor,s,armed,now,dt);
            // The bell on the ground says: here.
            if(lying) { Round(Use(Curtain,Amber,.4f,.3f),OnFloor(bell),1.7f,.8f);orbLight.transform.position=bell+Vector3.up*1.1f+Flat(bell-enemy.transform.position).normalized*1.2f;orbLight.intensity=Mathf.MoveTowards(orbLight.intensity,2.6f*fade,dt*30); }
            DrawActs(enemy,acts,now,dt,rig);
            foreach(var list in pool.Values) foreach(var m in list) if(m.Frame!=frame) m.Renderer.enabled=false;
            TickMatter(dt);
        }

        readonly float[] returned=new float[3];readonly double[] heard=new double[4];
        double seenHop;byte seenMissed;float waveDebt,sporeDebt;
        void DrawPuzzle(Transform boss,in CibariusState s,byte armed,double now,float dt)
        {
            // While he walks the arena sleeps: strips and reflectors wake for a puzzle.
            bool awake=s.Mode!=CibariusMode.Roam && s.Mode!=CibariusMode.Gather,series=s.Mode==CibariusMode.Ring;
            presence=Mathf.MoveTowards(presence,awake ? 1 : s.Mode==CibariusMode.Gather ? .6f : .16f,dt*1.5f);
            Vector3 center=boss.position;float t=Time.time;
            double arrival=s.StrikeFirst+CibariusArena.WaveTravel;
            int last=s.Third!=CibariusState.NoSector ? s.Third : s.Second,target=-1;float left=0;
            if(series && s.StrikeFirst>0 && s.Missed==0)
            {
                if(s.Hop==0) { target=s.First;left=Mathf.Clamp01((float)((arrival-now)/(arrival-s.ModeAt))); }
                else if(s.Hop!=CibariusState.Homeward) { target=s.Sector(s.Hop);left=Mathf.Clamp01((float)((s.HopDue-now)/System.Math.Max(.1,s.HopDue-s.HopFrom))); }
            }
            for(int i=0;i<3;i++)
            {
                Vector3 d=CibariusArena.Direction(boss,i);
                // Mycelium, waking toward the reflector he stomps at; the wave runs home along it.
                float wound=series && i==s.First && now<s.StrikeFirst ? Mathf.Clamp01((float)((now-s.ModeAt)/(s.StrikeFirst-s.ModeAt))) : 0;
                var strand=Use(Strand,Color.Lerp(Hypha,Amber,wound),presence*(.55f+.45f*wound),1,wound);
                Strip(strand,center+d*CibariusArena.FootRadius,center+d*CibariusArena.ReflectorRadius,CibariusArena.StripWidth,.04f);
                bool home=series && s.Hop==CibariusState.Homeward && i==last;
                strand.Material.SetFloat(PulseId,home ? (CibariusArena.ReflectorRadius-CibariusArena.FootRadius)*(1-Mathf.Clamp01((float)((now-s.HopFrom)/(s.HopDue-s.HopFrom)))) : -100);

                float level=CibariusArena.SporeLevel(s,i,now);
                if(level>.01f)
                {
                    Fan(Use(Mould,Spore,level,Mathf.Max(level,.45f)),center,d,CibariusArena.SporeInner,CibariusArena.SporeOuter,CibariusArena.SectorHalfAngle-1.5f,.06f);
                    Breathe(center,d,level,dt);
                }
                if(Once(ref heard[i],s.SporeAt(i),now)) Infest(center,d,s.Phase>=3 && i!=s.First ? 1 : .75f);
                // The last puzzle: the wave coming home burnt a way through.
                if(CibariusArena.PathClear(s,i,now))
                {
                    float open=Mathf.Clamp01((float)(now-s.PathAt)/.35f);
                    Strip(Use(Way,Amber,open*.8f,0),center+d*CibariusArena.ReflectorRadius,center+d*CibariusArena.SporeInner,CibariusArena.PathHalfWidth*2,.1f);
                }

                // Reflectors: how many dots says when their turn comes; the arc round them runs out as the wave nears.
                int order=series && s.Missed==0 ? s.Order(i) : -1;bool mine=i==target,cocked=(armed&(1<<i))!=0,burnt=(armed&(8<<i))!=0 && mine;
                returned[i]=Mathf.MoveTowards(returned[i],0,dt*1.8f);
                Vector3 at=CibariusArena.Reflector(boss,i);float show=presence*(mine ? 1 : order>=0 ? .8f : .5f);
                var bowl=Use(Bowl,Color.Lerp(mine || cocked ? Amber : Hypha,Color.white,returned[i]*.5f),show,mine ? left : 0,Mathf.Max(cocked ? 1 : 0,returned[i]));
                Disc(bowl,at,CibariusArena.ReflectorReach,.12f);
                bowl.Material.SetVector(DirId,new Vector4(order>=0 && !s.Has(s.Returned,i) ? order+1 : 0,burnt ? 1 : 0,0,0));
                if(mine)
                {
                    float beat=.5f+.5f*Mathf.Sin(t*(5+10*(1-left)));
                    Round(Use(Curtain,burnt ? Rust : Amber,.4f+.3f*beat,.35f),at,CibariusArena.ReflectorReach*.97f,cocked ? 1.5f : 2.6f);
                }
            }

            // The wave leaves the trunk in every direction.
            if(Once(ref heard[3],s.StrikeFirst,now))
            {
                CibariusAudio.At(CibariusAudio.Bell,center+Vector3.up*3,1,.84f);CibariusAudio.At(CibariusAudio.Thud,center+Vector3.up,1,.8f);CibariusAudio.Shake(.16f,.35f,center,26);
                Vector3 foot=CibariusArena.Foot(boss,Mathf.Min(s.First,(byte)2))+CibariusArena.Direction(boss,Mathf.Min(s.First,(byte)2));
                Dust(foot,26,6);Grow(CibariusFungi.Kind.Crown,foot,Vector3.one*1.5f,1.6f);Stain(foot,2.4f,3);
            }
            float front=s.StrikeFirst>0 ? CibariusArena.WaveStart+(float)(now-s.StrikeFirst)*CibariusArena.WaveSpeed : 0;
            if(series && now>=s.StrikeFirst && s.StrikeFirst>0 && front<CibariusArena.ReflectorRadius+1.5f) RingOf(center,front,CibariusArena.ReflectorRadius+1.5f,.65f,Amber);

            // On the rim it is a ball of light, climbing a note at every reflector.
            bool rim=series && s.Hop>0 && s.Hop!=CibariusState.Homeward;
            if(s.Hop>0 && s.HopFrom!=seenHop)
            {
                seenHop=s.HopFrom;bool home=s.Hop==CibariusState.Homeward;int from=home ? last : s.Sector(s.Hop-1);
                if(now-s.HopFrom<.6 && from<3)
                {
                    returned[from]=1;Vector3 at=CibariusArena.Reflector(boss,from);int step=home ? CibariusRules.Hops(s.Phase) : s.Hop-1;
                    CibariusAudio.At(CibariusAudio.Bell,at+Vector3.up,1,Mathf.Pow(2,(step*4+(home ? 3 : 0))/12f)*1.1f);
                    Chips(at+Vector3.up*.6f,30,7,Amber);Leave(Ripple,Amber,.6f,m=>Disc(m,at,5,.16f));CibariusAudio.Shake(.08f,.2f,at,16);
                }
            }
            if(s.Missed!=seenMissed) { seenMissed=s.Missed;if(s.Missed!=0) CibariusAudio.At(CibariusAudio.Crash,center+Vector3.up*3,.7f,1.25f); }
            float glow=0;
            if(rim)
            {
                int a=s.Sector(s.Hop-1),b=s.Sector(s.Hop);float k=Mathf.Clamp01((float)((now-s.HopFrom)/System.Math.Max(.05,s.HopDue-s.HopFrom)));
                Vector3 da=CibariusArena.Direction(boss,a),db=CibariusArena.Direction(boss,b);
                Arc(Use(Way,Amber,.9f,k),center,da,Vector3.SignedAngle(da,db,Vector3.up),CibariusArena.ReflectorRadius,1.5f,.1f);
                Vector3 at=CibariusArena.Rim(boss,a,b,k)+Vector3.up*(1.1f+.15f*Mathf.Sin(t*11));glow=1;
                Card(Use(Orb,Amber,1),at,2.3f+.25f*Mathf.Sin(t*17));orbLight.transform.position=at;
                waveDebt+=dt*(Reduced ? 12 : 55);
                for(;waveDebt>=1;waveDebt--) Mote(at+Random.insideUnitSphere*.5f,Random.insideUnitSphere*.8f+Vector3.up*.4f,Amber,Random.Range(.12f,.34f),Random.Range(.35f,.9f));
            }
            orbLight.intensity=Mathf.MoveTowards(orbLight.intensity,glow*3.2f*fade,dt*14);
        }
        // A ring running out over the floor, with what it leaves behind it.
        void RingOf(Vector3 center,float radius,float reach,float height,Color tint)
        {
            float end=Mathf.Clamp01((reach-radius)/1.6f);
            Round(Use(Hoop,tint,.5f+.5f*end),center,radius,height);
            Disc(Use(Ripple,tint,.9f*end,radius/(reach+.5f)),center,reach+.5f,.09f);
        }
        void Breathe(Vector3 center,Vector3 d,float level,float dt)
        {
            sporeDebt+=dt*level*(Reduced ? 4 : 20);
            for(;sporeDebt>=1;sporeDebt--)
            {
                Vector3 at=InSector(center,d);
                if(Random.value<.35f) Puff(OnFloor(at,.3f),Random.insideUnitSphere*.4f+Vector3.up*.25f,new Color(.34f,.42f,.12f,.3f),Random.Range(1f,2.2f),Random.Range(1.4f,2.6f));
                else Mote(OnFloor(at,.2f),new Vector3(Random.Range(-.3f,.3f),Random.Range(.3f,.9f),Random.Range(-.3f,.3f)),Spore,Random.Range(.05f,.15f),Random.Range(1.4f,2.8f));
            }
        }
        static Vector3 InSector(Vector3 center,Vector3 d) =>
            center+Quaternion.AngleAxis(Random.Range(-.95f,.95f)*CibariusArena.SectorHalfAngle,Vector3.up)*d*Mathf.Lerp(CibariusArena.SporeInner,CibariusArena.SporeOuter,Mathf.Sqrt(Random.value));
        // Spores settle: puffballs come up all over the sector.
        void Infest(Vector3 center,Vector3 d,float much)
        {
            CibariusAudio.At(CibariusAudio.Burst,center+d*6+Vector3.up,1,.7f);
            for(int i=0;i<(Reduced ? 6 : 16)*much;i++)
            {
                Vector3 at=OnFloor(InSector(center,d));
                Grow(CibariusFungi.Kind.Patch,at,Vector3.one*Random.Range(.45f,1.1f),CibariusArena.SporeFull+Random.Range(0,4f),Random.value*.4f);
                Cloud(at+Vector3.up*.4f,4,2.4f,new Color(.4f,.5f,.14f,.5f),1.6f);
            }
        }

        // His death: the marks go, what grew stays.
        public void Close(float left)
        {
            fade=Mathf.Clamp01(left);orbLight.intensity=0;
            foreach(var list in pool.Values) foreach(var m in list) m.Renderer.enabled=false;
        }
        public void Tick(float dt) => TickMatter(dt);
        public void Destroy()
        {
            if(!root) return;
            foreach(var f in root.GetComponentsInChildren<MeshFilter>(true)) if(f.sharedMesh && f.sharedMesh.name=="Cibarius mark") Object.Destroy(f.sharedMesh);
            foreach(var m in materials) if(m) Object.Destroy(m);
            Object.Destroy(root);
        }
    }
}
