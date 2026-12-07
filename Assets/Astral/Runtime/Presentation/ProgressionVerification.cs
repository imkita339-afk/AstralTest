#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    // Explicit developer run. Exercises the shipped network behaviours and renders their actual GUI.
    internal sealed partial class ProgressionVerification : MonoBehaviour
    {
        string output,mode;bool running;int checks;double deadline;
        readonly Stack<IEnumerator> work=new Stack<IEnumerator>();
        AstralPlayer player;AstralSession session;AstralHUD hud;RunDirector run;
        const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Initialize()
        {
            var args=Environment.GetCommandLineArgs();int at=Array.IndexOf(args,"-astral-progression-review"),folder=Array.IndexOf(args,"-astral-progression-output");
            if(at<0 || folder<0 || at+1>=args.Length || folder+1>=args.Length) return;
            var review=new GameObject("Progression integration review").AddComponent<ProgressionVerification>();
            review.mode=args[at+1];review.output=args[folder+1];Directory.CreateDirectory(review.output);
            review.deadline=Time.realtimeSinceStartupAsDouble+400;review.work.Push(review.Exercise());review.running=true;
        }
        void Update()
        {
            if(!running) return;
            try
            {
                if(Time.realtimeSinceStartupAsDouble>deadline) throw new Exception("Progression review timeout");
                if(work.Count==0) { Finish(0);return; }
                var job=work.Peek();if(!job.MoveNext()) work.Pop();else if(job.Current is IEnumerator nested) work.Push(nested);
            }
            catch(Exception e) { File.AppendAllText(Path.Combine(output,mode+".txt"),"FAIL "+e+"\n");Debug.LogException(e);Finish(1); }
        }
        void Finish(int code) { running=false;File.AppendAllText(Path.Combine(output,mode+".txt"),"RESULT "+code+" / checks "+checks+"\n");Application.Quit(code); }
        void Check(bool pass,string label) { if(!pass) throw new Exception(label);checks++;File.AppendAllText(Path.Combine(output,mode+".txt"),"PASS "+label+"\n"); }
        static IEnumerator Wait(float seconds) { float until=Time.time+seconds;while(Time.time<until) yield return null; }
        static IEnumerator Until(Func<bool> ready,float seconds=25,Func<string> detail=null)
        {
            float until=Time.realtimeSinceStartup+seconds;
            while(!ready())
            {
                if(Time.realtimeSinceStartup>until) throw new Exception(detail?.Invoke() ?? "Condition timed out");
                yield return null;
            }
        }
        void Signal(string name) => File.WriteAllText(Path.Combine(output,name+".ready"),"ready");
        bool Signaled(string name) => File.Exists(Path.Combine(output,name+".ready"));
        static object Call(object target,string method,params object[] args) => target.GetType().GetMethod(method,Hidden).Invoke(target,args);
        static void Set(object target,string field,object value) => target.GetType().GetField(field,Hidden).SetValue(target,value);
        static void Position(GameObject go,Vector3 point)
        { var cc=go.GetComponent<CharacterController>();if(cc) cc.enabled=false;go.transform.position=point;if(cc) cc.enabled=true;Physics.SyncTransforms(); }
        IEnumerator Capture(string name)
        {
            yield return Wait(.3f);ScreenCapture.CaptureScreenshot(Path.Combine(output,name+".png"));yield return Wait(.25f);
        }
        void Publish() => Call(player,"PublishBoard");
        void Fixture(string planet,params string[] stars)
        {
            player.ResetPlanetEffects();player.Inventory.Clear();int id=1;
            if(planet!=null) player.Inventory.Add(new InventoryItem(id++,session.Catalog.Star(planet).Spec,new Cell(-1,-1)){OnField=true,X=0,Y=0});
            var directions=new[]{Vector2.right,Vector2.left,Vector2.up,Vector2.down};
            for(int i=0;i<stars.Length;i++)
            {
                var star=new InventoryItem(id++,session.Catalog.Star(stars[i]).Spec,new Cell(-1,-1)){OnField=true};
                var point=directions[i%4]*(planet==null ? .4f : player.Inventory[0].Radius+star.Radius);
                star.X=point.x;star.Y=point.y;player.Inventory.Add(star);
            }
            Set(player,"nextItemId",100);Publish();
        }
        void ReadyPlanetCycles()
        {
            Call(player,"TickPlanets");
            var cycles=(System.Collections.IDictionary)typeof(AstralPlayer).GetField("planetCycles",Hidden).GetValue(player);
            foreach(object cycle in cycles.Values)
            { cycle.GetType().GetField("ReadyAt").SetValue(cycle,Time.time-1);cycle.GetType().GetField("ActivatedAt").SetValue(cycle,Time.time-16); }
            Set(player,"lastPlanetDamageAt",Time.time-16);
        }
        AstralEnemy Target(float distance=1.5f,bool training=true)
        {
            var point=SectorWorld.Instance.SurfacePoint(player.transform.position+Vector3.forward*distance,.02f);
            var go=Instantiate(session.EnemyPrefab,point,Quaternion.identity);var enemy=go.GetComponent<AstralEnemy>();enemy.RoleIndex=0;enemy.HomeZoneIndex=0;
            go.GetComponent<Unity.Netcode.NetworkObject>().Spawn();enemy.TrainingTarget.Value=training;enemy.Health.Value=1000;enemy.enabled=false;return enemy;
        }
        void RemoveTargets()
        { foreach(var e in FindObjectsByType<AstralEnemy>(FindObjectsSortMode.None)) if(e.IsSpawned) e.NetworkObject.Despawn(); }
        IEnumerator Exercise()
        {
            Debug.developerConsoleVisible=false;while(!Application.isBatchMode && !UnityEngine.Rendering.SplashScreen.isFinished) yield return null;
            Screen.SetResolution(1440,900,FullScreenMode.Windowed);yield return Wait(.25f);
            session=AstralSession.Instance;session.Port=7863;session.Address="127.0.0.1:7863";session.RequestedSeed=71334;session.ForcedBiome=0;
            bool solo=mode=="solo";
            int attempts=session.Attempts;
            if(mode=="client") yield return Until(()=>Signaled("HostListening"),90);
            session.StartSession(mode!="client");PlayerPrefs.SetInt("Astral.Attempts",attempts);
            if(mode=="host") Signal("HostListening");
            yield return Until(()=>AstralPlayer.Local && RunDirector.Instance && RunDirector.Instance.Phase.Value==RunPhase.Sanctuary);
            player=AstralPlayer.Local;run=RunDirector.Instance;hud=session.GetComponent<AstralHUD>();
            Screen.SetResolution(1440,900,FullScreenMode.Windowed);yield return Wait(.4f);
            Check(player.Inventory.Count==0 && player.Items.Count==0,"new run starts with zero stars and zero stored items");
            if(Environment.GetCommandLineArgs().Contains("-astral-loot-only"))
            {
                if(mode=="client")
                {
                    player.ChooseStartingWeapon(WeaponForm.Twin);
                    Signal("LootPeerReady");yield return Until(()=>Signaled("LootFinished"),180);
                    Check(player.Inventory.Any(i=>!i.IsPlanet),"the peer receives its own room stars over the network");
                    Signal("LootPeerChecked");yield break;
                }
                if(!solo) yield return Until(()=>RunDirector.Players.Length==2 && Signaled("LootPeerReady"),90);
                yield return LootRules();
                if(!solo) { Signal("LootFinished");yield return Until(()=>Signaled("LootPeerChecked")); }
                yield break;
            }
            yield return StartingWeapon(solo);
            if(!solo) yield return Until(()=>RunDirector.Players.Length==2,90);
            yield return TreasureRoom(solo);
            if(solo) { yield return PlanetariumReward(true);yield return TreasureNextFloor();yield break; }
            if(Environment.GetCommandLineArgs().Contains("-astral-treasure-only"))
            {
                yield return PlanetariumReward(false);
                Signal(mode+"Finished");
                yield return Until(()=>Signaled((mode=="host" ? "client" : "host")+"Finished"));
                yield return Wait(.5f);yield break;
            }
            var camera=Camera.main;camera.GetComponent<OrbitCamera>().enabled=false;
            if(mode=="client") { yield return Client();yield break; }
            yield return Until(()=>RunDirector.Players.Length==2 && Signaled("ClientReady"));run.enabled=false;
            var specs=session.Catalog.Stars.Select(asset=>asset.Spec).ToArray();
            var planetIds=specs.Where(spec=>spec.Kind==ItemKind.Planet).Select(spec=>spec.Id).ToArray();
            Check(Enum.GetValues(typeof(AttributeKind)).Cast<AttributeKind>().All(attribute=>
                Enumerable.Range(1,3).All(rank=>DustEconomy.StarIndex(specs,attribute,rank)>=0)) &&
                planetIds.Length>=5 && planetIds.Distinct(StringComparer.OrdinalIgnoreCase).Count()==planetIds.Length,
                "the catalog supplies every treasure tier and unique definitions for the planet drafts");
            Check(session.Catalog.Star("spatium").Spec.Kind==ItemKind.Planet && session.Catalog.Star("spatium").Spec.Rarity==5,"Spatium belongs to rarity-five planet content");
            Check(Resources.Load<Texture2D>("Progression/AttributeAtlas"),"generated raster attribute icons are packaged");
            int starsBeforeBoss=player.Inventory.Count;
            run.OnBossDefeated(player.transform.position+Vector3.forward*5);yield return Wait(.15f);
            Call(run,"UpdateBossDropVisual");
            Check(run.BossDropReady.Value && player.PendingReward.Value==0 && GameObject.Find("Planet reward / one of five"),"boss death creates a physical reward before pickup");
            Position(player.gameObject,run.BossDropPosition.Value);yield return Until(()=>player.PendingReward.Value==1);
            Check(player.BossRewardClaimed.Value && player.RewardIndices.Length==5 && player.RewardIndices.All(i=>session.Catalog.Stars[i].Spec.Kind==ItemKind.Planet),"approaching the cube opens exactly five planet choices");
            yield return Capture("Planet-choice-1440");
            Screen.SetResolution(1280,720,FullScreenMode.Windowed);yield return Capture("Planet-choice-1280");
            player.TakeReward(player.RewardIndices[0]);yield return Wait(.2f);
            Check(player.Inventory.Count==starsBeforeBoss+1 && player.PendingReward.Value==0,"boss cube grants only one planet");
            run.BossDropReady.Value=false;Call(run,"UpdateBossDropVisual");Screen.SetResolution(1440,900,FullScreenMode.Windowed);
            var remote=RunDirector.Players.First(p=>p!=player);
            Fixture("earth","anchor","lumen","pulse","shell");
            foreach(var item in player.Inventory) { item.X-=.5f;item.Y+=.4f; }
            var space=new InventoryItem(20,session.Catalog.Star("spatium").Spec,new Cell(-1,-1)){OnField=true,X=.46f,Y=-.31f};
            player.Inventory.Add(space);
            var feeding=new[]{"shell","shell","anchor","lumen","pulse"};
            for(int i=0;i<feeding.Length;i++)
            {
                var star=new InventoryItem(23+i,session.Catalog.Star(feeding[i]).Spec,new Cell(-1,-1)){OnField=true};
                float angle=i*2*Mathf.PI/feeding.Length,distance=space.Radius+star.Radius;
                star.X=space.X+distance*Mathf.Cos(angle);star.Y=space.Y+distance*Mathf.Sin(angle);player.Inventory.Add(star);
            }
            player.Inventory.Add(new InventoryItem(21,session.Catalog.Star("anchor").Spec,new Cell(-1,-1)){OnField=true,X=-.8f,Y=-.4f});
            player.Inventory.Add(new InventoryItem(22,session.Catalog.Star("anchor").Spec,new Cell(-1,-1)){OnField=true,X=-.56f,Y=-.4f});Publish();
            Check(player.Build.ActivePlanets.Count==2 && StarProgression.FusionPairs(player.Inventory).Count==1,"active Earth and Spatium coexist with a prepared fusion pair");
            hud.SetBoardOpen(true);Set(hud,"developmentOpen",false);yield return Capture("Inventory-build-1440");
            Screen.SetResolution(1920,1080,FullScreenMode.Windowed);yield return Capture("Inventory-build-1920");Screen.SetResolution(1440,900,FullScreenMode.Windowed);
            Signal("HostFixtureReady");yield return Until(()=>Signaled("ClientSnapshot"));
            Check(remote.Inventory.Count==remote.TreasureStars.Count && remote.Inventory[0].Detached && Mathf.Abs(remote.Inventory[0].X-.65f)<.01f,"remote owner reward, continuous movement and single-item detach reach the authoritative server");
            int before=player.Inventory.Count;int merged=player.MergeStarsForFloor();
            Check(merged==1 && player.Inventory.Count==before-1 && player.Inventory.Any(i=>i.Spec.Id=="anchor_1"),"floor-transition hook upgrades the prepared pair once");
            Signal("HostMerged");yield return Until(()=>Signaled("ClientDone"));
            run.BossDropReady.Value=false;yield return PlanetAbilities();
            yield return Rework();
            Fixture(null,"shell");
            player.Recover(1);
            float beforeFall=player.Health.Value;
            player.TeleportOwnerClientRpc(player.transform.position+Vector3.down*100f);
            yield return Until(()=>player.Health.Value<beforeFall && player.transform.position.y>-22);
            Check(player.Stats.Totum>CombatStats.StartingPoints && Mathf.Abs(beforeFall-player.Health.Value-player.MaxHealth*25f/120f)<.01f,"void fall scales with the hero's equipped Totum star and returns the hero to safety");
            RemoveTargets();Fixture(null);player.Health.Value=player.MaxHealth;
            int blows=0;while(player.Health.Value>0 && blows<10) { player.ReceiveDamage(22);blows++; }
            Check(blows==6,"120-HP zero-star player dies after six unblocked ordinary twenty-two-damage hits");
            player.Recover(1);Signal("HostComplete");yield return Wait(.4f);
        }
        IEnumerator Client()
        {
            Check(!player.CanUseAdminPanel && !player.TryAdminGiveStar(0,1,-1,out _),"remote client cannot use host-only item grants");Signal("ClientReady");
            int id=player.Inventory[0].InstanceId;
            player.MoveItem(id,.65f,0,true);yield return Until(()=>player.Inventory[0].OnField && Mathf.Abs(player.Inventory[0].X-.65f)<.01f);
            player.DetachItem(id);yield return Until(()=>player.Inventory[0].Detached);
            yield return Until(()=>Signaled("HostFixtureReady"));var host=RunDirector.Players.First(p=>p!=player);
            yield return Until(()=>host.Inventory.Count==13 && host.Build.ActivePlanets.Count==2);
            Check(Mathf.Abs(host.Build.SpaceBonus-.25f)<.001f && StarProgression.FusionPairs(host.Inventory).Count==1,"client reconstructs host planet activation, expansion and prepared fusion");
            Check(host.Items.Count==host.Inventory.Count && host.Build.Links.Count(l=>host.Inventory.First(i=>i.InstanceId==l.B).IsPlanet)==9,"typed inventory and direct activation links agree across peers");
            Signal("ClientSnapshot");yield return Until(()=>Signaled("HostMerged"));
            yield return Until(()=>host.Inventory.Count==12 && host.Inventory.Any(i=>i.Spec.Id=="anchor_1"));
            Check(StarProgression.FusionPairs(host.Inventory).Count==0,"client sees the merged tier and consumed pair after the server transition");
            player.ReleaseItem(id);yield return Until(()=>!player.Inventory[0].Detached);Signal("ClientDone");
            yield return ClientRework();
            yield return Until(()=>Signaled("HostComplete"),120);
        }
        IEnumerator PlanetAbilities()
        {
            RemoveTargets();Position(player.gameObject,SectorWorld.Instance.SurfacePoint(SectorWorld.Instance.Position(0),.1f));yield return Wait(.3f);
            Camera.main.transform.position=player.transform.position+new Vector3(0,6,-9);Camera.main.transform.LookAt(player.transform.position+Vector3.up*.7f);
            hud.SetBoardOpen(false);
            Fixture("mercury","pulse","anchor");ReadyPlanetCycles();yield return Wait(.1f);
            Check(player.PlanetMoveMultiplier>1.1f,"Mercury grants movement after fifteen damage-free seconds");
            player.ReceiveDamage(1);Check(player.PlanetMoveMultiplier==1,"received damage immediately removes Mercury acceleration");
            var target=Target();Fixture("venus","lumen","lumen","pulse");ReadyPlanetCycles();float hp=target.Health.Value;yield return Wait(.15f);
            Check(player.VenusAuraActive.Value && target.Health.Value<hp,"Venus applies its active gravity aura and periodic Lux damage");
            yield return Capture("Venus-aura");
            Fixture("earth","anchor","lumen","pulse","shell");ReadyPlanetCycles();hp=target.Health.Value;
            // Earth now travels up/apex/down. Observe the real hit instead of the former straight-flight .8s expectation.
            yield return Until(()=>target && target.Health.Value<hp,1.8f);
            Check(target.Health.Value<hp,"Earth launches a real server missile that damages a nearby enemy");
            Fixture("moon","lumen","pulse");ReadyPlanetCycles();yield return Wait(.15f);
            Check(target.MoveSpeedFactor<.9f,"Moon slows a nearby enemy when its twelve-second cycle is ready");
            Fixture(null);yield return Wait(.1f);Check(target.MoveSpeedFactor==1,"removing Moon removes its sourced slow");
            Fixture("phobos","anchor","pulse");target.TrainingTarget.Value=false;Call(player,"QueuePlanetDash");
            yield return Wait(.35f);
            Check(typeof(AstralEnemy).GetField("planetFear",Hidden).GetValue(target)!=null,"Phobos dash applies fear to an ordinary enemy");
            Vector3 before=target.transform.position;for(int i=0;i<12;i++) { Call(target,"TickPlanetControl");yield return null; }
            Check(Vector3.Distance(target.transform.position,player.transform.position)>Vector3.Distance(before,player.transform.position),"feared enemy actually flees through the terrain navigation");
            Call(target,"ClearPlanetControl");target.Boss.Value=true;Call(player,"QueuePlanetDash");
            yield return Wait(.35f);
            Check(typeof(AstralEnemy).GetField("planetFear",Hidden).GetValue(target)==null,"bosses are immune to Phobos fear");target.Boss.Value=false;
            Position(target.gameObject,SectorWorld.Instance.SurfacePoint(player.transform.position+Vector3.forward*1.5f,.02f));
            Fixture("neptune","lumen");hp=target.Health.Value;
            // The target stands 1.5 m along +Z. A wave aimed away from it must not reach it.
            Set(player,"planetAim",Vector3.back);
            for(int i=0;i<14;i++) Call(player,"RegisterPlanetWeaponHit");
            Check(target.Health.Value==hp,"Neptune does not fire before the fifteenth successful weapon hit");
            Call(player,"RegisterPlanetWeaponHit");yield return Wait(.9f);
            Check(target.Health.Value==hp,"Neptune wave runs toward the aim, not around the hero");
            Set(player,"planetAim",Vector3.forward);
            for(int i=0;i<15;i++) Call(player,"RegisterPlanetWeaponHit");
            yield return Until(()=>target.Health.Value<hp,2);
            Check(typeof(AstralEnemy).GetField("planetKnockback",Hidden).GetValue(target)!=null,"Neptune wave reaches an enemy in front along the ground with damage and knockback");
            Fixture("pluto","anchor","lumen");target.Health.Value=1;Vector3 death=target.transform.position;target.TakeDamage(100);
            var clouds=(System.Collections.IList)typeof(AstralPlayer).GetField("plutoClouds",Hidden).GetValue(player);
            Check(clouds.Count==1,"nearby enemy death creates a Pluto cloud through the real death hook");
            player.NotifyPlanetEnemyDeath(death);var survivor=Target();hp=survivor.Health.Value;yield return Wait(1.15f);
            float maximum=(player.Stats[AttributeKind.Gravis]+player.Stats[AttributeKind.Lux])/2;
            Check(survivor.Health.Value<hp && hp-survivor.Health.Value<=maximum+.01f,"overlapping Pluto clouds deal one periodic owner damage tick");
            float lastPulseAt=Time.time-.18f;
            foreach(var cloud in clouds)
            {
                cloud.GetType().GetField("BornAt").SetValue(cloud,lastPulseAt-4f);
                cloud.GetType().GetField("ExpiresAt").SetValue(cloud,lastPulseAt);
            }
            Set(player,"nextPlutoTick",lastPulseAt);
            hp=survivor.Health.Value;
            Call(player,"TickPlutoClouds");
            Check(Mathf.Abs(hp-survivor.Health.Value-maximum)<.01f && clouds.Count==0,"a frame 180 ms late delivers the final shared Pluto pulse exactly once");
            player.NotifyPlanetEnemyDeath(death);
            Fixture(null);hp=survivor.Health.Value;yield return Wait(1.1f);
            Check(survivor.Health.Value==hp && clouds.Count==0,"removing Pluto cancels clouds and prevents further damage");
            foreach(var material in session.Catalog.Biomes.Select(b=>b.TerrainMaterial)) Check(material && material.shader.isSupported,"biome surface shader is supported by the actual GPU");
            RemoveTargets();Fixture(null);player.Recover(1);run.Phase.Value=RunPhase.Combat;
            var pursuer=Target(3,false);pursuer.enabled=true;float beforeCombat=player.Health.Value;
            yield return Until(()=>player.Health.Value<beforeCombat,10);
            Check(beforeCombat-player.Health.Value>=20,"ordinary enemy closes distance and lands a real twenty-plus-damage attack");
            RemoveTargets();run.Phase.Value=RunPhase.Sanctuary;player.Recover(1);
        }
    }
}
#endif
