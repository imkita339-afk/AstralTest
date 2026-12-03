using Astral.Core;
using UnityEngine;

namespace Astral
{
    // Movement effects for every enemy, on every client, driven by the replicated body (its actual
    // displacement, attack phase and pose). Walkers kick dust at each stride, the infected beetle's wings
    // blur, push air down and shed spores, the drill worm's drill spins hot, throws sparks, chews rock and
    // tears up the ground over its tunnel, the wyrm sheds glowing spores, the mushroom ploughs dirt.
    // Presentation only: never touches the collider, damage or the network state.
    public sealed class EnemyMotionVfx : MonoBehaviour
    {
        AstralEnemy enemy;
        BiomeEnemyVisual biome;
        Vector3 last,velocity;
        bool primed;
        float stride,clock,debt;
        int foot;

        // Beetle wings: one swept fan per wing.
        WingFan[] fans;
        float lastBeat;
        // Drill worm.
        LineRenderer[] helix;
        LineRenderer[] whirl;
        EnemyVfxKit.Halo heat;
        bool tipKnown,tipBuried;
        float sparkDebt,debrisDebt,tunnelDebt,whirlAngle;

        static readonly Color DustColor=new Color(.52f,.48f,.44f,.5f);
        static readonly Color EarthColor=new Color(.2f,.17f,.15f,1);

        public static void Attach(AstralEnemy enemy)
        {
            if(enemy.GetComponent<EnemyMotionVfx>()) return;
            enemy.gameObject.AddComponent<EnemyMotionVfx>().enemy=enemy;
        }

        void LateUpdate()
        {
            if(!enemy || !enemy.IsSpawned || enemy.DeathPresented || AstralSession.SimulationPaused) { HideAll();return; }
            if(!biome) biome=GetComponent<BiomeEnemyVisual>();
            float dt=Time.deltaTime;
            if(dt<=0) return;
            Vector3 position=transform.position;
            Vector3 delta=position-last;last=position;
            if(!primed || delta.sqrMagnitude>9) { primed=true;velocity=Vector3.zero;return; }
            velocity=Vector3.Lerp(velocity,delta/dt,1-Mathf.Exp(-10*dt));
            clock+=dt;
            if(enemy.Spawning || !EnemyVfxKit.Near(position)) { HideAll();return; }
            var kind=enemy.Spec.Archetype;
            if(kind==EnemyArchetype.Karax || enemy.IsAnomaly) { HideAll();return; }
            float size=enemy.Spec.BodySize*(enemy.Boss.Value ? 1.5f : 1);
            Vector3 flat=new Vector3(velocity.x,0,velocity.z);
            float speed=flat.magnitude;
            switch(kind)
            {
                case EnemyArchetype.InfectedBeetle: Beetle(dt,size,speed);break;
                case EnemyArchetype.DrillWorm: DrillWorm(dt,size,speed);break;
                case EnemyArchetype.InfectedWyrm: Wyrm(dt,size,speed);break;
                case EnemyArchetype.MushroomEye: Mushroom(dt,size,speed,flat);break;
                case EnemyArchetype.FlyingStar: Embers(dt,size,speed);break;
                case EnemyArchetype.StarSlime: if(!enemy.HasDistributedBody) Walker(dt,size,speed,flat,kind);break;
                default: Walker(dt,size,speed,flat,kind);break;
            }
        }

        // ---------------------------------------------------------------- walkers
        void Walker(float dt,float size,float speed,Vector3 flat,EnemyArchetype kind)
        {
            if(speed<.25f) return;
            stride+=speed*dt;
            float step=Mathf.Max(.28f,size*.42f);
            if(stride<step) return;
            stride-=step;foot++;
            Vector3 forward=flat/speed,side=Vector3.Cross(Vector3.up,forward);
            float scale=Mathf.Sqrt(size);
            float sign=(foot&1)==0 ? 1 : -1;
            Vector3 at=EnemyVfxKit.Surface(transform.position+side*sign*size*.38f-forward*size*.1f,.06f);
            int puffs=kind==EnemyArchetype.EnergyCube ? 1 : 2;
            for(int i=0;i<puffs;i++)
                EnemyVfxKit.Emit(EnemyVfxKit.Fx.Dust,at+Random.insideUnitSphere*.08f*scale,
                    -forward*Random.Range(.2f,.6f)+side*sign*Random.Range(.1f,.5f)+Vector3.up*Random.Range(.15f,.45f),
                    Random.Range(.55f,.9f),Random.Range(.22f,.38f)*scale,DustColor);
            switch(kind)
            {
                case EnemyArchetype.CoilRobot:
                    // Static crawling off the feet.
                    EnemyVfxKit.Burst(EnemyVfxKit.Fx.Spark,3,at+Vector3.up*.05f,Vector3.up,.9f,new Vector2(1.2f,3),new Vector2(.08f,.2f),
                        new Vector2(.02f,.04f)*scale,new Color(.45f,.75f,1,1),new Color(.85f,.95f,1,1));
                    break;
                case EnemyArchetype.CleanerCrab:
                    if((foot%3)==0) EnemyVfxKit.Emit(EnemyVfxKit.Fx.Dust,transform.position+Vector3.up*size*.7f-forward*size*.4f,
                        Vector3.up*Random.Range(.5f,.9f)-forward*.3f,Random.Range(.8f,1.2f),.3f*scale,new Color(.82f,.84f,.86f,.22f));
                    break;
                case EnemyArchetype.EnergyCube:
                    EnemyVfxKit.Burst(EnemyVfxKit.Fx.Mote,4,at+Vector3.up*.1f,Vector3.up,.7f,new Vector2(.4f,1.1f),new Vector2(.35f,.7f),
                        new Vector2(.04f,.08f)*scale,new Color(.4f,.8f,1,.9f),new Color(.75f,.95f,1,.9f),size*.3f);
                    break;
                case EnemyArchetype.StarSlime:
                    // Goo flicks off the rim and a glistening drop or two lands behind.
                    EnemyVfxKit.Burst(EnemyVfxKit.Fx.Spark,3,at+Vector3.up*size*.2f,Vector3.up-forward*.6f+side*sign*.4f,.5f,new Vector2(1.4f,2.6f),new Vector2(.3f,.5f),
                        new Vector2(.04f,.07f)*scale,new Color(.5f,.28f,.78f,.8f),new Color(.75f,.5f,1,.8f));
                    break;
            }
        }

        void Embers(float dt,float size,float speed)
        {
            float rate=(6+Mathf.Min(speed,5)*4)*EnemyVfxKit.Budget;
            debt+=rate*dt;
            Vector3 center=enemy.CombatCenter;
            while(debt>=1)
            {
                debt--;
                EnemyVfxKit.Emit(EnemyVfxKit.Fx.Mote,center+Random.insideUnitSphere*size*.4f,-velocity*.25f+Random.insideUnitSphere*.35f+Vector3.up*.25f,
                    Random.Range(.5f,1),Random.Range(.04f,.08f)*Mathf.Sqrt(size),Color.Lerp(new Color(1,.68f,.3f,.9f),new Color(1,.9f,.6f,.9f),Random.value));
            }
        }

        // ---------------------------------------------------------------- infected beetle
        sealed class WingFan
        {
            const int Samples=11;
            readonly Mesh mesh;
            readonly Transform node;
            readonly MeshRenderer renderer;
            readonly MaterialPropertyBlock block=new MaterialPropertyBlock();
            readonly Vector3[] vertices=new Vector3[Samples*2];
            static readonly int PhaseId=Shader.PropertyToID("_Phase"),TintId=Shader.PropertyToID("_Tint"),IntensityId=Shader.PropertyToID("_Intensity");
            public Vector3 Tip,LastTip;
            public WingFan(Transform owner)
            {
                var go=new GameObject("Wing beat blur"){layer=2};
                node=go.transform;node.SetParent(owner,false);
                mesh=new Mesh{name="Wing beat blur"};mesh.MarkDynamic();
                var uv=new Vector2[Samples*2];var triangles=new int[(Samples-1)*6];
                for(int i=0;i<Samples;i++)
                {
                    float u=i/(Samples-1f);
                    uv[i*2]=new Vector2(0,u);uv[i*2+1]=new Vector2(1,u);
                    if(i==Samples-1) continue;
                    int t=i*6,a=i*2;
                    triangles[t]=a;triangles[t+1]=a+1;triangles[t+2]=a+3;triangles[t+3]=a;triangles[t+4]=a+3;triangles[t+5]=a+2;
                }
                mesh.vertices=vertices;mesh.uv=uv;mesh.triangles=triangles;
                go.AddComponent<MeshFilter>().sharedMesh=mesh;
                renderer=go.AddComponent<MeshRenderer>();renderer.sharedMaterial=EnemyVfxKit.Wing;
                renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;renderer.receiveShadows=false;
            }
            public bool Update(AuthoredBeetleRig rig,int wing,float beat,Color tint,float intensity)
            {
                bool any=false;
                for(int i=0;i<Samples;i++)
                {
                    float b=Mathf.Lerp(-1,1,i/(Samples-1f));
                    if(!rig.WingSpan(wing,b,out var root,out var tip)) return Show(false);
                    // The root of the blur sits a little out along the span: the base of the wing barely moves.
                    vertices[i*2]=node.InverseTransformPoint(Vector3.Lerp(root,tip,.08f));
                    vertices[i*2+1]=node.InverseTransformPoint(Vector3.LerpUnclamped(root,tip,1.04f));
                    any=true;
                }
                if(!any) return Show(false);
                rig.WingSpan(wing,beat,out _,out var now);
                LastTip=Tip;Tip=now;
                mesh.vertices=vertices;mesh.RecalculateBounds();
                block.SetFloat(PhaseId,(beat+1)*.5f);block.SetColor(TintId,tint);block.SetFloat(IntensityId,intensity);
                renderer.SetPropertyBlock(block);
                return Show(true);
            }
            public bool Show(bool on) { if(renderer.enabled!=on) renderer.enabled=on;return on; }
            public void Destroy() { if(node) Object.Destroy(node.gameObject);if(mesh) Object.Destroy(mesh); }
        }

        void Beetle(float dt,float size,float speed)
        {
            var rig=biome ? biome.Beetle : null;
            if(rig==null || rig.WingCount==0) { HideFans();return; }
            if(fans==null || fans.Length!=rig.WingCount)
            {
                HideFans();
                fans=new WingFan[rig.WingCount];
                for(int i=0;i<fans.Length;i++) fans[i]=new WingFan(transform);
            }
            var state=enemy.Attack.Value;
            bool winding=state.Phase==EnemyAttackPhase.Windup;
            float beat=rig.WingBeat;
            float scale=Mathf.Sqrt(size);
            // Thin-film wings: a cool green-violet sheen, a little brighter while the beetle winds up.
            var tint=new Color(.55f,.95f,.72f,1);
            float intensity=(winding ? .34f : .22f)*(EnemyVfxKit.Reduced ? .7f : 1);
            for(int i=0;i<fans.Length;i++) fans[i].Update(rig,i,beat,tint,intensity);

            // Each downstroke (the beat passing level on its way down) pushes a breath of air.
            bool down=lastBeat>0 && beat<=0;
            lastBeat=beat;
            Vector3 body=enemy.CombatCenter;
            if(down)
            {
                float ground=EnemyVfxKit.Ground(body);
                float height=body.y-ground;
                if(height<3.2f)
                {
                    float strength=Mathf.Clamp01(1.25f-height/3.2f);
                    Vector3 under=new Vector3(body.x,ground+.06f,body.z);
                    int puffs=Mathf.RoundToInt(5*strength*EnemyVfxKit.Budget);
                    for(int k=0;k<puffs;k++)
                    {
                        float a=Random.value*Mathf.PI*2;
                        Vector3 out_=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                        EnemyVfxKit.Emit(EnemyVfxKit.Fx.Dust,under+out_*size*Random.Range(.15f,.45f),out_*Random.Range(1.2f,2.4f)*scale+Vector3.up*.15f,
                            Random.Range(.45f,.75f),Random.Range(.22f,.4f)*scale,new Color(DustColor.r,DustColor.g,DustColor.b,.26f*strength+.06f));
                    }
                    // A faint ring of air rolling outward.
                    int ring=Mathf.RoundToInt(10*EnemyVfxKit.Budget);
                    float spin=Random.value*6.28f;
                    for(int k=0;k<ring;k++)
                    {
                        float a=spin+k*Mathf.PI*2/ring;
                        Vector3 out_=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                        EnemyVfxKit.Emit(EnemyVfxKit.Fx.Mote,under+out_*size*.25f+Vector3.up*.05f,out_*3.2f*scale,.32f,.09f*scale,new Color(.7f,.95f,.85f,.16f*strength));
                    }
                }
                // Wind peels off the wing tips.
                foreach(var fan in fans)
                {
                    Vector3 sweep=(fan.Tip-fan.LastTip)/Mathf.Max(dt,.001f);
                    EnemyVfxKit.Burst(EnemyVfxKit.Fx.Spark,2,fan.Tip,sweep.sqrMagnitude>.01f ? sweep : Vector3.down,.25f,new Vector2(1.5f,3),
                        new Vector2(.1f,.18f),new Vector2(.025f,.04f)*scale,new Color(.75f,1,.9f,.3f),new Color(.9f,.85f,1,.3f));
                }
            }
            // Infected spores trickle off the body, more when it flies fast.
            debt+=(2.5f+speed*2.2f)*EnemyVfxKit.Budget*dt;
            while(debt>=1)
            {
                debt--;
                EnemyVfxKit.Emit(EnemyVfxKit.Fx.Mote,body+Random.insideUnitSphere*size*.3f,-velocity*.2f+Random.insideUnitSphere*.25f+Vector3.down*.18f,
                    Random.Range(1,1.8f),Random.Range(.035f,.06f)*scale,Color.Lerp(new Color(.78f,.5f,1,.7f),new Color(.6f,1,.65f,.7f),Random.value*.6f));
            }
        }
        void HideFans()
        {
            if(fans==null) return;
            foreach(var fan in fans) fan.Destroy();
            fans=null;
        }

        // ---------------------------------------------------------------- drill worm
        // The fair warning that replaces the ground marker: for the last second before the worm breaks out,
        // the ground over its breach heaves. Pebbles hop and dust seeps across the whole damage area, growing
        // stronger; where the head will surface the soil bulges, cracks glow and sparks spit up.
        const float RumbleLead=1;
        float rumbleDebt,crackDebt;
        void Rumble(float dt,float size)
        {
            if(!enemy.DrillEmergence(out var point,out var surfacing,out double at,out float radius)) return;
            float lead=(float)(at-enemy.NetworkManager.ServerTime.Time);
            if(lead>RumbleLead || lead<-.05f) return;
            float k=Mathf.Clamp01(1-lead/RumbleLead);
            float scale=Mathf.Sqrt(size);
            float budget=Mathf.Max(.6f,EnemyVfxKit.Budget);   // a gameplay cue: kept even with reduced effects
            Vector3 center=EnemyVfxKit.Surface(point,.05f),mouth=EnemyVfxKit.Surface(surfacing,.05f);
            rumbleDebt+=(14+46*k)*budget*dt;
            while(rumbleDebt>=1)
            {
                rumbleDebt--;
                Vector2 r=Random.insideUnitCircle*radius;
                Vector3 p=EnemyVfxKit.Surface(point+new Vector3(r.x,0,r.y),.05f);
                EnemyVfxKit.Emit(EnemyVfxKit.Fx.Debris,p,Vector3.up*Random.Range(.8f,1.6f+2.2f*k)+Random.insideUnitSphere*.3f,Random.Range(.25f,.45f),
                    Random.Range(.04f,.09f)*scale,Color.Lerp(EarthColor,EarthColor*1.8f,Random.value));
                if(Random.value<.55f)
                    EnemyVfxKit.Emit(EnemyVfxKit.Fx.Dust,p,Vector3.up*Random.Range(.25f,.7f)+Random.insideUnitSphere*.2f,Random.Range(.6f,1),
                        Random.Range(.3f,.55f)*scale*(.7f+.5f*k),DustColor);
            }
            // The breaking point itself: a bulge of soil, a hot glow through the cracks, sparks from the bit below.
            crackDebt+=(10+40*k)*budget*dt;
            while(crackDebt>=1)
            {
                crackDebt--;
                Vector2 r=Random.insideUnitCircle*size*.45f;
                Vector3 p=mouth+new Vector3(r.x,0,r.y);
                EnemyVfxKit.Emit(EnemyVfxKit.Fx.Debris,p,(Vector3.up*Random.Range(1.6f,2.6f+3*k)+new Vector3(r.x,0,r.y)*2)*scale,Random.Range(.35f,.6f),Random.Range(.06f,.12f)*scale,EarthColor);
                if(k>.35f && Random.value<.5f)
                    EnemyVfxKit.Emit(EnemyVfxKit.Fx.Spark,p,(Vector3.up*Random.Range(2.5f,5)+Random.insideUnitSphere*1.2f)*scale,Random.Range(.15f,.3f),Random.Range(.025f,.045f)*scale,
                        Color.Lerp(new Color(1,.45f,.12f,1),new Color(1,.85f,.45f,1),Random.value));
            }
            if(Random.value<dt*(3+12*k))
                EnemyVfxKit.Emit(EnemyVfxKit.Fx.Flash,mouth+Vector3.up*.05f,Vector3.zero,.18f,size*(.5f+.9f*k),new Color(1,.42f,.12f,.35f+.45f*k));
            // The camera trembles a little when it happens close to the local hero.
            if(k>.5f && Random.value<dt*4)
            {
                var local=AstralPlayer.Local;var view=Camera.main ? Camera.main.GetComponent<OrbitCamera>() : null;
                if(local && view && view.Target==local.transform && Vector3.Distance(local.transform.position,center)<radius+6)
                    view.Shake(.015f+.02f*k,.12f,Random.insideUnitSphere);
            }
        }

        void DrillWorm(float dt,float size,float speed)
        {
            Rumble(dt,size);
            var skin=biome ? biome.WormSkin : null;
            var frame=skin?.DrillFrame;
            if(skin==null || !frame || !skin.DrillShape(out var tipLocal,out var baseLocal,out float radiusLocal)) { HideDrill();CrawlDust(dt,size,speed);return; }
            EnsureDrill();
            float spin=biome.DrillSpin;
            float fast=Mathf.Clamp01((spin-100)/1080f);
            Vector3 tip=frame.TransformPoint(tipLocal),basis=frame.TransformPoint(baseLocal);
            Vector3 axis=tip-basis;float length=axis.magnitude;
            if(length<1e-4f) { HideDrill();return; }
            axis/=length;
            float radius=radiusLocal*frame.lossyScale.x;
            // The spinner's own axes turn with the drill, so everything wound around them turns with it.
            var spinner=skin.Spinner;
            Vector3 x=Vector3.ProjectOnPlane(spinner.right,axis).normalized,y=Vector3.Cross(axis,x);
            // A frame that does not turn with the bit, for the spin blur.
            Vector3 bx=Vector3.ProjectOnPlane(frame.up,axis).normalized,by=Vector3.Cross(axis,bx);
            whirlAngle+=dt*(5+17*fast);
            float scale=Mathf.Sqrt(size);
            float glow=Mathf.Lerp(.32f,1,fast);

            // Flute highlights: three hot ribbons wound around the cone. As the drill turns they run toward the tip.
            for(int s=0;s<helix.Length;s++)
            {
                var line=helix[s];
                line.enabled=!EnemyVfxKit.Reduced || s==0;
                if(!line.enabled) continue;
                int n=line.positionCount;
                for(int k=0;k<n;k++)
                {
                    float u=k/(n-1f);
                    float a=u*2.3f*Mathf.PI*2+s*Mathf.PI*2/helix.Length;
                    float r=radius*(1-u*.9f)*1.06f+radius*.03f;
                    line.SetPosition(k,Vector3.Lerp(basis,tip,u)+(x*Mathf.Cos(a)+y*Mathf.Sin(a))*r);
                }
                line.widthMultiplier=radius*.16f*(1+fast*.6f);
                line.colorGradient=EnemyVfxKit.Gradient((0,new Color(.45f,.65f,1,.25f*glow)),(.45f,new Color(1,.5f,.16f,.75f*glow)),(1,new Color(1,.92f,.75f,glow)));
            }
            // Spin blur: two bright arcs whipping around the drill's base, faster than the eye follows.
            for(int s=0;s<whirl.Length;s++)
            {
                var line=whirl[s];
                line.enabled=fast>.05f;
                if(!line.enabled) continue;
                int n=line.positionCount;
                // The true turn is too fast to follow; a readable two-to-three turns a second reads as speed.
                float start=s*Mathf.PI+whirlAngle;
                Vector3 center=Vector3.Lerp(basis,tip,.18f);
                for(int k=0;k<n;k++)
                {
                    float a=start-k/(n-1f)*Mathf.PI*.85f;
                    line.SetPosition(k,center+(bx*Mathf.Cos(a)+by*Mathf.Sin(a))*radius*1.32f);
                }
                line.widthMultiplier=radius*.22f;
                line.colorGradient=EnemyVfxKit.Gradient((0,new Color(1,1,1,.7f*fast)),(.3f,new Color(.85f,.92f,1,.45f*fast)),(1,new Color(.7f,.85f,1,0)));
            }
            // The tip glows with friction heat.
            float flicker=.85f+.15f*Mathf.Sin(Time.time*47)+.1f*Mathf.Sin(Time.time*31);
            heat.Show(tip,radius*(2.2f+fast*2.4f),new Color(1,.48f,.14f,1),(.25f+fast*1.1f)*flicker);

            // Sparks thrown off the flutes, tangent to the turn.
            float ground=EnemyVfxKit.Ground(tip);
            float clearance=tip.y-ground;
            bool biting=clearance<radius*1.6f+.12f*size;
            sparkDebt+=(9+fast*70+(biting ? 45 : 0))*EnemyVfxKit.Budget*dt;
            while(sparkDebt>=1)
            {
                sparkDebt--;
                float u=Random.Range(.25f,1);float a=Random.value*Mathf.PI*2;
                Vector3 radial=x*Mathf.Cos(a)+y*Mathf.Sin(a);
                Vector3 tangent=Vector3.Cross(axis,radial)*Mathf.Sign(spin);
                Vector3 at=Vector3.Lerp(basis,tip,u)+radial*radius*(1-u*.9f);
                if(at.y<ground) continue;
                EnemyVfxKit.Emit(EnemyVfxKit.Fx.Spark,at,(tangent*Random.Range(3,7.5f)*(.5f+fast)+radial*Random.Range(.5f,2.5f)-axis*Random.Range(0,2f)+Vector3.up*1.2f)*scale,
                    Random.Range(.18f,.42f),Random.Range(.025f,.05f)*scale,Color.Lerp(new Color(1,.45f,.12f,1),new Color(1,.85f,.45f,1),Random.value));
            }
            // Biting into the ground: rock and dust fly, and a slow vortex of dust is dragged around the bit.
            if(biting)
            {
                Vector3 mouth=new Vector3(tip.x,ground+.05f,tip.z);
                debrisDebt+=(14+fast*46)*EnemyVfxKit.Budget*dt;
                while(debrisDebt>=1)
                {
                    debrisDebt--;
                    Vector2 r=Random.insideUnitCircle.normalized;Vector3 out_=new Vector3(r.x,0,r.y);
                    Vector3 swirl=Vector3.Cross(Vector3.up,out_)*Mathf.Sign(spin);
                    EnemyVfxKit.Emit(EnemyVfxKit.Fx.Debris,mouth+out_*radius*.6f,(Vector3.up*Random.Range(2,4.6f)+out_*Random.Range(.8f,2.6f)+swirl*Random.Range(.5f,2))*scale,
                        Random.Range(.55f,1),Random.Range(.07f,.16f)*scale,Color.Lerp(EarthColor,EarthColor*1.6f,Random.value));
                    if(Random.value<.6f)
                        EnemyVfxKit.Emit(EnemyVfxKit.Fx.Dust,mouth+out_*radius,(out_*Random.Range(.4f,1.2f)+swirl*Random.Range(1,2.2f)+Vector3.up*Random.Range(.4f,1))*scale,
                            Random.Range(.7f,1.2f),Random.Range(.35f,.7f)*scale,DustColor);
                }
            }
            // Crossing the surface (diving in, breaking out) bursts the ground open.
            bool buried=clearance<0;
            if(tipKnown && buried!=tipBuried) Breach(new Vector3(tip.x,ground,tip.z),size,buried ? -axis : axis);
            tipKnown=true;tipBuried=buried;
            // Underground, the tunnel heaves the surface above the head.
            Vector3 headPoint=frame.position;
            float headGround=EnemyVfxKit.Ground(headPoint);
            if(headPoint.y<headGround-.1f)
            {
                tunnelDebt+=(10+speed*6)*EnemyVfxKit.Budget*dt;
                Vector3 above=new Vector3(headPoint.x,headGround+.04f,headPoint.z);
                while(tunnelDebt>=1)
                {
                    tunnelDebt--;
                    Vector3 jitter=Random.insideUnitSphere*size*.35f;jitter.y=0;
                    EnemyVfxKit.Emit(EnemyVfxKit.Fx.Debris,above+jitter,(Vector3.up*Random.Range(1.4f,3.2f)+jitter*2)*scale,Random.Range(.4f,.75f),Random.Range(.05f,.1f)*scale,EarthColor);
                    if(Random.value<.8f) EnemyVfxKit.Emit(EnemyVfxKit.Fx.Dust,above+jitter,Vector3.up*Random.Range(.3f,.8f)+jitter,Random.Range(.8f,1.3f),Random.Range(.4f,.75f)*scale,DustColor);
                }
            }
            CrawlDust(dt,size,speed);
        }

        void Breach(Vector3 point,float size,Vector3 way)
        {
            float scale=Mathf.Sqrt(size);
            EnemyVfxKit.Burst(EnemyVfxKit.Fx.Debris,26,point+Vector3.up*.05f,Vector3.up+way*.4f,.75f,new Vector2(2.5f,6)*scale,new Vector2(.6f,1.2f),new Vector2(.06f,.15f)*scale,EarthColor,EarthColor*1.7f,size*.2f);
            int ring=Mathf.RoundToInt(14*EnemyVfxKit.Budget);
            for(int k=0;k<ring;k++)
            {
                float a=k*Mathf.PI*2/ring+Random.value*.3f;
                Vector3 out_=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                EnemyVfxKit.Emit(EnemyVfxKit.Fx.Dust,point+out_*size*.3f+Vector3.up*.08f,(out_*Random.Range(2,3.4f)+Vector3.up*Random.Range(.3f,.9f))*scale,Random.Range(.9f,1.4f),Random.Range(.5f,.85f)*scale,DustColor);
            }
            EnemyVfxKit.Burst(EnemyVfxKit.Fx.Spark,12,point+Vector3.up*.1f,Vector3.up,.8f,new Vector2(3,7)*scale,new Vector2(.2f,.45f),new Vector2(.03f,.05f)*scale,new Color(1,.5f,.15f,1),new Color(1,.85f,.5f,1));
        }

        void EnsureDrill()
        {
            if(helix!=null) return;
            helix=new LineRenderer[3];
            for(int i=0;i<helix.Length;i++) helix[i]=EnemyVfxKit.Ribbon("Drill flute glint",transform,18);
            whirl=new LineRenderer[2];
            for(int i=0;i<whirl.Length;i++) whirl[i]=EnemyVfxKit.Ribbon("Drill spin blur",transform,10);
            heat=new EnemyVfxKit.Halo("Drill heat",transform);
        }
        void HideDrill()
        {
            if(helix!=null) foreach(var line in helix) if(line) line.enabled=false;
            if(whirl!=null) foreach(var line in whirl) if(line) line.enabled=false;
            heat?.Hide();
            tipKnown=false;
        }

        // A long body sliding near the ground drags dust out from under its segments.
        void CrawlDust(float dt,float size,float speed)
        {
            var segments=biome ? biome.WormSegments : null;
            if(segments==null || segments.Length==0 || speed<.4f) return;
            stride+=speed*dt;
            float step=Mathf.Max(.2f,size*.3f);
            float scale=Mathf.Sqrt(size);
            while(stride>=step)
            {
                stride-=step;
                var segment=segments[Random.Range(0,segments.Length)];
                if(!segment) continue;
                Vector3 p=segment.position;
                float ground=EnemyVfxKit.Ground(p);
                if(p.y-ground>size*.55f || p.y<ground-.1f) continue;
                Vector3 side=Vector3.Cross(Vector3.up,segment.forward).normalized*(Random.value<.5f ? -1 : 1);
                EnemyVfxKit.Emit(EnemyVfxKit.Fx.Dust,new Vector3(p.x,ground+.06f,p.z)+side*size*.22f,(side*Random.Range(.3f,.8f)+Vector3.up*.25f)*scale,
                    Random.Range(.6f,1),Random.Range(.25f,.42f)*scale,DustColor);
            }
        }

        // ---------------------------------------------------------------- mycelium wyrm
        void Wyrm(float dt,float size,float speed)
        {
            var segments=biome ? biome.WormSegments : null;
            var head=biome ? biome.WormHead : null;
            if(segments==null || segments.Length==0 || !head) return;
            float scale=Mathf.Sqrt(size);
            debt+=(5+Mathf.Min(speed,6)*3.2f)*EnemyVfxKit.Budget*dt;
            while(debt>=1)
            {
                debt--;
                var from=Random.value<.2f ? head : segments[Random.Range(0,segments.Length)];
                if(!from) continue;
                Vector3 p=from.position+Random.insideUnitSphere*size*.18f;
                EnemyVfxKit.Emit(EnemyVfxKit.Fx.Mote,p,Random.insideUnitSphere*.3f+Vector3.down*.12f-velocity*.08f,Random.Range(1.2f,2.4f),Random.Range(.035f,.07f)*scale,
                    Color.Lerp(new Color(.75f,.5f,1,.75f),new Color(.55f,1,.85f,.75f),Random.value));
            }
            // Skimming low during its charge, it ploughs dust.
            if(enemy.Attack.Value.Phase==EnemyAttackPhase.Executing) CrawlDust(dt,size,speed);
        }

        // ---------------------------------------------------------------- mushroom eye
        void Mushroom(float dt,float size,float speed,Vector3 flat)
        {
            var creature=biome ? biome.Creature : null;
            float burrow=creature!=null ? creature.Burrow : 0;
            if(burrow<.3f || speed<.3f) return;
            Vector3 forward=flat/speed,side=Vector3.Cross(Vector3.up,forward);
            float scale=Mathf.Sqrt(size);
            Vector3 bow=EnemyVfxKit.Surface(transform.position+forward*size*.45f,.05f);
            debt+=(10+speed*7)*burrow*EnemyVfxKit.Budget*dt;
            while(debt>=1)
            {
                debt--;
                float s=Random.value<.5f ? -1 : 1;
                // The cap ploughs a furrow: soil curls off both sides of the bow wave.
                EnemyVfxKit.Emit(EnemyVfxKit.Fx.Debris,bow+side*s*size*Random.Range(.1f,.35f),(side*s*Random.Range(1,2.4f)+Vector3.up*Random.Range(1.6f,3)+forward*Random.Range(0,1))*scale,
                    Random.Range(.45f,.8f),Random.Range(.05f,.1f)*scale,Color.Lerp(EarthColor,EarthColor*1.7f,Random.value));
                if(Random.value<.45f)
                    EnemyVfxKit.Emit(EnemyVfxKit.Fx.Dust,bow-forward*size*.3f+side*s*size*.3f,(side*s*.5f+Vector3.up*.35f)*scale,Random.Range(.8f,1.3f),Random.Range(.3f,.55f)*scale,DustColor);
                if(Random.value<.15f)
                    EnemyVfxKit.Emit(EnemyVfxKit.Fx.Mote,bow+Vector3.up*size*.3f,Random.insideUnitSphere*.3f+Vector3.up*.2f,Random.Range(1,1.8f),.05f*scale,new Color(.85f,.55f,1,.7f));
            }
        }

        void HideAll()
        {
            HideDrill();
            if(fans!=null) foreach(var fan in fans) fan.Show(false);
        }

        void OnDestroy()
        {
            HideFans();
            if(helix!=null) foreach(var line in helix) if(line) Destroy(line.gameObject);
            if(whirl!=null) foreach(var line in whirl) if(line) Destroy(line.gameObject);
            heat?.Destroy();
        }
    }
}
