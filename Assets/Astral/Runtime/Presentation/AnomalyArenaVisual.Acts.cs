using System.Collections.Generic;
using Astral.Core;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Astral
{
    // The look of every strike of the three, each in its own matter: Delin's white ink and shards of light, Intuetur's
    // black shadow with a violet edge, Vorat's stars, ice and abyss smoke. Warnings are read from the replicated state,
    // what a strike leaves behind is a flash that lives for a moment. Presentation only.
    public sealed partial class AnomalyArenaVisual
    {
        static readonly int DirId=Shader.PropertyToID("_Dir");
        static readonly Color Violet=new Color(.62f,.36f,1f),Rose=new Color(1f,.34f,.62f),Abyss=new Color(.05f,.022f,.12f,.55f),Night=new Color(.02f,.012f,.045f,.75f);

        sealed class Flash { public Mark M;public int Kind;public float Age,Life,Alpha;public Color Tint;public Vector3 Size; }
        readonly List<Flash> flashes=new List<Flash>();
        readonly Dictionary<int,Stack<Mark>> spare=new Dictionary<int,Stack<Mark>>();
        readonly List<Material> particleMaterials=new List<Material>();
        ParticleSystem stars,mist,shards;

        readonly Mark[] waveStrips=new Mark[3],waveScars=new Mark[3],blades=new Mark[3],bars=new Mark[5],barLights=new Mark[5],copyLines=new Mark[3],copyPools=new Mark[3],looks=new Mark[4];
        Mark wayOut,shrine,gaze,whirl,snap,deep,crest,sweep,breath;
        readonly GameObject[] copies=new GameObject[3];Mesh copyMesh;Material copyMaterial;
        double seenLine,seenSlash,seenBite,seenLunge,seenRush,seenTear,seenPull,seenBurst,seenLook,seenCage;
        readonly double[] seenWave=new double[3],seenCopy=new double[3];
        float bladeDebt,stormDebt,breathDebt,pullDebt;

        void PrepareActs()
        {
            stars=Particles("Anomaly stars",700,0);mist=Particles("Anomaly abyss",260,-.04f);shards=Particles("Anomaly shards",420,1.5f);
            Dress(stars,11);Dress(mist,10);Dress(shards,16);
            var r=shards.GetComponent<ParticleSystemRenderer>();r.renderMode=ParticleSystemRenderMode.Stretch;r.lengthScale=2.6f;r.velocityScale=.05f;
            for(int i=0;i<3;i++)
            {
                waveStrips[i]=Make("Anomaly wave strip "+i,5,White);waveScars[i]=Make("Anomaly wave scar "+i,0,White);waveScars[i].Material.SetFloat(SeedId,i*9+2);
                blades[i]=Make("Anomaly wave "+i,13,White);Blade(blades[i].Mesh);blades[i].Material.SetFloat(SeedId,i*5+1);
                copyLines[i]=Make("Anomaly copy line "+i,2,Violet);copyPools[i]=Plate("Anomaly copy pool "+i,4,Violet);
            }
            for(int i=0;i<5;i++) { bars[i]=Make("Anomaly cage "+i,0,White);bars[i].Material.SetFloat(SeedId,i*4+6);barLights[i]=Make("Anomaly cage light "+i,6,White); }
            for(int i=0;i<4;i++) looks[i]=Plate("Anomaly look "+i,18,Violet);
            wayOut=Make("Anomaly way out",1,Amber);
            shrine=Plate("Anomaly shrine",14,White);gaze=Plate("Anomaly gaze",18,Violet);whirl=Plate("Anomaly whirl",21,Ice);snap=Plate("Anomaly snap",9,Ice);
            deep=Plate("Anomaly deep",23,Ice);crest=Plate("Anomaly crest",22,Ice);sweep=Plate("Anomaly sweep",24,Ice);breath=Plate("Anomaly breath",24,Ice);
            sweep.Material.SetFloat(LitId,0);breath.Material.SetFloat(LitId,1);
        }
        Mark Plate(string name,int kind,Color tint) { var m=Make(name,kind,tint);Disc(m.Mesh);return m; }
        void Dress(ParticleSystem ps,int kind) { var m=Ground(kind,Color.white);particleMaterials.Add(m);ps.GetComponent<ParticleSystemRenderer>().sharedMaterial=m; }
        static bool Once(ref double seen,double at,double now)
        {
            if(at<=0 || now<at || seen==at) return false;
            seen=at;return now-at<.5;
        }

        // A brush stroke: a thin crescent lying in the plane XZ, its belly toward +Z.
        static void Blade(Mesh mesh)
        {
            const int n=22;var v=new Vector3[(n+1)*3];var uv=new Vector2[v.Length];var tri=new int[n*12];
            for(int i=0;i<=n;i++)
            {
                float t=i/(float)n,a=(t-.5f)*2.5f,wide=.4f*Mathf.Pow(Mathf.Sin(Mathf.PI*Mathf.Clamp01(t*.94f+.03f)),.75f);
                Vector3 d=new Vector3(Mathf.Sin(a),0,Mathf.Cos(a));
                for(int j=0;j<3;j++) { v[i*3+j]=d*(1-wide*(1-j*.5f));uv[i*3+j]=new Vector2(t,j*.5f); }
                if(i==n) continue;
                for(int j=0;j<2;j++) { int k=(i*2+j)*6,o=i*3+j;tri[k]=o;tri[k+1]=o+1;tri[k+2]=o+3;tri[k+3]=o+1;tri[k+4]=o+4;tri[k+5]=o+3; }
            }
            mesh.vertices=v;mesh.uv=uv;mesh.triangles=tri;mesh.RecalculateBounds();
        }
        // Crystals standing in a ring, leaning outward; the whole grows along Y.
        static void Crystals(Mesh mesh,int count,float ring)
        {
            var v=new Vector3[count*12];var uv=new Vector2[v.Length];var tri=new int[v.Length];
            for(int c=0;c<count;c++)
            {
                float a=(c+Random.value*.7f)/count*Mathf.PI*2,r=ring*Random.Range(.72f,1.05f),h=Random.Range(.45f,1f),w=Random.Range(.1f,.22f);
                Vector3 away=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a)),at=away*r,tip=at+away*h*Random.Range(.25f,.8f)+Vector3.up*h;
                for(int f=0;f<4;f++)
                {
                    float b=f*Mathf.PI*.5f+a,e=b+Mathf.PI*.5f;int o=c*12+f*3;
                    v[o]=at+new Vector3(Mathf.Cos(b),0,Mathf.Sin(b))*w-Vector3.up*.05f;v[o+1]=tip;v[o+2]=at+new Vector3(Mathf.Cos(e),0,Mathf.Sin(e))*w-Vector3.up*.05f;
                    float shade=f==0 ? 1 : f==1 ? .25f : f==2 ? .6f : .05f;
                    uv[o]=new Vector2(shade,0);uv[o+1]=new Vector2(shade,1);uv[o+2]=new Vector2(shade,0);
                    tri[o]=o;tri[o+1]=o+1;tri[o+2]=o+2;
                }
            }
            mesh.Clear();mesh.vertices=v;mesh.uv=uv;mesh.triangles=tri;mesh.RecalculateBounds();
        }

        // ------------------------------------------------------------------ what a strike leaves
        Flash Leave(int kind,Color tint,float life,float alpha=1)
        {
            if(!spare.TryGetValue(kind,out var stack)) spare[kind]=stack=new Stack<Mark>();
            Mark m;
            if(stack.Count>0) m=stack.Pop();
            else { m=Make("Anomaly flash "+kind,kind,tint);if(kind==13) Blade(m.Mesh);if(kind==15 || kind==22) Disc(m.Mesh); }
            m.Material.SetFloat(SeedId,Random.Range(0,60));
            var f=new Flash{M=m,Kind=kind,Life=life,Tint=tint,Alpha=alpha,Size=Vector3.one};flashes.Add(f);Show(m,true,tint,alpha,0);
            return f;
        }
        void Stroke(Vector3 at,Quaternion turn,float size,float life,float alpha=1)
        {
            var f=Leave(13,White,life,alpha);f.M.T.SetPositionAndRotation(at,turn);f.M.T.localScale=Vector3.one*size;
        }
        void Splat(Vector3 at,float radius,float life) { Lay(Leave(15,White,life,.9f).M,at,radius,.12f); }
        void Wall(Vector3 a,Vector3 b,float height,float life) { Curtain(Leave(17,Violet,life).M,a,b,height); }
        void Rift(Vector3 a,Vector3 b,float width,float life) { Ribbon(Leave(19,Ice,life).M,a,b,width,.125f); }
        void Frost(Vector3 at,float ring,int count,float height,float life)
        {
            var f=Leave(20,Ice,life);Crystals(f.M.Mesh,Reduced ? count/2 : count,ring/Mathf.Max(.1f,height));
            f.M.T.position=OnFloor(at);f.Size=Vector3.one*height;f.M.T.localScale=new Vector3(height,.01f,height);
        }
        void TickFlashes(float dt)
        {
            for(int i=flashes.Count-1;i>=0;i--)
            {
                var f=flashes[i];f.Age+=dt;float t=f.Age/f.Life;
                if(t>=1) { f.M.Renderer.enabled=false;spare[f.Kind].Push(f.M);flashes.RemoveAt(i);continue; }
                if(f.Kind==20)
                {
                    float up=t<.14f ? 1-Mathf.Pow(1-t/.14f,3) : 1-Mathf.Pow(Mathf.Clamp01((t-.55f)/.45f),2);
                    f.M.T.localScale=new Vector3(f.Size.x,Mathf.Max(.01f,f.Size.y*up),f.Size.z);
                }
                Show(f.M,true,f.Tint,f.Alpha*Mathf.Clamp01((1-t)*(f.Kind==13 ? 4 : 2.5f)),t);
            }
        }
        // Shards of light, stars, the abyss' smoke.
        void Shards(Vector3 at,int count,float speed)
        {
            if(Reduced) count=Mathf.Min(count,6);
            for(int i=0;i<count;i++)
                shards.Emit(new ParticleSystem.EmitParams{position=at+Random.insideUnitSphere*.3f,velocity=Random.onUnitSphere*speed*Random.Range(.5f,1)+Vector3.up*speed*.45f,
                    startColor=Color.Lerp(White,new Color(.8f,.84f,1),Random.value),startSize=Random.Range(.07f,.2f),startLifetime=Random.Range(.3f,.75f)},1);
        }
        void Stars(Vector3 at,int count,float speed,float spread=.5f)
        {
            if(Reduced) count=Mathf.Min(count,8);
            for(int i=0;i<count;i++)
                stars.Emit(new ParticleSystem.EmitParams{position=at+Random.insideUnitSphere*spread,velocity=Random.insideUnitSphere*speed+Vector3.up*speed*.35f,
                    startColor=Color.Lerp(Ice,Random.value<.3f ? Violet : Color.white,Random.value),startSize=Random.Range(.15f,.55f),startLifetime=Random.Range(.4f,1.2f)},1);
        }
        void Mist(Vector3 at,int count,float speed,Color color,float size=1.6f)
        {
            if(Reduced) count=Mathf.Min(count,4);
            for(int i=0;i<count;i++)
            {
                Vector3 d=Random.insideUnitSphere;d.y=Mathf.Abs(d.y)*.5f;
                mist.Emit(new ParticleSystem.EmitParams{position=at+d*.5f,velocity=d*speed,startColor=color,startSize=size*Random.Range(.6f,1.3f),startLifetime=Random.Range(.6f,1.3f),rotation=Random.value*360},1);
            }
        }

        // ------------------------------------------------------------------ the strikes of each
        void DrawActs(in AnomalyState s,double now,bool live,AnomalyVisual[] bodies)
        {
            float dt=Time.deltaTime;
            if(live) Struck(s,now);
            DrawInk(s,live ? s.BentAct : default,now,dt);
            DrawShadow(s,live ? s.WatcherAct : default,now,bodies[1]);
            DrawStars(live ? s.MawAct : default,now,dt,bodies[2]);
        }

        // The attacks they always had.
        void Struck(in AnomalyState s,double now)
        {
            if(s.Lines==0 && Once(ref seenLine,s.LineAt,now))
                for(int k=0;k<lineCount;k++)
                {
                    Vector3 to=AnomalyArena.LineEnd(s,k,lineCount);Wall(s.LineFrom,to,k*2==lineCount-1 ? 2 : 1.5f,.6f);
                    for(int i=1;i<5;i++) Mist(OnFloor(Vector3.Lerp(s.LineFrom,to,i*.2f),.4f),2,1.2f,Night,1.2f);
                }
            if(s.Slashes==0 && Once(ref seenSlash,s.SlashAt,now))
                for(int i=0;i<2;i++) Slash(i==0 ? s.SlashA0 : s.SlashA1,i==0 ? s.SlashB0 : s.SlashB1);
            if(s.Bite==0 && Once(ref seenBite,s.BiteAt,now))
            {
                Frost(s.BitePoint,AnomalyArena.BiteRadius*.92f,18,1.9f,.95f);Stars(s.BitePoint+Vector3.up,30,7,1);Mist(s.BitePoint+Vector3.up*.4f,9,3,Abyss,2);
            }
            if(s.Lunge!=0 && Once(ref seenLunge,s.LungeAt,now)) { Rift(s.LungeFrom,s.LungeTo,2.6f,1.2f);Stars(s.LungeFrom+Vector3.up,14,4,1); }
            if(s.Mode==AnomalyMode.Charge && Once(ref seenRush,s.RushAt,now)) Rift(s.From,s.To,4,1.9f);
            if(Once(ref seenTear,s.TornAt,now))
                for(int i=0;i<s.Seams;i++)
                    if(s.IsTorn(i)) { Vector3 mid=(s.A(i)+s.B(i))*.5f;Frost(mid,2.1f,16,2.4f,1.3f);Shards(mid+Vector3.up,50,10);Splat(mid,3.2f,1.8f); }
        }
        void Slash(Vector3 a,Vector3 b)
        {
            Vector3 d=b-a;d.y=0;float length=d.magnitude;if(length<.1f) return;
            Vector3 mid=OnFloor((a+b)*.5f),across=Vector3.Cross(Vector3.up,d/length);
            // It comes up out of the cut.
            Stroke(mid-Vector3.up*length*.22f,Quaternion.LookRotation(Vector3.up+across*.22f,across),length*.62f,.42f);
            Stroke(mid-Vector3.up*length*.3f,Quaternion.LookRotation(Vector3.up-across*.3f,across),length*.5f,.55f,.6f);
            Splat(mid,length*.45f,1.1f);
            for(int k=0;k<5;k++) Shards(OnFloor(Vector3.Lerp(a,b,k/4f),.3f),6,7);
        }

        // Delin: flying cuts, the cage, the circle of cuts.
        void DrawInk(in AnomalyState s,in AnomalyMove m,double now,float dt)
        {
            bool wave=m.Kind==AnomalyAct.Wave,cage=m.Kind==AnomalyAct.Cage,storm=m.Kind==AnomalyAct.Storm;
            bladeDebt+=dt;bool trail=bladeDebt>.045f;if(trail) bladeDebt=0;
            for(int k=0;k<3;k++)
            {
                float since=wave ? (float)(now-AnomalyActs.WaveAt(m,k)) : 0;
                bool aimed=wave && m.Yaw[k]!=AnomalyActs.Unset;Vector3 dir=aimed ? AnomalyActs.Ahead(m.Yaw[k]) : Vector3.forward,from=m.From+dir*1.2f;
                Vector3 to=aimed ? AnomalyArena.Along(s,m.From,dir) : from;float length=Vector3.Distance(from,to);
                bool warn=aimed && since<0,fly=aimed && since>=0 && since*AnomalyActs.WaveSpeed<length+2;
                if(warn) Ribbon(waveStrips[k],from,to,AnomalyActs.WaveHalf*2,.13f+k*.01f);
                Show(waveStrips[k],warn,White,.85f,Mathf.Clamp01(1+since/AnomalyActs.WaveLock));
                bool scar=aimed && since>=0;
                if(scar) { Ribbon(waveScars[k],from,to,1.5f,.15f);waveScars[k].Material.SetFloat(RevealId,Mathf.Clamp01(since*AnomalyActs.WaveSpeed/Mathf.Max(1,length))); }
                Show(waveScars[k],scar,White,Mathf.Clamp01((1.25f-since)*1.8f),.8f);
                if(fly)
                {
                    var turn=Quaternion.LookRotation(dir)*Quaternion.AngleAxis(k==0 ? 34 : k==1 ? -34 : 12,Vector3.forward)*Quaternion.AngleAxis(-48,Vector3.right);
                    Vector3 at=m.From+dir*since*AnomalyActs.WaveSpeed+Vector3.up*1.35f;
                    blades[k].T.SetPositionAndRotation(at-dir*1.1f-Vector3.up*.5f,turn);blades[k].T.localScale=new Vector3(AnomalyActs.WaveHalf*1.2f,1,2.3f);
                    if(trail) { Stroke(at-dir*1.9f-Vector3.up*.5f,turn,AnomalyActs.WaveHalf*1.1f,.28f,.55f);Shards(at-Vector3.up,3,4); }
                    if(Once(ref seenWave[k],AnomalyActs.WaveAt(m,k),now)) { Shards(at,16,8);AnomalyVisual.PlayAt(AnomalyAudio.Cut,m.From+Vector3.up*2,.9f,.95f+k*.08f);AnomalyVisual.Shake(.05f,.16f,m.From,22); }
                }
                Show(blades[k],fly,White,1,.36f);
            }
            float half=cage ? AnomalyActs.CageHalf(m,now) : 0,drawn=cage ? AnomalyActs.Warned(m,now) : 0;bool closing=cage && now>=m.At;
            for(int i=0;i<5;i++)
            {
                if(cage)
                {
                    // The open side comes last, in two pieces.
                    float yaw=m.Turn+(m.Side+(i<3 ? i+1 : 0))*90;Vector3 f=AnomalyActs.Ahead(yaw),r=Vector3.Cross(Vector3.up,f),c=m.From+f*half;
                    float gap=Mathf.Min(AnomalyActs.CageGap,half-.05f);
                    Vector3 a=i<3 ? c-r*half : i==3 ? c-r*half : c+r*gap,b=i<3 ? c+r*half : i==3 ? c-r*gap : c+r*half;
                    Ribbon(bars[i],OnFloor(a),OnFloor(b),1.5f,.15f);Curtain(barLights[i],a,b,closing ? 2.5f : 1.1f);
                    bars[i].Material.SetFloat(LitId,closing ? 1 : .25f+.5f*drawn);bars[i].Material.SetFloat(RevealId,closing ? 1 : Mathf.Clamp01(drawn*1.6f));
                }
                Show(bars[i],cage,White,1);Show(barLights[i],cage,White,closing ? .85f : .3f*drawn);
            }
            if(cage) { Vector3 f=AnomalyActs.Ahead(m.Turn+m.Side*90);Ribbon(wayOut,m.From+f*(half-.6f),m.From+f*(half+2.4f),AnomalyActs.CageGap*1.7f,.14f); }
            Show(wayOut,cage,Amber,.95f,1);
            if(cage && Once(ref seenCage,m.At+AnomalyActs.Lasts(m.Kind)-.06,now))
            {
                for(int i=0;i<4;i++) Stroke(m.From+Vector3.up*.4f,Quaternion.LookRotation(Vector3.up,AnomalyActs.Ahead(m.Turn+i*45)),2.6f,.4f);
                Splat(m.From,3,1.2f);Shards(m.From+Vector3.up,40,9);AnomalyVisual.PlayAt(AnomalyAudio.Cut,m.From,1,.7f);AnomalyVisual.Shake(.1f,.25f,m.From,14);
            }
            float done=storm ? AnomalyActs.Done(m,now) : 0;
            if(storm) Lay(shrine,m.From,AnomalyActs.StormRadius*1.05f,.16f);
            Show(shrine,storm,White,1-Mathf.Max(0,done-.75f)*3,storm ? AnomalyActs.Warned(m,now) : 0);
            if(!storm || now<m.At) { stormDebt=1;return; }
            stormDebt+=dt*(Reduced ? 14 : 38);
            for(;stormDebt>=1;stormDebt--)
            {
                Vector2 o=Random.insideUnitCircle*AnomalyActs.StormRadius*.85f;Vector3 at=OnFloor(m.From+new Vector3(o.x,0,o.y),Random.Range(.4f,2.6f));
                Stroke(at,Random.rotationUniform,Random.Range(1.3f,2.7f),Random.Range(.16f,.3f));
                if(Random.value<.3f) { Splat(at,Random.Range(.8f,1.8f),.8f);Shards(at,5,7); }
                if(Random.value<.28f) AnomalyVisual.PlayAt(AnomalyAudio.Cut,at,.4f,Random.Range(.95f,1.5f));
            }
        }

        // Intuetur: the look, and the copies at the edge.
        void DrawShadow(in AnomalyState s,in AnomalyMove m,double now,AnomalyVisual watcher)
        {
            bool still=m.Kind==AnomalyAct.Still,run=m.Kind==AnomalyAct.Run,look=still || run,copy=m.Kind==AnomalyAct.Copies;
            Color tint=run ? Rose : Violet;
            // The lids stay shut until the moment itself.
            float open=look ? Mathf.Clamp01((float)(now-m.At)/.09f) : 0,warned=look ? AnomalyActs.Warned(m,now) : 0;
            int n=0;
            if(look)
                foreach(var p in RunDirector.Players)
                {
                    if(!p || p.Health.Value<=0 || n>=looks.Length || (p.transform.position-s.Center).magnitude>s.Radius+6) continue;
                    Lay(looks[n],p.transform.position,1.9f,.17f);Eye(looks[n],open,run,p.transform.position-m.From);Show(looks[n],true,tint,1,warned);n++;
                }
            for(;n<looks.Length;n++) Show(looks[n],false,tint,0);
            if(look) { Lay(gaze,m.From,6.5f,.12f);Eye(gaze,open,run,AstralPlayer.Local ? AstralPlayer.Local.transform.position-m.From : Vector3.forward); }
            Show(gaze,look,tint,.8f,warned);
            if(look && Once(ref seenLook,m.At,now))
            {
                var f=Leave(22,tint,.6f);f.M.Material.SetFloat(LitId,0);Lay(f.M,m.From,s.Radius,.13f);
                Mist(m.From+Vector3.up*2,16,6,Night,2.2f);AnomalyVisual.PlayAt(AnomalyAudio.Stroke,m.From+Vector3.up*3,1,still ? .6f : 1.1f);AnomalyVisual.Shake(.07f,.2f,m.From,40);
            }
            if(copy && !copies[0]) RaiseCopies(s,m,watcher);
            if(!copy && copies[0]) { foreach(var c in copies) if(c) { Mist(c.transform.position+Vector3.up*2,9,2.5f,Night,2);Mist(c.transform.position+Vector3.up*3.5f,5,2,Night,1.6f); } DropCopies(); }
            if(copy && copyMaterial) copyMaterial.SetFloat("_Dissolve",Mathf.Clamp01(1-AnomalyActs.Warned(m,now)*2.6f));
            for(int k=0;k<3;k++)
            {
                bool aimed=copy && m.Yaw[k]!=AnomalyActs.Unset;float since=copy ? (float)(now-AnomalyActs.CopyAt(m,k)) : 0;
                Vector3 from=copy ? AnomalyActs.Copy(s,m,k) : Vector3.zero;
                if(copy) Lay(copyPools[k],from,2.2f,.11f);
                Show(copyPools[k],copy,Violet,1);
                if(aimed)
                {
                    Vector3 to=AnomalyArena.Along(s,from,AnomalyActs.Ahead(m.Yaw[k]));
                    if(since<0) Ribbon(copyLines[k],from,to,AnomalyArena.LineHalf*2,.14f);
                    if(copies[k]) copies[k].transform.rotation=Quaternion.LookRotation(AnomalyActs.Ahead(m.Yaw[k]));
                    if(Once(ref seenCopy[k],AnomalyActs.CopyAt(m,k),now)) { Wall(from,to,2,.6f);Mist(from+Vector3.up*2,8,4,Night);AnomalyVisual.PlayAt(AnomalyAudio.Stroke,from+Vector3.up*2,.9f,.8f+k*.12f); }
                }
                Show(copyLines[k],aimed && since<0,Violet,1,Mathf.Clamp01(1+since/AnomalyActs.CopyLock));
            }
        }
        static void Eye(Mark m,float open,bool run,Vector3 way)
        {
            way.y=0;way=way.sqrMagnitude>.04f ? way.normalized : Vector3.forward;m.Material.SetVector(DirId,new Vector4(way.x,way.z,0,0));
            m.Material.SetFloat(RevealId,.04f+.96f*open);m.Material.SetFloat(LitId,run ? 1 : 0);
        }
        // The look found someone.
        internal void Judge(Vector3 at,bool run)
        {
            for(int i=0;i<3;i++) { Vector3 d=AnomalyActs.Ahead(i*60)*1.9f;Wall(at-d,at+d,3.2f,.7f); }
            Mist(at+Vector3.up,8,3,Night);Burst(at+Vector3.up,run ? Rose : Violet,22,6);
        }
        void RaiseCopies(in AnomalyState s,in AnomalyMove m,AnomalyVisual watcher)
        {
            var skin=watcher ? watcher.Skin : null;if(!skin) return;
            if(!copyMaterial)
            {
                copyMaterial=new Material(Resources.Load<Shader>("Anomalies/AnomalyBody")){color=new Color(.008f,.006f,.016f)};
                copyMaterial.SetColor("_RimColor",Violet);copyMaterial.SetFloat("_Rim",1.7f);copyMaterial.SetFloat("_RimPower",3.2f);copyMaterial.SetFloat("_Smooth",0);
                copyMaterial.SetColor("_DissolveColor",Violet);copyMaterial.SetFloat("_Dissolve",1);
            }
            copyMesh=new Mesh();skin.BakeMesh(copyMesh,true);
            var mats=new Material[Mathf.Max(1,copyMesh.subMeshCount)];for(int i=0;i<mats.Length;i++) mats[i]=copyMaterial;
            for(int k=0;k<3;k++)
            {
                var go=copies[k]=new GameObject("Anomaly copy"){layer=2};go.transform.SetParent(root.transform,false);
                go.transform.SetPositionAndRotation(watcher.transform.position,watcher.transform.rotation);
                var part=new GameObject("Copy body"){layer=2};part.transform.SetPositionAndRotation(skin.transform.position,skin.transform.rotation);part.transform.localScale=skin.transform.lossyScale;
                part.transform.SetParent(go.transform,true);part.AddComponent<MeshFilter>().sharedMesh=copyMesh;part.AddComponent<MeshRenderer>().sharedMaterials=mats;
                Vector3 at=AnomalyActs.Copy(s,m,k);go.transform.SetPositionAndRotation(OnFloor(at),Quaternion.LookRotation(new Vector3(s.Center.x-at.x,0,s.Center.z-at.z)));
            }
        }
        void DropCopies()
        {
            for(int k=0;k<3;k++) { if(copies[k]) Object.Destroy(copies[k]);copies[k]=null; }
            if(copyMesh) Object.Destroy(copyMesh);copyMesh=null;
        }

        // Vorat: the pull, the shadow under the floor and its burst, the breath.
        void DrawStars(in AnomalyMove m,double now,float dt,AnomalyVisual maw)
        {
            bool pull=m.Kind==AnomalyAct.Pull,dive=m.Kind==AnomalyAct.Dive,fire=m.Kind==AnomalyAct.Breath;float warned=m.On ? AnomalyActs.Warned(m,now) : 0;
            bool drawing=pull && now<m.At;
            if(drawing) { Lay(whirl,m.From,AnomalyActs.PullReach,.12f);Lay(snap,m.From,AnomalyActs.PullSnap*1.04f,.17f); }
            Show(whirl,drawing,Ice,Mathf.Clamp01(warned*5),warned);Show(snap,drawing,Ice,Mathf.Clamp01(warned*4),warned*warned);
            if(drawing)
            {
                pullDebt+=dt*(Reduced ? 25 : 110)*(.4f+warned);Vector3 mouth=maw ? maw.Weak : m.From+Vector3.up*1.5f;
                for(;pullDebt>=1;pullDebt--)
                {
                    float a=Random.value*Mathf.PI*2,r=Random.Range(4,AnomalyActs.PullReach);Vector3 at=m.From+new Vector3(Mathf.Cos(a)*r,Random.Range(.2f,3.2f),Mathf.Sin(a)*r);float time=Random.Range(.45f,.9f);
                    stars.Emit(new ParticleSystem.EmitParams{position=at,velocity=(mouth-at)/time,startColor=Color.Lerp(Ice,Color.white,Random.value),startSize=Random.Range(.12f,.38f),startLifetime=time},1);
                }
            }
            if(pull && Once(ref seenPull,m.At,now))
            {
                Frost(m.From,AnomalyActs.PullSnap*.9f,24,2.6f,1.1f);Stars(m.From+Vector3.up,60,11,1.5f);Mist(m.From+Vector3.up,16,5,Abyss,2.6f);
                AnomalyVisual.PlayAt(AnomalyAudio.Slam,m.From,1,1);AnomalyVisual.Shake(.18f,.35f,m.From,24);
            }
            bool under=dive && now<m.At;
            Vector3 shadow=maw ? maw.transform.position : m.From;float close=under ? 1-Mathf.Clamp01((float)(m.At-now)/AnomalyActs.DiveLock) : 0;
            if(under) Lay(deep,close>0 ? m.From : shadow,AnomalyActs.DiveRadius*1.15f*Mathf.Clamp01(warned*6),.14f);
            Show(deep,under,Ice,1,close);
            if(under && Random.value<dt*14) Mist(OnFloor(shadow,.2f),1,1,Abyss,1.3f);
            float run=dive ? AnomalyActs.Done(m,now) : 0;bool ring=dive && now>=m.At;
            if(ring) Lay(crest,m.From,AnomalyActs.WaveRun*1.087f,.16f);
            Show(crest,ring,Ice,Mathf.Clamp01((1-run)*4),run);
            if(dive && Once(ref seenBurst,m.At,now))
            {
                Frost(m.From,AnomalyActs.DiveRadius*.8f,26,3.1f,1.3f);Stars(m.From+Vector3.up,80,13,1.5f);Mist(m.From+Vector3.up,20,6,Abyss,2.8f);
                AnomalyVisual.PlayAt(AnomalyAudio.Slam,m.From,1,.75f);AnomalyVisual.PlayAt(AnomalyAudio.Howl,m.From,.9f,1.2f);AnomalyVisual.Shake(.24f,.5f,m.From,30);
            }
            bool burning=fire && now>=m.At;
            if(fire) { Lay(sweep,m.From,AnomalyActs.BreathLength,.12f);Cone(sweep,m.Turn,AnomalyActs.BreathSweep*.5f+AnomalyActs.BreathHalf); }
            Show(sweep,fire,Ice,burning ? .45f : .9f,warned);
            if(burning) { Lay(breath,m.From,AnomalyActs.BreathLength,.17f);Cone(breath,AnomalyActs.BreathYaw(m,now),AnomalyActs.BreathHalf); }
            Show(breath,burning,Ice,Mathf.Clamp01((1-AnomalyActs.Done(m,now))*6));
            if(!burning) return;
            breathDebt+=dt*(Reduced ? 80 : 420);Vector3 throat=maw ? maw.Weak : m.From+Vector3.up*1.5f;
            for(;breathDebt>=1;breathDebt--)
            {
                Vector3 d=AnomalyActs.Ahead(AnomalyActs.BreathYaw(m,now)+Random.Range(-1f,1f)*AnomalyActs.BreathHalf*.95f);float time=Random.Range(.16f,.34f),far=Random.Range(.6f,AnomalyActs.BreathLength-3);
                // Born all along the cone, so the fire stays in it as it sweeps.
                Vector3 v=d*9+Vector3.Cross(Vector3.up,d)*(m.Side*far*AnomalyActs.BreathSweep*Mathf.Deg2Rad/AnomalyActs.Lasts(m.Kind))+Vector3.up*Random.Range(-1f,1.6f),at=throat+d*far+Random.insideUnitSphere*far*.1f-Vector3.up*far*.06f;
                if(Random.value<.18f) mist.Emit(new ParticleSystem.EmitParams{position=at,velocity=v*.8f,startColor=new Color(.1f,.06f,.34f,.5f),startSize=Random.Range(.8f,1.4f)+far*.13f,startLifetime=time*1.5f,rotation=Random.value*360},1);
                else stars.Emit(new ParticleSystem.EmitParams{position=at,velocity=v,startColor=Color.Lerp(Ice,Random.value<.3f ? Violet : Color.white,Random.value),startSize=Random.Range(.4f,1.1f),startLifetime=time},1);
            }
        }
        static void Cone(Mark m,float yaw,float half)
        {
            Vector3 d=AnomalyActs.Ahead(yaw);m.Material.SetVector(DirId,new Vector4(d.x,d.z,half*Mathf.Deg2Rad,AnomalyActs.BreathNear/AnomalyActs.BreathLength));
        }
    }
}
