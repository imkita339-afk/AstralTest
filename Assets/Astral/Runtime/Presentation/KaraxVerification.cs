#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    // Development review of the Karax fight: a host walks into the end site of the second star cemetery floor
    // through RunDirector's own entry and plays all four phases: kills minions, walks over their particles,
    // tries a wrong activator, stands in and answers every
    // attack, walks a hero of ordinary speed through every combination, lights the planets in the melody's order, baits a dash through a lit projection,
    // strikes the open core, lets one window run out (the same melody again), sees the last phase's beams, and
    // watches the death. Run a Development player with -astral-karax-review <dir>.
    internal sealed partial class KaraxVerification : MonoBehaviour
    {
        string output;int checks,errors;string firstError;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Initialize()
        {
            var args=Environment.GetCommandLineArgs();int option=Array.IndexOf(args,"-astral-karax-review");
            bool two=option<0;if(two) option=Array.IndexOf(args,"-astral-karax-coop");
            if(option<0 || option+1>=args.Length) return;
            var v=new GameObject("Karax verification").AddComponent<KaraxVerification>();v.output=args[option+1];v.coop=two;v.client=args.Contains("-karax-client");
        }
        string FileAt(string name) => Path.Combine(output,name);
        void Log(string line) => File.AppendAllText(FileAt(client ? "Client.txt" : "Karax.txt"),line+"\n");
        void Check(bool value,string message)
        {
            Log((value ? "PASS " : "FAIL ")+message);
            if(!value) { Application.Quit(1);throw new Exception(message); }checks++;
        }
        IEnumerator Until(Func<bool> predicate,string label,float seconds=45)
        {
            float deadline=Time.realtimeSinceStartup+seconds;
            while(!predicate())
            {
                Refill();
                if(Time.realtimeSinceStartup>deadline) { Check(false,label+" timeout / mode "+(boss ? S.Mode+" phase "+S.Phase+" lit "+S.Song.Lit+"/"+S.Song.Count : "none"));yield break; }
                yield return null;
            }
        }
        IEnumerator Hold(float seconds) { float until=Time.realtimeSinceStartup+seconds;while(Time.realtimeSinceStartup<until) { Refill();yield return null; } }
        IEnumerator Capture(string name) { yield return new WaitForEndOfFrame();ScreenCapture.CaptureScreenshot(FileAt(name));yield return new WaitForSeconds(.25f); }
        void OnLog(string text,string trace,LogType type)
        {
            if(type!=LogType.Error && type!=LogType.Exception && type!=LogType.Assert) return;
            errors++;firstError??=text+"\n"+trace;
        }

        AstralPlayer player;AstralEnemy boss;Vector3 center;
        KaraxState S => boss.Karax.Value;
        double Now => boss.NetworkManager.ServerTime.Time;
        void Refill() { if(player && player.Health.Value>0 && player.Health.Value<player.MaxHealth) player.Health.Value=player.MaxHealth; }
        void Stand(Vector3 point) { player.TeleportOwnerClientRpc(SectorWorld.Instance.SurfacePoint(point,.15f)); }
        void Overview()
        {
            var cam=Camera.main;Vector3 toBoss=boss ? boss.transform.position-center : Vector3.forward;toBoss.y=0;toBoss=toBoss.sqrMagnitude>1 ? toBoss.normalized : Vector3.forward;
            cam.transform.position=center-toBoss*9+Vector3.up*23;cam.transform.LookAt(center+toBoss*5);
        }
        // Like the orbit camera behind a hero at `from` looking at `at`.
        void FrameLow(Vector3 from,Vector3 at,float distance=7,float height=3.2f)
        {
            var cam=Camera.main;Vector3 d=from-at;d.y=0;d=d.sqrMagnitude>1e-3f ? d.normalized : Vector3.back;
            cam.transform.position=SectorWorld.Instance.SurfacePoint(from+d*distance)+Vector3.up*height;cam.transform.LookAt(at+Vector3.up*1.6f);
        }
        KaraxMote[] Motes() { var list=new System.Collections.Generic.List<KaraxMote>();foreach(var m in boss.KaraxMotes) list.Add(m);return list.ToArray(); }
        static bool InCamera(Renderer renderer,Camera cam,Plane[] frustum) =>
            renderer && cam && cam.isActiveAndEnabled && renderer.gameObject.activeInHierarchy && renderer.enabled &&
            !renderer.forceRenderingOff && renderer.isVisible && (cam.cullingMask & (1<<renderer.gameObject.layer))!=0 &&
            GeometryUtility.TestPlanesAABB(frustum,renderer.bounds);
        static string RenderState(Renderer renderer) => renderer ?
            $"active={renderer.gameObject.activeInHierarchy}, enabled={renderer.enabled}, forceOff={renderer.forceRenderingOff}, visible={renderer.isVisible}, bounds={renderer.bounds}" : "missing";

        IEnumerator CheckShell(bool closed)
        {
            if(!boss || !boss.IsSpawned) { Check(false,"Karax despawned before the shell check");yield break; }
            var expected=S;
            string when=" in act "+expected.Phase+" / "+expected.Mode;
            if(player && Vector3.Distance(player.transform.position,boss.transform.position)>60)
                Stand((expected.Center+boss.transform.position)*.5f);
            var shader=Resources.Load<Shader>("Karax/KaraxCarapace");
            var frustum=new Plane[6];
            float deadline=Time.realtimeSinceStartup+5;
            Camera framed=null;
            SkinnedMeshRenderer body,shield;
            while(true)
            {
                var cam=Camera.main;
                if(cam && cam!=framed && boss)
                {
                    // The review disables OrbitCamera before teleporting the hero to the boss floor.
                    Vector3 inward=expected.Center-boss.transform.position;inward.y=0;
                    if(inward.sqrMagnitude<.01f) inward=-boss.transform.forward;
                    FrameLow(boss.transform.position+inward.normalized*10,boss.transform.position,3,5);
                    framed=cam;
                }
                yield return null;
                bool live=boss && boss.IsSpawned;
                var visual=live ? boss.GetComponent<KaraxVisual>() : null;
                body=visual ? visual.ShellRenderer as SkinnedMeshRenderer : null;
                shield=visual ? visual.ShieldRenderer : null;
                var boundShader=shield && shield.sharedMaterial ? shield.sharedMaterial.shader : null;
                bool sameMode=live && S.Phase==expected.Phase && S.Mode==expected.Mode;
                if(cam) GeometryUtility.CalculateFrustumPlanes(cam,frustum);
                float heroDistance=live && player ? Vector3.Distance(player.transform.position,boss.transform.position) : -1;
                if(sameMode && boss.KaraxDamageOpen!=closed && heroDistance>=0 && heroDistance<=60 &&
                    InCamera(body,cam,frustum) && shield && shader && shader.isSupported && boundShader==shader &&
                    (closed ? InCamera(shield,cam,frustum) : !shield.enabled)) break;
                if(!sameMode || Time.realtimeSinceStartup>=deadline)
                {
                    string state=live ? $"act {S.Phase} / {S.Mode}, client={boss.IsClient}, spawning={boss.Spawning}, damageOpen={boss.KaraxDamageOpen}" : "boss despawned";
                    float cameraDistance=live && cam ? Vector3.Distance(cam.transform.position,boss.transform.position) : -1;
                    string shaderState=shader ? $"{shader.name}, supported={shader.isSupported}" : "missing resource Karax/KaraxCarapace";
                    string reason=sameMode ? "5 s timeout" : "encounter state changed before a visible frame";
                    Check(false,$"{reason} waiting for visible body and shield {(closed ? "on" : "off")}{when} | {state} | hero={heroDistance:F1} m, camera={cameraDistance:F1} m | body [{RenderState(body)}] | shield [{RenderState(shield)}] | shader [{shaderState}], bound={(boundShader ? boundShader.name : "none")}");
                    yield break;
                }
                Refill();
            }
            Check(shield.sharedMesh==body.sharedMesh,"protection follows the visible authored mesh"+when);
            if(closed) Check(shield.sharedMaterial.GetFloat("_Motion")==(AstralSession.Instance.ReducedEffects ? 0 : 1),"shield motion follows the effects setting"+when);
            for(int i=0;i<KaraxRules.Planets;i++)
            {
                Check((GameObject.Find("Karax projection "+i)!=null)==closed && (GameObject.Find("Karax light column "+i)!=null)==closed,
                    "floor projection "+i+when);
                Check(GameObject.Find("Karax planet "+KaraxArena.PlanetNames[i]),"airborne planet "+i+when);
            }
            Check((GameObject.Find("Karax orbit 0")!=null)==closed && (GameObject.Find("Karax orbit 1")!=null)==closed,"floor orbits"+when);
        }
        AstralEnemy[] Summons(bool crystals=false) => AstralEnemy.Live.Where(e=>e && e.IsSpawned && e.Health.Value>0 && e.IsKaraxSummon && (crystals || e.Spec.Archetype!=EnemyArchetype.KaraxCrystal)).ToArray();
        void Give(KaraxRune rune,bool activator,int count=5) => player.KaraxLoad.Value=new KaraxCarry{Rune=rune,Count=activator ? 5 : count,Activator=activator}.Pack();

        IEnumerator LightAll(string shot=null)
        {
            float deadline=Time.realtimeSinceStartup+90;
            while(S.Song.Lit<S.Song.Count && S.Mode==KaraxMode.Gather)
            {
                if(Time.realtimeSinceStartup>deadline) Check(false,"the melody can be lit / "+S.Song.Lit+"/"+S.Song.Count);
                int planet=S.Song.Next(),lit=S.Song.Lit;
                Give(S.Song.Rune(planet),true);
                Stand(KaraxArena.Projection(S,planet,Now));
                yield return Hold(.25f);
                Stand(KaraxArena.Projection(S,planet,Now));
                yield return Hold(.1f);
                boss.KaraxDeposit(player,planet);
                yield return Hold(.15f);
                if(shot!=null && S.Song.Lit>lit) { Overview();yield return Capture(shot);shot=null; }
            }
        }

        IEnumerator Start()
        {
            Directory.CreateDirectory(output);
            File.WriteAllText(FileAt(client ? "Client.txt" : "Karax.txt"),"");
            Application.logMessageReceived+=OnLog;
            while(!UnityEngine.Rendering.SplashScreen.isFinished) yield return null;
            Screen.SetResolution(1440,900,FullScreenMode.Windowed);
            if(coop) { yield return Coop();yield break; }
            var session=AstralSession.Instance;
            session.Port=7853;session.Address="127.0.0.1:7853";session.RequestedSeed=5151;session.ForcedBiome=(int)BiomeId.StarCemetery;
            int attempts=session.Attempts;
            session.StartSession(true);
            PlayerPrefs.SetInt("Astral.Attempts",attempts);
            yield return Until(()=>AstralPlayer.Local && RunDirector.Instance && RunDirector.Instance.IsSpawned,"network startup");
            player=AstralPlayer.Local;player.enabled=false;
            player.ChooseStartingWeapon(WeaponForm.Heavy);
            yield return Until(()=>player.Evolution.Value>=1,"starting weapon equipped");
            var run=RunDirector.Instance;Camera.main.GetComponent<OrbitCamera>().enabled=false;
            var world=SectorWorld.Instance;
            yield return new WaitForSeconds(1);
            run.JumpToBossFloor(BiomeId.StarCemetery);
            yield return new WaitForSeconds(1);
            yield return Until(()=>world.Layout!=null && run.Floor.Value.LocalFloor==TowerRoute.FloorsPerStage,"boss floor");
            Check(KaraxArena.Hosts(world,run.Floor.Value),"the second star cemetery floor hosts Karax at its end site");
            Check(!KaraxArena.Hosts(world,new RunFloorState{LocalFloor=1}) && !CibariusArena.Hosts(world,run.Floor.Value),"other floors keep their own ends");

            int end=world.Layout.End;
            center=world.SurfacePoint(world.Position(end));
            // Walk in: the director starts the end site's encounter itself.
            Stand(world.InnerPoint(end,center+Vector3.back*12));
            yield return Until(()=>(boss=AstralEnemy.Live.FirstOrDefault(e=>e && e.IsSpawned && e.IsKarax))!=null,"Karax spawns");
            yield return Hold(.5f);
            Check(AstralEnemy.Live.Count(e=>e && e.IsSpawned && e.IsKarax)==1,"he stands alone");
            Check(boss.Boss.Value && run.Phase.Value==RunPhase.Combat,"boss combat begins");
            yield return Until(()=>boss.GetComponent<KaraxVisual>() && boss.GetComponentInChildren<SkinnedMeshRenderer>(),"authored Karax is presented");
            yield return Until(()=>S.Phase==1,"the fight starts");
            Check(S.Song.Count==2 && S.Song.Lit==0 && S.Mode==KaraxMode.Gather,"phase 1 asks for two planets");
            Check(world.RoomAt(S.Center,0)==end && S.WalkRadius>8,"his arena lies in the end site");
            for(int i=0;i<8;i++) Check(world.RoomAt(KaraxArena.Projection(S,i,Now),0)==end,"projection of "+KaraxArena.PlanetNames[i]+" lies inside the arena");
            yield return Hold(1.5f);
            Check(GameObject.Find("Karax arena") && GameObject.Find("Karax projection 0") && GameObject.Find("Karax planet "+KaraxArena.PlanetNames[4]),"planets and projections are drawn");
            float cap=boss.HealthCap.Value;
            Check(boss.TakeWeaponDamage(500,player)==0 && boss.Health.Value==cap,"the closed shell takes no damage");
            yield return CheckShell(true);
            Overview();yield return Capture("01-arena.png");
            Vector3 start=boss.transform.position;

            // Minions come; the first kill shows the melody and drops three particles.
            yield return Until(()=>Summons().Length>=4,"the first wave of minions");
            yield return Hold(1.4f);
            var firstRune=S.Song.Rune(S.Song.Next());
            var firstWave=Summons();
            Check(firstWave.Length==4 && firstWave.Count(e=>KaraxArena.RuneOf(e.Spec.Archetype)==firstRune)==2,"four minions arrive, two carrying the first rune");
            var first=firstWave.First(e=>KaraxArena.RuneOf(e.Spec.Archetype)==firstRune);
            FrameLow(first.transform.position+(center-first.transform.position).normalized*4,first.transform.position,3,2);yield return Capture("02-minion.png");
            var rune=KaraxArena.RuneOf(first.Spec.Archetype);
            Check(rune!=KaraxRune.None,"minions drop a rune of their kind");
            Stand(first.transform.position+(center-first.transform.position).normalized*6);
            yield return Hold(.3f);
            first.TakeDamage(1e5f,player);
            yield return Until(()=>boss.KaraxMotes.Count>=3,"three particles fall");
            Check(Motes().Count(m=>m.Rune==rune)==3,"a minion drops exactly three particles of its rune");
            Check(S.Revealed==1,"the first kill reveals the melody");
            Check(Vector3.Distance(start,boss.transform.position)>.5f,"he walks the arena's edge");
            yield return Hold(.7f);
            var motes=Motes().Where(m=>m.Rune==rune).ToArray();
            FrameLow(motes[0].To+Vector3.back*.1f,motes[0].To,4,2.2f);yield return Capture("03-particles.png");
            // Walk over them one by one.
            player.KaraxLoad.Value=0;
            int got=0;
            foreach(var m in motes)
            {
                Stand(m.To);
                yield return Until(()=>player.KaraxHeld.Count>got || Motes().All(x=>x.Id!=m.Id),"pick up a particle",4);
                got=player.KaraxHeld.Count;
            }
            Check(player.KaraxHeld.Rune==rune && player.KaraxHeld.Count==3,"walking over three particles carries 3/5");
            yield return Until(()=>Summons().Count(e=>KaraxArena.RuneOf(e.Spec.Archetype)==rune)>=2,"the first rune is replenished",10);
            Check(firstWave.Count(e=>e && e.IsSpawned && e.Health.Value>0)==3,"the missing carrier returns while the other three minions are still alive");
            // The melody plays.
            yield return Until(()=>Enumerable.Range(0,8).Any(i=>KaraxArena.Flash(S,i,Now,out _,out _)>.8f),"a planet flashes its note",15);
            Overview();yield return Capture("04-melody.png");

            // A wrong activator: the projection lashes out, the activator stays.
            int next=S.Song.Next();var need=S.Song.Rune(next);
            var wrong=need==KaraxRune.Comet ? KaraxRune.Ring : KaraxRune.Comet;
            Give(wrong,true);
            Stand(KaraxArena.Projection(S,next,Now));yield return Hold(.3f);Stand(KaraxArena.Projection(S,next,Now));yield return Hold(.15f);
            FrameLow(player.transform.position,boss.transform.position,6,3.5f);yield return Capture("05-hint.png");
            float health=player.Health.Value;
            boss.KaraxDeposit(player,next);
            yield return Hold(.35f);
            Check(S.Song.Lit==0 && player.KaraxHeld.Activator && player.KaraxHeld.Rune==wrong,"a wrong rune is refused and the hero keeps the activator");
            yield return Capture("05b-wrong.png");
            int other=Enumerable.Range(0,8).First(i=>i!=next && S.Song.Step(i)!=0);
            Give(S.Song.Rune(other),true);
            Stand(KaraxArena.Projection(S,other,Now));yield return Hold(.3f);Stand(KaraxArena.Projection(S,other,Now));yield return Hold(.1f);
            boss.KaraxDeposit(player,other);yield return Hold(.2f);
            Check(S.Song.Lit==0 && player.KaraxHeld.Activator,"a planet out of order refuses the activator");
            // Scattering.
            boss.KaraxScatter(player);yield return Hold(.1f);
            Check(player.KaraxHeld.Empty,"G scatters the activator");
            FrameLow(boss.transform.position+boss.transform.forward*9,boss.transform.position,4,3);
            yield return Capture("01b-karax.png");

            if(!Environment.GetCommandLineArgs().Contains("-karax-short")) { yield return Acts();yield return Duel(); }
            boss.ReviewKaraxPhase(1);yield return Hold(.2f);
            Check(S.Song.Count==2 && S.Song.Lit==0,"phase 1 again");
            boss.KaraxMotes.Clear();

            // Light the melody.
            yield return LightAll("06-lit.png");
            yield return Until(()=>S.Mode==KaraxMode.Rally,"the last planet opens the window",4);
            yield return CheckShell(true);
            boss.ReviewQuiet(false);
            yield return Hold(.2f);
            Check(Summons(true).Length==0 && boss.KaraxMotes.Count==0,"the window sends the minions away");
            // Bait the dash through a lit planet's projection.
            int bait=-1;float best=float.MaxValue;
            for(int i=0;i<8;i++) if(S.IsLit(i)) { float d=Vector3.Distance(KaraxArena.Projection(S,i,Now),boss.transform.position);if(d<best) { best=d;bait=i; } }
            Stand(KaraxArena.Projection(S,bait,Now+KaraxArena.RallyTime));
            yield return Until(()=>S.Mode==KaraxMode.Swing,"the swing");
            yield return CheckShell(true);
            yield return Hold(.6f);
            FrameLow(player.transform.position+(player.transform.position-boss.transform.position).normalized*2,boss.transform.position,6,4);yield return Capture("07-swing.png");
            Stand(player.transform.position+Vector3.Cross(Vector3.up,(S.DashTo-S.DashFrom).normalized)*(KaraxArena.DashHalfWidth+2));
            yield return Until(()=>S.Mode==KaraxMode.Dash,"the dash");
            yield return CheckShell(true);
            yield return Until(()=>S.Mode==KaraxMode.Exposed,"the opening");
            yield return CheckShell(false);
            Log("dash bait: planet "+bait+" at "+best.ToString("0.0")+" m, pulse "+S.Pulse);
            if(S.Pulse==2) Check(S.ExposedUntil-S.ModeAt>KaraxCombos.Open(1)+1,"a pulse makes the opening longer");
            yield return Hold(.6f);
            var flank=KaraxArena.Flank(boss.transform,-1);
            FrameLow(flank-boss.transform.right*2f+boss.transform.forward*2,flank,5,2.5f);yield return Capture("08-exposed.png");
            Overview();yield return Capture("08b-exposed-wide.png");
            float before=boss.Health.Value;
            Check(boss.TakeWeaponDamage(10,player)>0 && boss.Health.Value<before,"the open core takes damage");
            boss.TakeDamage(cap);
            Check(Mathf.Abs(boss.Health.Value-cap*.75f)<1,"phase 1 damage stops at 75%");
            Check(!boss.KaraxDamageOpen && boss.TakeDamage(1)==0,"the phase floor closes the window on the same hit");
            yield return Until(()=>S.Mode==KaraxMode.Closing,"closing after the phase floor",5);
            yield return CheckShell(true);
            yield return Until(()=>S.Phase==2 && S.Mode==KaraxMode.Gather,"phase 2 begins",15);
            Check(S.Song.Count==2 && S.Song.Lit==0 && S.Revealed==0 && player.KaraxHeld.Empty,"phase 2: two planets, a new melody, carries reset");

            // Phase 2: let the whole window run out; the same melody comes back.
            uint order=S.Song.Order;
            yield return Until(()=>Summons().Length>0,"phase 2 minions");
            Summons()[0].TakeDamage(1e5f,player);
            yield return LightAll();
            yield return Until(()=>S.Mode==KaraxMode.Swing,"phase 2 window");
            Stand(boss.transform.position+boss.transform.right*14);
            yield return Until(()=>S.Mode==KaraxMode.Recover,"recovery after the first timed opening",20);
            yield return CheckShell(true);
            yield return Until(()=>S.Series==2 && S.Chain==1,"two dashes in a row in the last attack",60);
            yield return Until(()=>S.Mode==KaraxMode.Closing,"three attacks run out",60);
            yield return Until(()=>S.Mode==KaraxMode.Gather,"back to gathering",15);
            Check(S.Phase==2 && S.Song.Order==order && S.Song.Lit==KaraxCombos.Kept(S.Song.Count,1) && S.Revealed==1 && S.Attempt==1,"without the quarter the same melody comes back, half of it lit");
            Check(Mathf.Abs(boss.Health.Value-cap*.75f)<1,"damage dealt stays (none was dealt)");
            yield return LightAll();
            yield return Until(()=>S.Mode==KaraxMode.Exposed,"phase 2 opening",20);
            yield return CheckShell(false);
            boss.TakeDamage(cap);
            Check(Mathf.Abs(boss.Health.Value-cap*.5f)<1,"phase 2 damage stops at 50%");
            yield return Until(()=>S.Phase==3 && S.Mode==KaraxMode.Gather,"phase 3 begins",15);
            Check(S.Song.Count==4,"phase 3 asks one hero for four planets");
            yield return Until(()=>Summons().Any(e=>e.Spec.Archetype==EnemyArchetype.KaraxCrystalbearer) || boss.KaraxStrikeList.Count>0,"phase 3 pressure",20);
            yield return Hold(2);
            Overview();yield return Capture("09-phase3.png");
            yield return LightAll();
            yield return Until(()=>S.Mode==KaraxMode.Exposed,"phase 3 opening",20);
            yield return CheckShell(false);
            boss.TakeDamage(cap);
            yield return Until(()=>S.Phase==4 && S.Mode==KaraxMode.Gather,"phase 4 begins",15);
            Check(S.Song.Count==4,"the last phase asks one hero for four planets");
            yield return LightAll();
            yield return Until(()=>S.Mode==KaraxMode.Swing,"phase 4 swing",10);
            KaraxStrike[] Beams() { var list=new System.Collections.Generic.List<KaraxStrike>();foreach(var k in boss.KaraxStrikeList) if(k.Kind==KaraxAct.Beam) list.Add(k);return list.ToArray(); }
            var beams=Beams();
            Check(beams.Length>0,"beams run between projections in the last phase");
            foreach(var k in beams)
                Check(KaraxArena.SegmentDistance(S.DashTo,KaraxArena.Projection(S,k.A,k.Until),KaraxArena.Projection(S,k.B,k.Until))>4,"a beam leaves the place of the first dash free");
            yield return Until(()=>Now>beams[0].At+.1,"beams go live",5);
            Overview();yield return Capture("10-beams.png");
            yield return Until(()=>S.Mode==KaraxMode.Exposed,"phase 4 opening",12);
            yield return CheckShell(false);
            Check(Beams().All(k=>Now>k.Until-.05),"beams are gone when the shell opens");
            yield return Until(()=>boss.KaraxStrikeList.Count>0,"open, he still strikes",4);

            // Death.
            var at=boss.transform.position;
            boss.TakeDamage(1e7f);
            yield return Until(()=>!boss || !boss.IsSpawned,"Karax dies");
            yield return null;
            var remains=GameObject.Find("Karax remains");
            Check(remains,"his remains play out after despawn");
            var deathView=remains.GetComponent<KaraxVisual>();
            var carapace=deathView ? deathView.ShieldRenderer : null;
            Check(carapace && !carapace.enabled && !GameObject.Find("Karax planet marks"),"the death scene has no shield or floor projections / "+RenderState(carapace));
            Check(run.BossDropReady.Value,"boss reward appears");
            Vector3 inward=center-at;inward.y=0;inward=inward.sqrMagnitude>1 ? inward.normalized : Vector3.back;
            Vector3 eye=at+inward*13;
            yield return new WaitForSeconds(1.5f);FrameLow(eye,at,0,5);yield return Capture("11-death.png");
            yield return new WaitForSeconds(1.8f);FrameLow(eye,at,0,5);yield return Capture("12-black-hole.png");
            yield return new WaitForSeconds(1.5f);FrameLow(eye,at,0,5);yield return Capture("12b-swallow.png");
            yield return new WaitForSeconds(.75f);FrameLow(eye,at,0,5);yield return Capture("13-implosion.png");yield return new WaitForSeconds(.4f);FrameLow(eye,at,0,5);yield return Capture("14-burnt.png");
            yield return Until(()=>!GameObject.Find("Karax remains") && !GameObject.Find("Karax arena"),"remains and arena clean up",12);
            yield return Until(()=>run.Remaining.Value==0,"the site is cleared",5);
            Check(errors==0,"no errors or exceptions in the log / "+firstError);
            Log("DONE "+checks+" checks");
            Application.logMessageReceived-=OnLog;
            session.Manager.Shutdown();
            Application.Quit(0);
        }
    }
}
#endif
