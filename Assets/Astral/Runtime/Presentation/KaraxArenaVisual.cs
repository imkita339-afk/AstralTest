using System.Collections.Generic;
using Astral.Core;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Astral
{
    // Karax's arena on every client, drawn from the replicated state: the eight planets over the floor and their
    // projections with runes, the melody (flashes and notes), lit planets' light columns, the claw's wall of force,
    // the dash strip, the last phase's beams, particles on the floor and in the heroes' orbits, activators, and the
    // transient rings of errors and pulses. Presentation only.
    public sealed class KaraxArenaVisual
    {
        static Shader groundShader,energyShader,planetShader;
        static Mesh quad;
        static readonly int TintId=Shader.PropertyToID("_Tint"),RuneColorId=Shader.PropertyToID("_RuneColor"),RuneId=Shader.PropertyToID("_Rune"),
            GlowId=Shader.PropertyToID("_Glow"),FlashId=Shader.PropertyToID("_Flash"),LitId=Shader.PropertyToID("_Lit"),SpinId=Shader.PropertyToID("_Spin"),
            FillId=Shader.PropertyToID("_Fill"),SunId=Shader.PropertyToID("_Sun"),AlphaId=Shader.PropertyToID("_Alpha");

        sealed class PlanetView
        {
            public Transform Body,Ring;public Material Material,RingMaterial;
            public Transform Projection;public Material ProjectionMaterial;
            public LineRenderer Column;public Material ColumnMaterial;
            public double NoteAt=-1;public float LitFlash,Pulse,Wrong;
        }
        sealed class Ripple { public LineRenderer Line;public Vector3 At;public float Born,Radius,Life;public Color Color; }

        readonly KaraxVisual owner;
        readonly GameObject root;
        readonly PlanetView[] planets=new PlanetView[8];
        readonly LineRenderer[] orbits=new LineRenderer[2];
        readonly Material orbitMaterial;
        readonly MeshRenderer wall,wallFloor,strip;readonly Mesh wallMesh,wallFloorMesh,stripMesh;readonly Material wallMaterial,wallFloorMaterial,stripMaterial;
        readonly MeshRenderer[] beams=new MeshRenderer[3];readonly Mesh[] beamMeshes=new Mesh[3];readonly Material[] beamMaterials=new Material[3];
        readonly ParticleSystem motes,sparks,dust;
        ParticleSystem.Particle[] buffer=new ParticleSystem.Particle[256];
        readonly List<Transform> glyphs=new List<Transform>();readonly List<Material> glyphMaterials=new List<Material>();
        readonly List<Ripple> ripples=new List<Ripple>();
        readonly Material rippleMaterial;
        float fade=1,wallLength;

        public KaraxArenaVisual(KaraxVisual owner)
        {
            this.owner=owner;
            LoadShaders();
            root=new GameObject("Karax arena");
            if(SectorWorld.Instance && SectorWorld.Instance.EffectsRoot) root.transform.SetParent(SectorWorld.Instance.EffectsRoot,false);
            for(int i=0;i<8;i++) planets[i]=MakePlanet(i);
            orbitMaterial=EnergyMaterial(new Color(.55f,.6f,1f,.35f),.5f,.6f,false);
            for(int i=0;i<2;i++)
            {
                var l=new GameObject("Karax orbit "+i).AddComponent<LineRenderer>();l.transform.SetParent(root.transform,false);
                l.useWorldSpace=true;l.loop=true;l.sharedMaterial=orbitMaterial;l.widthMultiplier=.12f;l.positionCount=0;
                l.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;l.receiveShadows=false;
                orbits[i]=l;
            }
            wall=Ribbon("Karax claw wall",out wallMesh,wallMaterial=EnergyMaterial(new Color(.78f,.55f,1f,.9f),1.4f,2.5f,true));
            wallFloor=Ribbon("Karax claw wall floor",out wallFloorMesh,wallFloorMaterial=EnergyMaterial(new Color(.85f,.6f,1f,.8f),1.2f,2,false));
            strip=Ribbon("Karax dash strip",out stripMesh,stripMaterial=EnergyMaterial(new Color(1f,.45f,.35f,.75f),1.1f,1.5f,false));
            for(int i=0;i<3;i++) beams[i]=Ribbon("Karax beam "+i,out beamMeshes[i],beamMaterials[i]=EnergyMaterial(new Color(1f,.5f,.8f,.9f),1.6f,4,false));
            motes=Particles("Karax particles",512);
            sparks=Particles("Karax sparks",600,true);
            dust=Particles("Karax dust",400,true,.25f);
            rippleMaterial=EnergyMaterial(Color.white,1.6f,3,false);
        }

        // ------------------------------------------------------------------ shared helpers
        static void LoadShaders()
        {
            if(!groundShader) groundShader=Resources.Load<Shader>("Karax/KaraxGround");
            if(!energyShader) energyShader=Resources.Load<Shader>("Karax/KaraxEnergy");
            if(!planetShader) planetShader=Resources.Load<Shader>("Karax/KaraxPlanet");
        }
        internal static Material GroundMaterial(Color tint,Color rune,int runeKind,float glow)
        {
            LoadShaders();
            var m=new Material(groundShader ? groundShader : Shader.Find("Sprites/Default"));
            m.SetColor(TintId,tint);m.SetColor(RuneColorId,rune);m.SetFloat(RuneId,runeKind);m.SetFloat(GlowId,glow);
            return m;
        }
        internal static Material EnergyMaterial(Color tint,float glow,float speed,bool vertical)
        {
            LoadShaders();
            var m=new Material(energyShader ? energyShader : Shader.Find("Sprites/Default"));
            m.SetColor(TintId,tint);m.SetFloat(GlowId,glow);m.SetFloat("_Speed",speed);m.SetFloat("_Vertical",vertical ? 1 : 0);
            return m;
        }
        internal static GameObject Quad(string name,Transform parent,Material material)
        {
            if(!quad)
            {
                quad=new Mesh{name="Karax quad"};
                quad.vertices=new[]{new Vector3(-1,-1,0),new Vector3(1,-1,0),new Vector3(1,1,0),new Vector3(-1,1,0)};
                quad.uv=new[]{new Vector2(-1,-1),new Vector2(1,-1),new Vector2(1,1),new Vector2(-1,1)};
                quad.triangles=new[]{0,2,1,0,3,2};quad.RecalculateBounds();
                quad.bounds=new Bounds(Vector3.zero,Vector3.one*4);
            }
            var go=new GameObject(name){layer=2};go.transform.SetParent(parent,false);
            go.AddComponent<MeshFilter>().sharedMesh=quad;
            var r=go.AddComponent<MeshRenderer>();r.sharedMaterial=material;
            r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;r.receiveShadows=false;
            return go;
        }
        MeshRenderer Ribbon(string name,out Mesh mesh,Material material)
        {
            var go=new GameObject(name){layer=2};go.transform.SetParent(root.transform,false);
            mesh=new Mesh{name=name};mesh.MarkDynamic();
            go.AddComponent<MeshFilter>().sharedMesh=mesh;
            var r=go.AddComponent<MeshRenderer>();r.sharedMaterial=material;r.enabled=false;
            r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;r.receiveShadows=false;
            return r;
        }
        ParticleSystem Particles(string name,int max,bool physics=false,float gravity=0)
        {
            var go=new GameObject(name);go.transform.SetParent(root.transform,false);
            var ps=go.AddComponent<ParticleSystem>();ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=ps.main;main.loop=true;main.playOnAwake=false;main.simulationSpace=ParticleSystemSimulationSpace.World;
            main.maxParticles=max;main.startSpeed=0;main.gravityModifier=gravity;main.startLifetime=1;
            var emission=ps.emission;emission.rateOverTime=0;
            var shape=ps.shape;shape.enabled=false;
            if(physics)
            {
                var col=ps.colorOverLifetime;col.enabled=true;
                var g=new Gradient();g.SetKeys(new[]{new GradientColorKey(Color.white,0),new GradientColorKey(Color.white,1)},new[]{new GradientAlphaKey(1,0),new GradientAlphaKey(.8f,.4f),new GradientAlphaKey(0,1)});
                col.color=g;
                var size=ps.sizeOverLifetime;size.enabled=true;size.size=new ParticleSystem.MinMaxCurve(1,AnimationCurve.Linear(0,1,1,.2f));
            }
            var r=go.GetComponent<ParticleSystemRenderer>();r.sharedMaterial=CosmicVisuals.Particles;
            r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;r.receiveShadows=false;r.maxParticleSize=2;
            ps.Play();
            return ps;
        }
        static Vector3 Ground(Vector3 p,float lift=0) => SectorWorld.Instance ? SectorWorld.Instance.SurfacePoint(p,lift) : p+Vector3.up*lift;

        // A flat ribbon on the floor from a to b (draped every metre); uv.x in metres along it.
        static void FloorRibbon(Mesh mesh,Vector3 a,Vector3 b,float width,float lift)
        {
            Vector3 d=b-a;d.y=0;float length=d.magnitude;
            Vector3 dir=length>1e-3f ? d/length : Vector3.forward,side=Vector3.Cross(Vector3.up,dir)*(width*.5f);
            int n=Mathf.Clamp(Mathf.CeilToInt(length)+1,2,64);
            var v=new Vector3[n*2];var uv=new Vector2[n*2];var tri=new int[(n-1)*6];
            for(int i=0;i<n;i++)
            {
                float x=length*i/(n-1);Vector3 c=a+dir*x;
                v[i*2]=Ground(c-side,lift);v[i*2+1]=Ground(c+side,lift);
                uv[i*2]=new Vector2(x,0);uv[i*2+1]=new Vector2(x,1);
                if(i<n-1) { int k=i*6,o=i*2;tri[k]=o;tri[k+1]=o+2;tri[k+2]=o+1;tri[k+3]=o+1;tri[k+4]=o+2;tri[k+5]=o+3; }
            }
            mesh.Clear();mesh.vertices=v;mesh.uv=uv;mesh.triangles=tri;mesh.RecalculateBounds();
        }
        // A standing wall: half-length along x, height up; uv.x metres along, uv.y 0..1 up.
        static void WallMesh(Mesh mesh,float half,float height)
        {
            int n=Mathf.Clamp(Mathf.CeilToInt(half*2)+1,2,40);
            var v=new Vector3[n*2];var uv=new Vector2[n*2];var tri=new int[(n-1)*6];
            for(int i=0;i<n;i++)
            {
                float x=Mathf.Lerp(-half,half,i/(float)(n-1));
                v[i*2]=new Vector3(x,0,0);v[i*2+1]=new Vector3(x,height,0);
                uv[i*2]=new Vector2(x+half,0);uv[i*2+1]=new Vector2(x+half,1);
                if(i<n-1) { int k=i*6,o=i*2;tri[k]=o;tri[k+1]=o+1;tri[k+2]=o+2;tri[k+3]=o+1;tri[k+4]=o+3;tri[k+5]=o+2; }
            }
            mesh.Clear();mesh.vertices=v;mesh.uv=uv;mesh.triangles=tri;mesh.RecalculateBounds();
        }

        // ------------------------------------------------------------------ planets
        PlanetView MakePlanet(int i)
        {
            var view=new PlanetView();
            var sphere=GameObject.CreatePrimitive(PrimitiveType.Sphere);sphere.name="Karax planet "+KaraxArena.PlanetNames[i];
            Object.Destroy(sphere.GetComponent<Collider>());
            sphere.layer=2;sphere.transform.SetParent(root.transform,false);
            sphere.transform.localScale=Vector3.one*KaraxArena.PlanetSizes[i]*2;
            view.Body=sphere.transform;
            view.Material=new Material(planetShader ? planetShader : Shader.Find("Standard"));
            view.Material.mainTexture=PlanetTexture(i);
            view.Material.SetColor(TintId,KaraxArena.PlanetColors[i]);
            var r=sphere.GetComponent<Renderer>();r.sharedMaterial=view.Material;r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            if(i==5)
            {
                // Saturn's rings: a flat annulus, uv.x across the ring.
                var go=new GameObject("Saturn rings"){layer=2};go.transform.SetParent(view.Body,false);
                go.transform.localRotation=Quaternion.Euler(18,0,8);
                var mesh=new Mesh{name="Saturn rings"};
                const int n=64;var v=new Vector3[n*2+2];var uv=new Vector2[v.Length];var tri=new int[n*6];
                for(int k=0;k<=n;k++)
                {
                    float a=k/(float)n*Mathf.PI*2;Vector3 d=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                    v[k*2]=d*.75f;v[k*2+1]=d*1.45f;uv[k*2]=new Vector2(0,0);uv[k*2+1]=new Vector2(1,0);
                    if(k<n) { int o=k*6,b=k*2;tri[o]=b;tri[o+1]=b+1;tri[o+2]=b+2;tri[o+3]=b+1;tri[o+4]=b+3;tri[o+5]=b+2; }
                }
                mesh.vertices=v;mesh.uv=uv;mesh.triangles=tri;mesh.RecalculateNormals();mesh.RecalculateBounds();
                go.AddComponent<MeshFilter>().sharedMesh=mesh;
                var rr=go.AddComponent<MeshRenderer>();
                view.RingMaterial=new Material(view.Material);view.RingMaterial.mainTexture=RingTexture();view.RingMaterial.SetFloat("_Mode",1);
                rr.sharedMaterial=view.RingMaterial;rr.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                view.Ring=go.transform;
            }
            view.ProjectionMaterial=GroundMaterial(KaraxArena.PlanetColors[i],Color.white,0,.6f);
            view.Projection=Quad("Karax projection "+i,root.transform,view.ProjectionMaterial).transform;
            view.Projection.localScale=Vector3.one*KaraxArena.ProjectionRadius;
            view.ColumnMaterial=EnergyMaterial(KaraxArena.PlanetColors[i],1.2f,1.5f,false);
            view.Column=new GameObject("Karax light column "+i).AddComponent<LineRenderer>();
            view.Column.transform.SetParent(root.transform,false);view.Column.useWorldSpace=true;view.Column.sharedMaterial=view.ColumnMaterial;
            view.Column.positionCount=2;view.Column.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;view.Column.enabled=false;
            return view;
        }

        static Texture2D PlanetTexture(int i)
        {
            const int w=128,h=64;
            var tex=new Texture2D(w,h,TextureFormat.RGBA32,true){wrapMode=TextureWrapMode.Repeat,name="Karax planet "+i};
            var px=new Color[w*h];
            var rng=new System.Random(311+i*17);
            float ox=(float)rng.NextDouble()*100,oy=(float)rng.NextDouble()*100;
            for(int y=0;y<h;y++)
            for(int x=0;x<w;x++)
            {
                float u=x/(float)w,v=y/(float)h;
                float lat=(v-.5f)*2;
                float n=Mathf.PerlinNoise(ox+u*6,oy+v*3),n2=Mathf.PerlinNoise(ox*2+u*18,oy+v*9);
                Color c;
                switch(i)
                {
                    case 0: c=Color.Lerp(new Color(.42f,.4f,.38f),new Color(.72f,.69f,.66f),n)*(n2>.68f ? .65f : 1);break;          // Mercury: craters
                    case 1: c=Color.Lerp(new Color(.86f,.7f,.42f),new Color(.98f,.9f,.68f),Mathf.PerlinNoise(ox+u*4+Mathf.Sin(v*9)*.5f,oy+v*2));break; // Venus: cloud swirls
                    case 2:
                    {
                        bool land=Mathf.PerlinNoise(ox+u*5,oy+v*4)+n2*.3f>.78f;
                        c=land ? Color.Lerp(new Color(.25f,.5f,.2f),new Color(.6f,.5f,.3f),n2) : Color.Lerp(new Color(.08f,.25f,.6f),new Color(.15f,.4f,.85f),n);
                        if(Mathf.Abs(lat)>.82f || n2>.8f) c=Color.Lerp(c,Color.white,.85f);
                        break;
                    }
                    case 3: c=Color.Lerp(new Color(.62f,.24f,.12f),new Color(.9f,.5f,.3f),n)*(n2>.7f ? .7f : 1);if(Mathf.Abs(lat)>.88f) c=Color.Lerp(c,Color.white,.8f);break;
                    case 4:
                    {
                        float band=Mathf.Sin(lat*18+Mathf.PerlinNoise(ox+u*8,oy+v*2)*2.5f);
                        c=Color.Lerp(new Color(.68f,.48f,.32f),new Color(.95f,.88f,.76f),band*.5f+.5f);
                        Vector2 spot=new Vector2((u-.62f)*2.2f,(lat+.35f)*3.2f);
                        if(spot.magnitude<.45f) c=Color.Lerp(c,new Color(.8f,.32f,.2f),1-spot.magnitude/.45f);
                        break;
                    }
                    case 5: c=Color.Lerp(new Color(.8f,.68f,.45f),new Color(.97f,.9f,.7f),Mathf.Sin(lat*14+n*1.5f)*.5f+.5f);break;
                    case 6: c=Color.Lerp(new Color(.5f,.82f,.86f),new Color(.68f,.93f,.95f),Mathf.Sin(lat*6+n)*.5f+.5f);break;
                    default:
                    {
                        c=Color.Lerp(new Color(.15f,.25f,.75f),new Color(.32f,.48f,.95f),Mathf.Sin(lat*9+n*2)*.5f+.5f);
                        Vector2 spot=new Vector2((u-.3f)*2.5f,(lat-.25f)*4);
                        if(spot.magnitude<.3f) c=Color.Lerp(c,new Color(.07f,.1f,.35f),1-spot.magnitude/.3f);
                        break;
                    }
                }
                c.a=1;px[y*w+x]=c;
            }
            tex.SetPixels(px);tex.Apply(true,true);
            return tex;
        }
        static Texture2D RingTexture()
        {
            const int w=128;
            var tex=new Texture2D(w,2,TextureFormat.RGBA32,false){wrapMode=TextureWrapMode.Clamp,name="Saturn rings"};
            var px=new Color[w*2];
            for(int x=0;x<w;x++)
            {
                float u=x/(float)w;
                float bands=.5f+.5f*Mathf.Sin(u*40)*Mathf.Sin(u*13+1);
                float gap=Mathf.Abs(u-.62f)<.035f ? .1f : 1;
                var c=Color.Lerp(new Color(.75f,.66f,.5f),new Color(.98f,.92f,.78f),bands);c.a=(.45f+.5f*bands)*gap;
                px[x]=px[x+w]=c;
            }
            tex.SetPixels(px);tex.Apply(false,true);
            return tex;
        }

        public Vector3 PlanetPosition(int i) => planets[i]!=null && planets[i].Body ? planets[i].Body.position : root.transform.position;

        // ------------------------------------------------------------------ per frame
        public void Draw(AstralEnemy enemy,in KaraxState s,double now,float dt,AudioSource melody)
        {
            if(!root || s.Phase==0) return;
            var cam=Camera.main;
            Vector3 core=enemy ? enemy.transform.position+Vector3.up*KaraxArena.BodyHeight : s.Center;
            // Orbits on the floor.
            for(int r=0;r<2;r++)
            {
                var l=orbits[r];
                float radius=KaraxArena.OrbitRadius(s,r==0 ? 0 : 4)-.45f*Mathf.Sin((r==0 ? 0 : 4)*1.7f+s.Spin);
                if(l.positionCount!=96)
                {
                    l.positionCount=96;
                    for(int k=0;k<96;k++) { float a=k/96f*Mathf.PI*2;l.SetPosition(k,Ground(s.Center+new Vector3(Mathf.Cos(a),0,Mathf.Sin(a))*radius,.07f)); }
                }
                l.widthMultiplier=.1f*fade;
            }
            bool melodyActive=false;
            for(int i=0;i<8;i++)
            {
                var p=planets[i];
                Vector3 at=KaraxArena.Planet(s,i,now);
                p.Body.position=at;
                p.Body.rotation=Quaternion.Euler(0,(float)(now*(12+i*3))%360,0);
                float flash=KaraxArena.Flash(s,i,now,out _,out double noteAt);
                if(noteAt>0 && now>=noteAt && now-noteAt<.3 && p.NoteAt!=noteAt)
                {
                    p.NoteAt=noteAt;
                    if(melody) melody.PlayOneShot(KaraxAudio.Note(i),.85f);
                    KaraxMusic.Duck=1;
                }
                if(flash>.05f) melodyActive=true;
                bool lit=s.IsLit(i);
                int step=s.Step(i);
                p.LitFlash=Mathf.MoveTowards(p.LitFlash,0,dt*.9f);p.Pulse=Mathf.MoveTowards(p.Pulse,0,dt*.7f);p.Wrong=Mathf.MoveTowards(p.Wrong,0,dt*1.8f);
                float glow=(lit ? .9f : step>=0 ? .15f : 0)+flash*1.6f+p.LitFlash*2+p.Pulse*2.5f;
                p.Material.SetFloat(GlowId,glow);p.Material.SetVector(SunId,s.Center+Vector3.up*40+(core-s.Center)*.3f);p.Material.SetFloat(AlphaId,fade);
                if(p.RingMaterial) { p.RingMaterial.SetFloat(GlowId,glow);p.RingMaterial.SetFloat(AlphaId,fade); }
                // Projection: under the planet, on the floor, with its rune.
                Vector3 floor=KaraxArena.Projection(s,i,now);
                var normal=SectorWorld.Instance ? SectorWorld.Instance.SurfaceNormal(floor) : Vector3.up;
                p.Projection.position=floor+normal*.09f;
                p.Projection.rotation=Quaternion.LookRotation(-normal,Vector3.forward);
                bool showRune=s.Mode==KaraxMode.Gather;
                var rune=s.Rune(i);
                p.ProjectionMaterial.SetFloat(RuneId,showRune ? (int)rune : 0);
                p.ProjectionMaterial.SetColor(RuneColorId,KaraxArena.RuneColors[(int)rune]*new Color(1,1,1,fade));
                var tint=Color.Lerp(KaraxArena.PlanetColors[i],new Color(1,.3f,.25f),p.Wrong);tint.a=fade;
                p.ProjectionMaterial.SetColor(TintId,tint);
                p.ProjectionMaterial.SetFloat(FlashId,flash+p.LitFlash+p.Pulse+p.Wrong);
                p.ProjectionMaterial.SetFloat(LitId,lit ? 1 : 0);
                p.ProjectionMaterial.SetFloat(GlowId,.55f+(lit ? .3f : 0));
                p.ProjectionMaterial.SetFloat(SpinId,(float)(now%1000)*(lit ? .6f : .25f)+i);
                p.Projection.localScale=Vector3.one*KaraxArena.ProjectionRadius*(1+.12f*flash+.2f*p.Pulse);
                // Light column from the planet to its projection: steady when lit, a flash at its note.
                float column=(lit ? .55f : 0)+flash*.9f+p.LitFlash+p.Pulse*1.5f;
                p.Column.enabled=column>.03f && fade>.05f;
                if(p.Column.enabled)
                {
                    p.Column.SetPosition(0,floor+Vector3.up*.1f);p.Column.SetPosition(1,at);
                    p.Column.widthMultiplier=(.35f+.5f*flash+.6f*p.Pulse)*KaraxArena.PlanetSizes[i];
                    var c=KaraxArena.PlanetColors[i];c.a=Mathf.Clamp01(column)*fade;p.ColumnMaterial.SetColor(TintId,c);
                }
            }
            if(melodyActive) KaraxMusic.Duck=Mathf.Max(KaraxMusic.Duck,.7f);
            DrawWall(s,now);
            DrawStrip(s,now);
            DrawBeams(s,now);
            DrawMotes(enemy,now,cam);
            DrawRipples();
        }

        void DrawWall(in KaraxState s,double now)
        {
            bool windup=s.WaveAt>0 && now<s.WaveAt && now>s.WaveAt-KaraxArena.WaveWindup;
            float front=(float)(now-s.WaveAt)*KaraxArena.WaveSpeed;
            bool moving=s.WaveAt>0 && now>=s.WaveAt && front<=s.WaveRange;
            wall.enabled=wallFloor.enabled=(windup || moving) && fade>.05f;
            if(!wall.enabled) return;
            if(Mathf.Abs(wallLength-s.WaveHalf)>.01f)
            {
                wallLength=s.WaveHalf;
                WallMesh(wallMesh,s.WaveHalf,KaraxArena.WaveHeight);
            }
            Vector3 dir=s.WaveDir.sqrMagnitude>.01f ? s.WaveDir : Vector3.forward;
            Vector3 side=Vector3.Cross(Vector3.up,dir);
            float k=windup ? 1-(float)(s.WaveAt-now)/KaraxArena.WaveWindup : 1;
            Vector3 center=s.WaveFrom+dir*Mathf.Max(0,moving ? front : 0);
            wall.transform.position=Ground(center);
            wall.transform.rotation=Quaternion.LookRotation(dir);
            wall.transform.localScale=new Vector3(windup ? Mathf.Lerp(.2f,1,k) : 1,windup ? .25f+.2f*k : 1,1);
            float end=moving ? Mathf.Clamp01((s.WaveRange-front)/3) : 1;
            wallMaterial.SetColor(TintId,new Color(.8f,.55f,1f,(windup ? .55f : .95f)*fade*end));
            FloorRibbon(wallFloorMesh,center-side*s.WaveHalf,center+side*s.WaveHalf,KaraxArena.WaveThickness*(windup ? .6f : 1.3f),.12f);
            wallFloorMaterial.SetColor(TintId,new Color(.85f,.6f,1f,(windup ? .5f+.5f*Mathf.Sin(Time.time*20) : .9f)*fade*end));
        }

        void DrawStrip(in KaraxState s,double now)
        {
            bool swing=s.Mode==KaraxMode.Swing,dash=s.Mode==KaraxMode.Dash && now<s.DashAt+KaraxArena.DashTime;
            strip.enabled=(swing || dash) && fade>.05f;
            if(!strip.enabled) return;
            Vector3 d=s.DashTo-s.DashFrom;d.y=0;float length=d.magnitude;
            Vector3 dir=length>.01f ? d/length : Vector3.forward;
            FloorRibbon(stripMesh,s.DashFrom,s.DashTo+dir*KaraxArena.ShellRadius,KaraxArena.DashHalfWidth*2,.11f);
            float k=swing ? Mathf.Clamp01((float)(now-s.ModeAt)/KaraxArena.SwingLength(s.Phase)) : 1;
            stripMaterial.SetFloat(FillId,(length+KaraxArena.ShellRadius)*k);
            stripMaterial.SetColor(TintId,new Color(1,.42f,.32f,(.55f+.4f*k)*fade));
        }

        void DrawBeams(in KaraxState s,double now)
        {
            for(int i=0;i<3;i++)
            {
                bool on=s.BeamCount>i && now>=s.BeamsFrom && now<=s.BeamsUntil && fade>.05f;
                beams[i].enabled=on;
                if(!on || !KaraxArena.BeamSegment(s,i,now,out var a,out var b)) { beams[i].enabled=false;continue; }
                bool live=now>=s.BeamsAt;
                float width=live ? KaraxArena.BeamWidth : .18f+.1f*Mathf.Sin(Time.time*30);
                FloorRibbon(beamMeshes[i],a,b,width,.14f);
                beamMaterials[i].SetColor(TintId,live ? new Color(1,.5f,.85f,.95f*fade) : new Color(1,.6f,.9f,(.35f+.3f*Mathf.Sin(Time.time*24))*fade));
                beamMaterials[i].SetFloat(GlowId,live ? 2 : 1);
                if(live && Random.value<.4f) Emit(sparks,Vector3.Lerp(a,b,Random.value)+Vector3.up*.2f,Random.insideUnitSphere*2+Vector3.up*2,new Color(1,.6f,.9f),.12f,.4f);
            }
        }

        void DrawMotes(AstralEnemy enemy,double now,Camera cam)
        {
            int count=0;
            float t=Time.time;
            if(enemy && enemy.KaraxMotes!=null)
                foreach(var m in enemy.KaraxMotes)
                {
                    if(m.State==KaraxMote.Held || count>=buffer.Length-4) continue;
                    Vector3 p=KaraxArena.MotePosition(m,now);
                    bool settled=m.State==KaraxMote.Loose && now>=m.At+KaraxArena.MoteFlight;
                    if(settled) p+=Vector3.up*(.45f+.12f*Mathf.Sin(t*3+m.Id));
                    var c=KaraxArena.RuneColors[(int)m.Rune];
                    Put(ref count,p,Color.Lerp(c,Color.white,.4f)*new Color(1,1,1,fade),.32f);
                    Put(ref count,p,new Color(c.r,c.g,c.b,.35f*fade),.95f+.15f*Mathf.Sin(t*5+m.Id));
                }
            // Heroes' particles orbit them; an activator floats over the head with its rune.
            int glyph=0;
            foreach(var hero in RunDirector.Players)
            {
                if(!hero || hero.Health.Value<=0) continue;
                var carry=hero.KaraxHeld;
                if(carry.Empty) continue;
                var c=KaraxArena.RuneColors[(int)carry.Rune];
                Vector3 chest=hero.transform.position+Vector3.up*1.15f;
                int n=carry.Activator ? 5 : carry.Count;
                for(int k=0;k<n && count<buffer.Length-2;k++)
                {
                    float a=t*(carry.Activator ? 4 : 2.2f)+k*Mathf.PI*2/n+hero.NetworkObjectId;
                    float r=carry.Activator ? .45f : .75f;
                    Vector3 p=(carry.Activator ? chest+Vector3.up*1.05f : chest)+new Vector3(Mathf.Cos(a)*r,Mathf.Sin(a*2+k)*.15f,Mathf.Sin(a)*r);
                    Put(ref count,p,Color.Lerp(c,Color.white,.5f)*new Color(1,1,1,fade),.22f);
                }
                if(carry.Activator && cam)
                {
                    var g=Glyph(glyph++);
                    g.gameObject.SetActive(true);
                    g.position=chest+Vector3.up*1.05f;
                    g.rotation=Quaternion.LookRotation(g.position-cam.transform.position);
                    g.localScale=Vector3.one*(.48f+.04f*Mathf.Sin(t*6));
                    var mat=glyphMaterials[glyph-1];
                    mat.SetFloat(RuneId,(int)carry.Rune);mat.SetColor(RuneColorId,c);mat.SetColor(TintId,new Color(c.r,c.g,c.b,.8f*fade));
                    mat.SetFloat(FlashId,.4f+.3f*Mathf.Sin(t*5));mat.SetFloat(SpinId,t);
                }
            }
            for(int i=glyph;i<glyphs.Count;i++) glyphs[i].gameObject.SetActive(false);
            motes.SetParticles(buffer,count);
        }
        void Put(ref int count,Vector3 p,Color c,float size)
        {
            buffer[count++]=new ParticleSystem.Particle{position=p,startColor=c,startSize=size,remainingLifetime=10,startLifetime=10,randomSeed=(uint)count};
        }
        Transform Glyph(int i)
        {
            while(glyphs.Count<=i)
            {
                var m=GroundMaterial(Color.white,Color.white,1,1.2f);m.SetFloat("_Ring",1);
                glyphMaterials.Add(m);
                glyphs.Add(Quad("Karax activator",root.transform,m).transform);
            }
            return glyphs[i];
        }

        // ------------------------------------------------------------------ one-shots
        public void LitFlash(int planet) { if(planet>=0 && planet<8) { planets[planet].LitFlash=1.4f;Ring(planets[planet].Projection.position,KaraxArena.ProjectionRadius*2.4f,KaraxArena.PlanetColors[planet],.8f); } }
        public void PulseFlash(int planet)
        {
            if(planet<0 || planet>=8) return;
            planets[planet].Pulse=1.5f;
            Ring(planets[planet].Projection.position,6,Color.Lerp(KaraxArena.PlanetColors[planet],Color.white,.5f),.9f);
            Sparks(planets[planet].Body.position,KaraxArena.PlanetColors[planet],40);
        }
        public void Wrong(int planet)
        {
            if(planet<0 || planet>=8) return;
            planets[planet].Wrong=1;
            Ring(planets[planet].Projection.position,KaraxArena.WrongWaveRadius,new Color(1,.35f,.3f),.5f);
        }
        void Ring(Vector3 at,float radius,Color color,float life)
        {
            var l=new GameObject("Karax ripple").AddComponent<LineRenderer>();
            l.transform.SetParent(root.transform,false);l.useWorldSpace=true;l.loop=true;l.sharedMaterial=rippleMaterial;l.positionCount=48;
            l.startColor=l.endColor=color;l.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            ripples.Add(new Ripple{Line=l,At=at,Born=Time.time,Radius=radius,Life=life,Color=color});
        }
        void DrawRipples()
        {
            for(int i=ripples.Count-1;i>=0;i--)
            {
                var r=ripples[i];float k=(Time.time-r.Born)/r.Life;
                if(k>=1 || !r.Line) { if(r.Line) Object.Destroy(r.Line.gameObject);ripples.RemoveAt(i);continue; }
                float radius=r.Radius*(1-(1-k)*(1-k));
                for(int p=0;p<48;p++) { float a=p/48f*Mathf.PI*2;r.Line.SetPosition(p,Ground(r.At+new Vector3(Mathf.Cos(a),0,Mathf.Sin(a))*radius,.15f)); }
                var c=r.Color;c.a=(1-k)*fade;r.Line.startColor=r.Line.endColor=c;r.Line.widthMultiplier=.35f*(1-k)+.05f;
            }
        }
        public void Sparks(Vector3 at,Color color,int count)
        {
            if(!sparks || AstralSession.Instance && AstralSession.Instance.ReducedEffects && count>6) count=6;
            for(int i=0;i<count;i++) Emit(sparks,at,Random.insideUnitSphere*3.2f+Vector3.up*1.5f,Color.Lerp(color,Color.white,Random.value*.5f),Random.Range(.08f,.2f),Random.Range(.35f,.8f));
        }
        public void Dust(Vector3 at,int count,float spread)
        {
            if(!dust) return;
            for(int i=0;i<count;i++)
            {
                Vector3 d=Random.insideUnitSphere;d.y=Mathf.Abs(d.y)*.5f;
                Emit(dust,at+d*spread*.3f,d*spread*1.3f+Vector3.up*.8f,new Color(.55f,.5f,.6f,.5f),Random.Range(.4f,1.1f),Random.Range(.6f,1.3f));
            }
        }
        static void Emit(ParticleSystem ps,Vector3 at,Vector3 velocity,Color color,float size,float life)
        {
            ps.Emit(new ParticleSystem.EmitParams{position=at,velocity=velocity,startColor=color,startSize=size,startLifetime=life,applyShapeToPosition=false},1);
        }

        public void Fade(float value) { fade=Mathf.Clamp01(value); }

        // His death: nobody carries anything any more and the floor marks stop.
        public void Freeze()
        {
            foreach(var g in glyphs) if(g) g.gameObject.SetActive(false);
            if(motes) motes.SetParticles(buffer,0);
            wall.enabled=wallFloor.enabled=strip.enabled=false;
            foreach(var b in beams) b.enabled=false;
        }

        public void Destroy()
        {
            if(!root) return;
            foreach(var p in planets)
            {
                if(p==null) continue;
                Object.Destroy(p.Material);if(p.RingMaterial) Object.Destroy(p.RingMaterial);
                Object.Destroy(p.ProjectionMaterial);Object.Destroy(p.ColumnMaterial);
                if(p.Material && p.Material.mainTexture) Object.Destroy(p.Material.mainTexture);
            }
            foreach(var m in glyphMaterials) Object.Destroy(m);
            Object.Destroy(orbitMaterial);Object.Destroy(wallMaterial);Object.Destroy(wallFloorMaterial);Object.Destroy(stripMaterial);Object.Destroy(rippleMaterial);
            foreach(var m in beamMaterials) Object.Destroy(m);
            Object.Destroy(wallMesh);Object.Destroy(wallFloorMesh);Object.Destroy(stripMesh);
            foreach(var m in beamMeshes) Object.Destroy(m);
            Object.Destroy(root);
        }
    }
}
