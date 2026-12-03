using System.Collections.Generic;
using Astral.Core;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Astral
{
    // The floor of the three anomalies' fight on every client, drawn from the replicated state: white seams and the
    // light standing over them, the ring after a hero and the double it leaves, the Maw's wide strip, the Watcher's
    // narrow line, the cut the Bent is about to make, the shadow that leaves his flank for the double, the thread
    // between the bars, and the lamps that grow dim in the last phase. Presentation only.
    public sealed class AnomalyArenaVisual
    {
        static Shader ground;
        static readonly int TintId=Shader.PropertyToID("_Tint"),KindId=Shader.PropertyToID("_Kind"),FillId=Shader.PropertyToID("_Fill"),
            LengthId=Shader.PropertyToID("_Length"),SeedId=Shader.PropertyToID("_Seed");
        static readonly Color White=new Color(1,.98f,.94f),Ice=new Color(.5f,.86f,1f),Dusk=new Color(.66f,.68f,1f),Amber=new Color(1f,.72f,.42f);

        // A mark on the floor: its own mesh and material, hidden until drawn.
        sealed class Mark
        {
            public Transform T;public MeshRenderer Renderer;public Mesh Mesh;public Material Material;
            public Vector3 From,To;public float Width;
        }
        sealed class Scrap { public Transform T;public Vector3 Velocity,Spin;public float Life; }

        readonly GameObject root;
        readonly Mark[] seams=new Mark[2],curtains=new Mark[2];
        readonly Mark cut,strip,line,ring,pool;
        readonly LineRenderer thread,flow;readonly Material threadMaterial,flowMaterial;
        readonly ParticleSystem sparks,smoke;
        GameObject doubled;readonly List<Mesh> doubleMeshes=new List<Mesh>();Material doubleMaterial;double doubledAt=-1;
        readonly List<Light> lamps=new List<Light>();readonly List<float> lampLevels=new List<float>();
        readonly float[] torn=new float[2];
        float dim=1,fade=1;

        public AnomalyArenaVisual()
        {
            root=new GameObject("Anomaly arena");
            if(SectorWorld.Instance && SectorWorld.Instance.EffectsRoot) root.transform.SetParent(SectorWorld.Instance.EffectsRoot,false);
            for(int i=0;i<2;i++)
            {
                seams[i]=Make("Anomaly seam "+i,0,White);seams[i].Material.SetFloat(SeedId,i*7+3);
                curtains[i]=Make("Anomaly seam light "+i,6,White);curtains[i].Material.SetFloat(SeedId,i*5+1);
            }
            cut=Make("Anomaly cut",5,White);strip=Make("Anomaly strip",1,Ice);line=Make("Anomaly line",2,Dusk);
            ring=Make("Anomaly ring",3,Dusk);pool=Make("Anomaly pool",4,Dusk);
            Disc(ring.Mesh);Disc(pool.Mesh);
            threadMaterial=Ground(7,Amber);flowMaterial=Ground(7,new Color(.12f,.1f,.3f));
            thread=Line("Anomaly thread",threadMaterial,.5f);flow=Line("Anomaly shadow flow",flowMaterial,1.1f);
            sparks=Particles("Anomaly sparks",500,1.2f);smoke=Particles("Anomaly dust",300,.1f);
        }

        static Material Ground(int kind,Color tint)
        {
            if(!ground) ground=Resources.Load<Shader>("Anomalies/AnomalyGround");
            var m=new Material(ground ? ground : Shader.Find("Sprites/Default"));
            m.SetFloat(KindId,kind);m.SetColor(TintId,tint);
            return m;
        }
        Mark Make(string name,int kind,Color tint)
        {
            var go=new GameObject(name){layer=2};go.transform.SetParent(root.transform,false);
            var mark=new Mark{T=go.transform,Mesh=new Mesh{name=name},Material=Ground(kind,tint)};
            go.AddComponent<MeshFilter>().sharedMesh=mark.Mesh;
            mark.Renderer=go.AddComponent<MeshRenderer>();mark.Renderer.sharedMaterial=mark.Material;mark.Renderer.enabled=false;
            mark.Renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;mark.Renderer.receiveShadows=false;
            return mark;
        }
        LineRenderer Line(string name,Material material,float width)
        {
            var l=new GameObject(name){layer=2}.AddComponent<LineRenderer>();l.transform.SetParent(root.transform,false);
            l.useWorldSpace=true;l.sharedMaterial=material;l.widthMultiplier=width;l.textureMode=LineTextureMode.Tile;l.positionCount=0;
            l.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;l.receiveShadows=false;l.enabled=false;
            return l;
        }
        ParticleSystem Particles(string name,int max,float gravity)
        {
            var go=new GameObject(name){layer=2};go.transform.SetParent(root.transform,false);
            var ps=go.AddComponent<ParticleSystem>();ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=ps.main;main.loop=true;main.playOnAwake=false;main.simulationSpace=ParticleSystemSimulationSpace.World;
            main.maxParticles=max;main.startSpeed=0;main.gravityModifier=gravity;
            var emission=ps.emission;emission.rateOverTime=0;var shape=ps.shape;shape.enabled=false;
            var col=ps.colorOverLifetime;col.enabled=true;
            var g=new Gradient();g.SetKeys(new[]{new GradientColorKey(Color.white,0),new GradientColorKey(Color.white,1)},new[]{new GradientAlphaKey(1,0),new GradientAlphaKey(.7f,.4f),new GradientAlphaKey(0,1)});
            col.color=g;
            var r=go.GetComponent<ParticleSystemRenderer>();r.sharedMaterial=CosmicVisuals.Particles;
            r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;r.receiveShadows=false;r.maxParticleSize=2;
            ps.Play();return ps;
        }
        static Vector3 OnFloor(Vector3 p,float lift=0) => SectorWorld.Instance ? SectorWorld.Instance.SurfacePoint(p,lift) : p+Vector3.up*lift;

        static void Disc(Mesh mesh)
        {
            // A soft grid, so the mark lies on uneven floor (its points are set every frame by Lay).
            const int n=8;var v=new Vector3[(n+1)*(n+1)];var uv=new Vector2[v.Length];var tri=new int[n*n*6];
            for(int y=0;y<=n;y++) for(int x=0;x<=n;x++) uv[y*(n+1)+x]=new Vector2(x/(float)n*2-1,y/(float)n*2-1);
            int k=0;
            for(int y=0;y<n;y++) for(int x=0;x<n;x++)
            { int o=y*(n+1)+x;tri[k++]=o;tri[k++]=o+n+1;tri[k++]=o+1;tri[k++]=o+1;tri[k++]=o+n+1;tri[k++]=o+n+2; }
            mesh.MarkDynamic();mesh.vertices=v;mesh.uv=uv;mesh.triangles=tri;
        }
        static Vector3[] discPoints=new Vector3[81];
        static void Lay(Mark m,Vector3 at,float radius,float lift)
        {
            for(int y=0;y<=8;y++) for(int x=0;x<=8;x++) discPoints[y*9+x]=OnFloor(at+new Vector3(x/4f-1,0,y/4f-1)*radius,lift);
            m.Mesh.vertices=discPoints;m.Mesh.RecalculateBounds();
        }
        // A ribbon draped on the floor; rebuilt only when it moves.
        static void Ribbon(Mark m,Vector3 a,Vector3 b,float width,float lift)
        {
            if(m.From==a && m.To==b && Mathf.Abs(m.Width-width)<.001f) return;
            m.From=a;m.To=b;m.Width=width;
            Vector3 d=b-a;d.y=0;float length=Mathf.Max(.01f,d.magnitude);Vector3 dir=d/length,side=Vector3.Cross(Vector3.up,dir)*width*.5f;
            int n=Mathf.Clamp(Mathf.CeilToInt(length*1.5f)+1,2,72),w=Mathf.Clamp(Mathf.CeilToInt(width),1,5);
            var v=new Vector3[n*(w+1)];var uv=new Vector2[v.Length];var tri=new int[(n-1)*w*6];int k=0;
            for(int i=0;i<n;i++)
                for(int j=0;j<=w;j++)
                {
                    float x=length*i/(n-1),y=j/(float)w;int o=i*(w+1)+j;
                    v[o]=OnFloor(a+dir*x+side*(y*2-1),lift);uv[o]=new Vector2(x,y);
                    if(i<n-1 && j<w) { tri[k++]=o;tri[k++]=o+w+1;tri[k++]=o+1;tri[k++]=o+1;tri[k++]=o+w+1;tri[k++]=o+w+2; }
                }
            m.Mesh.Clear();m.Mesh.vertices=v;m.Mesh.uv=uv;m.Mesh.triangles=tri;m.Mesh.RecalculateBounds();
            m.Material.SetFloat(LengthId,length);
        }
        static void Curtain(Mark m,Vector3 a,Vector3 b,float height)
        {
            if(m.From==a && m.To==b && Mathf.Abs(m.Width-height)<.02f) return;
            m.From=a;m.To=b;m.Width=height;
            float length=Vector3.Distance(a,b);const int n=12;
            var v=new Vector3[n*2];var uv=new Vector2[n*2];var tri=new int[(n-1)*6];
            for(int i=0;i<n;i++)
            {
                float t=i/(float)(n-1);Vector3 p=OnFloor(Vector3.Lerp(a,b,t),.02f);
                v[i*2]=p;v[i*2+1]=p+Vector3.up*height;uv[i*2]=new Vector2(t*length,0);uv[i*2+1]=new Vector2(t*length,1);
                if(i<n-1) { int k=i*6,o=i*2;tri[k]=o;tri[k+1]=o+1;tri[k+2]=o+2;tri[k+3]=o+1;tri[k+4]=o+3;tri[k+5]=o+2; }
            }
            m.Mesh.Clear();m.Mesh.vertices=v;m.Mesh.uv=uv;m.Mesh.triangles=tri;m.Mesh.RecalculateBounds();
            m.Material.SetFloat(LengthId,length);
        }
        void Show(Mark m,bool on,Color tint,float alpha,float fill=1)
        {
            m.Renderer.enabled=on && alpha*fade>.01f;
            if(!m.Renderer.enabled) return;
            tint.a=alpha*fade;m.Material.SetColor(TintId,tint);m.Material.SetFloat(FillId,fill);
        }

        // ------------------------------------------------------------------ per frame
        public void Draw(in AnomalyState s,double now,float dt,AnomalyVisual[] bodies)
        {
            if(!root || s.Phase==0) return;
            bool live=s.Mode!=AnomalyMode.Finale && s.Mode!=AnomalyMode.Turn;
            // Seams: white until torn; a torn one gutters out.
            for(int i=0;i<2;i++)
            {
                bool shown=i<s.Seams && s.IsShown(i);
                bool whole=shown && !s.IsTorn(i);
                torn[i]=whole ? 1 : Mathf.MoveTowards(torn[i],0,dt*(shown ? 1.1f : 2.5f));
                if(i<s.Seams && shown)
                {
                    Ribbon(seams[i],s.A(i),s.B(i),1.7f,.12f);
                    // The edge rises in front of the Maw while it rests behind it.
                    Curtain(curtains[i],s.A(i),s.B(i),s.Mode==AnomalyMode.Rest ? 2.3f : 1.1f);
                }
                float open=Mathf.SmoothStep(0,1,(float)(now-s.ShownAt)/.3f);
                Show(seams[i],torn[i]>0,White,torn[i],shown && i==s.Carving && s.Mode==AnomalyMode.Carve ? open : 1);
                Show(curtains[i],torn[i]>0,White,torn[i]*(s.Mode==AnomalyMode.Rest ? .8f : .5f));
            }
            // What the Bent is about to cut.
            bool carving=s.Mode==AnomalyMode.Carve && s.SlamAt>0 && now<s.SlamAt+.05 && !s.IsShown(s.Carving);
            if(carving) Ribbon(cut,s.A(s.Carving),s.B(s.Carving),AnomalyArena.CarveHalfWidth*2,.13f);
            Show(cut,carving,White,.95f,1-Mathf.Clamp01((float)(s.SlamAt-now)/AnomalyArena.CarveWindup));
            // The Maw's path: the charge and, narrower, its lunge.
            bool charge=s.Mode==AnomalyMode.Charge,lunge=s.Mode==AnomalyMode.Skirmish && s.Strike==AnomalyStrike.Lunge;
            if(charge) Ribbon(strip,s.From,s.To,AnomalyArena.ChargeHalf*2,.11f);
            else if(lunge) Ribbon(strip,s.StrikeFrom,s.StrikeTo,AnomalyArena.LungeHalf*2,.11f);
            float warn=charge ? 1-(float)(s.RushAt-now)/AnomalyArena.ChargeWarn : 1-(float)(s.StrikeAt-now)/AnomalyArena.LungeWindup;
            Show(strip,charge || lunge,Ice,Mathf.Clamp01(warn*5),Mathf.Clamp01(warn));
            // The Watcher's line.
            bool stroke=s.Mode==AnomalyMode.Skirmish && s.Strike==AnomalyStrike.Line;
            if(stroke) Ribbon(line,s.StrikeFrom,s.StrikeTo,AnomalyArena.LineHalf*2,.14f);
            Show(line,stroke,Dusk,1,Mathf.Clamp01(1-(float)(s.StrikeAt-now)/AnomalyArena.LineWindup));
            // The ring.
            bool marking=s.Mode==AnomalyMode.Mark;
            float mark=marking ? Mathf.Clamp01(1-(float)(s.LockAt-now)/AnomalyArena.MarkTime) : 1;
            if(marking || charge) Lay(ring,s.Mark,AnomalyArena.MarkRadius*1.25f,.15f);
            Show(ring,marking || charge,Dusk,charge ? .55f : 1,mark);
            DrawDouble(s,now,charge);
            // The pool the Watcher sinks into.
            float sunk=AnomalyArena.Sunk(s,now);
            var watcher=bodies[1];
            if(sunk>0 && watcher) Lay(pool,watcher.transform.position,2.6f*Mathf.Sqrt(sunk),.1f);
            Show(pool,sunk>0 && watcher,Dusk,1);
            // The shadow leaves the Bent's flank for the double.
            float flowing=charge && s.Hand!=0 ? Mathf.Clamp01((float)(now-s.ModeAt)/.55f) : 0;
            flow.enabled=flowing>0 && flowing<1 && bodies[0] && fade>.05f;
            if(flow.enabled)
            {
                flow.positionCount=14;Vector3 a=bodies[0].Weak,b=s.Mark+Vector3.up*1.1f;
                for(int i=0;i<14;i++)
                {
                    float k=i/13f,t=Mathf.Clamp01(Mathf.Lerp(flowing*1.5f-.5f,flowing*1.5f,k));
                    flow.SetPosition(i,Vector3.Lerp(a,b,t)+Vector3.up*Mathf.Sin(t*Mathf.PI)*1.4f);
                }
            }
            // The thread from whoever lends its guard to the most wounded.
            thread.enabled=s.Linked!=0 && live && fade>.05f;
            if(thread.enabled)
            {
                int from=-1,to=-1;
                for(int i=0;i<3;i++) { if((s.OpenMask&(1<<i))!=0 && from<0) from=i;if((s.GuardMask&(1<<i))!=0 && to<0) to=i; }
                if(from<0 || to<0 || !bodies[from] || !bodies[to]) thread.enabled=false;
                else
                {
                    thread.positionCount=16;Vector3 a=bodies[from].Chest,b=bodies[to].Chest;
                    for(int i=0;i<16;i++) { float t=i/15f;thread.SetPosition(i,Vector3.Lerp(a,b,t)-Vector3.up*Mathf.Sin(t*Mathf.PI)*.3f); }
                }
            }
            Dim(s,s.Phase>=AnomalyRules.Phases && s.Mode!=AnomalyMode.Finale ? .3f : s.Mode==AnomalyMode.Open ? 1.15f : 1,dt);
        }

        // The lamps and flasks around the platform grow dim in the last phase.
        void Dim(in AnomalyState s,float target,float dt)
        {
            if(lamps.Count==0 && target<1)
                foreach(var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                {
                    if(l.type!=LightType.Point || l.GetComponentInParent<AstralEnemy>() || l.GetComponentInParent<AstralPlayer>()) continue;
                    Vector3 d=l.transform.position-s.Center;d.y=0;
                    if(d.magnitude<s.Radius+14) { lamps.Add(l);lampLevels.Add(l.intensity); }
                }
            if(lamps.Count==0) return;
            dim=Mathf.MoveTowards(dim,target,dt*.35f);
            for(int i=0;i<lamps.Count;i++) if(lamps[i]) lamps[i].intensity=lampLevels[i]*dim*(dim<.6f ? .85f+.15f*Mathf.PerlinNoise(Time.time*6,i) : 1);
        }

        // The hero's motionless double: his own shape as it stood when the eyes went out.
        void DrawDouble(in AnomalyState s,double now,bool on)
        {
            if(!on)
            {
                DropDouble();
                return;
            }
            if(!doubled && doubledAt!=s.ModeAt)
            {
                doubledAt=s.ModeAt;
                AstralPlayer hero=null;
                foreach(var p in RunDirector.Players) if(p && p.NetworkObjectId==s.Hero) hero=p;
                if(hero) BuildDouble(hero,s.Mark);
            }
            if(!doubled) return;
            float age=(float)(now-s.ModeAt);
            doubleMaterial.SetFloat("_Dissolve",Mathf.Max(0,1-age*3.2f));
            // Broken by the Maw as it runs through.
            float run=AnomalyArena.RushProgress(s,now)*Vector3.Distance(s.From,s.To);
            if(run>Vector3.Distance(s.From,s.Mark)-1) { Burst(s.Mark+Vector3.up*1.2f,Dusk,40,5);Smoke(s.Mark+Vector3.up,12,new Color(.1f,.09f,.2f,.8f));DropDouble(); }
        }
        void DropDouble()
        {
            if(doubled) Object.Destroy(doubled);
            doubled=null;
            foreach(var m in doubleMeshes) Object.Destroy(m);
            doubleMeshes.Clear();
        }
        void BuildDouble(AstralPlayer hero,Vector3 at)
        {
            doubled=new GameObject("Anomaly double"){layer=2};
            doubled.transform.SetParent(root.transform,false);
            if(!doubleMaterial)
            {
                doubleMaterial=new Material(Resources.Load<Shader>("Anomalies/AnomalyBody")){color=new Color(.012f,.012f,.02f)};
                doubleMaterial.SetColor("_RimColor",Dusk);doubleMaterial.SetFloat("_Rim",1.5f);doubleMaterial.SetFloat("_RimPower",2.4f);doubleMaterial.SetFloat("_Smooth",0);
                doubleMaterial.SetColor("_DissolveColor",Dusk);
            }
            Vector3 shift=at-hero.transform.position;
            foreach(var r in hero.GetComponentsInChildren<Renderer>(false))
            {
                if(!r.enabled || r.forceRenderingOff) continue;
                Mesh mesh=null;bool own=false;
                if(r is SkinnedMeshRenderer skin && skin.sharedMesh) { mesh=new Mesh();skin.BakeMesh(mesh,true);own=true; }
                else if(r is MeshRenderer && r.TryGetComponent<MeshFilter>(out var f)) mesh=f.sharedMesh;
                if(!mesh || r.bounds.size.magnitude>5 || (r.bounds.center-hero.transform.position).magnitude>3) { if(own) Object.Destroy(mesh);continue; }
                if(own) doubleMeshes.Add(mesh);
                var go=new GameObject("Double part"){layer=2};
                go.transform.SetPositionAndRotation(r.transform.position+shift,r.transform.rotation);go.transform.localScale=r.transform.lossyScale;
                go.transform.SetParent(doubled.transform,true);
                go.AddComponent<MeshFilter>().sharedMesh=mesh;
                var mats=new Material[Mathf.Max(1,mesh.subMeshCount)];for(int i=0;i<mats.Length;i++) mats[i]=doubleMaterial;
                go.AddComponent<MeshRenderer>().sharedMaterials=mats;
            }
        }

        // ------------------------------------------------------------------ one-shots
        static bool Reduced => AstralSession.Instance && AstralSession.Instance.ReducedEffects;
        public void Burst(Vector3 at,Color color,int count,float speed)
        {
            if(!sparks) return;
            if(Reduced) count=Mathf.Min(count,8);
            for(int i=0;i<count;i++)
                sparks.Emit(new ParticleSystem.EmitParams{position=at,velocity=Random.insideUnitSphere*speed+Vector3.up*speed*.5f,startColor=Color.Lerp(color,Color.white,Random.value*.6f),
                    startSize=Random.Range(.07f,.2f),startLifetime=Random.Range(.35f,.9f)},1);
        }
        public void Smoke(Vector3 at,int count,Color color)
        {
            if(!smoke) return;
            if(Reduced) count=Mathf.Min(count,5);
            for(int i=0;i<count;i++)
            {
                Vector3 d=Random.insideUnitSphere;d.y=Mathf.Abs(d.y)*.4f;
                smoke.Emit(new ParticleSystem.EmitParams{position=at+d*.6f,velocity=d*2.6f,startColor=color,startSize=Random.Range(.5f,1.4f),startLifetime=Random.Range(.6f,1.4f)},1);
            }
        }
        public void AlongSeam(in AnomalyState s,int i,int count,float speed)
        {
            for(int k=0;k<count;k++) Burst(OnFloor(Vector3.Lerp(s.A(i),s.B(i),k/(float)Mathf.Max(1,count-1)),.2f),White,5,speed);
        }

        // Their death: the floor clears, the lamps come back.
        public void Close(float left)
        {
            fade=Mathf.Clamp01(left);
            foreach(var m in new[]{seams[0],seams[1],curtains[0],curtains[1]}) m.Renderer.enabled&=fade>.05f;
            cut.Renderer.enabled=strip.Renderer.enabled=line.Renderer.enabled=ring.Renderer.enabled=pool.Renderer.enabled=false;
            thread.enabled=flow.enabled=false;
            DropDouble();
            for(int i=0;i<lamps.Count;i++) if(lamps[i]) lamps[i].intensity=Mathf.Lerp(lampLevels[i],lampLevels[i]*dim,fade);
        }

        public void Destroy()
        {
            if(!root) return;
            for(int i=0;i<lamps.Count;i++) if(lamps[i]) lamps[i].intensity=lampLevels[i];
            DropDouble();
            foreach(var m in new[]{seams[0],seams[1],curtains[0],curtains[1],cut,strip,line,ring,pool}) { Object.Destroy(m.Mesh);Object.Destroy(m.Material); }
            Object.Destroy(threadMaterial);Object.Destroy(flowMaterial);if(doubleMaterial) Object.Destroy(doubleMaterial);
            Object.Destroy(root);
        }
    }
}
