using Astral.Core;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Astral
{
    // Short lines about Karax's fight for the HUD (what just happened, for the local hero first).
    internal static class KaraxFeed
    {
        public static string Line;public static float At=-100;public static Color Color=Color.white;
        public static void Post(string line,Color color) { Line=line;At=Time.unscaledTime;Color=color; }
    }

    // Draws Karax from the replicated fight state on every client: the pose of the authored rig (KaraxRig, KaraxVisual.Pose)
    // on ten planted feet, the core's light, his reactions, the arena (KaraxArenaVisual: planets,
    // projections, the melody, waves, the dash strip, beams, particles) and his death. Nothing here decides the fight.
    public sealed partial class KaraxVisual : MonoBehaviour
    {
        static readonly Color Violet=new Color(.72f,.5f,1f),Core=new Color(.62f,.42f,1f),Hot=new Color(1f,.86f,1f);

        AstralEnemy enemy;
        KaraxRig rig;
        internal Renderer ShellRenderer => rig?.Renderer;
        internal SkinnedMeshRenderer ShieldRenderer => rig?.ShieldRenderer;
        readonly KaraxPose pose=new KaraxPose(),target=new KaraxPose();
        internal KaraxArenaVisual Arena;
        AudioSource voice,melody;
        Light coreLight;
        Transform[] flankGlow;
        Material flankMaterial;
        Vector3 lastPosition,velocity;bool hasLast;
        // Heard events.
        double heardDash=-1,heardExposed=-1,heardRally=-1;
        float lastHealth=-1,hitFlash;
        // Death.
        bool dying,retired;float deathTime;Vector3 deathBlow;KaraxDeath death;

        public void Bind(AstralEnemy owner)
        {
            enemy=owner;
            if(rig==null) rig=KaraxRig.Create(owner.transform);
            if(owner.IsClient) rig?.BindShield();
            if(!voice) voice=Source("Karax voice",.75f,14,90);
            if(!melody) melody=Source("Karax melody",.25f,30,140);
            if(!coreLight)
            {
                var go=new GameObject("Karax core light");go.transform.SetParent(transform,false);
                coreLight=go.AddComponent<Light>();coreLight.type=LightType.Point;coreLight.color=Core;coreLight.range=9;coreLight.intensity=1.2f;coreLight.shadows=LightShadows.None;
            }
            if(flankGlow==null)
            {
                flankMaterial=KaraxArenaVisual.Star(9,KaraxArenaVisual.Gold);
                flankGlow=new Transform[2];
                for(int i=0;i<2;i++) flankGlow[i]=KaraxArenaVisual.Quad("Karax flank glow",transform,flankMaterial).transform;
            }
            lastHealth=owner.Health.Value;
        }

        AudioSource Source(string name,float blend,float min,float max)
        {
            var go=new GameObject(name);go.transform.SetParent(transform,false);
            var a=go.AddComponent<AudioSource>();
            a.playOnAwake=false;a.spatialBlend=blend;a.rolloffMode=AudioRolloffMode.Linear;a.minDistance=min;a.maxDistance=max;a.dopplerLevel=0;
            return a;
        }

        void OnDestroy()
        {
            death?.Destroy();death=null;
            rig?.Destroy();rig=null;
            Arena?.Destroy();Arena=null;
            if(flankMaterial) Destroy(flankMaterial);
        }

        void LateUpdate()
        {
            if(retired) return;
            if(dying) { TickDeath();return; }
            if(!enemy || rig==null) return;
            bool active=enemy.KaraxFightActive,damageOpen=enemy.KaraxDamageOpen;
            rig.ShowShield(active && !damageOpen,
                AstralSession.Instance && AstralSession.Instance.ReducedEffects);
            if(!active)
            {
                Lights(false);
                Arena?.SetVisible(false);
                return;
            }
            var s=enemy.Karax.Value;
            double now=enemy.ServerNow;
            float dt=Time.deltaTime;
            if(Arena==null && s.Phase>0 && SectorWorld.Instance) Arena=new KaraxArenaVisual(this);
            Track(dt);
            Events(s,now);
            Pose(s,now,dt);
            rig.Apply(pose);
            Lights(damageOpen);
            Arena?.Draw(enemy,s,now,dt,melody);
            hitFlash=Mathf.MoveTowards(hitFlash,0,dt*3);
        }

        void Track(float dt)
        {
            Vector3 p=transform.position;
            if(!hasLast) { lastPosition=p;hasLast=true; }
            Vector3 v=(p-lastPosition)/Mathf.Max(1e-4f,dt);v.y=0;
            if(v.magnitude>40) v=Vector3.zero;
            velocity=Vector3.Lerp(velocity,v,1-Mathf.Exp(-8*dt));
            lastPosition=p;
        }

        // ------------------------------------------------------------------ reactions
        void Events(in KaraxState s,double now)
        {
            if(lastHealth>=0 && enemy.Health.Value<lastHealth-.01f)
            {
                hitFlash=1;
                var hero=AstralPlayer.Local;
                int side=hero && Vector3.Dot(hero.transform.position-transform.position,transform.right)<0 ? 0 : 1;
                flinch=1;flinchDir=-transform.right*(side==0 ? -1 : 1);
                if(s.Mode==KaraxMode.Exposed && Arena!=null) Arena.Sparks(rig.Flank(side),Hot,10);
            }
            lastHealth=enemy.Health.Value;
            if(s.Mode==KaraxMode.Rally && heardRally!=s.ModeAt) { heardRally=s.ModeAt;Arena?.Flare(rig.Core,s.Radius); }
            if(s.Mode==KaraxMode.Dash && heardDash!=s.DashAt) { heardDash=s.DashAt;Play(voice,KaraxAudio.Roar,1.25f+.12f*s.Chain,.8f);Play(voice,KaraxAudio.Whoosh,.7f,1); }
            if(s.Mode==KaraxMode.Exposed && heardExposed!=s.ModeAt)
            {
                heardExposed=s.ModeAt;
                Play(voice,KaraxAudio.Slam,.8f,1);
                Arena?.Dust(transform.position+transform.forward*4.5f,50,3.5f);
                Arena?.Debris(transform.position+transform.forward*4+Vector3.up*.3f,new Color(.5f,.42f,.6f),26,6);
                Arena?.Sparks(rig.Flank(0),Hot,24);Arena?.Sparks(rig.Flank(1),Hot,24);
                Shake(.16f,.5f,transform.position,26);
            }
        }

        internal void OnEvent(KaraxEvent kind,byte a,byte b,Vector3 point,ulong hero)
        {
            var local=AstralPlayer.Local;
            bool mine=local && local.NetworkObjectId==hero;
            var rune=(KaraxRune)Mathf.Clamp(a,0,3);
            switch(kind)
            {
                case KaraxEvent.Pickup:
                    PlayAt(KaraxAudio.Pickup(b),point,mine ? .9f : .45f,1);
                    Arena?.Sparks(point+Vector3.up*.5f,KaraxArena.RuneColors[(int)rune],8);
                    break;
                case KaraxEvent.Activator:
                    PlayAt(KaraxAudio.Activator,point,mine ? 1 : .5f,1);
                    Arena?.Sparks(point+Vector3.up*1.2f,KaraxArena.RuneColors[(int)rune],26);
                    if(mine) KaraxFeed.Post("Активатор "+KaraxArena.RuneNames[(int)rune]+" собран · неси его в проекцию нужной планеты",KaraxArena.RuneColors[(int)rune]);
                    break;
                case KaraxEvent.Lit:
                    melody.PlayOneShot(KaraxAudio.Chord(a),1);ExpeditionMusic.DuckKarax();
                    Arena?.LitFlash(a);
                    KaraxFeed.Post(KaraxArena.PlanetNames[a]+" отвечает · "+KaraxRules.NoteNames[a]+" · "+b+"/"+enemy.Karax.Value.Song.Count,KaraxArena.PlanetColors[a]);
                    break;
                case KaraxEvent.Wrong:
                    PlayAt(KaraxAudio.Error,point,1,1);
                    Arena?.Wrong(a);
                    if(mine) KaraxFeed.Post(b==(byte)KaraxDeposit.WrongRune ? "Руна не та · нужен другой активатор" : "Не та планета · слушай порядок мелодии",new Color(1,.45f,.4f));
                    break;
                case KaraxEvent.Scatter:
                    PlayAt(KaraxAudio.Scatter,point,mine ? .9f : .5f,1);
                    Arena?.Sparks(point,KaraxArena.RuneColors[(int)rune],30);
                    break;
                case KaraxEvent.Pulse:
                    melody.PlayOneShot(KaraxAudio.Pulse,1);
                    Arena?.PulseFlash(a);
                    KaraxFeed.Post(KaraxArena.PlanetNames[a]+" даёт импульс",KaraxArena.PlanetColors[a]);
                    break;
                case KaraxEvent.Phase:
                    Play(voice,KaraxAudio.Roar,.9f,1);
                    KaraxFeed.Post("Панцирь закрылся · новая мелодия: "+b+" планет",Violet);
                    Arena?.Flare(rig.Core,enemy.Karax.Value.Radius);
                    break;
                case KaraxEvent.Retry:
                    Play(voice,KaraxAudio.Roar,1.1f,.7f);
                    KaraxFeed.Post("Панцирь закрылся · та же мелодия, уже горит "+b,Violet);
                    break;
                case KaraxEvent.Window:
                    Play(voice,KaraxAudio.Roar,.8f,1);
                    break;
                case KaraxEvent.Reveal:
                    KaraxFeed.Post(enemy.Karax.Value.Song.Voices>1 ? "Планеты поют парами · зажигайте обе вместе" : "Планеты поют мелодию · запомни порядок",new Color(.8f,.9f,1));
                    break;
                case KaraxEvent.Half:
                    melody.PlayOneShot(KaraxAudio.Chord(a),.8f);ExpeditionMusic.DuckKarax();
                    Arena?.LitFlash(a);
                    KaraxFeed.Post(KaraxArena.PlanetNames[a]+" ждёт второй голос · "+Mathf.RoundToInt(KaraxCombos.ChordTime(enemy.Karax.Value.Phase))+" секунд",KaraxArena.PlanetColors[a]);
                    break;
                case KaraxEvent.HalfLost:
                    PlayAt(KaraxAudio.Error,point,.8f,.8f);Arena?.Wrong(a);
                    KaraxFeed.Post(KaraxArena.PlanetNames[a]+" погас · частицы остались у проекции",new Color(1,.55f,.45f));
                    break;
                case KaraxEvent.Devour:
                    Play(voice,KaraxAudio.Roar,.65f,.9f);
                    break;
                case KaraxEvent.Devoured:
                    PlayAt(KaraxAudio.Error,point,1,.6f);Arena?.Wrong(a);
                    KaraxFeed.Post(KaraxArena.PlanetNames[a]+" · свет погас",new Color(1,.5f,.42f));
                    break;
                case KaraxEvent.Saved:
                    melody.PlayOneShot(KaraxAudio.Chord(a),1);Arena?.LitFlash(a);flinch=1;flinchDir=(transform.position-point).normalized;
                    KaraxFeed.Post(KaraxArena.PlanetNames[a]+" спасён · свет вернулся частицами",KaraxArenaVisual.Ice);
                    break;
                case KaraxEvent.Knocked:
                    PlayAt(KaraxAudio.Scatter,point,mine ? 1 : .5f,.8f);
                    Arena?.Sparks(point,KaraxArena.RuneColors[(int)rune],24);
                    if(mine) KaraxFeed.Post("Частицы выбиты из рук · подбери их",new Color(1,.6f,.45f));
                    break;
            }
        }

        // What a strike sounds and feels like, from the same data it is drawn from.
        internal void StrikeWarned(in KaraxStrike k)
        {
            switch(k.Kind)
            {
                case KaraxAct.Comet: PlayAt(KaraxAudio.Comet,k.To,.5f,.9f+.04f*(k.Id%5));break;
                case KaraxAct.Ring: if(k.A==0) Play(voice,KaraxAudio.Roar,1.15f,.45f);break;
                case KaraxAct.Well: PlayAt(KaraxAudio.Hum,k.To,1,1);break;
                case KaraxAct.Eclipse: melody.PlayOneShot(KaraxAudio.Rise,1);ExpeditionMusic.DuckKarax();break;
                case KaraxAct.Planet: PlayAt(KaraxAudio.Comet,k.To,1,.55f);if(k.B==1) melody.PlayOneShot(KaraxAudio.Chord(k.A),.8f);break;
                case KaraxAct.Hand: melody.PlayOneShot(KaraxAudio.Pulse,.8f);break;
                case KaraxAct.Wave: Play(voice,KaraxAudio.Roar,1.35f,.35f);break;
            }
        }
        internal void StrikeLanded(in KaraxStrike k,bool fresh)
        {
            if(!fresh) return;
            switch(k.Kind)
            {
                case KaraxAct.Wave: Play(voice,KaraxAudio.Slam,1,1.1f);Play(voice,KaraxAudio.Whoosh,.6f,1);Shake(.14f,.45f,k.From,26);Arena?.Dust(k.From,30,3);Arena?.Debris(k.From+Vector3.up*.3f,new Color(.5f,.42f,.6f),18,6);break;
                case KaraxAct.Snap: Play(voice,KaraxAudio.Slam,1.5f,.65f);Shake(.07f,.2f,k.To,12);break;
                case KaraxAct.Ring: Play(voice,KaraxAudio.Slam,.9f+.08f*k.A,1);Shake(.11f,.35f,k.From,30);break;
                case KaraxAct.Comet: PlayAt(KaraxAudio.Slam,k.To,.5f,1.6f);Shake(.04f,.15f,k.To,7);break;
                case KaraxAct.Well: PlayAt(KaraxAudio.Slam,k.To,1.2f,.6f);PlayAt(KaraxAudio.Pulse,k.To,.8f,.5f);Shake(.18f,.6f,k.To,26);break;
                case KaraxAct.Eclipse: Play(voice,KaraxAudio.Slam,.55f,1.2f);Play(voice,KaraxAudio.Whoosh,.45f,1);Shake(.16f,.7f,k.From,60);break;
                case KaraxAct.Planet: PlayAt(KaraxAudio.Slam,k.To,1.3f,.65f);PlayAt(KaraxAudio.Note(k.A),k.To,.7f,.5f);Shake(.2f,.6f,k.To,26);break;
                case KaraxAct.Hand: Play(voice,KaraxAudio.Whoosh,.8f,.8f);break;
            }
        }

        void Play(AudioSource source,AudioClip clip,float pitch,float gain) { if(!source || !clip) return;source.pitch=pitch;source.PlayOneShot(clip,gain); }
        void PlayAt(AudioClip clip,Vector3 at,float gain,float pitch)
        {
            if(!clip) return;
            var go=new GameObject("Karax sound");go.transform.position=at;
            var a=go.AddComponent<AudioSource>();a.spatialBlend=.7f;a.minDistance=6;a.maxDistance=60;a.rolloffMode=AudioRolloffMode.Linear;a.dopplerLevel=0;
            a.pitch=pitch;a.PlayOneShot(clip,gain);Destroy(go,clip.length+.2f);
        }
        void Shake(float strength,float time,Vector3 from,float range)
        {
            var local=AstralPlayer.Local;var view=Camera.main ? Camera.main.GetComponent<OrbitCamera>() : null;
            if(local && view && view.Target==local.transform && Vector3.Distance(local.transform.position,from)<range) view.Shake(strength,time,local.transform.position-from);
        }

        void Lights(bool damageOpen)
        {
            if(coreLight)
            {
                coreLight.transform.position=rig.Core;
                float open=pose.ShellOpen;
                coreLight.intensity=1.1f+pose.Glow*.6f+open*3.2f+hitFlash;
                coreLight.range=8+open*6;
            }
            if(flankGlow!=null)
            {
                var cam=Camera.main;
                for(int i=0;i<2;i++)
                {
                    flankGlow[i].gameObject.SetActive(damageOpen);
                    if(!damageOpen) continue;
                    float open=Mathf.Max(.55f,pose.ShellOpen);
                    Vector3 at=rig.Flank(i);
                    if(cam) at+=(cam.transform.position-at).normalized*1.2f;
                    flankGlow[i].position=at;
                    if(cam) flankGlow[i].rotation=Quaternion.LookRotation(flankGlow[i].position-cam.transform.position);
                    flankGlow[i].localScale=Vector3.one*(2.1f+.2f*Mathf.Sin(Time.time*7+i))*open;
                }
                flankMaterial.SetFloat("_Live",hitFlash*.3f);
            }
        }

        // ------------------------------------------------------------------ death
        public void Die(Vector3 blow)
        {
            if(rig==null) { Destroy(this);return; }
            rig.ShowShield(false);
            Lights(false);
            var go=new GameObject("Karax remains");
            if(SectorWorld.Instance && SectorWorld.Instance.EffectsRoot) go.transform.SetParent(SectorWorld.Instance.EffectsRoot,true);
            go.transform.SetPositionAndRotation(transform.position,transform.rotation);
            var remains=go.AddComponent<KaraxVisual>();
            rig.Detach(go.transform);
            remains.rig=rig;remains.Arena=Arena;remains.enemy=null;
            Arena?.Freeze();
            remains.pose.Lean=pose.Lean;remains.pose.Drop=pose.Drop;remains.pose.ShellOpen=pose.ShellOpen;remains.pose.Glow=pose.Glow;
            for(int i=0;i<10;i++) remains.pose.Feet[i]=pose.Feet[i];
            for(int i=0;i<2;i++) { remains.pose.ClawLift[i]=pose.ClawLift[i];remains.pose.ClawSpread[i]=pose.ClawSpread[i]; }
            remains.pose.Look=pose.Look;remains.pose.Twist=pose.Twist;
            blow.y=0;remains.deathBlow=blow.sqrMagnitude>1e-4f ? blow.normalized : -go.transform.forward;
            remains.dying=true;
            remains.voice=remains.Source("Karax death voice",.5f,20,120);
            remains.melody=remains.Source("Karax death melody",.2f,30,160);
            remains.Play(remains.voice,KaraxAudio.Roar,.7f,1.2f);
            rig=null;Arena=null;
            retired=true;   // this component goes with the despawned body; the remains play the death
            Destroy(this);
        }

        void TickDeath()
        {
            deathTime+=Time.deltaTime;
            if(rig==null || deathTime>KaraxDeath.Length) { death?.Destroy();rig?.Destroy();Arena?.Destroy();death=null;rig=null;Arena=null;Destroy(gameObject);return; }
            death??=new KaraxDeath(transform,rig,pose);
            death.Tick(deathTime,pose,Arena,this);
        }

        internal void DeathSound(AudioClip clip,float pitch,float gain) => Play(voice,clip,pitch,gain);
        internal void DeathMelody(AudioClip clip,float gain) { if(melody && clip) melody.PlayOneShot(clip,gain); }
        internal void DeathShake(float strength,float time) => Shake(strength,time,transform.position,40);
        internal Vector3 DeathBlow => deathBlow;
    }
}
