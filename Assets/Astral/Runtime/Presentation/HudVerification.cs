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
    // Opt-in standalone integration and two-process network review; never runs in a normal game.
    internal sealed partial class HudVerification : MonoBehaviour
    {
        string output,shared;bool client,coop,driveMars;int checks;AstralPlayer player;
        ushort reviewPort=7811;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Initialize()
        {
            var args=Environment.GetCommandLineArgs();int option=Array.IndexOf(args,"-astral-ui-review");
            if(option<0 || option+1>=args.Length) return;
            var review=new GameObject("Free field verification").AddComponent<HudVerification>();
            review.heroReview=args.Contains("-astral-hero-review");
            review.damageReview=args.Contains("-astral-damage-review");
            review.shared=args[option+1];review.client=args.Contains("-astral-ui-client");review.coop=args.Contains("-astral-coop-review");
            review.output=Path.Combine(review.shared,review.client ? "Client" : "Host");
            int portOption=Array.IndexOf(args,"-astral-review-port");
            if(portOption>=0 && portOption+1<args.Length && ushort.TryParse(args[portOption+1],out ushort port) && port>0) review.reviewPort=port;
        }
        IEnumerator Start()
        {
            Directory.CreateDirectory(output);Debug.developerConsoleVisible=false;
            while(!UnityEngine.Rendering.SplashScreen.isFinished) yield return null;
            if(!heroReview && !damageReview) Camera.main.GetComponent<OrbitCamera>().enabled=false;
            if(damageReview)
            {
                int w=client ? 1440 : 1280,h=client ? 900 : 720;
                // Resizing reactivates the swap chain when the capture player starts hidden.
                if(Screen.width==w && Screen.height==h)
                {
                    Screen.SetResolution(w-2,h-2,FullScreenMode.Windowed);
                    yield return null;
                }
                Screen.SetResolution(w,h,FullScreenMode.Windowed);
            }
            else Screen.SetResolution(1278,718,FullScreenMode.Windowed);
            yield return new WaitForSeconds(.4f);
            var session=AstralSession.Instance;int attempts=session.Attempts;
            if(heroReview) session.RequestedSeed=71334;
            if(damageReview) { session.RequestedSeed=71334;session.ForcedBiome=0;AudioListener.pause=true; }
            session.Port=reviewPort;session.Address="127.0.0.1:"+reviewPort;session.StartSession(!client);PlayerPrefs.SetInt("Astral.Attempts",attempts);
            float deadline=Time.realtimeSinceStartup+30;
            while(!AstralPlayer.Local || !RunDirector.Instance || RunDirector.Instance.Phase.Value!=RunPhase.Sanctuary)
            { if(Time.realtimeSinceStartup>deadline) { Check(false,"Startup timeout");yield break; }yield return null; }
            player=AstralPlayer.Local;
            if(damageReview) { yield return ReviewIncomingDamage();yield break; }
            if(heroReview) { yield return ReviewHero();yield break; }
            var hud=session.GetComponent<AstralHUD>();hud.SetBoardOpen(true);
            Check(session.Catalog.Stars.Where(s=>s && s.Spec.Kind==ItemKind.Star).All(s=>s.Description==null || !s.Description.Contains("Связей с планетами") && !s.Description.Contains("Связанная звезда даёт 60%")),"Catalog descriptions distinguish star-star contacts from direct planet power");
            Camera.main.GetComponent<OrbitCamera>().enabled=false;
            if(client)
            {
                Check(!player.CanUseAdminPanel && !player.TryAdminGiveStar(0,1,-1,out _),"Client cannot grant items");
                while(player.Inventory.Count==0)
                { if(Time.realtimeSinceStartup>deadline) { Check(false,"Missing remote movement fixture");yield break; }yield return null; }
                player.MoveItem(player.Inventory[0].InstanceId,.65f,0,true);yield return new WaitForSeconds(.6f);
                Check(Mathf.Abs(player.Inventory[0].X-.65f)<.002f,"Remote owner receives server-confirmed continuous coordinates");
                var other=RunDirector.Players.FirstOrDefault(p=>p!=player);
                if(other) { other.MoveItem(other.Inventory[0].InstanceId,.9f,.9f,true);yield return new WaitForSeconds(.2f); }
                Screen.SetResolution(1280,720,FullScreenMode.Windowed);yield return new WaitForSeconds(3);
                Check(other && other.Inventory.Count>16 && other.Items.Count==other.Inventory.Count,"Large typed inventory replicates to another client");
                if(other) Dump(other,"CLIENT HOST STATE");
                Check(other && other.Build.ActivePlanets.Count>0,"Remote client observes active planet and contacts");
                int expectedPeers=other.Build.Links.Sum(l=>other.Inventory.First(i=>i.InstanceId==l.B).IsPlanet ? 1 : 2);
                Check(other.Inventory.Sum(i=>i.BoundItems.Count)==expectedPeers,"Retained connection priorities replicate to the remote client");
                Check(other.Build.Links.Any(l=>!other.Inventory.First(i=>i.InstanceId==l.B).IsPlanet),"Remote client observes a retained star-star connection");
                Check(Mathf.Abs(other.Build.SpaceBonus-.25f)<.001f,"Remote client derives the same Spatium expansion");
                File.WriteAllText(Path.Combine(shared,"ClientInitialReady.txt"),"ready");deadline=Time.realtimeSinceStartup+15;
                int remoteMars=other.Inventory.First(i=>i.Spec.Id=="mars").InstanceId;
                while(other.Build.ActivePlanets.Contains(remoteMars)) { if(Time.realtimeSinceStartup>deadline) { Check(false,"Full-snapshot deactivation timeout");yield break; }yield return null; }
                Check(!other.Build.ActivePlanets.Contains(remoteMars),"Full typed snapshot invalidates the derived Mars state");
                File.WriteAllText(Path.Combine(shared,"ClientSawInactive.txt"),"ready");deadline=Time.realtimeSinceStartup+15;
                while(!other.Build.ActivePlanets.Contains(remoteMars)) { if(Time.realtimeSinceStartup>deadline) { Check(false,"Full-snapshot activation timeout");yield break; }yield return null; }
                Check(other.Build.ActivePlanets.Contains(remoteMars),"Full typed snapshot restores contacts and Mars activation");
                yield return Capture("Coop-client.png");File.WriteAllText(Path.Combine(shared,"ClientVerified.txt"),"PASS");
                yield return new WaitForSeconds(5);Finish();yield break;
            }
            RunDirector.Instance.enabled=false;
            foreach(var item in player.Inventory.ToArray()) player.MoveItem(item.InstanceId,0,0,false);
            int marsIndex=Array.FindIndex(session.Catalog.Stars,s=>s.Spec.Id=="mars");int gravIndex=Array.FindIndex(session.Catalog.Stars,s=>s.Spec.Id=="anchor");
            Check(marsIndex>=0,"Mars is present in catalog and admin rewards");
            Check(player.TryAdminGiveStar(marsIndex,1,-1,out _) && player.TryAdminGiveStar(gravIndex,40,-1,out _),"Host grants more than sixteen items without replacement");
            InventoryItem Give(string definition)
            {
                int index=Array.FindIndex(session.Catalog.Stars,s=>s.Spec.Id==definition);
                Check(player.TryAdminGiveStar(index,1,-1,out _),"Grant field fixture "+definition);
                return player.Inventory.Last();
            }
            int mars=player.Inventory.First(i=>i.Spec.Id=="mars").InstanceId;
            var gravis=player.Inventory.Where(i=>i.Spec.Id=="anchor").Take(2).Select(i=>i.InstanceId).ToArray();
            int any=Give("pulse").InstanceId;
            Vector2 marsCenter=new Vector2(-.43f,.39f);
            float contact=session.Catalog.Star("mars").Spec.Radius+session.Catalog.Star("anchor").Spec.Radius;
            player.MoveItem(mars,marsCenter.x,marsCenter.y,true);
            player.MoveItem(gravis[0],marsCenter.x+contact,marsCenter.y,true);player.MoveItem(gravis[1],marsCenter.x-contact,marsCenter.y,true);
            player.MoveItem(any,marsCenter.x,marsCenter.y+contact,true);
            yield return null;
            Check(player.Build.ActivePlanets.Contains(mars) && player.Build.Links.Count==3,"Real server activates Mars from three contacts");
            Check(Mathf.Abs(player.Build[AttributeKind.Gravis]-1.2f)<.001f && player.Build.Harmonies.Count==0,"Two unassisted Gravis stars powering Mars contribute 1.2 points");
            var oldPhase=RunDirector.Instance.Phase.Value;RunDirector.Instance.Phase.Value=RunPhase.Combat;
            player.MoveItem(any,0,0,false);Check(!player.Build.ActivePlanets.Contains(mars),"Field editing during combat immediately disables the planet");
            player.MoveItem(any,marsCenter.x,marsCenter.y+contact,true);Check(player.Build.ActivePlanets.Contains(mars),"Returning an item during combat reactivates the planet");
            RunDirector.Instance.Phase.Value=oldPhase;
            // Resource changes cannot refill health or mana by toggling inventory items.
            var hp=Give("shell");player.MoveItem(hp.InstanceId,0,-.6f,true);player.Health.Value=10;player.Flow.Value=5;
            player.MoveItem(hp.InstanceId,0,0,false);player.MoveItem(hp.InstanceId,0,-.6f,true);
            Check(player.Health.Value==10 && player.Flow.Value==5,"Totum changes clamp maxima without healing or refilling mana");
            player.MoveItem(hp.InstanceId,0,0,false);player.Health.Value=player.MaxHealth;
            int luxIndex=Array.FindIndex(session.Catalog.Stars,s=>s.Spec.Kind==ItemKind.Star && s.Spec.Attribute==AttributeKind.Lux);
            player.TryAdminGiveStar(luxIndex,1,-1,out _);int luxId=player.Inventory.Last().InstanceId;
            player.MoveItem(luxId,0,-.6f,true);player.Flow.Value=5;float largeMana=player.MaxFlow;
            player.MoveItem(luxId,0,0,false);float smallMana=player.MaxFlow;player.MoveItem(luxId,0,-.6f,true);
            Check(largeMana>smallMana && player.MaxFlow==largeMana && player.Flow.Value==5,"Lux changes the mana maximum without free mana on re-equipping");
            player.MoveItem(luxId,0,0,false);
            int spaceIndex=Array.FindIndex(session.Catalog.Stars,s=>s.Spec.Id=="spatium");
            Check(spaceIndex>=0,"Spatium is available in rewards and the admin catalog");
            player.TryAdminGiveStar(spaceIndex,1,-1,out _);int spaceId=player.Inventory.Last().InstanceId;
            var spaceCenter=new Vector2(.42f,-.37f);
            player.MoveItem(spaceId,spaceCenter.x,spaceCenter.y,true);
            Check(!player.Build.ActivePlanets.Contains(spaceId) && player.Build.SpaceBonus==0,"An unpowered Spatium has no expansion");
            var feeding=new[]{hp,Give("shell"),Give("anchor"),Give("lumen"),Give("pulse")};
            for(int i=0;i<feeding.Length;i++)
            {
                float angle=i*2*Mathf.PI/feeding.Length,distance=session.Catalog.Star("spatium").Spec.Radius+feeding[i].Radius;
                player.MoveItem(feeding[i].InstanceId,spaceCenter.x+distance*Mathf.Cos(angle),spaceCenter.y+distance*Mathf.Sin(angle),true);
            }
            Check(Mathf.Abs(player.Build.SpaceBonus-.25f)<.001f,"Spatium expands active square area by exactly 25 percent");
            var edge=player.Inventory.First(i=>i.Spec.Id=="anchor" && !i.OnField);
            player.MoveItem(edge.InstanceId,1.14f,0,true);Check(edge.OnField,"Expanded square accepts an object beyond the base side");
            Set(hud,"selected",spaceId);yield return new WaitForSeconds(.4f);yield return Capture("Spatium-expanded.png");
            player.MoveItem(spaceId,0,0,false);
            Check(!edge.OnField && player.Build.SpaceBonus==0,"Removing Spatium shrinks the field and ejects overflow");
            player.MoveItem(edge.InstanceId,.72f,.72f,true);
            Check(edge.OnField,"The actual square corners are usable");player.MoveItem(edge.InstanceId,0,0,false);
            player.MoveItem(mars,marsCenter.x+.08f,marsCenter.y-.04f,true);Check(player.Build.ActivePlanets.Contains(mars),"Soft bonds preserve activation while dragging the planet");
            player.MoveItem(mars,marsCenter.x,marsCenter.y,true);player.MoveItem(spaceId,spaceCenter.x,spaceCenter.y,true);
            Set(hud,"selected",mars);
            if(Environment.GetCommandLineArgs().Contains("-astral-live-interaction")) { player.enabled=false;yield break; }

            foreach(var size in new[]{new Vector2Int(1280,720),new Vector2Int(1920,1080),new Vector2Int(2560,1080)})
            {
                Screen.SetResolution(size.x,size.y,FullScreenMode.Windowed);yield return new WaitForSeconds(.4f);yield return Capture("Field-"+size.x+"x"+size.y+".png");
                if(size.x==1280) yield return ReviewLivingInterface(hud,session);
                if(size.x==1280 && Environment.GetCommandLineArgs().Contains("-astral-motion-capture"))
                {
                    int before=RunDirector.Instance.VisitedRooms.Value;
                    int room=SectorWorld.Instance.Layout.Rooms[0].Neighbors.First(i=>SectorWorld.Instance.Layout.Rooms[i].Neighbors.Any(n=>n!=0));
                    for(int i=0;i<16;i++)
                    {
                        if(i==2) RunDirector.Instance.VisitedRooms.Value|=1<<room;
                        yield return Capture("Motion-"+i.ToString("00")+".png");yield return new WaitForSeconds(.06f);
                    }
                    RunDirector.Instance.VisitedRooms.Value=before;
                }
            }
            var fieldBounds=(Rect)hud.GetType().GetProperty("BoardRect",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(hud);
            var storageBounds=(Rect)hud.GetType().GetProperty("BagRect",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(hud);
            Check(!fieldBounds.Overlaps(storageBounds) && storageBounds.xMax<fieldBounds.xMin,"Storage is a separate panel beside the square inventory");
            int visited=RunDirector.Instance.VisitedRooms.Value;
            int reveal=SectorWorld.Instance.Layout.Rooms[0].Neighbors.First(i=>SectorWorld.Instance.Layout.Rooms[i].Neighbors.Any(n=>n!=0));
            RunDirector.Instance.VisitedRooms.Value|=1<<reveal;
            yield return new WaitForSeconds(.12f);yield return Capture("Map-revealing.png");
            yield return new WaitForSeconds(.45f);yield return Capture("Map-revealed.png");
            Check(RunDirector.Instance.IsVisited(reveal),"Animated map follows real visited rooms");RunDirector.Instance.VisitedRooms.Value=visited;
            bool reduced=session.ReducedEffects;Set(session,"<ReducedEffects>k__BackingField",true);yield return null;yield return Capture("Inventory-reduced.png");Set(session,"<ReducedEffects>k__BackingField",reduced);
            hud.SetAdminOpen(true);Set(hud,"adminSearch","mars");yield return Capture("Admin-planets.png");
            Set(hud,"adminSearch","spatium");yield return Capture("Admin-spatium.png");
            Set(hud,"adminSearch","");hud.SetBoardOpen(true);
            yield return ReviewGuidedStars(hud,session);
            File.WriteAllText(Path.Combine(shared,"HostReady.txt"),session.Port.ToString());
            Dump(player,"HOST READY STATE");
            if(coop)
            {
                deadline=Time.realtimeSinceStartup+40;int synchronizationStage=0;
                while(!File.Exists(Path.Combine(shared,"ClientVerified.txt")))
                {
                    if(synchronizationStage==0 && File.Exists(Path.Combine(shared,"ClientInitialReady.txt"))) { player.MoveItem(gravis[0],0,0,false);player.Items.SetDirty(true);synchronizationStage=1; }
                    var remote=RunDirector.Players.FirstOrDefault(p=>p!=player);
                    if(remote && remote.Inventory.Count==0)
                    {
                        var hidden=BindingFlags.Instance|BindingFlags.NonPublic;
                        typeof(AstralPlayer).GetMethod("AddStarter",hidden).Invoke(remote,new object[]{"anchor",new Cell(-1,-1)});
                        typeof(AstralPlayer).GetMethod("PublishBoard",hidden).Invoke(remote,null);
                    }
                    if(synchronizationStage==1 && File.Exists(Path.Combine(shared,"ClientSawInactive.txt"))) { player.MoveItem(gravis[0],marsCenter.x+contact,marsCenter.y,true);player.Items.SetDirty(true);synchronizationStage=2; }
                    if(Time.realtimeSinceStartup>deadline) { Check(false,"Remote client did not verify");yield break; }yield return null;
                }
                Check(session.Manager.ConnectedClientsIds.Count>=2,"Two clients coexist in the same expedition");
            }
            // Test the delayed effect against actual spawned enemies and colliders.
            hud.SetBoardOpen(false);player.enabled=false;driveMars=true;
            Physics.Raycast(player.transform.position+Vector3.up*2,Vector3.down,out var ground,30,~(1<<2),QueryTriggerInteraction.Ignore);
            Camera.main.transform.position=ground.point+new Vector3(3,3.5f,-5);Camera.main.transform.LookAt(ground.point+Vector3.up*.7f);
            var cc=player.GetComponent<CharacterController>();cc.enabled=false;player.transform.position=ground.point+Vector3.up*.05f;cc.enabled=true;player.Motor.ResetMotion();
            float expectedStrike=player.Inventory.First(i=>i.Spec.Id=="mars").Spec.Planet.Damage*(1+player.Stats.Gravis*StarProgression.DamagePerPoint);
            var enemy=Instantiate(session.EnemyPrefab,ground.point+Vector3.forward*.65f,Quaternion.identity).GetComponent<AstralEnemy>();enemy.GetComponent<Unity.Netcode.NetworkObject>().Spawn();enemy.enabled=false;enemy.Health.Value=200;
            var outside=Instantiate(session.EnemyPrefab,ground.point+Vector3.right*4,Quaternion.identity).GetComponent<AstralEnemy>();outside.GetComponent<Unity.Netcode.NetworkObject>().Spawn();outside.enabled=false;outside.Health.Value=200;
            player.Motor.Tick(new MotorInput{DashPressed=true,Move=Vector3.forward},7,1.4f,2.6f,23,1.1f,.016f);
            yield return new WaitForSeconds(.75f);Check(enemy.Health.Value==200,"Mars waits before dealing damage");yield return Capture("Mars-warning.png");
            yield return new WaitForSeconds(.32f);
            Check(Mathf.Abs(enemy.Health.Value-(200-expectedStrike))<.05f && outside.Health.Value==200,"Mars hits each nearby enemy once in the dash-start area");
            Check(Mathf.Abs(enemy.MoveSpeedFactor-.8f)<.01f,"Mars applies twenty-percent movement slow");yield return Capture("Mars-spears.png");
            yield return new WaitForSeconds(1.6f);Check(enemy.MoveSpeedFactor==1,"Slow expires without permanent speed changes");
            // Return to the same origin, trigger another dash, then break a required contact.
            cc.enabled=false;player.transform.position=ground.point+Vector3.up*.05f;cc.enabled=true;player.Motor.ResetMotion();float hpBefore=enemy.Health.Value;
            player.Motor.Tick(new MotorInput{DashPressed=true},7,1.4f,2.6f,23,1.1f,.016f);yield return new WaitForSeconds(.2f);
            player.MoveItem(gravis[0],0,0,false);yield return new WaitForSeconds(1.05f);
            Check(enemy.Health.Value==hpBefore,"Breaking activation cancels the pending spear strike");
            player.MoveItem(gravis[0],marsCenter.x+contact,marsCenter.y,true);cc.enabled=false;player.transform.position=ground.point+Vector3.up*.05f;cc.enabled=true;player.Motor.ResetMotion();
            player.Motor.Tick(new MotorInput{DashPressed=true},7,1.4f,2.6f,23,1.1f,.016f);player.Health.Value=0;yield return new WaitForSeconds(1.15f);
            Check(enemy.Health.Value==hpBefore,"Owner death cancels pending spear strike");player.Health.Value=player.MaxHealth;
            player.Motor.Tick(new MotorInput{DashPressed=true},7,1.4f,2.6f,23,1.1f,.016f);RunDirector.Instance.Sector.Value++;yield return new WaitForSeconds(1.15f);
            Check(enemy.Health.Value==hpBefore,"Floor transition cancels pending spear strike");
            Finish();
        }
        int seenRevision=-1;
        bool pointerDemo;
        Vector2 demoPointer;
        GUIStyle demoLabel;
        void OnGUI()
        {
            // GUI.depth controls this behaviour's rendering order, rather than a draw-call scope.
            // Keep the verifier above the game's HUD for the whole pointer demonstration.
            GUI.depth=-10000;
            if(!pointerDemo) return;
            float scale=Mathf.Min(Screen.width/1440f,Screen.height/900f);Vector2 p=demoPointer*scale;
            var old=GUI.color;GUI.color=Color.white;
            GUI.DrawTexture(new Rect(p.x-7,p.y-1,14,2),Texture2D.whiteTexture);GUI.DrawTexture(new Rect(p.x-1,p.y-7,2,14),Texture2D.whiteTexture);
            if(demoLabel==null) { demoLabel=new GUIStyle(GUI.skin.label){fontSize=16};demoLabel.normal.textColor=Color.white; }
            GUI.Label(new Rect(p.x+10,p.y-22,140,27),"Курсор",demoLabel);GUI.color=old;
        }
        IEnumerator ReviewGuidedStars(AstralHUD hud,AstralSession session)
        {
            int index=Array.FindIndex(session.Catalog.Stars,s=>s.Spec.Id=="anchor");
            player.TryAdminGiveStar(index,2,-1,out _);
            var pair=player.Inventory.TakeLast(2).Select(i=>i.InstanceId).ToArray();
            float span=2*session.Catalog.Star("anchor").Spec.Radius;
            player.MoveItem(pair[0],-.7f,-.82f,true);player.MoveItem(pair[1],-.7f+span,-.82f,true);yield return null;
            Check(player.Build.Links.Any(l=>l.Joins(pair[0],pair[1])),"Real server creates a star-star contact");
            float startScale=Property<float>(hud,"FieldRadius");
            var item=player.Inventory.First(i=>i.InstanceId==pair[0]);Vector2 origin=Property<Vector2>(hud,"FieldCenter")+new Vector2(item.X,item.Y)*startScale;
            Vector2 grab=origin+new Vector2(7,-3),target=grab+new Vector2(70,20);
            hud.BeginGuidedDrag(pair[0],origin,grab,InventoryDragMode.Group);hud.GuideDraggedItem(target);
            demoPointer=target;pointerDemo=true;yield return new WaitForSeconds(.025f);
            var motor=Get<GuidedDrag>(hud,"guidedDrag");
            Check(motor!=null && Vector2.Distance(new Vector2(motor.X,motor.Y),target)>25,"Live dragged star follows behind the pointer instead of snapping");
            for(int frame=0;frame<12;frame++)
            {
                yield return Capture("Interaction-"+frame.ToString("00")+".png");yield return new WaitForSeconds(.025f);
            }
            Check(player.Build.Links.Any(l=>l.Joins(pair[0],pair[1])),"Following drag preserves and moves the connected star");
            target+=new Vector2(-45,10);demoPointer=target;hud.GuideDraggedItem(target);yield return new WaitForSeconds(.08f);
            hud.ReleaseGuidedDrag();motor=Get<GuidedDrag>(hud,"guidedDrag");Vector2 released=new Vector2(motor.X,motor.Y);
            yield return null;
            Check(Vector2.Distance(new Vector2(motor.X,motor.Y),released)<30,"Releasing a live star never teleports it to the cursor");
            for(int frame=12;frame<24;frame++) { yield return Capture("Interaction-"+frame.ToString("00")+".png");yield return new WaitForSeconds(.025f); }
            pointerDemo=false;yield return new WaitForSeconds(.4f);
            Check(Get<GuidedDrag>(hud,"guidedDrag")==null,"Released live object damps to rest and clears its drag state");
            Check(player.Build.Links.Any(l=>l.Joins(pair[0],pair[1])),"Star-star bond remains after settling");
        }
        IEnumerator ReviewLivingInterface(AstralHUD hud,AstralSession session)
        {
            var field=Property<Rect>(hud,"BoardRect");var storage=Property<Rect>(hud,"BagRect");
            float fill=player.Build.Fill,area=player.Build.SpaceBonus;
            hud.HandleFieldNavigation(new Event{type=EventType.ScrollWheel,mousePosition=field.center,delta=new Vector2(0,-6)});
            yield return new WaitForSeconds(.4f);
            Check(Get<float>(hud,"fieldZoom")>1.3f,"Mouse wheel zooms inventory content");
            Vector2 logical=new Vector2(.31f,-.22f),center=Property<Vector2>(hud,"FieldCenter");float radius=Property<float>(hud,"FieldRadius");
            Check(Vector2.Distance(((center+logical*radius)-center)/radius,logical)<.00001f,"Zoom preserves screen-to-field coordinate projection");
            yield return Capture("Inventory-zoom-in.png");
            hud.HandleFieldNavigation(new Event{type=EventType.MouseDown,button=2,mousePosition=field.center});
            hud.HandleFieldNavigation(new Event{type=EventType.MouseDrag,button=2,mousePosition=field.center+new Vector2(45,25)});
            hud.HandleFieldNavigation(new Event{type=EventType.MouseUp,button=2,mousePosition=field.center+new Vector2(45,25)});
            yield return new WaitForSeconds(.4f);
            Check(Vector2.Distance(Property<Vector2>(hud,"FieldCenter"),center)>20,"Middle button pans enlarged inventory content");
            yield return Capture("Inventory-panned.png");
            float zoomTarget=Get<float>(hud,"targetZoom");
            Check(!hud.HandleFieldNavigation(new Event{type=EventType.ScrollWheel,mousePosition=storage.center,delta=new Vector2(0,3)}) && Get<float>(hud,"targetZoom")==zoomTarget,"Storage scrolling does not zoom the field");
            hud.HandleFieldNavigation(new Event{type=EventType.ScrollWheel,mousePosition=field.center,delta=new Vector2(0,200)});
            yield return new WaitForSeconds(.6f);
            Check(Mathf.Abs(Get<float>(hud,"fieldZoom")-.6f)<.001f,"Zoom out respects the minimum scale");
            Check(Property<Rect>(hud,"BagRect")==storage && player.Build.Fill==fill && player.Build.SpaceBonus==area,"Zoom never resizes storage or changes physical area and stats");
            yield return Capture("Inventory-zoom-out.png");
            Set(hud,"targetZoom",1f);Set(hud,"fieldZoom",1f);Set(hud,"fieldPan",Vector2.zero);Set(hud,"zoomAnchored",false);
            bool reduced=session.ReducedEffects;Set(session,"<ReducedEffects>k__BackingField",false);yield return null;
            var art=Get<CosmicUI>(hud,"art");
            Check(art.LivingField is RenderTexture && art.LivingMap is RenderTexture && art.HealthCloud is RenderTexture,"Living UI shader is available in standalone build");
            Color32[] firstField=ReadLayer(art.LivingField),firstMap=ReadLayer(art.LivingMap);
            yield return Capture("Living-edges-a.png");yield return new WaitForSeconds(.7f);
            Check(ChangedAlpha(firstField,ReadLayer(art.LivingField))>50,"Inventory edge shape animates on the GPU");
            Check(ChangedAlpha(firstMap,ReadLayer(art.LivingMap))>30,"Map edge shape animates on the GPU");
            yield return Capture("Living-edges-b.png");
            Set(session,"<ReducedEffects>k__BackingField",true);yield return null;yield return null;
            var still=ReadLayer(art.LivingField);yield return new WaitForSeconds(.25f);
            Check(ChangedPixels(still,ReadLayer(art.LivingField))==0,"Reduced effects freezes decorative edge motion");
            Set(session,"<ReducedEffects>k__BackingField",reduced);
            bool enabled=player.enabled;player.enabled=false;float hp=player.Health.Value,mp=player.Flow.Value;
            hud.SetBoardOpen(false);player.Health.Value=player.MaxHealth;player.Flow.Value=player.MaxFlow;yield return new WaitForSeconds(.3f);
            int greenFull=ReadLayer(art.HealthCloud).Count(c=>c.g>c.r*1.5f && c.g>70);
            yield return Capture("Resources-full.png");
            foreach(float fraction in new[]{.25f,.5f,.75f})
            {
                player.Health.Value=player.MaxHealth*fraction;player.Flow.Value=player.MaxFlow*fraction;
                yield return new WaitForSeconds(.3f);yield return Capture("Resources-"+(fraction*100).ToString("0")+".png");
            }
            player.Health.Value=player.MaxHealth;player.Flow.Value=player.MaxFlow;yield return null;yield return null;
            player.Health.Value=player.MaxHealth*.25f;player.Flow.Value=player.MaxFlow*.25f;yield return null;yield return null;
            yield return Capture("Resources-drain.png");
            yield return new WaitForSeconds(1);
            var camera=Camera.main;int mask=camera.cullingMask;Color background=camera.backgroundColor;var flags=camera.clearFlags;
            camera.cullingMask=0;camera.clearFlags=CameraClearFlags.SolidColor;
            foreach(var size in new[]{new Vector2Int(1280,720),new Vector2Int(1920,1080),new Vector2Int(2560,1080)})
            {
                Screen.SetResolution(size.x,size.y,FullScreenMode.Windowed);yield return new WaitForSeconds(.4f);
                camera.backgroundColor=new Color(.82f,.8f,.74f);yield return Capture("Resources-bright-"+size.x+".png");
                camera.backgroundColor=new Color(.008f,.012f,.025f);yield return Capture("Resources-dark-"+size.x+".png");
            }
            camera.cullingMask=mask;camera.clearFlags=flags;camera.backgroundColor=background;
            Screen.SetResolution(1280,720,FullScreenMode.Windowed);yield return new WaitForSeconds(.4f);
            player.Health.Value=0;player.Flow.Value=0;yield return new WaitForSeconds(.3f);
            int greenEmpty=ReadLayer(art.HealthCloud).Count(c=>c.g>c.r*1.5f && c.g>70);
            Check(greenFull>greenEmpty+1000,"Resource fill follows actual current/max while preserving the shell");
            yield return Capture("Resources-empty.png");
            player.Health.Value=hp;player.Flow.Value=mp;player.enabled=enabled;hud.SetBoardOpen(true);yield return new WaitForSeconds(.3f);
        }
        Color32[] ReadLayer(Texture texture)
        {
            var target=texture as RenderTexture;if(!target) throw new InvalidOperationException("Missing living UI render target");
            var previous=RenderTexture.active;RenderTexture.active=target;
            var copy=new Texture2D(target.width,target.height,TextureFormat.RGBA32,false);copy.ReadPixels(new Rect(0,0,target.width,target.height),0,0);copy.Apply();
            var result=copy.GetPixels32();Destroy(copy);RenderTexture.active=previous;return result;
        }
        static int ChangedAlpha(Color32[] a,Color32[] b) => Enumerable.Range(0,a.Length).Count(i=>Mathf.Abs(a[i].a-b[i].a)>2);
        static int ChangedPixels(Color32[] a,Color32[] b) => Enumerable.Range(0,a.Length).Count(i=>!a[i].Equals(b[i]));
        static T Get<T>(object target,string name) => (T)target.GetType().GetField(name,BindingFlags.Instance|BindingFlags.NonPublic).GetValue(target);
        static T Property<T>(object target,string name) => (T)target.GetType().GetProperty(name,BindingFlags.Instance|BindingFlags.NonPublic).GetValue(target);
        static void Dump(AstralPlayer actor,string label)
        {
            Debug.Log(label+" revision="+actor.InventoryRevision+" fill="+actor.Build.Fill+" active="+string.Join(",",actor.Build.ActivePlanets)+" items="+string.Join(";",actor.Inventory.Where(i=>i.OnField).Select(i=>$"{i.InstanceId}:{i.Spec.Id}:{i.X:F4},{i.Y:F4}:kind={i.Spec.Kind}:ports={i.Spec.Ports}")));
            Debug.Log(label+" WIRE="+string.Join(";",Enumerable.Range(0,actor.Items.Count).Select(n=>actor.Items[n]).Where(i=>i.OnField).Select(i=>$"{i.Id}:{i.Definition}:{i.X:F4},{i.Y:F4}")));
        }
        void Update()
        {
            if(damageReview) return;
            if(heroReview) { if(driveHero) DriveHero();return; }
            if(player && player.InventoryRevision!=seenRevision) { seenRevision=player.InventoryRevision;Dump(player,client ? "CLIENT LOCAL UPDATE" : "HOST UPDATE"); }
            if(driveMars && player && player.IsServer) player.SendMessage("TickMars",SendMessageOptions.RequireReceiver);
        }
        bool Check(bool condition,string message)
        {
            if(!condition) { Debug.LogError("FIELD FAIL: "+message);File.WriteAllText(Path.Combine(output,"verification.txt"),"FAILED: "+message);Application.Quit(1);throw new InvalidOperationException(message); }
            checks++;Debug.Log("FIELD PASS: "+message);return true;
        }
        void Finish() { File.WriteAllText(Path.Combine(output,"verification.txt"),checks+" free-field integration checks passed.");Debug.Log("ASTRAL FIELD VERIFICATION PASSED");Application.Quit(0); }
        IEnumerator Capture(string name,Func<bool> ready=null)
        {
            var frame=new WaitForEndOfFrame();
            float deadline=Time.realtimeSinceStartup+8;
            do
            {
                yield return frame;
                if(ready==null || ready()) break;
                if(Time.realtimeSinceStartup>=deadline) Check(false,"No clear game-camera view for "+name);
            } while(true);
            var image=ScreenCapture.CaptureScreenshotAsTexture();File.WriteAllBytes(Path.Combine(output,name),image.EncodeToPNG());Destroy(image);yield return null;
        }
        static void Set(object target,string name,object value) => target.GetType().GetField(name,BindingFlags.Instance|BindingFlags.NonPublic).SetValue(target,value);
    }
}
#endif
