using Astral.Core;
using UnityEngine;

namespace Astral
{
    // The lobbed projectiles, on every client, from the replicated attack (AstralEnemy.LobInFlight):
    // the infected beetle's acid glob and the mushroom eye's spore bomb. Each gathers during the windup,
    // flies with a light, a trail and shed matter, and bursts where it lands (acid splash and a simmering
    // pool; a spore cloud). Presentation only: the server still owns the arc, the hit and the damage.
    public sealed class EnemyLobVfx : MonoBehaviour
    {
        sealed class Style
        {
            public Color Light,Core,Skin,Deep,Shed,Smoke,Spark,Pool;
            public bool Glob;
        }
        static readonly Style Acid=new Style{Glob=true,
            Light=new Color(.5f,1,.18f,1),Core=new Color(.55f,1,.15f,1),Skin=new Color(.85f,1,.45f,1),Deep=new Color(.04f,.12f,.02f,1),
            Shed=new Color(.55f,1,.2f,1),Smoke=new Color(.1f,.15f,.07f,.42f),Spark=new Color(.85f,1,.5f,1),Pool=new Color(.4f,1,.12f,1)};
        static readonly Style Spores=new Style{Glob=false,
            Light=new Color(.85f,.38f,1,1),Core=new Color(.8f,.4f,1,1),Skin=new Color(1,.75f,1,1),Deep=new Color(.15f,.05f,.2f,1),
            Shed=new Color(1,.7f,1,.9f),Smoke=new Color(.52f,.3f,.66f,.42f),Spark=new Color(1,.82f,1,1),Pool=new Color(.75f,.3f,1,1)};

        AstralEnemy enemy;
        BiomeEnemyVisual biome;
        bool flying;
        Vector3 lastPosition,previous,launchOffset;
        float lastProgress;
        Transform glob;
        MeshRenderer globRenderer;
        MaterialPropertyBlock block;
        EnemyVfxKit.Halo shine;
        LineRenderer trail;
        readonly Vector3[] history=new Vector3[16];
        int historyCount;
        float shedDebt,smokeDebt,moteDebt,chargeDebt,seed;
        static readonly int CoreId=Shader.PropertyToID("_Core"),SkinId=Shader.PropertyToID("_Skin"),DeepId=Shader.PropertyToID("_Deep"),SeedId=Shader.PropertyToID("_Seed"),ChurnId=Shader.PropertyToID("_Churn");

        public static void Attach(AstralEnemy enemy)
        {
            if(enemy.GetComponent<EnemyLobVfx>()) return;
            enemy.gameObject.AddComponent<EnemyLobVfx>().enemy=enemy;
        }

        void LateUpdate()
        {
            if(!enemy || !enemy.IsSpawned || enemy.DeathPresented || !enemy.GathersShot) { Hide();flying=false;return; }
            if(!biome) biome=GetComponent<BiomeEnemyVisual>();
            var style=enemy.Spec.Archetype==EnemyArchetype.InfectedBeetle ? Acid : Spores;
            float dt=Mathf.Max(Time.deltaTime,1e-4f);
            var state=enemy.Attack.Value;
            double now=enemy.NetworkManager.ServerTime.Time;
            float progress=Mathf.Clamp01((float)(now-state.At)/Mathf.Max(.01f,enemy.Spec.TravelTime));
            float size=enemy.Spec.BodySize*(enemy.Boss.Value ? 1.5f : 1);
            if(enemy.LobInFlight(out var position))
            {
                if(!flying)
                {
                    flying=true;historyCount=0;seed=Random.value*50;
                    // The acid leaves the mandibles, not the body centre: ease from the mouth onto the true arc.
                    var nose=style.Glob && biome && biome.Beetle!=null ? biome.Beetle.Nose : null;
                    launchOffset=nose ? nose.position-position : Vector3.zero;
                    previous=position;
                    Launch(style,position+launchOffset,state.Point-position,size);
                }
                position+=launchOffset*(1-Mathf.SmoothStep(0,1,progress/.22f));
                Fly(style,position,dt,size);
                lastPosition=position;lastProgress=progress;
                return;
            }
            if(flying) { flying=false;HideFlight();Land(style,lastPosition,lastProgress,state.Point,size); }
            if(state.Phase==EnemyAttackPhase.Windup && state.Variant==0 && biome) Gather(style,dt,size);
            else HideFlight();
        }

        // ---------------------------------------------------------------- windup
        void Gather(Style style,float dt,float size)
        {
            float charge=biome.Charge;
            Vector3 point;float grow;
            if(style.Glob)
            {
                var nose=biome.Beetle?.Nose;
                if(!nose) { HideFlight();return; }
                point=nose.position+nose.forward*.04f;grow=Mathf.SmoothStep(0,1,charge);
                EnsureGlob(style);
                float d=.4f*Mathf.Sqrt(size)*grow*(1+.06f*Mathf.Sin(Time.time*19));
                ShowGlob(point,Quaternion.identity,Vector3.one*Mathf.Max(.001f,d),grow>.02f);
            }
            else
            {
                var creature=biome.Creature;
                if(creature==null) return;
                point=creature.BombPoint;grow=creature.BombGrowth;
            }
            if(grow<.02f) { shine?.Hide();return; }
            EnsureLight();
            float pulse=1+.25f*Mathf.Sin(Time.time*(8+charge*14));
            shine.Show(point,(.6f+grow*.9f)*Mathf.Sqrt(size),style.Light,(.35f+grow*.75f)*pulse);
            // Motes stream in from around the body and vanish into the growing shot.
            chargeDebt+=(10+30*charge)*EnemyVfxKit.Budget*dt;
            while(chargeDebt>=1)
            {
                chargeDebt--;
                Vector3 from=point+Random.onUnitSphere*Random.Range(.5f,1.1f)*Mathf.Sqrt(size);
                float life=Random.Range(.25f,.42f);
                EnemyVfxKit.Emit(EnemyVfxKit.Fx.Mote,from,(point-from)/life,life,Random.Range(.04f,.07f),style.Shed);
            }
            if(style.Glob && Random.value<dt*(2+charge*6))
                EnemyVfxKit.Emit(EnemyVfxKit.Fx.Spark,point,Vector3.down*.4f+Random.insideUnitSphere*.2f,.5f,.04f,style.Core);
        }

        // ---------------------------------------------------------------- flight
        void Launch(Style style,Vector3 at,Vector3 toward,float size)
        {
            float scale=Mathf.Sqrt(size);
            Vector3 way=new Vector3(toward.x,0,toward.z).normalized+Vector3.up*.6f;
            EnemyVfxKit.Emit(EnemyVfxKit.Fx.Flash,at,Vector3.zero,.2f,.9f*scale,style.Light);
            if(style.Glob)
                EnemyVfxKit.Burst(EnemyVfxKit.Fx.Spark,10,at,way,.6f,new Vector2(1.5f,3.5f),new Vector2(.3f,.55f),new Vector2(.03f,.06f),style.Core,style.Spark);
            else
                EnemyVfxKit.Burst(EnemyVfxKit.Fx.Dust,7,at,Vector3.up,1,new Vector2(.4f,1.2f),new Vector2(.8f,1.3f),new Vector2(.35f,.6f)*scale,style.Smoke,style.Smoke*1.3f);
            EnemyVfxKit.Burst(EnemyVfxKit.Fx.Mote,10,at,way,1,new Vector2(1,2.6f),new Vector2(.25f,.5f),new Vector2(.04f,.08f),style.Shed,style.Spark);
        }

        void Fly(Style style,Vector3 position,float dt,float size)
        {
            float scale=Mathf.Sqrt(size);
            Vector3 motion=(position-previous)/dt;previous=position;
            float speed=motion.magnitude;
            Vector3 forward=speed>.01f ? motion/speed : Vector3.forward;
            float wobble=Mathf.Sin(Time.time*23+seed)*.08f;
            float d=(style.Glob ? .42f : .5f)*scale;
            if(style.Glob)
            {
                EnsureGlob(style);
                // Squashes along its flight like a drop of liquid, and trembles.
                float stretch=Mathf.Clamp01(speed/14);
                ShowGlob(position,Quaternion.LookRotation(forward)*Quaternion.Euler(0,0,Time.time*90),
                    new Vector3(d*(1-.16f*stretch+wobble),d*(1-.16f*stretch-wobble),d*(1+.4f*stretch)),true);
            }
            EnsureLight();
            float flicker=1+.12f*Mathf.Sin(Time.time*31+seed)+.08f*Mathf.Sin(Time.time*53);
            shine.Show(position,d*(style.Glob ? 3.4f : 4.2f),style.Light,1.05f*flicker);

            // Trail: the arc it has just flown, bright at the head.
            if(historyCount==0 || (history[0]-position).sqrMagnitude>.0016f)
            {
                for(int i=Mathf.Min(historyCount,history.Length-1);i>0;i--) history[i]=history[i-1];
                history[0]=position;historyCount=Mathf.Min(historyCount+1,history.Length);
            }
            history[0]=position;
            EnsureTrail();
            trail.enabled=historyCount>1;
            if(trail.enabled)
            {
                trail.positionCount=historyCount;
                for(int i=0;i<historyCount;i++) trail.SetPosition(i,history[i]);
                trail.widthMultiplier=d*(style.Glob ? 1.1f : 1.3f);
                Color head=style.Light;head.a=.9f;Color tail=style.Deep;tail.a=0;
                trail.colorGradient=EnemyVfxKit.Gradient((0,head),(.35f,new Color(style.Core.r,style.Core.g,style.Core.b,.45f)),(1,tail));
            }

            float budget=EnemyVfxKit.Budget;
            // Shed matter: acid drips fall; spores drift.
            shedDebt+=(style.Glob ? 18 : 10)*budget*dt;
            while(shedDebt>=1)
            {
                shedDebt--;
                if(style.Glob)
                    EnemyVfxKit.Emit(EnemyVfxKit.Fx.Spark,position+Random.insideUnitSphere*d*.35f,motion*.12f+Vector3.down*.6f+Random.insideUnitSphere*.6f,
                        Random.Range(.45f,.7f),Random.Range(.035f,.055f),Color.Lerp(style.Core,style.Spark,Random.value*.4f));
                else
                    EnemyVfxKit.Emit(EnemyVfxKit.Fx.Mote,position+Random.insideUnitSphere*d*.5f,motion*.05f+Random.insideUnitSphere*.5f+Vector3.down*.1f,
                        Random.Range(.8f,1.5f),Random.Range(.04f,.075f),Color.Lerp(style.Shed,style.Core,Random.value*.5f));
            }
            // Smoke (acid fumes / a spore haze) left hanging in the air.
            smokeDebt+=(style.Glob ? 20 : 24)*budget*dt;
            while(smokeDebt>=1)
            {
                smokeDebt--;
                EnemyVfxKit.Emit(EnemyVfxKit.Fx.Dust,position-forward*d*.4f+Random.insideUnitSphere*d*.3f,Random.insideUnitSphere*.25f+Vector3.up*(style.Glob ? .25f : .08f),
                    Random.Range(.5f,.9f)*(style.Glob ? 1 : 1.5f),Random.Range(.22f,.36f)*scale*(style.Glob ? 1 : 1.25f),style.Smoke);
            }
            // Sparkles orbiting the shot.
            moteDebt+=16*budget*dt;
            while(moteDebt>=1)
            {
                moteDebt--;
                Vector3 radial=Random.onUnitSphere;
                Vector3 tangent=Vector3.Cross(forward,radial);
                EnemyVfxKit.Emit(EnemyVfxKit.Fx.Mote,position+radial*d*.75f,tangent*2.2f+motion*.6f,Random.Range(.14f,.26f),Random.Range(.03f,.05f),style.Spark);
            }
        }

        // ---------------------------------------------------------------- landing
        void Land(Style style,Vector3 at,float progress,Vector3 target,float size)
        {
            if(!EnemyVfxKit.Near(at,60)) return;
            float ground=EnemyVfxKit.Ground(at);
            // Cancelled mid-air (the enemy was stunned or the floor ended): it only fizzles out.
            if(progress<.75f && at.y-ground>.9f)
            {
                EnemyVfxKit.Emit(EnemyVfxKit.Fx.Flash,at,Vector3.zero,.18f,.5f,style.Light);
                EnemyVfxKit.Burst(EnemyVfxKit.Fx.Mote,8,at,Vector3.zero,1,new Vector2(.5f,1.5f),new Vector2(.2f,.4f),new Vector2(.03f,.05f),style.Shed,style.Spark);
                return;
            }
            float radius=Mathf.Max(.6f,enemy.Spec.AreaRadius);
            // Splash on the ground the shot met (a wall stop splashes where it stopped).
            Vector3 point=at.y-ground<.9f ? new Vector3(at.x,ground+.05f,at.z) : at;
            if(style.Glob) AcidSplash(point,radius);
            else SporeBurst(point,radius);
            var view=Camera.main ? Camera.main.GetComponent<OrbitCamera>() : null;
            var local=AstralPlayer.Local;
            if(view && local && view.Target==local.transform && Vector3.Distance(local.transform.position,point)<radius+2.5f)
                view.Shake(.035f,.14f,point-local.transform.position);
        }

        void AcidSplash(Vector3 point,float radius)
        {
            var s=Acid;
            EnemyVfxKit.Emit(EnemyVfxKit.Fx.Flash,point+Vector3.up*.15f,Vector3.zero,.32f,radius*1.5f,s.Light);
            EnemyVfxKit.Emit(EnemyVfxKit.Fx.Flash,point+Vector3.up*.15f,Vector3.zero,.16f,radius*.6f,new Color(1,1,.85f,1));
            // A crown of acid thrown up and out.
            int crown=Mathf.RoundToInt(32*EnemyVfxKit.Budget);
            for(int i=0;i<crown;i++)
            {
                float a=i*Mathf.PI*2/crown+Random.value*.2f;
                Vector3 out_=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                EnemyVfxKit.Emit(EnemyVfxKit.Fx.Spark,point+out_*radius*.15f+Vector3.up*.05f,out_*Random.Range(1.5f,4)*Mathf.Sqrt(radius)+Vector3.up*Random.Range(2.5f,5.5f),
                    Random.Range(.5f,.9f),Random.Range(.04f,.075f),Color.Lerp(s.Core,s.Spark,Random.value*.5f));
            }
            // The splash front skims outward along the ground to the real radius.
            int ring=Mathf.RoundToInt(26*EnemyVfxKit.Budget);
            for(int i=0;i<ring;i++)
            {
                float a=i*Mathf.PI*2/ring;
                Vector3 out_=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                EnemyVfxKit.Emit(EnemyVfxKit.Fx.Mote,point+out_*radius*.1f+Vector3.up*.08f,out_*radius*3.2f,.28f,.12f,new Color(s.Light.r,s.Light.g,s.Light.b,.8f));
            }
            // Fumes, then the pool keeps simmering: bubbles rise and pop for a moment.
            EnemyVfxKit.Burst(EnemyVfxKit.Fx.Dust,12,point+Vector3.up*.2f,Vector3.up,.9f,new Vector2(.5f,1.3f),new Vector2(1.1f,1.9f),new Vector2(.4f,.8f),
                new Color(.55f,.7f,.42f,.36f),new Color(.2f,.28f,.12f,.4f),radius*.4f);
            int bubbles=Mathf.RoundToInt(22*EnemyVfxKit.Budget);
            for(int i=0;i<bubbles;i++)
            {
                Vector2 r=Random.insideUnitCircle*radius*.75f;
                Vector3 p=EnemyVfxKit.Surface(point+new Vector3(r.x,0,r.y),.06f);
                EnemyVfxKit.Emit(EnemyVfxKit.Fx.Mote,p,Vector3.up*Random.Range(.15f,.5f),Random.Range(.4f,1.8f),Random.Range(.05f,.1f),Color.Lerp(s.Core,s.Spark,Random.value));
            }
            EnemyVfxKit.GroundGlow(point,radius*.9f,s.Pool,2.8f);
        }

        void SporeBurst(Vector3 point,float radius)
        {
            var s=Spores;
            EnemyVfxKit.Emit(EnemyVfxKit.Fx.Flash,point+Vector3.up*.3f,Vector3.zero,.34f,radius*1.6f,s.Light);
            EnemyVfxKit.Emit(EnemyVfxKit.Fx.Flash,point+Vector3.up*.3f,Vector3.zero,.16f,radius*.55f,new Color(1,.9f,1,1));
            // The cloud: a rolling ring of spore puffs and a column climbing out of the middle.
            int puffs=Mathf.RoundToInt(18*EnemyVfxKit.Budget);
            for(int i=0;i<puffs;i++)
            {
                float a=i*Mathf.PI*2/puffs+Random.value*.3f;
                Vector3 out_=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                EnemyVfxKit.Emit(EnemyVfxKit.Fx.Dust,point+out_*radius*.2f+Vector3.up*.2f,out_*Random.Range(1.4f,2.8f)*Mathf.Sqrt(radius)+Vector3.up*Random.Range(.2f,.7f),
                    Random.Range(1.6f,2.6f),Random.Range(.6f,1)*radius*.75f,Color.Lerp(s.Smoke,new Color(.78f,.5f,.86f,.4f),Random.value));
            }
            EnemyVfxKit.Burst(EnemyVfxKit.Fx.Dust,7,point+Vector3.up*.3f,Vector3.up,.25f,new Vector2(1.4f,2.6f),new Vector2(1.6f,2.4f),new Vector2(.5f,.85f)*radius*.75f,
                s.Smoke,new Color(.85f,.6f,.9f,.38f),radius*.15f);
            // Glittering spores hang in the air and settle.
            int glitter=Mathf.RoundToInt(40*EnemyVfxKit.Budget);
            for(int i=0;i<glitter;i++)
            {
                Vector3 way=Random.onUnitSphere;way.y=Mathf.Abs(way.y)*.8f+.1f;
                EnemyVfxKit.Emit(EnemyVfxKit.Fx.Mote,point+Vector3.up*.25f,way*Random.Range(1,3.6f)*Mathf.Sqrt(radius),Random.Range(1.1f,2.4f),Random.Range(.04f,.08f),
                    Color.Lerp(s.Shed,s.Core,Random.value*.6f));
            }
            int ring=Mathf.RoundToInt(24*EnemyVfxKit.Budget);
            for(int i=0;i<ring;i++)
            {
                float a=i*Mathf.PI*2/ring;
                Vector3 out_=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                EnemyVfxKit.Emit(EnemyVfxKit.Fx.Mote,point+out_*radius*.1f+Vector3.up*.1f,out_*radius*3,.3f,.12f,new Color(s.Light.r,s.Light.g,s.Light.b,.75f));
            }
            EnemyVfxKit.GroundGlow(point,radius*.95f,s.Pool,2.4f);
        }

        // ---------------------------------------------------------------- parts
        void EnsureGlob(Style style)
        {
            if(glob) return;
            globRenderer=CemeteryPolishGeometry.Renderer("Acid glob",transform,CemeteryPolishGeometry.Sphere,EnemyVfxKit.Glob,out glob);
            block=new MaterialPropertyBlock();
            block.SetColor(CoreId,style.Core);block.SetColor(SkinId,style.Skin);block.SetColor(DeepId,style.Deep);
            block.SetFloat(SeedId,Random.value*40);block.SetFloat(ChurnId,1.4f);
            globRenderer.SetPropertyBlock(block);
            glob.gameObject.SetActive(false);
        }
        void ShowGlob(Vector3 position,Quaternion rotation,Vector3 scale,bool on)
        {
            if(!glob) return;
            if(glob.gameObject.activeSelf!=on) glob.gameObject.SetActive(on);
            if(!on) return;
            glob.SetPositionAndRotation(position,rotation);
            Vector3 parent=transform.lossyScale;
            // The sphere mesh has radius 1: halve the diameter.
            glob.localScale=new Vector3(scale.x/parent.x,scale.y/parent.y,scale.z/parent.z)*.5f;
        }
        void EnsureLight() { if(shine==null) shine=new EnemyVfxKit.Halo("Lob light",transform); }
        void EnsureTrail()
        {
            if(trail) return;
            trail=EnemyVfxKit.Ribbon("Lob trail",transform,history.Length);
            trail.widthCurve=new AnimationCurve(new Keyframe(0,1),new Keyframe(.4f,.55f),new Keyframe(1,0));
        }
        void HideFlight()
        {
            if(glob && glob.gameObject.activeSelf) glob.gameObject.SetActive(false);
            shine?.Hide();
            if(trail) trail.enabled=false;
            historyCount=0;
        }
        void Hide() => HideFlight();
        void OnDestroy()
        {
            if(glob) Destroy(glob.gameObject);
            shine?.Destroy();
            if(trail) Destroy(trail.gameObject);
        }
    }
}
