using Astral.Core;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Rendering;

namespace Astral
{
    // Client presentation of EnemyHazards: every client rebuilds each hazard from its replicated description
    // and the server clock. Built from the shared EnemyVfxKit emitters (pooled particle systems), one light
    // quad and at most one line per hazard, so a volley stays cheap. Presentation only.
    internal static class EnemyHazardVfx
    {
        internal static void Play(EnemyHazard hazard)
        {
            var go=new GameObject("Enemy hazard "+hazard.Kind){layer=2};
            if(SectorWorld.Instance && SectorWorld.Instance.EffectsRoot) go.transform.SetParent(SectorWorld.Instance.EffectsRoot,false);
            go.AddComponent<HazardView>().Begin(hazard);
        }

        internal static Color Tint(byte style) => (EnemyArchetype)style switch
        {
            EnemyArchetype.FlyingStar => new Color(1,.82f,.4f,1),
            EnemyArchetype.EnergyCube => new Color(.35f,.85f,1,1),
            EnemyArchetype.StarSlime => new Color(.72f,.55f,1,1),
            EnemyArchetype.InfectedWyrm => new Color(.68f,1,.3f,1),
            EnemyArchetype.InfectedBeetle => new Color(.5f,1,.18f,1),
            EnemyArchetype.DrillWorm => new Color(1,.55f,.22f,1),
            EnemyArchetype.CleanerCrab => new Color(.5f,.92f,1,1),
            EnemyArchetype.MushroomEye => new Color(.8f,.4f,1,1),
            EnemyArchetype.CoilRobot => new Color(.45f,.68f,1,1),
            EnemyArchetype.Cibarius => new Color(.66f,.9f,.38f,1),
            EnemyArchetype.Karax => new Color(.72f,.5f,1,1),
            EnemyArchetype.KaraxHound => new Color(.42f,.86f,1,1),
            EnemyArchetype.KaraxShield => new Color(1,.78f,.32f,1),
            EnemyArchetype.KaraxCrystalbearer => new Color(.74f,.4f,1,1),
            EnemyArchetype.AnomalyBent => new Color(1,.96f,.9f,1),
            EnemyArchetype.AnomalyWatcher => new Color(.62f,.66f,1,1),
            EnemyArchetype.AnomalyMaw => new Color(.45f,.85f,1,1),
            _ => new Color(1,.5f,.3f,1)
        };
        internal static Color Hot(byte style) => Color.Lerp(Tint(style),Color.white,.55f);
        internal static Color Faded(Color c,float a) { c.a=a;return c; }

        static AstralPlayer[] players=new AstralPlayer[0];
        static int playersFrame=-1;
        // One player lookup per frame, shared by every hazard in flight.
        internal static AstralPlayer[] Players
        {
            get
            {
                if(playersFrame!=Time.frameCount) { playersFrame=Time.frameCount;players=Object.FindObjectsByType<AstralPlayer>(FindObjectsSortMode.None); }
                return players;
            }
        }

        internal static double Now => NetworkManager.Singleton ? NetworkManager.Singleton.ServerTime.Time : Time.timeAsDouble;

        // A flat light disc lying on the ground (markers, cloud floors).
        internal sealed class Disc
        {
            readonly Transform node;
            readonly MeshRenderer renderer;
            readonly MaterialPropertyBlock block=new MaterialPropertyBlock();
            static readonly int TintId=Shader.PropertyToID("_Tint"),IntensityId=Shader.PropertyToID("_Intensity");
            internal Disc(string name,Transform parent)
            {
                var go=new GameObject(name){layer=2};node=go.transform;node.SetParent(parent,false);
                go.AddComponent<MeshFilter>().sharedMesh=EnemyVfxKit.Quad;
                renderer=go.AddComponent<MeshRenderer>();renderer.sharedMaterial=EnemyVfxKit.Glow;
                renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;
                renderer.lightProbeUsage=LightProbeUsage.Off;renderer.reflectionProbeUsage=ReflectionProbeUsage.Off;
                go.SetActive(false);
            }
            internal void Show(Vector3 ground,float radius,Color color,float intensity,float spin=0)
            {
                if(radius<=.01f || intensity<=.005f) { Hide();return; }
                if(!node.gameObject.activeSelf) node.gameObject.SetActive(true);
                node.SetPositionAndRotation(ground+Vector3.up*.06f,Quaternion.Euler(90,spin,0));
                node.localScale=Vector3.one*radius*2;
                block.SetColor(TintId,color);block.SetFloat(IntensityId,intensity);renderer.SetPropertyBlock(block);
            }
            internal void Hide() { if(node && node.gameObject.activeSelf) node.gameObject.SetActive(false); }
        }
    }

    sealed class HazardView : MonoBehaviour
    {
        EnemyHazard h;
        Color tint,hot;
        EnemyVfxKit.Halo core;
        EnemyHazardVfx.Disc disc;
        LineRenderer line;
        Vector3 last;
        bool started,finished;
        float debt,seed;
        // The coil robot's lightning: a jagged bolt from the sky onto the mark, flickering out.
        LineRenderer lightning;
        float lightningAge=-1;

        internal void Begin(EnemyHazard hazard)
        {
            h=hazard;tint=EnemyHazardVfx.Tint(h.Style);hot=EnemyHazardVfx.Hot(h.Style);seed=Random.value*100;
            last=h.Origin;
            switch(h.Kind)
            {
                case HazardKind.Bolt:
                case HazardKind.Lob:
                    core=new EnemyVfxKit.Halo("Hazard core",transform);
                    if(h.Kind==HazardKind.Bolt)
                    {
                        line=EnemyVfxKit.Ribbon("Hazard streak",transform,2);
                        line.widthMultiplier=Mathf.Max(.12f,h.Radius*.9f);
                        line.startColor=EnemyHazardVfx.Faded(tint,0);line.endColor=hot;
                    }
                    break;
                case HazardKind.Cloud:
                case HazardKind.Blast:
                    disc=new EnemyHazardVfx.Disc("Hazard ground",transform);
                    break;
                case HazardKind.Wave:
                    line=EnemyVfxKit.Ribbon("Hazard wave",transform,33);
                    line.loop=true;line.widthMultiplier=Mathf.Max(.25f,h.Speed*.7f);
                    line.startColor=line.endColor=tint;
                    break;
            }
        }

        void Update()
        {
            double now=EnemyHazardVfx.Now;
            if(now>h.EndsAt+1.2 || !NetworkManager.Singleton) { Destroy(gameObject);return; }
            if(lightningAge>=0) Lightning(Time.deltaTime);
            if(now<h.At || finished) return;
            float dt=Mathf.Max(Time.deltaTime,1e-4f);
            float age=(float)(now-h.At);
            switch(h.Kind)
            {
                case HazardKind.Bolt: Bolt(now,age,dt);break;
                case HazardKind.Lob: Lob(age,dt);break;
                case HazardKind.Cloud: Cloud(age,dt);break;
                case HazardKind.Blast: Blast(age,dt);break;
                case HazardKind.Wave: Wave(age);break;
                case HazardKind.Cone: Cone();break;
            }
        }

        void Finish()
        {
            finished=true;
            core?.Hide();disc?.Hide();
            if(line) line.enabled=false;
        }

        // ------------------------------------------------------------ bolt
        void Bolt(double now,float age,float dt)
        {
            float scale=Mathf.Max(.6f,h.Radius/.28f);
            if(!started)
            {
                started=true;
                EnemyVfxKit.Emit(EnemyVfxKit.Fx.Flash,h.Origin,Vector3.zero,.16f,.7f*scale,tint);
                EnemyVfxKit.Burst(EnemyVfxKit.Fx.Spark,6,h.Origin,h.Direction,.5f,new Vector2(2,5),new Vector2(.15f,.3f),new Vector2(.03f,.06f),tint,hot);
            }
            Vector3 position=EnemyHazards.BoltPosition(h,System.Math.Min(now,h.At+h.Duration));
            Vector3 travel=position-last;float length=travel.magnitude;
            bool end=age>=h.Duration;Vector3 stop=position;
            if(length>1e-4f && EnemyHazards.TryWall(last,travel/length,length,Mathf.Min(.15f,h.Radius),out var wall)) { stop=wall.point;end=true; }
            if(!end)
                foreach(var player in EnemyHazardVfx.Players)
                {
                    if(!player || player.Health.Value<=0) continue;
                    if(Vector3.Distance(player.transform.position+Vector3.up*.9f,position)<=h.Radius+.45f) { end=true;stop=position;break; }
                }
            if(end) { Impact(stop,scale);Finish();return; }
            core.Show(position,.55f*scale*(1+.12f*Mathf.Sin(Time.time*30+seed)),hot,1.3f);
            line.enabled=true;
            line.SetPosition(0,position-h.Direction*Mathf.Min(1.4f*scale,h.Speed*age));line.SetPosition(1,position);
            if(EnemyVfxKit.Near(position))
            {
                debt+=28*EnemyVfxKit.Budget*dt;
                while(debt>=1) { debt--;EnemyVfxKit.Emit(EnemyVfxKit.Fx.Mote,position+Random.insideUnitSphere*.12f*scale,-h.Direction*1.2f+Random.insideUnitSphere*.5f,Random.Range(.2f,.38f),Random.Range(.05f,.1f)*scale,tint); }
            }
            last=position;
        }

        void Impact(Vector3 at,float scale)
        {
            EnemyVfxKit.Emit(EnemyVfxKit.Fx.Flash,at,Vector3.zero,.2f,.9f*scale,hot);
            EnemyVfxKit.Burst(EnemyVfxKit.Fx.Spark,10,at,Vector3.zero,1,new Vector2(1.5f,4),new Vector2(.2f,.4f),new Vector2(.03f,.07f),tint,hot);
            if(h.Splash>0)
            {
                AttackImpactVfx.Shock(at,h.Splash,tint);
                EnemyVfxKit.Burst(EnemyVfxKit.Fx.Dust,8,at,Vector3.up,.8f,new Vector2(.6f,1.6f),new Vector2(.5f,.8f),new Vector2(.5f,.9f),EnemyHazardVfx.Faded(tint,.4f),EnemyHazardVfx.Faded(hot,.25f));
            }
        }

        // ------------------------------------------------------------ lob
        void Lob(float age,float dt)
        {
            float t=Mathf.Clamp01(age/Mathf.Max(.05f,h.Duration));
            Vector3 position=Vector3.Lerp(h.Origin,h.Target,t)+Vector3.up*Mathf.Sin(t*Mathf.PI)*h.Speed;
            if(t>=1)
            {
                AttackImpactVfx.Shock(h.Target,h.Radius,tint);
                EnemyVfxKit.Burst(EnemyVfxKit.Fx.Spark,12,h.Target,Vector3.up,.9f,new Vector2(2,5),new Vector2(.3f,.55f),new Vector2(.04f,.08f),tint,hot);
                EnemyVfxKit.Burst(EnemyVfxKit.Fx.Dust,8,h.Target,Vector3.up,.7f,new Vector2(.5f,1.5f),new Vector2(.6f,.9f),new Vector2(.6f,1.1f),EnemyHazardVfx.Faded(tint,.45f),EnemyHazardVfx.Faded(hot,.25f));
                EnemyVfxKit.GroundGlow(h.Target,h.Radius,tint,1.4f);
                Finish();return;
            }
            core.Show(position,.75f*(1+.1f*Mathf.Sin(Time.time*20+seed)),hot,1.2f);
            if(EnemyVfxKit.Near(position))
            {
                debt+=22*EnemyVfxKit.Budget*dt;
                while(debt>=1) { debt--;EnemyVfxKit.Emit(EnemyVfxKit.Fx.Mote,position+Random.insideUnitSphere*.18f,Random.insideUnitSphere*.6f,Random.Range(.25f,.45f),Random.Range(.08f,.14f),tint); }
            }
        }

        // ------------------------------------------------------------ cloud
        void Cloud(float age,float dt)
        {
            float life=Mathf.Max(.1f,h.Duration);
            if(age>=life) { Finish();return; }
            float grow=Mathf.SmoothStep(0,1,Mathf.Clamp01(age/.35f)),fade=Mathf.Clamp01((life-age)/.6f);
            disc.Show(h.Origin,h.Radius*(.55f+.45f*grow),tint,(.45f+.1f*Mathf.Sin(Time.time*3+seed))*fade,age*12+seed);
            if(!EnemyVfxKit.Near(h.Origin,60) || age>life-.5f) return;
            // Soft, slowly turning puffs fill the damage volume; bright spores drift through them.
            debt+=(5+4*h.Radius)*EnemyVfxKit.Budget*dt;
            while(debt>=1)
            {
                debt--;
                Vector2 r=Random.insideUnitCircle*h.Radius*.85f;
                Vector3 at=EnemyVfxKit.Surface(h.Origin+new Vector3(r.x,0,r.y),Random.Range(.3f,1.4f));
                EnemyVfxKit.Emit(EnemyVfxKit.Fx.Dust,at,new Vector3(Random.Range(-.25f,.25f),Random.Range(.1f,.35f),Random.Range(-.25f,.25f)),Random.Range(1.3f,1.9f),Random.Range(1.1f,1.8f),EnemyHazardVfx.Faded(tint,.32f));
                if(Random.value<.55f)
                    EnemyVfxKit.Emit(EnemyVfxKit.Fx.Mote,at+Random.insideUnitSphere*.4f,Vector3.up*Random.Range(.2f,.6f)+Random.insideUnitSphere*.2f,Random.Range(.8f,1.4f),Random.Range(.05f,.09f),hot);
            }
        }

        // ------------------------------------------------------------ delayed blast
        void Blast(float age,float dt)
        {
            float delay=Mathf.Max(.05f,h.Delay),charge=Mathf.Clamp01(age/delay);
            if(age>=delay)
            {
                AttackImpactVfx.Shock(h.Origin,h.Radius,tint);
                var kind=(EnemyArchetype)h.Style;
                if(kind==EnemyArchetype.CoilRobot) { lightningAge=0;Lightning(0); }
                EnemyVfxKit.Emit(EnemyVfxKit.Fx.Flash,h.Origin+Vector3.up*.3f,Vector3.zero,.22f,h.Radius*1.4f,hot);
                EnemyVfxKit.Burst(EnemyVfxKit.Fx.Spark,12,h.Origin,Vector3.up,.6f,new Vector2(3,7),new Vector2(.3f,.55f),new Vector2(.04f,.08f),tint,hot);
                if(kind==EnemyArchetype.DrillWorm)
                    EnemyVfxKit.Burst(EnemyVfxKit.Fx.Debris,10,h.Origin,Vector3.up,.5f,new Vector2(3,6.5f),new Vector2(.6f,1),new Vector2(.12f,.25f),new Color(.32f,.24f,.18f,1),new Color(.55f,.42f,.3f,1),.4f);
                EnemyVfxKit.Burst(EnemyVfxKit.Fx.Dust,7,h.Origin,Vector3.up,.8f,new Vector2(.6f,1.8f),new Vector2(.6f,1),new Vector2(.6f,1.1f),EnemyHazardVfx.Faded(tint,.35f),EnemyHazardVfx.Faded(hot,.2f));
                EnemyVfxKit.GroundGlow(h.Origin,h.Radius,tint,1);
                Finish();return;
            }
            // The marker swells to the real damage radius and pulses faster as the burst nears.
            float pulse=.5f+.5f*Mathf.Sin(Time.time*(6+charge*18)+seed);
            disc.Show(h.Origin,h.Radius*Mathf.Lerp(.3f,1,Mathf.SmoothStep(0,1,charge)),tint,.25f+.45f*charge+.2f*pulse*charge,seed*3);
            var style=(EnemyArchetype)h.Style;
            if(style==EnemyArchetype.InfectedBeetle || style==EnemyArchetype.FlyingStar)
            {
                // A drop falls from above onto the marker in the last part of the delay.
                float fall=Mathf.Clamp01((age-(delay-.4f))/.4f);
                if(fall>0)
                {
                    core??=new EnemyVfxKit.Halo("Hazard drop",transform);
                    Vector3 drop=h.Origin+Vector3.up*Mathf.Lerp(7,0,fall*fall);
                    core.Show(drop,.6f,hot,1.2f);
                    if(Random.value<dt*40*EnemyVfxKit.Budget) EnemyVfxKit.Emit(EnemyVfxKit.Fx.Mote,drop,Vector3.up*2,.25f,.08f,tint);
                }
            }
            else if(EnemyVfxKit.Near(h.Origin) && Random.value<dt*(6+charge*20)*EnemyVfxKit.Budget)
            {
                // Rising motes (spores, sparks, grit) betray the spot.
                Vector2 r=Random.insideUnitCircle*h.Radius*.8f;
                var color=style==EnemyArchetype.DrillWorm ? new Color(.6f,.45f,.3f,.8f) : tint;
                EnemyVfxKit.Emit(style==EnemyArchetype.DrillWorm ? EnemyVfxKit.Fx.Debris : EnemyVfxKit.Fx.Mote,
                    EnemyVfxKit.Surface(h.Origin+new Vector3(r.x,0,r.y),.1f),Vector3.up*Random.Range(.8f,2.2f),Random.Range(.3f,.6f),Random.Range(.05f,.1f),color);
            }
        }

        void Lightning(float dt)
        {
            const float life=.24f;
            lightningAge+=dt;
            if(!lightning)
            {
                lightning=EnemyVfxKit.Ribbon("Coil lightning",transform,12);
            }
            if(lightningAge>=life) { lightning.enabled=false;lightningAge=-1;return; }
            float k=1-lightningAge/life;
            lightning.enabled=Random.value<.85f;
            Color c=Color.Lerp(tint,Color.white,.6f);c.a=k;
            lightning.startColor=c;lightning.endColor=EnemyHazardVfx.Faded(hot,k);
            lightning.widthMultiplier=Mathf.Lerp(.06f,.32f,k);
            Vector3 top=h.Origin+Vector3.up*11+new Vector3(Mathf.Sin(seed)*1.2f,0,Mathf.Cos(seed)*1.2f);
            for(int i=0;i<12;i++)
            {
                float u=i/11f;
                Vector3 p=Vector3.Lerp(top,h.Origin+Vector3.up*.05f,u);
                if(i>0 && i<11) p+=new Vector3(Random.Range(-.45f,.45f),0,Random.Range(-.45f,.45f))*(1-u*.6f);
                lightning.SetPosition(i,p);
            }
        }

        // ------------------------------------------------------------ wave
        void Wave(float age)
        {
            float progress=Mathf.Clamp01(age/Mathf.Max(.05f,h.Duration));
            if(progress>=1) { Finish();return; }
            float radius=Mathf.Max(.2f,h.Radius*progress);
            line.enabled=true;
            Color c=EnemyHazardVfx.Faded(tint,Mathf.Lerp(1,.25f,progress));
            line.startColor=line.endColor=c;
            for(int i=0;i<33;i++)
            {
                float a=i*Mathf.PI*2/33;
                line.SetPosition(i,EnemyVfxKit.Surface(h.Origin+new Vector3(Mathf.Cos(a),0,Mathf.Sin(a))*radius,.15f));
            }
            if(!started)
            {
                started=true;
                AttackImpactVfx.Shock(h.Origin,1.4f,tint);
                EnemyVfxKit.Emit(EnemyVfxKit.Fx.Flash,h.Origin+Vector3.up*.3f,Vector3.zero,.2f,2,hot);
            }
            if(EnemyVfxKit.Near(h.Origin) && Random.value<.7f*EnemyVfxKit.Budget)
            {
                float a=Random.value*Mathf.PI*2;Vector3 radial=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                EnemyVfxKit.Emit(EnemyVfxKit.Fx.Dust,EnemyVfxKit.Surface(h.Origin+radial*radius,.2f),radial*2+Vector3.up*.6f,.5f,Random.Range(.5f,.8f),EnemyHazardVfx.Faded(tint,.4f));
            }
        }

        // ------------------------------------------------------------ cone
        void Cone()
        {
            float spread=Mathf.Clamp(h.Speed/120,.15f,.9f);
            Vector3 forward=new Vector3(h.Direction.x,0,h.Direction.z).normalized;
            EnemyVfxKit.Emit(EnemyVfxKit.Fx.Flash,h.Origin,Vector3.zero,.18f,1.2f,hot);
            EnemyVfxKit.Burst(EnemyVfxKit.Fx.Dust,26,h.Origin,forward,spread,new Vector2(h.Radius*1.2f,h.Radius*2),new Vector2(.45f,.7f),new Vector2(.6f,1.2f),EnemyHazardVfx.Faded(tint,.45f),EnemyHazardVfx.Faded(hot,.3f),.2f);
            EnemyVfxKit.Burst(EnemyVfxKit.Fx.Mote,22,h.Origin,forward,spread,new Vector2(h.Radius*1.4f,h.Radius*2.4f),new Vector2(.3f,.5f),new Vector2(.06f,.12f),tint,hot,.15f);
            Finish();
        }

        void OnDestroy() { core?.Destroy(); }
    }

    // The windup of an enemy's second attack: a light gathers on the body in the attack's colour while motes
    // stream in and a ring closes around it. Distinct from the main windup so players can tell which comes.
    public sealed class EnemyVariantTelegraphVfx : MonoBehaviour
    {
        AstralEnemy enemy;
        EnemyVfxKit.Halo glow;
        LineRenderer ring;
        double windupStart=-1,windupAt;
        float debt;

        internal static void Attach(AstralEnemy enemy)
        {
            if(enemy.GetComponent<EnemyVariantTelegraphVfx>()) return;
            enemy.gameObject.AddComponent<EnemyVariantTelegraphVfx>().enemy=enemy;
        }

        void LateUpdate()
        {
            if(!enemy || !enemy.IsSpawned || enemy.DeathPresented) { Hide();return; }
            var state=enemy.Attack.Value;
            if(state.Variant==0 || state.Phase!=EnemyAttackPhase.Windup) { Hide();windupStart=-1;return; }
            double now=EnemyHazardVfx.Now;
            if(windupStart<0 || windupAt!=state.At) { windupStart=now;windupAt=state.At; }
            float charge=Mathf.Clamp01((float)((now-windupStart)/System.Math.Max(.05,state.At-windupStart)));
            byte style=(byte)enemy.Spec.Archetype;
            Color tint=EnemyHazardVfx.Tint(style),hot=EnemyHazardVfx.Hot(style);
            float size=enemy.Spec.BodySize*(enemy.Boss.Value ? 1.5f : 1);
            Vector3 center=enemy.CombatCenter+Vector3.up*size*.35f;
            glow??=new EnemyVfxKit.Halo("Variant windup glow",transform);
            float pulse=1+.3f*Mathf.Sin(Time.time*(10+charge*22));
            glow.Show(center,(.5f+charge*1.1f)*Mathf.Sqrt(size)*pulse,hot,.5f+charge);
            if(!ring)
            {
                ring=EnemyVfxKit.Ribbon("Variant windup ring",transform,25);
                ring.loop=true;ring.widthMultiplier=.12f;
            }
            ring.enabled=true;ring.startColor=ring.endColor=EnemyHazardVfx.Faded(tint,.4f+.6f*charge);
            float radius=Mathf.Lerp(2.4f,.7f,charge)*size;
            Vector3 feet=enemy.transform.position;
            for(int i=0;i<25;i++)
            {
                float a=i*Mathf.PI*2/25+charge*2;
                ring.SetPosition(i,EnemyVfxKit.Surface(feet+new Vector3(Mathf.Cos(a),0,Mathf.Sin(a))*radius,.12f));
            }
            if(!EnemyVfxKit.Near(center)) return;
            debt+=(12+26*charge)*EnemyVfxKit.Budget*Time.deltaTime;
            while(debt>=1)
            {
                debt--;
                Vector3 from=center+Random.onUnitSphere*Random.Range(.8f,1.5f)*Mathf.Sqrt(size);
                float life=Random.Range(.22f,.38f);
                EnemyVfxKit.Emit(EnemyVfxKit.Fx.Mote,from,(center-from)/life,life,Random.Range(.05f,.09f),tint);
            }
        }

        void Hide() { glow?.Hide();if(ring) ring.enabled=false; }
        void OnDestroy() { glow?.Destroy(); }
    }
}
