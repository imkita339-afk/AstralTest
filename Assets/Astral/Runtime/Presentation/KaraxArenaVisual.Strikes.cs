using System.Collections.Generic;
using Astral.Core;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Astral
{
    // The look of Karax's strikes, all in his own matter: windows into deep space cut through the floor, orbits and
    // star light, falling comets, Saturn's bands, real planets torn from their orbits, black holes. Every warning is
    // read from the same KaraxStrike the server strikes with; what a strike leaves is a mark that burns out.
    public sealed partial class KaraxArenaVisual
    {
        static readonly int KindId=Shader.PropertyToID("_Kind"),LiveId=Shader.PropertyToID("_Live"),LengthId=Shader.PropertyToID("_Length"),SeedId=Shader.PropertyToID("_Seed"),
            UmbraId=Shader.PropertyToID("_Umbra"),ShadeId=Shader.PropertyToID("_Shade"),NearId=Shader.PropertyToID("_Near");
        internal static readonly Color Gold=new Color(1f,.74f,.3f),Ember=new Color(1f,.43f,.2f),Ice=new Color(.45f,.85f,1f),Nova=new Color(1f,.9f,.68f),Amethyst=new Color(.72f,.48f,1f);
        static Shader starShader,rockShader;static Mesh rockMesh;

        // A piece of light: its own mesh and material, taken from a pool.
        sealed class Mark
        {
            public Transform T;public MeshRenderer Renderer;public Mesh Mesh;public Material Material;
            public Vector3 A,B;public float W=-1;public bool Board;
        }
        sealed class View { public readonly List<Mark> Marks=new List<Mark>();public LineRenderer Line;public bool Warned,Landed,Seen;public float Debt; }
        sealed class Afterglow { public Mark M;public float Born,Life,Alpha,Grow,Size;public Color Tint;public bool Scar;public Vector3 At; }

        readonly List<Mark> all=new List<Mark>();
        readonly Stack<Mark> flatSpare=new Stack<Mark>(),boardSpare=new Stack<Mark>();
        readonly Dictionary<ushort,View> views=new Dictionary<ushort,View>();
        readonly List<ushort> gone=new List<ushort>();
        readonly List<Afterglow> afterglows=new List<Afterglow>();
        readonly List<LineRenderer> lines=new List<LineRenderer>();readonly Stack<LineRenderer> lineSpare=new Stack<LineRenderer>();
        readonly Vector4[] umbra=new Vector4[8];
        ParticleSystem debris,rocks;Material rockMaterial;
        ParticleSystem.Particle[] rockBuffer=new ParticleSystem.Particle[400];int rockCount;
        // Where a planet is while he has torn it from its orbit; when it comes back.
        readonly Vector3[] tornAt=new Vector3[8];readonly float[] tornSize=new float[8];readonly float[] backAt=new float[8];
        Mark dashStrip;double dashSeen;

        static bool Few => AstralSession.Instance && AstralSession.Instance.ReducedEffects;

        internal static Material Star(int kind,Color tint)
        {
            if(!starShader) starShader=Resources.Load<Shader>("Karax/KaraxStar");
            var m=new Material(starShader ? starShader : Shader.Find("Sprites/Default"));
            m.SetFloat(KindId,kind);m.SetColor(TintId,tint);
            return m;
        }

        void PrepareStrikes()
        {
            for(int i=0;i<8;i++) { tornSize[i]=1;backAt[i]=-10; }
            if(!rockShader) rockShader=Resources.Load<Shader>("Karax/KaraxRock");
            rockMaterial=new Material(rockShader ? rockShader : Shader.Find("Sprites/Default"));
            debris=Particles("Karax debris",260,true,1.6f);rocks=Particles("Karax rocks",400);
            foreach(var ps in new[]{debris,rocks})
            {
                var r=ps.GetComponent<ParticleSystemRenderer>();
                r.renderMode=ParticleSystemRenderMode.Mesh;r.mesh=RockMesh();r.enableGPUInstancing=false;r.sharedMaterial=rockMaterial;r.alignment=ParticleSystemRenderSpace.World;
                var main=ps.main;main.startRotation3D=true;
            }
            var turn=debris.rotationOverLifetime;turn.enabled=true;turn.separateAxes=true;
            turn.x=new ParticleSystem.MinMaxCurve(-4,4);turn.y=new ParticleSystem.MinMaxCurve(-4,4);turn.z=new ParticleSystem.MinMaxCurve(-4,4);
        }

        // A lump of stone: an icosahedron with its corners pushed about, flat shaded.
        static Mesh RockMesh()
        {
            if(rockMesh) return rockMesh;
            float g=(1+Mathf.Sqrt(5))/2;
            var c=new[]{new Vector3(-1,g,0),new Vector3(1,g,0),new Vector3(-1,-g,0),new Vector3(1,-g,0),new Vector3(0,-1,g),new Vector3(0,1,g),new Vector3(0,-1,-g),new Vector3(0,1,-g),
                new Vector3(g,0,-1),new Vector3(g,0,1),new Vector3(-g,0,-1),new Vector3(-g,0,1)};
            var rng=new System.Random(5);
            for(int i=0;i<12;i++) c[i]=c[i].normalized*(.36f+.2f*(float)rng.NextDouble());
            int[] f={0,11,5,0,5,1,0,1,7,0,7,10,0,10,11,1,5,9,5,11,4,11,10,2,10,7,6,7,1,8,3,9,4,3,4,2,3,2,6,3,6,8,3,8,9,4,9,5,2,4,11,6,2,10,8,6,7,9,8,1};
            var v=new Vector3[f.Length];var tri=new int[f.Length];
            for(int i=0;i<f.Length;i++) { v[i]=c[f[i]];tri[i]=i; }
            rockMesh=new Mesh{name="Karax rock",vertices=v,triangles=tri};rockMesh.RecalculateNormals();rockMesh.RecalculateBounds();
            return rockMesh;
        }

        // ------------------------------------------------------------------ marks
        Mark Take(int kind,Color tint,bool board=false)
        {
            var pool=board ? boardSpare : flatSpare;Mark m;
            if(pool.Count>0) m=pool.Pop();
            else
            {
                m=new Mark{Material=Star(kind,tint),Board=board};
                if(board)
                {
                    var go=Quad("Karax glow",root.transform,m.Material);m.T=go.transform;m.Renderer=go.GetComponent<MeshRenderer>();
                }
                else
                {
                    var go=new GameObject("Karax mark"){layer=2};go.transform.SetParent(root.transform,false);
                    m.T=go.transform;m.Mesh=new Mesh{name="Karax mark"};m.Mesh.MarkDynamic();go.AddComponent<MeshFilter>().sharedMesh=m.Mesh;
                    m.Renderer=go.AddComponent<MeshRenderer>();m.Renderer.sharedMaterial=m.Material;
                    m.Renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;m.Renderer.receiveShadows=false;
                }
                all.Add(m);
            }
            m.W=-1;m.Material.SetFloat(KindId,kind);m.Material.SetFloat(SeedId,Random.value*20);m.Material.SetFloat(LiveId,0);m.Material.SetFloat(FillId,0);
            m.Renderer.enabled=false;
            return m;
        }
        void Give(Mark m) { m.Renderer.enabled=false;(m.Board ? boardSpare : flatSpare).Push(m); }
        void Show(Mark m,Color tint,float alpha,float fill=1,float live=0)
        {
            m.Renderer.enabled=alpha*fade>.01f;
            if(!m.Renderer.enabled) return;
            tint.a=alpha*fade;m.Material.SetColor(TintId,tint);m.Material.SetFloat(FillId,fill);m.Material.SetFloat(LiveId,live);
        }
        void Board(Mark m,Vector3 at,float size,Color tint,float alpha,float live=0)
        {
            var cam=Camera.main;
            m.T.position=at;m.T.localScale=Vector3.one*size;
            if(cam) m.T.rotation=Quaternion.LookRotation(at-cam.transform.position);
            Show(m,tint,size>.01f ? alpha : 0,1,live);
        }
        static bool Same(Mark m,Vector3 a,Vector3 b,float w)
        {
            if(m.W==w && m.A==a && m.B==b) return true;
            m.A=a;m.B=b;m.W=w;return false;
        }

        // A round mark draped over the floor, uv -1..1.
        static void Lay(Mark m,Vector3 at,float radius,float lift=.1f)
        {
            if(Same(m,at,Vector3.zero,radius)) return;
            int n=Mathf.Clamp(Mathf.CeilToInt(radius*1.6f),5,36);
            var v=new Vector3[(n+1)*(n+1)];var uv=new Vector2[v.Length];var tri=new int[n*n*6];int k=0;
            for(int y=0;y<=n;y++)
            for(int x=0;x<=n;x++)
            {
                int o=y*(n+1)+x;Vector2 u=new Vector2(x/(float)n*2-1,y/(float)n*2-1);
                uv[o]=u;v[o]=Ground(at+new Vector3(u.x,0,u.y)*radius,lift);
                if(x<n && y<n) { tri[k++]=o;tri[k++]=o+n+1;tri[k++]=o+1;tri[k++]=o+1;tri[k++]=o+n+1;tri[k++]=o+n+2; }
            }
            m.Mesh.Clear();m.Mesh.vertices=v;m.Mesh.uv=uv;m.Mesh.triangles=tri;m.Mesh.RecalculateBounds();
        }
        // A strip draped over the floor: uv.x metres along it, uv.y across.
        static void Strip(Mark m,Vector3 a,Vector3 b,float width,float lift=.11f)
        {
            if(Same(m,a,b,width)) return;
            Vector3 d=b-a;d.y=0;float length=Mathf.Max(.01f,d.magnitude);Vector3 dir=d/length,side=Vector3.Cross(Vector3.up,dir)*width*.5f;
            int n=Mathf.Clamp(Mathf.CeilToInt(length)+1,2,60),w=Mathf.Clamp(Mathf.CeilToInt(width),1,12);
            Grid(m,n,w+1,(i,j)=>Ground(a+dir*(length*i/(n-1))+side*(j/(float)w*2-1),lift),(i,j)=>new Vector2(length*i/(n-1),j/(float)w));
            m.Material.SetFloat(LengthId,length);
        }
        // A band around a centre: uv.x metres around, uv.y 0 inside .. 1 outside.
        static void Band(Mark m,Vector3 at,float inner,float outer,float lift=.12f)
        {
            if(Same(m,at,new Vector3(inner,0,0),outer)) return;
            const int n=80;
            Grid(m,n+1,4,(i,j)=>
            {
                float a=i/(float)n*Mathf.PI*2;
                return Ground(at+new Vector3(Mathf.Cos(a),0,Mathf.Sin(a))*Mathf.Lerp(inner,outer,j/3f),lift);
            },(i,j)=>new Vector2(i/(float)n*Mathf.PI*2*outer,j/3f));
        }
        // A standing curtain from a to b: uv.x metres along, uv.y up; it leans with the way it runs.
        static void Curtain(Mark m,Vector3 a,Vector3 b,float height,Vector3 lean)
        {
            if(Same(m,a,b,height)) return;
            float length=Vector3.Distance(a,b);int n=Mathf.Clamp(Mathf.CeilToInt(length)+1,4,22);
            Grid(m,n,4,(i,j)=>
            {
                float t=i/(float)(n-1),u=j/3f;
                return Ground(Vector3.Lerp(a,b,t),-.05f)+Vector3.up*height*u+lean*u*u*Mathf.Sin(t*Mathf.PI);
            },(i,j)=>new Vector2(length*i/(n-1),j/3f));
            m.Material.SetFloat(LengthId,length);
        }
        // The sector behind (or before) a turning line: uv.x metres from the middle, uv.y from the line on.
        static void Fan(Mark m,Vector3 at,float yaw,float span,float length,float lift=.1f)
        {
            if(Same(m,at,new Vector3(yaw,span,0),length)) return;
            int n=Mathf.Clamp(Mathf.CeilToInt(length*.6f),4,16);
            Grid(m,n+1,6,(i,j)=>Ground(at+KaraxStrikes.Ahead(yaw+span*j/5f)*(length*i/n),lift),(i,j)=>new Vector2(length*i/n,j/5f));
            m.Material.SetFloat(LengthId,length);
        }
        static void Grid(Mark m,int n,int w,System.Func<int,int,Vector3> point,System.Func<int,int,Vector2> map)
        {
            var v=new Vector3[n*w];var uv=new Vector2[n*w];var tri=new int[(n-1)*(w-1)*6];int k=0;
            for(int i=0;i<n;i++)
            for(int j=0;j<w;j++)
            {
                int o=i*w+j;v[o]=point(i,j);uv[o]=map(i,j);
                if(i<n-1 && j<w-1) { tri[k++]=o;tri[k++]=o+w;tri[k++]=o+1;tri[k++]=o+1;tri[k++]=o+w;tri[k++]=o+w+1; }
            }
            m.Mesh.Clear();m.Mesh.vertices=v;m.Mesh.uv=uv;m.Mesh.triangles=tri;m.Mesh.RecalculateBounds();
        }
        LineRenderer TakeLine()
        {
            if(lineSpare.Count>0) { var l=lineSpare.Pop();l.enabled=true;return l; }
            var r=new GameObject("Karax light line"){layer=2}.AddComponent<LineRenderer>();r.transform.SetParent(root.transform,false);
            r.useWorldSpace=true;r.sharedMaterial=Star(8,Gold);r.textureMode=LineTextureMode.Tile;r.numCapVertices=2;
            r.sharedMaterial.SetFloat(LengthId,1000);r.sharedMaterial.SetFloat(LiveId,1);
            r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;r.receiveShadows=false;lines.Add(r);return r;
        }
        void GiveLine(LineRenderer l) { if(!l) return;l.enabled=false;lineSpare.Push(l); }

        // ------------------------------------------------------------------ what a strike leaves
        void Leave(int kind,Vector3 at,float size,Color tint,float life,float alpha=1,float grow=0)
        {
            bool scar=kind==7;
            if(scar)
            {
                int count=0;foreach(var a in afterglows) if(a.Scar) count++;
                if(count>=(Few ? 5 : 14)) foreach(var a in afterglows) if(a.Scar) { Give(a.M);afterglows.Remove(a);break; }
            }
            var m=Take(kind,tint);Lay(m,at,size,scar ? .07f : .13f);
            afterglows.Add(new Afterglow{M=m,Born=Time.time,Life=life,Alpha=alpha,Tint=tint,Scar=scar,At=at,Size=size,Grow=grow});
        }
        void DrawAfterglows()
        {
            for(int i=afterglows.Count-1;i>=0;i--)
            {
                var a=afterglows[i];float k=(Time.time-a.Born)/a.Life;
                if(k>=1) { Give(a.M);afterglows.RemoveAt(i);continue; }
                if(a.Scar) Show(a.M,a.Tint,a.Alpha*Mathf.Clamp01((1-k)*4),k);
                else Show(a.M,a.Tint,a.Alpha*(1-k),1,Mathf.Lerp(.05f,1,1-(1-k)*(1-k)));
            }
        }
        internal void Debris(Vector3 at,Color color,int count,float force,float size=.3f)
        {
            if(Few) count/=3;
            for(int i=0;i<count;i++)
            {
                Vector3 d=Random.insideUnitSphere;d.y=Mathf.Abs(d.y)*1.3f+.35f;
                debris.Emit(new ParticleSystem.EmitParams{position=at+d*.4f,velocity=d*force*Random.Range(.5f,1.2f),startColor=Color.Lerp(color,new Color(.2f,.15f,.3f),Random.value*.8f),
                    startSize=size*Random.Range(.5f,1.6f),startLifetime=Random.Range(.8f,1.5f),rotation3D=Random.insideUnitSphere*180,applyShapeToPosition=false},1);
            }
        }
        void Rock(Vector3 at,float size,Color color,float seed)
        {
            if(rockCount>=rockBuffer.Length) return;
            float t=Time.time;
            rockBuffer[rockCount++]=new ParticleSystem.Particle{position=at,startColor=color,startSize=size,remainingLifetime=10,startLifetime=10,
                rotation3D=new Vector3(seed*70+t*90,seed*130+t*60,seed*40),randomSeed=(uint)rockCount};
        }

        // ------------------------------------------------------------------ per frame
        void DrawStrikes(AstralEnemy enemy,in KaraxState s,double now,float dt,Vector3 core)
        {
            rockCount=0;
            foreach(var v in views.Values) v.Seen=false;
            if(enemy && enemy.KaraxStrikeList!=null)
                foreach(var k in enemy.KaraxStrikeList)
                {
                    if(!views.TryGetValue(k.Id,out var v)) views[k.Id]=v=new View();
                    v.Seen=true;
                    if(now<k.Born) continue;
                    bool landed=!v.Landed && now>=k.At;
                    if(!v.Warned) { v.Warned=true;owner.StrikeWarned(k); }
                    DrawStrike(v,k,s,now,dt,core,landed);
                    if(landed) { v.Landed=true;owner.StrikeLanded(k,now-k.At<.6); }
                }
            gone.Clear();
            foreach(var p in views) if(!p.Value.Seen) gone.Add(p.Key);
            foreach(ushort id in gone) { var v=views[id];foreach(var m in v.Marks) Give(m);GiveLine(v.Line);views.Remove(id); }
            DrawDash(s,now);
            DrawMinions(now);
            DrawAfterglows();
            rocks.SetParticles(rockBuffer,rockCount);
        }

        Mark Part(View v,int index,int kind,Color tint,bool board=false)
        {
            while(v.Marks.Count<=index) v.Marks.Add(Take(kind,tint,board));
            return v.Marks[index];
        }

        void DrawStrike(View v,in KaraxStrike k,in KaraxState s,double now,float dt,Vector3 core,bool landed)
        {
            float warned=k.Warned(now),since=(float)(now-k.At);bool live=now>=k.At;
            float appear=Mathf.Clamp01((float)(now-k.Born)/.18f);
            switch(k.Kind)
            {
                case KaraxAct.Wave:
                {
                    Vector3 side=Vector3.Cross(Vector3.up,k.To);
                    float run=(float)(k.Until-k.At)*k.Turn,front=KaraxStrikes.Front(k,now);
                    var way=Part(v,0,1,Gold);var wall=Part(v,1,3,Gold);var foot=Part(v,2,8,Gold);
                    float reach=Mathf.Min(run,Inside(s,k.From,k.To));
                    Strip(way,k.From,k.From+k.To*reach,k.Size*2,.09f);
                    Show(way,Gold,live ? .55f*Mathf.Clamp01(1-since*.35f) : appear*.8f,live ? 1 : warned);
                    bool runs=live && front<reach+1;
                    // Before it runs, the fold rises at his claw.
                    float rise=live ? 1 : Mathf.Clamp01((warned-.55f)/.45f);rise*=rise;
                    Vector3 mid=k.From+k.To*(live ? front : 0);float half=k.Size*(live ? 1 : .35f+.65f*rise);
                    float end=Mathf.Clamp01((reach+1-front)/2.5f);
                    if(rise>.02f && (runs || !live))
                    {
                        Curtain(wall,mid-side*half,mid+side*half,KaraxStrikes.WaveHeight*Mathf.Max(.05f,rise)*(live ? 1 : .7f),k.To*(live ? 1.1f : -.6f));
                        Strip(foot,mid-side*half,mid+side*half,KaraxStrikes.WaveThick*1.6f,.15f);
                        foot.Material.SetVector(SunId,new Vector4(0,0,0,1));
                        Show(wall,Gold,(live ? 1 : .8f)*end);Show(foot,Nova,(live ? 1 : .6f*rise)*end,1,1);
                        if(live) for(v.Debt+=dt*(Few ? 14 : 46);v.Debt>1;v.Debt--)
                        {
                            Vector3 p=Ground(mid+side*Random.Range(-half,half),.2f);
                            if(Random.value<.4f) debris.Emit(new ParticleSystem.EmitParams{position=p,velocity=k.To*k.Turn*.8f+Vector3.up*Random.Range(1.5f,5),startColor=new Color(.42f,.35f,.55f),
                                startSize=Random.Range(.1f,.34f),startLifetime=.8f,rotation3D=Random.insideUnitSphere*180,applyShapeToPosition=false},1);
                            else Emit(sparks,p+Vector3.up*Random.value*2,k.To*k.Turn*.5f+Vector3.up*2,Nova,Random.Range(.06f,.16f),.5f);
                        }
                    }
                    else { wall.Renderer.enabled=foot.Renderer.enabled=false; }
                    break;
                }
                case KaraxAct.Snap:
                case KaraxAct.Comet:
                case KaraxAct.Planet:
                {
                    float radius=k.Kind==KaraxAct.Snap ? KaraxStrikes.SnapRadius : k.Kind==KaraxAct.Comet ? KaraxStrikes.CometRadius : KaraxStrikes.PlanetRadius;
                    bool shared=k.Kind==KaraxAct.Planet && k.B==1;
                    Color tint=shared ? Gold : k.Kind==KaraxAct.Planet ? Color.Lerp(Ember,KaraxArena.PlanetColors[k.A],.25f) : Ember;
                    var mark=Part(v,0,shared ? 11 : 0,tint);
                    Lay(mark,k.To,radius);
                    Show(mark,tint,live ? 0 : appear,warned);
                    if(k.Kind==KaraxAct.Comet) DrawComet(v,k,now,warned,live);
                    else if(k.Kind==KaraxAct.Planet) DrawFall(v,k,s,now,dt,live,shared);
                    if(!landed) break;
                    Leave(0,k.To,radius*1.12f,k.Kind==KaraxAct.Planet ? Nova : tint,.45f,1);
                    Leave(7,k.To,radius*(k.Kind==KaraxAct.Planet ? 1.15f : 1.05f),k.Kind==KaraxAct.Planet ? KaraxArena.PlanetColors[k.A] : Gold,k.Kind==KaraxAct.Planet ? 9 : 5.5f);
                    Color stone=k.Kind==KaraxAct.Planet ? KaraxArena.PlanetColors[k.A] : new Color(.5f,.4f,.62f);
                    Debris(k.To+Vector3.up*.3f,stone,k.Kind==KaraxAct.Planet ? 46 : k.Kind==KaraxAct.Snap ? 16 : 9,k.Kind==KaraxAct.Planet ? 9 : 5,k.Kind==KaraxAct.Planet ? .55f : .28f);
                    Dust(k.To,k.Kind==KaraxAct.Planet ? 40 : 10,radius*.8f);
                    if(k.Kind!=KaraxAct.Snap) Ring(k.To,radius*(k.Kind==KaraxAct.Planet ? 2.2f : 1.5f),tint,.55f);
                    Sparks(k.To+Vector3.up*.4f,tint,k.Kind==KaraxAct.Planet ? 50 : 16);
                    break;
                }
                case KaraxAct.Ring:
                {
                    var band=Part(v,0,2,Gold);var hub=Part(v,1,0,Gold);
                    float front=KaraxStrikes.Front(k,now);
                    // Gathering, the ring turns around him and tightens; then it runs.
                    Lay(hub,k.From,KaraxStrikes.RingStart+2.4f);Show(hub,Gold,live ? 0 : appear*.95f,warned);
                    float outer=live ? front+KaraxStrikes.RingHalf : Mathf.Lerp(7.5f,KaraxStrikes.RingStart+1.2f,warned*warned);
                    float inner=live ? front-KaraxStrikes.RingHalf-.5f : outer-1.3f;
                    if(front>k.Size) { band.Renderer.enabled=false;break; }
                    float end=live ? Mathf.Clamp01((k.Size-front)/3) : appear*(.35f+.6f*warned);
                    Band(band,k.From,Mathf.Max(.1f,inner),outer);Show(band,Gold,end,1,live ? 1 : 0);
                    int n=Few ? 14 : 34;
                    for(int i=0;i<n;i++)
                    {
                        float a=i*Mathf.PI*2/n+(float)(now%1000)*(live ? .5f : 1.5f+warned*2)+k.Id,r=Mathf.Lerp(inner,outer,.35f+.5f*Mathf.Repeat(i*.618f,1));
                        Vector3 p=k.From+new Vector3(Mathf.Cos(a),0,Mathf.Sin(a))*r;
                        if((p-s.Center).magnitude>s.Radius+3) continue;
                        Rock(Ground(p,.18f+.2f*Mathf.Repeat(i*.37f,1)),(.2f+.3f*Mathf.Repeat(i*.71f,1))*end,Color.Lerp(new Color(.95f,.78f,.52f),new Color(.55f,.42f,.36f),Mathf.Repeat(i*.43f,1)),i);
                    }
                    if(landed) { Leave(0,k.From,KaraxStrikes.RingStart+2.4f,Nova,.4f);Dust(k.From,24,3); }
                    break;
                }
                case KaraxAct.Well:
                {
                    var floor=Part(v,0,4,Amethyst);var hole=Part(v,1,6,Gold,true);
                    Lay(floor,k.To,KaraxStrikes.WellReach,.08f);
                    float mouth=KaraxStrikes.WellMouth/KaraxStrikes.WellReach;floor.Material.SetFloat(LengthId,mouth);
                    float fadeOut=live ? Mathf.Clamp01(1-since/.5f) : appear;
                    Show(floor,Gold,fadeOut*.95f,warned,live ? Mathf.Clamp01(since/.5f) : 0);
                    // It hangs over the mouth, swells, and closes on itself.
                    float size=live ? 5.2f*Mathf.Max(0,1-since/.22f) : Mathf.Lerp(.4f,4.6f,Mathf.Sqrt(warned))*(1+.03f*Mathf.Sin(Time.time*17)*warned);
                    Board(hole,k.To+Vector3.up*(3.1f+.2f*Mathf.Sin(Time.time*1.7f)),size,Gold,1);
                    if(!live) for(v.Debt+=dt*(Few ? 20 : 70)*(.4f+warned);v.Debt>1;v.Debt--)
                    {
                        float a=Random.value*Mathf.PI*2,r=Random.Range(KaraxStrikes.WellMouth,KaraxStrikes.WellReach*.85f);
                        Vector3 o=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));Vector3 p=Ground(k.To+o*r,.2f);
                        float life=.75f;Vector3 to=k.To+Vector3.up*2.8f-p;
                        Emit(sparks,p,to/life*.9f+Vector3.Cross(Vector3.up,o)*5,Color.Lerp(Nova,Amethyst,Random.value),Random.Range(.08f,.22f),life);
                    }
                    if(landed)
                    {
                        Leave(0,k.To,KaraxStrikes.WellMouth*1.1f,Amethyst,.5f);Leave(7,k.To,KaraxStrikes.WellMouth*1.1f,Amethyst,8);
                        Ring(k.To,KaraxStrikes.WellMouth*2.4f,Amethyst,.7f);Debris(k.To+Vector3.up*2,new Color(.5f,.35f,.8f),40,9,.4f);Sparks(k.To+Vector3.up*2.6f,Nova,60);Dust(k.To,30,4);
                    }
                    break;
                }
                case KaraxAct.Eclipse:
                {
                    var flood=Part(v,0,5,Nova);var sun=Part(v,1,9,Nova,true);
                    Lay(flood,s.Center,s.Radius+3,.1f);
                    for(int i=0;i<8;i++) { Vector3 q=KaraxArena.Projection(s,i,now);umbra[i]=new Vector4(q.x,0,q.z,(k.A&1<<i)!=0 ? 1 : 0); }
                    flood.Material.SetVectorArray(UmbraId,umbra);flood.Material.SetVector(SunId,k.From);
                    flood.Material.SetVector(ShadeId,new Vector4(KaraxStrikes.ShadeHalf,KaraxStrikes.ShadeNear,0,0));flood.Material.SetFloat(LengthId,s.Radius*2+3);
                    float gone=live ? Mathf.Clamp01(1-since/.6f) : appear;
                    Show(flood,Gold,gone,warned,live ? gone*gone : 0);
                    float burst=live ? Mathf.Lerp(10,4,Mathf.Clamp01(since/.5f)) : Mathf.Lerp(2.5f,7.5f,warned*warned);
                    Board(sun,Closer(core+Vector3.up*1.2f,3.5f),burst,Gold,gone*(.4f+.35f*warned),live ? gone*.3f : 0);
                    if(landed) { Sparks(core,Nova,60);Ring(k.From,s.Radius*1.7f,Nova,.6f); }
                    break;
                }
                case KaraxAct.Hand:
                {
                    float length=s.Radius+1,gone=now>k.Until ? 0 : Mathf.Clamp01((float)(k.Until-now)/.5f);
                    var hub=Part(v,0,0,Gold);Lay(hub,k.From,1.5f);Show(hub,Gold,appear*gone*.9f,live ? 1 : warned);
                    for(int a=0;a<k.A;a++)
                    {
                        float yaw=KaraxStrikes.HandYaw(k,a,now),turn=Mathf.Sign(k.Size);
                        var line=Part(v,1+a*2,8,Gold);var fan=Part(v,2+a*2,10,Gold);
                        Vector3 d=KaraxStrikes.Ahead(yaw);
                        Strip(line,k.From+d*.5f,k.From+d*length,live ? 1.5f : .9f,.17f);
                        line.Material.SetVector(SunId,new Vector4(0,0,0,live ? .75f : .45f));
                        Show(line,live ? Nova : Gold,(live ? 1 : appear*(.5f+.5f*warned))*gone,1,live ? 1 : 0);
                        // Where it goes while it is only shown; the light it drags when it turns.
                        Fan(fan,k.From,yaw,live ? -turn*34*Mathf.Clamp01(since) : turn*(8+26*warned),length);
                        Show(fan,live ? Gold : Ember,(live ? .85f : .8f*appear)*gone);
                        if(live && gone>.5f && Random.value<dt*(Few ? 8 : 30)) { Vector3 p=Ground(k.From+d*Random.Range(1,length),.3f);Emit(sparks,p,Vector3.up*Random.Range(1,3)-Vector3.Cross(Vector3.up,d)*turn*3,Nova,Random.Range(.08f,.2f),.6f); }
                    }
                    break;
                }
                case KaraxAct.Devour:
                {
                    // Light runs from the planet to his mouth; its projection calls for somebody to stand in.
                    Vector3 at=KaraxArena.Projection(s,k.A,now);
                    var call=Part(v,0,11,Ice);Color c=Color.Lerp(Ice,Ember,Mathf.Clamp01(warned*1.3f-.5f));
                    Lay(call,at,KaraxArena.ProjectionRadius+.35f,.14f);Show(call,c,live ? 0 : appear*(.8f+.2f*Mathf.Sin(Time.time*(5+warned*9))),k.Size);
                    if(!v.Line) v.Line=TakeLine();
                    Vector3 from=KaraxArena.Planet(s,k.A,now),mouth=core+(from-core).normalized*2.2f;
                    const int n=16;v.Line.positionCount=n;
                    Vector3 sag=Vector3.up*3.2f+Vector3.Cross(Vector3.up,(mouth-from).normalized)*Mathf.Sin(Time.time*1.8f+k.A)*1.4f;
                    for(int i=0;i<n;i++) { float t=i/(float)(n-1);v.Line.SetPosition(i,Vector3.Lerp(from,mouth,t)+sag*Mathf.Sin(t*Mathf.PI)); }
                    var pc=Color.Lerp(KaraxArena.PlanetColors[k.A],Nova,.3f);pc.a=(live ? 0 : appear)*fade*(1-.6f*k.Size);
                    v.Line.startColor=v.Line.endColor=pc;v.Line.startWidth=v.Line.endWidth=.9f;v.Line.widthMultiplier=.5f+.5f*warned;
                    if(!live && Random.value<dt*40) Emit(sparks,Vector3.Lerp(from,mouth,Random.value)+sag*.6f,(mouth-from)*.8f,pc,.16f,.5f);
                    if(landed) GiveLineNow(v);
                    break;
                }
                case KaraxAct.Beam:
                {
                    var beam=Part(v,0,8,Ember);float gone=Mathf.Clamp01((float)(k.Until-now)/.2f);
                    Strip(beam,KaraxArena.Projection(s,k.A,now),KaraxArena.Projection(s,k.B,now),live ? 1.5f : .8f,.16f);
                    beam.Material.SetVector(SunId,new Vector4(0,0,0,.75f));
                    Show(beam,live ? Amethyst : Ember,live ? gone : appear*(.55f+.3f*Mathf.Sin(Time.time*22)),1,live ? 1 : 0);
                    break;
                }
            }
        }
        void GiveLineNow(View v) { GiveLine(v.Line);v.Line=null; }
        // Moved toward the camera, so a board is not cut by what it belongs to.
        static Vector3 Closer(Vector3 at,float by) { var cam=Camera.main;return cam ? at+(cam.transform.position-at).normalized*by : at; }
        // How far a line runs before the edge of the floor.
        static float Inside(in KaraxState s,Vector3 from,Vector3 dir)
        {
            Vector3 o=from-s.Center;o.y=0;float along=Vector3.Dot(o,dir);
            return Mathf.Max(4,-along+Mathf.Sqrt(Mathf.Max(0,along*along+(s.Radius+1)*(s.Radius+1)-o.sqrMagnitude)));
        }

        void DrawComet(View v,in KaraxStrike k,double now,float warned,bool live)
        {
            const float fall=.62f;
            float u=1-(float)(k.At-now)/fall;
            var glow=Part(v,1,9,Gold,true);
            if(u<=0 || live) { glow.Renderer.enabled=false;if(live) GiveLineNow(v);return; }
            Vector3 way=(Quaternion.Euler(0,k.Id*47,0)*Vector3.forward*.45f+Vector3.up).normalized;
            Vector3 head=k.To+way*(26*(1-u*u)+.4f);
            Rock(head,1.5f,new Color(1,.72f,.4f),k.Id);
            Board(glow,Closer(head,.8f),1.9f+.3f*Mathf.Sin(Time.time*40),Gold,1,.3f);
            if(!v.Line) v.Line=TakeLine();
            v.Line.positionCount=2;v.Line.SetPosition(0,head);v.Line.SetPosition(1,head+way*(3+8*u));
            v.Line.startWidth=1.25f;v.Line.endWidth=.05f;v.Line.widthMultiplier=1;
            var c=Gold;c.a=fade;v.Line.startColor=c;c=Amethyst;c.a=0;v.Line.endColor=c;
            if(Random.value<.5f) Emit(sparks,head,way*3+Random.insideUnitSphere*2,Nova,.16f,.5f);
        }

        void DrawFall(View v,in KaraxStrike k,in KaraxState s,double now,float dt,bool live,bool shared)
        {
            int i=k.A;float left=(float)(k.At-now);
            if(live)
            {
                // Broken; it gathers again on its orbit.
                if(backAt[i]<Time.time) backAt[i]=Time.time+1.2f;
                tornSize[i]=0;GiveLineNow(v);return;
            }
            float total=(float)(k.At-k.Born),u=1-left/total;
            Vector3 orbit=KaraxArena.Planet(s,i,now),above=k.To+Vector3.up*11;
            // Torn from its orbit, held over the place, thrown down.
            float carry=Mathf.SmoothStep(0,1,u/.55f),drop=Mathf.Clamp01(1-left/.5f);drop*=drop;
            float grow=Mathf.Lerp(1,Mathf.Max(1,2.2f/KaraxArena.PlanetSizes[i]),carry);
            Vector3 p=Vector3.Lerp(orbit,above,carry)+Vector3.up*Mathf.Sin(carry*Mathf.PI)*2.5f;
            p=Vector3.Lerp(p,k.To+Vector3.up*.8f,drop);
            if(left>.5f) p+=Random.insideUnitSphere*.08f*u;
            tornAt[i]=p;tornSize[i]=-grow;   // negative: drawn at tornAt
            if(!v.Line) v.Line=TakeLine();
            v.Line.positionCount=2;v.Line.SetPosition(0,p);v.Line.SetPosition(1,k.To+Vector3.up*.2f);
            v.Line.startWidth=.12f;v.Line.endWidth=.3f;v.Line.widthMultiplier=1;
            var c=shared ? Gold : Ember;c.a=.25f+.5f*carry;v.Line.startColor=v.Line.endColor=c*new Color(1,1,1,fade);
            if(Random.value<dt*(Few ? 20 : 60)) Emit(sparks,p+Random.onUnitSphere*KaraxArena.PlanetSizes[i]*grow,(drop>0 ? Vector3.up*6 : Vector3.down)+Random.insideUnitSphere,Color.Lerp(KaraxArena.PlanetColors[i],Nova,.4f),Random.Range(.1f,.25f),.6f);
        }
        // Where a planet is drawn and how big, with the strikes taken in.
        void Torn(int i,ref Vector3 at,out float size)
        {
            size=1;
            if(tornSize[i]<0) { at=tornAt[i];size=-tornSize[i];tornSize[i]=1;return; }
            float back=backAt[i]-Time.time;
            if(back>0) size=Mathf.SmoothStep(1,0,Mathf.Clamp01(back/.9f));
            tornSize[i]=1;
        }

        // Where a minion is about to strike.
        readonly Dictionary<ulong,View> minions=new Dictionary<ulong,View>();readonly List<ulong> left=new List<ulong>();
        void DrawMinions(double now)
        {
            foreach(var v in minions.Values) v.Seen=false;
            foreach(var e in AstralEnemy.Live)
            {
                if(!e || !e.IsSpawned || e.Health.Value<=0 || !e.IsKaraxSummon) continue;
                var st=e.Attack.Value;var kind=e.Spec.Archetype;
                bool runs=st.Phase==EnemyAttackPhase.Executing && kind==EnemyArchetype.KaraxShield;
                if(st.Phase!=EnemyAttackPhase.Windup && !runs) continue;
                if(!minions.TryGetValue(e.NetworkObjectId,out var v)) minions[e.NetworkObjectId]=v=new View();
                v.Seen=true;
                float length=kind==EnemyArchetype.KaraxHound ? st.Variant==1 ? .42f : .5f : kind==EnemyArchetype.KaraxShield ? st.Variant==1 ? 1 : .85f :
                    kind==EnemyArchetype.KaraxCrystal ? AstralEnemy.CrystalWarn : st.Variant==1 ? 1.1f : .6f;
                float k=runs ? 1 : 1-Mathf.Clamp01((float)(st.At-now)/length),show=runs ? 1 : Mathf.Clamp01(k*6);Vector3 at=e.transform.position;
                if(kind==EnemyArchetype.KaraxHound || kind==EnemyArchetype.KaraxShield && st.Variant==1)
                {
                    var m=Part(v,0,1,Ember);Strip(m,st.Origin,st.Point+(st.Point-st.Origin).normalized*.9f,kind==EnemyArchetype.KaraxHound ? 2.1f : AstralEnemy.RushHalf*2);Show(m,Ember,show*.9f,k);
                }
                else if(kind==EnemyArchetype.KaraxShield)
                {
                    var m=Part(v,0,1,Ember);Fan(m,at,e.transform.eulerAngles.y-57.5f,115,3.9f);m.Material.SetFloat(LengthId,3.9f);Show(m,Ember,show*.9f,k);
                }
                else if(kind==EnemyArchetype.KaraxCrystal)
                {
                    var m=Part(v,0,0,Amethyst);Lay(m,at,AstralEnemy.CrystalBurst);Show(m,Amethyst,show,k);v.Landed=now>st.At-.15;m.A=at;
                }
                else if(st.Variant==1) { var m=Part(v,0,0,Amethyst);Lay(m,st.Point,1.3f);Show(m,Amethyst,show*.8f,k); }
                else
                {
                    var boss=AstralEnemy.KaraxBoss;int fan=boss && boss.Karax.Value.Phase>=3 ? 1 : 0;
                    for(int i=-fan;i<=fan;i++)
                    {
                        Vector3 d=st.Point-at;d.y=0;d=Quaternion.AngleAxis(i*15,Vector3.up)*d.normalized;
                        var m=Part(v,i+fan,1,Amethyst);Strip(m,at+d*.8f,at+d*13,.75f);Show(m,Amethyst,show*.75f,k);
                    }
                }
            }
            left.Clear();
            foreach(var p in minions) if(!p.Value.Seen) left.Add(p.Key);
            foreach(ulong id in left)
            {
                var v=minions[id];
                if(v.Landed && v.Marks.Count>0) { Vector3 at=v.Marks[0].A;Leave(0,at,AstralEnemy.CrystalBurst,Amethyst,.45f);Leave(7,at,AstralEnemy.CrystalBurst*.9f,Amethyst,5);Debris(at+Vector3.up,new Color(.6f,.35f,.95f),26,7,.3f); }
                foreach(var m in v.Marks) Give(m);
                minions.Remove(id);
            }
        }

        void DrawDash(in KaraxState s,double now)
        {
            dashStrip??=Take(1,Ember);
            bool swing=s.Mode==KaraxMode.Swing,dash=s.Mode==KaraxMode.Dash && now<s.DashAt+KaraxArena.DashTime;
            if(!swing && !dash) { dashStrip.Renderer.enabled=false;return; }
            Vector3 d=s.DashTo-s.DashFrom;d.y=0;Vector3 dir=d.sqrMagnitude>.01f ? d.normalized : Vector3.forward;
            Strip(dashStrip,s.DashFrom,s.DashTo+dir*KaraxArena.ShellRadius,KaraxArena.DashHalfWidth*2);
            float k=swing ? Mathf.Clamp01((float)(now-s.ModeAt)/KaraxArena.SwingLength(s)) : 1;
            Show(dashStrip,Ember,swing ? Mathf.Clamp01((float)(now-s.ModeAt)/.15f) : 1,k,dash ? 1 : 0);
            if(dash && dashSeen!=s.DashAt)
            {
                dashSeen=s.DashAt;
                // What he burns into the floor.
                float length=d.magnitude;
                for(float x=1.5f;x<length;x+=3.2f) Leave(7,s.DashFrom+dir*x,2.3f,Ember,5+x*.1f,.9f);
            }
            if(dash)
            {
                Vector3 at=KaraxArena.DashPoint(s,KaraxArena.DashProgress(s,now)),side=Vector3.Cross(Vector3.up,dir);
                for(int i=0;i<(Few ? 1 : 4);i++)
                {
                    float w=Random.value<.5f ? -1 : 1;Vector3 p=Ground(at+side*w*Random.Range(1.5f,3)-dir*Random.Range(0,2),.3f);
                    Emit(sparks,p+Vector3.up*Random.value*2,-dir*6+side*w*3+Vector3.up*2,Color.Lerp(Ember,Nova,Random.value),Random.Range(.12f,.3f),.6f);
                }
                Debris(at-dir*1.5f,new Color(.45f,.36f,.55f),2,5,.3f);
            }
        }

        // His core flares over the whole floor: a new phase, the last planet lit.
        internal void Flare(Vector3 core,float radius)
        {
            Vector3 at=Ground(core);
            Leave(0,at,9,Nova,.7f);Ring(at,radius*1.5f,Gold,1.1f);Ring(at,radius,Amethyst,.8f);Ring(at,radius*.5f,Nova,.6f);
            Sparks(core,Nova,70);
        }

        // His death: what is loose winds into the hole; a planet falls into it (k 0..1).
        internal void Devoured(Vector3 hole,float t,float pull)
        {
            rockCount=0;
            int n=Few ? 24 : 90;
            for(int i=0;i<n && pull>0;i++)
            {
                float k=Mathf.Repeat(i*.618f+t*(.16f+.2f*pull),1),r=Mathf.Lerp(15,1.2f,k*k),a=i*2.4f+t*1.5f+9*k*k;
                Vector3 p=hole+new Vector3(Mathf.Cos(a)*r,0,Mathf.Sin(a)*r);p.y=Mathf.Lerp(Ground(p).y+.3f,hole.y,Mathf.Clamp01(k*1.5f));
                Rock(p,(.2f+.45f*Mathf.Repeat(i*.37f,1))*pull*Mathf.Clamp01(k*6)*(1-.6f*k),Color.Lerp(new Color(.55f,.46f,.66f),new Color(1,.72f,.4f),k),i);
            }
            rocks.SetParticles(rockBuffer,rockCount);
            DrawAfterglows();DrawRipples();
        }
        internal void Burnt(Vector3 at) { Leave(7,at,10,Gold,2.8f);Leave(0,at,8,Nova,.8f);Ring(at,20,Gold,1.2f);Ring(at,13,Amethyst,.9f); }
        internal void PlanetFalls(int i,Vector3 hole,float k)
        {
            var p=planets[i];
            if(p==null || !p.Body) return;
            p.Column.enabled=false;
            if(k<=0) { p.Start=p.Body.position;return; }
            Vector3 o=p.Start-hole;float turn=k*k*200;
            p.Body.position=hole+Quaternion.AngleAxis(turn,Vector3.up)*o*(1-k*k);
            p.Body.localScale=Vector3.one*KaraxArena.PlanetSizes[i]*2*Mathf.Clamp01((1-k)*2.2f);
            if(k<1 && Random.value<.5f) Emit(sparks,p.Body.position,(hole-p.Body.position).normalized*4+Random.insideUnitSphere,Color.Lerp(KaraxArena.PlanetColors[i],Color.white,.3f),.22f,.6f);
        }

        void ClearStrikes()
        {
            foreach(var v in views.Values) { foreach(var m in v.Marks) Give(m);GiveLine(v.Line); }
            views.Clear();
            foreach(var v in minions.Values) foreach(var m in v.Marks) Give(m);
            minions.Clear();
            if(dashStrip!=null) dashStrip.Renderer.enabled=false;
            rocks.SetParticles(rockBuffer,0);
        }
        void DestroyStrikes()
        {
            foreach(var m in all) { Object.Destroy(m.Material);if(m.Mesh) Object.Destroy(m.Mesh); }
            foreach(var l in lines) if(l) Object.Destroy(l.sharedMaterial);
            Object.Destroy(rockMaterial);
        }
    }
}
