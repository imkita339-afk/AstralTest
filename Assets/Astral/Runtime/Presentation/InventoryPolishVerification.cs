#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    // Opt-in only. The coordinator runs this against the final development build.
    // Run a complete IMGUI input pass, including stock buttons and nested scroll views.
    // All inputs are local to this test player.
    [DefaultExecutionOrder(-1000)]
    internal sealed class InventoryPolishVerification : MonoBehaviour
    {
        const BindingFlags Hidden=BindingFlags.NonPublic|BindingFlags.Instance;
        readonly Stack<IEnumerator> work=new Stack<IEnumerator>();
        string output,shared,role,stage="initialize";bool running;int checks;double deadline;ushort port=7871;
        AstralPlayer player;AstralHUD hud;AstralSession session;
        string lastInput;
#if !UNITY_EDITOR
        bool nativeMouse,awaitingMouse;
        EventType requestedMouseType;
        int requestedButton;
        Vector2 requestedPixel;
#endif
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Initialize()
        {
            var args=Environment.GetCommandLineArgs();int at=Array.IndexOf(args,"-astral-inventory-polish-review");
            int folder=Array.IndexOf(args,"-astral-inventory-polish-output");
            if(at<0 || folder<0 || at+1>=args.Length || folder+1>=args.Length) return;
            var job=new GameObject("Inventory polish integration review").AddComponent<InventoryPolishVerification>();
            job.role=args[at+1];job.shared=args[folder+1];job.output=Path.Combine(job.shared,job.role);
#if !UNITY_EDITOR
            job.nativeMouse=args.Contains("-astral-inventory-native-mouse");
#endif
            int portAt=Array.IndexOf(args,"-astral-inventory-polish-port");
            if(portAt>=0 && portAt+1<args.Length && ushort.TryParse(args[portAt+1],out ushort value)) job.port=value;
            Directory.CreateDirectory(job.output);
            File.WriteAllText(Path.Combine(job.output,"state.csv"),"label,realtime,owner,id,x,y,on_field,detached,bonds\n");
            File.WriteAllText(Path.Combine(job.output,"stages.tsv"),"realtime\tframe\tstage\tdiagnostic\n");
            job.deadline=Time.realtimeSinceStartupAsDouble+180;job.work.Push(job.Exercise());job.running=true;
        }
        static T Get<T>(object target,string name) => (T)target.GetType().GetField(name,Hidden).GetValue(target);
        static T Property<T>(object target,string name) => (T)target.GetType().GetProperty(name,Hidden).GetValue(target);
        static object Call(object target,string name,params object[] args) => target.GetType().GetMethod(name,Hidden).Invoke(target,args);
        static IEnumerator Wait(float seconds)
        { double until=Time.realtimeSinceStartupAsDouble+seconds;while(Time.realtimeSinceStartupAsDouble<until) yield return null; }
        IEnumerator Until(Func<bool> ready,float seconds=25,string label="condition")
        {
            Stage(label+"/wait");
            double until=Time.realtimeSinceStartupAsDouble+seconds;
            while(!ready())
            {
                if(Time.realtimeSinceStartupAsDouble>until) throw new Exception("Condition timed out: "+label+"; "+Diagnostic());
                yield return null;
            }
            Stage(label+"/ready");
        }
        string Diagnostic()
        {
            string state="role="+role+";screen="+Screen.width+"x"+Screen.height+";focused="+Application.isFocused;
            if(player) state+=";phase="+RunDirector.Instance.Phase.Value+";spawned="+player.IsSpawned+";items="+player.Inventory.Count+";editable="+player.CanEditField+
                ";pendingCommands="+(Get<InventoryDragPrediction>(player,"inventoryPrediction")?.PendingCount ?? 0);
            if(hud)
            {
                var menu=Get<AstralMenu>(hud,"menu");
                state+=";hudEnabled="+hud.isActiveAndEnabled+";boardOpen="+Get<bool>(hud,"boardOpen")+";menuOpen="+(menu && menu.IsOpen)+
                    ";selected="+Get<int>(hud,"selected")+";dragging="+Get<int>(hud,"dragging")+";armed="+Get<bool>(hud,"pointerArmed")+
                    ";input="+lastInput;
            }
            return state;
        }
        void Stage(string value)
        {
            stage=value;
            File.AppendAllText(Path.Combine(output,"stages.tsv"),Time.realtimeSinceStartupAsDouble.ToString("F4",CultureInfo.InvariantCulture)+"\t"+Time.frameCount+"\t"+value+"\t"+Diagnostic()+"\n");
        }
        void Update()
        {
            if(!running) return;
            try
            {
                if(Time.realtimeSinceStartupAsDouble>deadline) throw new Exception("Inventory review timeout at "+stage+"; "+Diagnostic());
                if(work.Count==0) { Finish(0);return; }
                var job=work.Peek();if(!job.MoveNext()) work.Pop();else if(job.Current is IEnumerator nested) work.Push(nested);
            }
            catch(Exception e) { Fail(e); }
        }
        void Fail(Exception error)
        { File.AppendAllText(Path.Combine(output,"checks.txt"),"FAIL stage="+stage+"; "+Diagnostic()+"\n"+error+"\n");Debug.LogException(error);Finish(1); }
        void Finish(int code)
        {
            running=false;
#if !UNITY_EDITOR
            if(hud) { hud.SetInterfaceReviewPointer(null);hud.InterfaceReviewMouseEvent-=ObserveWindowMouse; }
#endif
            File.AppendAllText(Path.Combine(output,"checks.txt"),"RESULT "+code+" / checks "+checks+"\n");
#if UNITY_EDITOR
            UnityEditor.EditorApplication.Exit(code);
#else
            Application.Quit(code);
#endif
        }
        void Check(bool pass,string label)
        { if(!pass) throw new Exception(label);checks++;File.AppendAllText(Path.Combine(output,"checks.txt"),"PASS "+label+"\n"); }
        bool Signaled(string label) => File.Exists(Path.Combine(shared,label+".ready"));
        void Signal(string label) => File.WriteAllText(Path.Combine(shared,label+".ready"),"ready");
        Vector2 Center => Property<Vector2>(hud,"FieldCenter");
        float Scale => Property<float>(hud,"FieldRadius");
        Vector2 Point(int id)
        { var i=player.InventoryPreview.First(s=>s.InstanceId==id);return (Vector2)Call(hud,"ItemPoint",i); }
        IEnumerator ProjectedItemReady(int id,string label)
        {
            yield return Until(()=>
            {
                var item=player.InventoryPreview.FirstOrDefault(i=>i.InstanceId==id);
                if(item==null || !item.OnField || Scale<=0) return false;
                Vector2 drawn=Point(id),projected=Center+new Vector2(item.X,item.Y)*Scale;
                // A fixture can move an existing ID a long way. Wait for its actual
                // displayed position instead of folding that lag into the grab offset.
                return (drawn-projected).sqrMagnitude<=.25f && Property<Rect>(hud,"BoardRect").Contains(drawn);
            },3,label+"/rendered-item-projection");
        }
        IEnumerator Pointer(EventType type,int button,Vector2 point)
        {
            string label="pointer/"+type+"/button-"+button+"/"+point.x.ToString("F2",CultureInfo.InvariantCulture)+","+point.y.ToString("F2",CultureInfo.InvariantCulture);
            Stage(label+"/queue");
#if UNITY_EDITOR
            var target=point*Get<float>(hud,"scale");
            if(!calibrated)
            {
                // EditorWindow.SendEvent includes the host tab strip. Measure its inset
                // in this Game View with a release before the first button is pressed.
                yield return GameViewMouse(EventType.MouseUp,0,target);
                editorInset=target-observedPixels;calibrated=true;
            }
            yield return GameViewMouse(type,button,target);
#else
            if(nativeMouse)
            {
                requestedPixel=point*Get<float>(hud,"scale");requestedMouseType=type;requestedButton=button;awaitingMouse=true;
                File.AppendAllText(Path.Combine(output,"mouse-requests.tsv"),FormattableString.Invariant(
                    $"{type}\t{button}\t{requestedPixel.x:F2}\t{requestedPixel.y:F2}\n"));
                yield return Until(()=>!awaitingMouse,10,label+"/window-input");
                yield break;
            }
            int serial=hud.InterfaceReviewSerial;
            hud.SetInterfaceReviewPointer(point);
            hud.QueueInterfaceReviewEvent(new Event{type=type,button=button,mousePosition=point});
            yield return Until(()=>hud.InterfaceReviewSerial>serial,3,label+"/hud-dispatch");
            lastInput=hud.InterfaceReviewDiagnostic;
#endif
        }
#if UNITY_EDITOR
        bool calibrated,observed;
        Vector2 editorInset,observedPixels;
        EventType expectedType;
        int expectedButton;
        IEnumerator GameViewMouse(EventType type,int button,Vector2 target)
        {
            expectedType=type;expectedButton=button;observed=false;bool sent=false;
            UnityEditor.EditorApplication.delayCall+=()=>
            {
                var view=UnityEditor.EditorWindow.GetWindow(typeof(UnityEditor.EditorWindow).Assembly.GetType("UnityEditor.GameView"));
                var local=(target+editorInset)/Property<float>(view,"gameMouseScale")-Property<Vector2>(view,"gameMouseOffset");
                view.SendEvent(new Event{mousePosition=local,button=button,clickCount=1,displayIndex=0,type=type});
                sent=true;
            };
            yield return Until(()=>sent && (calibrated || observed),4,"game-view/"+type);
            yield return null;yield return null;
        }
        IEnumerator ReopenBoard()
        {
            yield return Until(()=>Property<float>(hud,"InventoryDepth")>=1,3,"inventory/shown");
            var toggle=new Vector2(152,77);
            yield return ClickAt(toggle);
            yield return Until(()=>!Get<bool>(hud,"boardOpen") && Property<float>(hud,"InventoryDepth")==0,3,"inventory/closed");
            // The game normally locks the mouse in the world. Enable its Alt cursor
            // mode so a background Game View can click the visible inventory button.
            typeof(AstralHUD).GetField("worldPointer",Hidden).SetValue(hud,true);
            yield return null;yield return null;
            yield return ClickAt(toggle);
            yield return Until(()=>Get<bool>(hud,"boardOpen") && Property<float>(hud,"InventoryDepth")>=1,3,"inventory/reopened");
        }
        void OnGUI()
        {
            var e=Event.current;
            if(e.rawType==expectedType && e.button==expectedButton)
            {
                lastInput=e.rawType+"/"+e.button+"@"+e.mousePosition;
                observedPixels=e.mousePosition;observed=true;
            }
        }
        IEnumerator ClickAt(Vector2 point,int button=0)
        {
            yield return Pointer(EventType.MouseDown,button,point);
            yield return Pointer(EventType.MouseUp,button,point);
        }
#else
        void ObserveWindowMouse(Event evt)
        {
            if(!awaitingMouse) return;
            lastInput=evt.rawType+"/"+evt.button+"@"+evt.mousePosition;
            if(evt.rawType==requestedMouseType && evt.button==requestedButton &&
                Vector2.Distance(evt.mousePosition*Get<float>(hud,"scale"),requestedPixel)<=2) awaitingMouse=false;
        }
        IEnumerator ReopenBoard()
        {
            hud.SetBoardOpen(false);
            yield return Until(()=>hud.InventoryDepth==0,3,"inventory/closed");
            hud.SetBoardOpen(true);
            yield return Until(()=>hud.InventoryDepth==1,3,"inventory/reopened");
        }
#endif
        void Trace(string label,AstralPlayer owner=null)
        {
            if(!owner) owner=player;
            foreach(var i in owner.Inventory)
                File.AppendAllText(Path.Combine(output,"state.csv"),string.Join(",",label,Time.realtimeSinceStartupAsDouble.ToString("F4",CultureInfo.InvariantCulture),owner.OwnerClientId,
                    i.InstanceId,i.X.ToString("R",CultureInfo.InvariantCulture),i.Y.ToString("R",CultureInfo.InvariantCulture),i.OnField ? 1 : 0,i.Detached ? 1 : 0,string.Join("|",i.BoundItems))+"\n");
        }
        bool Acknowledged()
        {
            var prediction=Get<InventoryDragPrediction>(player,"inventoryPrediction");
            return prediction==null || prediction.PendingCount==0;
        }
        static void Fixture(AstralPlayer owner,bool edge=false)
        {
            var spec=AstralSession.Instance.Catalog.Star("anchor").Spec;
            owner.Inventory.Clear();owner.Inventory.Add(new InventoryItem(600,spec,new Cell(-1,-1)){OnField=true,X=edge ? .86f : -.12f,Y=0});
            if(!edge) owner.Inventory.Add(new InventoryItem(601,spec,new Cell(-1,-1)){OnField=true,X=.12f,Y=0});
            typeof(AstralPlayer).GetField("nextItemId",Hidden).SetValue(owner,700);Call(owner,"PublishBoard");
        }
        IEnumerator DragPair(int button,string label)
        {
            Stage(label+"/begin");Trace(label+"_fixture");
            yield return ProjectedItemReady(600,label);
            Vector2 start=Point(600),target=start+new Vector2(-.27f,.15f)*Scale;
            float neighborX=player.Inventory.First(i=>i.InstanceId==601).X,neighborY=player.Inventory.First(i=>i.InstanceId==601).Y;
            Stage(label+"/hit-geometry/root="+start+"/board="+Property<Rect>(hud,"BoardRect")+"/center="+Center+"/scale="+Scale.ToString("F3",CultureInfo.InvariantCulture));
            yield return Pointer(EventType.MouseDown,button,start);
            Check(Get<int>(hud,"selected")==600 && Get<bool>(hud,"pointerArmed"),
                label+" MouseDown passes the displayed item's real hit test");
            yield return Pointer(EventType.MouseDrag,button,target);
            yield return Wait(.15f);
            Check(Get<GuidedDrag>(hud,"guidedDrag")!=null,"clipped HUD starts "+label+" drag through its real button handler");
            yield return Pointer(EventType.MouseUp,1-button,target);
            Check(Get<GuidedDrag>(hud,"guidedDrag")!=null,"opposite-button release leaves "+label+" capture active");
            for(int frame=0;frame<10;frame++)
            {
                Trace(label+"_"+frame);ScreenCapture.CaptureScreenshot(Path.Combine(output,label+"-"+frame.ToString("00")+".png"));yield return Wait(.05f);
            }
            yield return Pointer(EventType.MouseUp,button,target);yield return Wait(.5f);yield return Until(Acknowledged,label:label+"/release-ack");
            var neighbor=player.Inventory.First(i=>i.InstanceId==601);
            Check(player.Inventory.All(i=>!i.Detached) && Get<GuidedDrag>(hud,"guidedDrag")==null,label+" release reaches authority and clears transient detach/capture");
            Check(button==0 ? Mathf.Abs(neighbor.X-neighborX)<.002f && Mathf.Abs(neighbor.Y-neighborY)<.002f : neighbor.X<neighborX-.1f && neighbor.Y>neighborY+.08f,
                label+(button==0 ? " moves one star without pulling its former neighbor" : " carries the linked neighbor in both axes"));
            if(button==1) Check(player.Build.Links.Any(l=>l.Joins(600,601)) && StarProgression.FusionPairs(player.Inventory).Count==1,"group release retains real links and one next-floor fusion pair");
            Trace(label+"_end");
        }
        IEnumerator ClickPair(int button,string label)
        {
            Stage(label+"/begin");Trace(label+"_fixture");
            yield return ProjectedItemReady(600,label);
            Vector2 start=Point(600),target=start+new Vector2(-.28f,.14f)*Scale;
            float neighborX=player.Inventory.First(i=>i.InstanceId==601).X;
            yield return Pointer(EventType.MouseDown,button,start);yield return Pointer(EventType.MouseUp,button,start);
            yield return Pointer(EventType.MouseDown,button,target);yield return Pointer(EventType.MouseUp,button,target);
            yield return Wait(.2f);yield return Until(Acknowledged,label:label+"/place-ack");
            var neighbor=player.Inventory.First(i=>i.InstanceId==601);
            Check(player.Inventory.First(i=>i.InstanceId==600).X<-.3f && (button==0 ? Mathf.Abs(neighbor.X-neighborX)<.002f : neighbor.X<neighborX-.1f),label+" two-click path executes the same single/group mechanics");
            Check(player.Inventory.All(i=>!i.Detached),label+" two-click path ends its atomic operation");Trace(label);
        }
        IEnumerator Edge()
        {
            Stage("host_edge/begin");
            Fixture(player,true);yield return Wait(.3f);yield return ProjectedItemReady(600,"edge/soft-start");
            Vector2 target=Center+new Vector2(.9f,0)*Scale;
            yield return Pointer(EventType.MouseDown,0,Point(600));yield return Pointer(EventType.MouseDrag,0,target);yield return Wait(.6f);
            Check(player.Inventory[0].OnField && player.Inventory[0].X<.9f,"real HUD soft edge absorbs a small sustained overshoot");
            yield return Pointer(EventType.MouseUp,0,target);yield return Wait(.4f);yield return Until(Acknowledged,label:"edge/release-ack");
            Check(player.Inventory[0].OnField,"released inertia does not push a compressed edge item into storage");Trace("soft_edge_release");
            yield return ProjectedItemReady(600,"edge/pressure-start");
            target=Center+new Vector2(1.2f,0)*Scale;
            yield return Pointer(EventType.MouseDown,0,Point(600));yield return Pointer(EventType.MouseDrag,0,target);yield return Wait(.7f);
            Check(player.Inventory.Count==1 && player.Inventory[0].InstanceId==600 && !player.Inventory[0].OnField,"sustained directed pressure crosses the edge into storage without deletion");
            yield return Pointer(EventType.MouseDrag,0,Center);yield return Pointer(EventType.MouseUp,0,Center);yield return Wait(.2f);
            Check(!player.Inventory[0].OnField && !player.Inventory[0].Detached,"a continuing pointer gesture cannot reinsert an ejected item");Trace("overflow_storage");
        }
        IEnumerator RewardTransfer()
        {
            yield return Until(()=>player.TreasureStars.Count>=1,label:"reward/room");
            var star=player.TreasureStars[0];
            var definition=session.Catalog.Stars[star.Definition].Spec.Id;
            ScreenCapture.CaptureScreenshot(Path.Combine(output,"reward-in-room.png"));
            var controller=player.GetComponent<CharacterController>();controller.enabled=false;
            player.transform.position=SectorWorld.Instance.SurfacePoint(star.Position,.1f);controller.enabled=true;Physics.SyncTransforms();
            yield return Wait(.4f);player.Interact();
            yield return Until(()=>player.PendingReward.Value==0 && player.Inventory.Count==1,label:"reward/received");
            var reward=player.Inventory.Single();int id=reward.InstanceId;
            Check(reward.Spec.Id==definition && !reward.OnField,"the room reward grants exactly the chosen stored item");
            hud.SetBoardOpen(true);
            yield return ReopenBoard();
            var storage=Property<Rect>(hud,"BagRect").position+new Vector2(22,22);
            var destination=Center+new Vector2(.24f,-.23f)*Scale;
            yield return Pointer(EventType.MouseDown,0,storage);
            Check(Get<int>(hud,"selected")==id && Get<bool>(hud,"pointerArmed"),"MouseDown grabs the reward in the storage scroll view");
            yield return Pointer(EventType.MouseDrag,0,destination);
            yield return Pointer(EventType.MouseUp,0,destination);
            yield return Until(()=>Acknowledged() && Get<int>(hud,"dragging")<0 && !player.Inventory.Single().Detached,label:"reward/drop-ack");
            var placed=player.Inventory.Single();
            Trace("quick-drop");
            Check(placed.InstanceId==id && placed.OnField && !placed.Detached && (Point(id)-destination).magnitude<8,
                "quick storage drag places the reward at the released pointer");
            yield return ReopenBoard();
            yield return ProjectedItemReady(id,"reward/reopened");
            Check(player.Inventory.Single().OnField && Get<bool>(hud,"boardOpen"),"the same item is on the reopened field");
            ScreenCapture.CaptureScreenshot(Path.Combine(output,"reward-on-reopened-field.png"));Trace("reward-reopened");
            Signal(role+"RewardPlaced");
            string otherRole=role=="host" ? "client" : "host";
            var peer=RunDirector.Players.First(p=>p!=player);
            yield return Until(()=>Signaled(otherRole+"RewardPlaced") && peer.Inventory.Count==1 && peer.Inventory[0].OnField,label:"reward/peer-field");
            Check(!peer.Inventory[0].Detached && Mathf.Abs(peer.Inventory[0].X-.24f)<.04f && Mathf.Abs(peer.Inventory[0].Y+.23f)<.04f,
                "peer observes the released position");Trace("peer-reopened",peer);
            Signal(role+"SawField");yield return Until(()=>Signaled(otherRole+"SawField"),label:"reward/field-barrier");
            yield return Pointer(EventType.MouseDown,0,Point(id));yield return Pointer(EventType.MouseDrag,0,storage);yield return Pointer(EventType.MouseUp,0,storage);
            yield return Until(()=>Acknowledged() && !player.Inventory.Single().OnField && !player.Inventory[0].Detached,label:"reward/return-ack");
            yield return ReopenBoard();
            Check(Get<bool>(hud,"boardOpen") && player.Inventory.Single().InstanceId==id && !player.Inventory[0].OnField && !player.Inventory[0].Detached,
                "reverse drag returns the original reward to storage after reopening");
            ScreenCapture.CaptureScreenshot(Path.Combine(output,"reward-back-in-storage.png"));Trace("reward-returned");
            yield return Until(()=>peer.Inventory.Count==1 && !peer.Inventory[0].OnField,label:"reward/peer-storage");
            Signal(role+"RewardDone");
            yield return Until(()=>Signaled(otherRole+"RewardDone"),label:"reward/done");
        }
        static void FillWithPlanets(AstralPlayer owner)
        {
            var planet=AstralSession.Instance.Catalog.Star("mars").Spec;
            owner.Inventory.Clear();
            for(int i=0;i<9;i++)
                owner.Inventory.Add(new InventoryItem(800+i,planet,new Cell(-1,-1)){
                    OnField=true,X=(i%3-1)*.68f,Y=(i/3-1)*.68f});
            owner.Inventory.Add(new InventoryItem(809,planet,new Cell(-1,-1)));
            Call(owner,"PublishBoard");
        }
        IEnumerator CrowdedTransfer()
        {
            yield return Until(()=>player.Inventory.Count==10 && player.Inventory.Last().InstanceId==809,label:"crowded/replicated");
            Check(player.Inventory.Count(i=>i.OnField)==9 && player.Inventory.Where(i=>i.OnField).All(i=>FreeField.Inside(i,1)),
                "nine separated planets fill the available space for another planet");
            var storage=Property<Rect>(hud,"BagRect").position+new Vector2(22,22);
            yield return Pointer(EventType.MouseDown,1,storage);
            yield return Pointer(EventType.MouseDrag,1,Center+new Vector2(-.99f,-.1f)*Scale);
            yield return Wait(2);
            Check(Get<int>(hud,"dragging")==809,"a planet from storage remains held while crossing the edge");
            var destination=Center+new Vector2(.67f,.65f)*Scale;
            yield return Pointer(EventType.MouseDrag,1,destination);yield return Pointer(EventType.MouseUp,1,destination);
            yield return Until(()=>Acknowledged() && Get<int>(hud,"dragging")<0 && player.Inventory.All(i=>!i.Detached),label:"crowded/release-ack");
            var items=player.Inventory;var ids=items.Select(i=>i.InstanceId).OrderBy(id=>id);
            Check(ids.SequenceEqual(Enumerable.Range(800,10)) && items.All(i=>!i.Detached) && items.Last().OnField &&
                items.Any(i=>!i.OnField) && items.All(i=>!i.OnField || FreeField.Inside(i,FreeField.HalfSize(items))),
                "crowded field keeps every unique planet and sends overflow to storage");
            Trace("crowded-drop");
        }
        float maxGripError;
        bool singleCapturedImage=true;
        IEnumerator TurnInGap(int id,int button,Vector2 grip,bool outbound,string label)
        {
            var bag=Property<Rect>(hud,"BagRect");
            var board=Property<Rect>(hud,"BoardRect");
            var nearBag=new Vector2(Mathf.Lerp(bag.xMax,board.xMin,.18f),Center.y-34);
            var nearField=new Vector2(Mathf.Lerp(bag.xMax,board.xMin,.82f),Center.y+27);
            var first=outbound ? nearBag : nearField;
            var second=outbound ? nearField : nearBag;
            foreach(var pointer in new[]{first,second,first})
            {
                yield return Pointer(EventType.MouseDrag,button,pointer);
                // Read the submitted icon from the next repaint, without waiting for convergence.
                int repaint=hud.InterfaceReviewRepaints;
                while(hud.InterfaceReviewRepaints==repaint) yield return null;
                var drawn=hud.InterfaceReviewNodeCenter;
                float error=drawn.HasValue ? Vector2.Distance(drawn.Value+grip,pointer) : float.PositiveInfinity;
                maxGripError=Mathf.Max(maxGripError,error);
                singleCapturedImage &= Get<int>(hud,"dragging")==id && hud.InterfaceReviewNodeDraws==1;
                File.AppendAllText(Path.Combine(output,"motion.tsv"),FormattableString.Invariant(
                    $"{label}\t{Time.frameCount}\t{pointer.x:F2}\t{pointer.y:F2}\t{drawn?.x:F2}\t{drawn?.y:F2}\t{error:F2}\t{Get<int>(hud,"dragging")==id}\t{hud.InterfaceReviewNodeDraws}\n"));
            }
            ScreenCapture.CaptureScreenshot(Path.Combine(output,label+".png"));
        }
        IEnumerator TransferMotion()
        {
            hud.SetBoardOpen(true);
            yield return Until(()=>hud.InventoryDepth==1,4,"motion/field-open");
            File.WriteAllText(Path.Combine(output,"motion.tsv"),"gesture\tframe\tpointer_x\tpointer_y\tdrawn_x\tdrawn_y\tgrip_error\tcaptured\tdraws\n");
            foreach(string definition in new[]{"anchor","mars"})
            foreach(int button in new[]{0,1})
            {
                string label=definition+(button==0 ? "-single" : "-group");
                var held=new InventoryItem(710,session.Catalog.Star(definition).Spec,new Cell(-1,-1));
                var neighbor=new InventoryItem(711,session.Catalog.Star("pulse").Spec,new Cell(-1,-1)){OnField=true,Y=-.12f};
                Vector2 placement=new Vector2(-.18f,neighbor.Y);
                neighbor.X=placement.x+held.Radius+neighbor.Radius;
                player.Inventory.Clear();player.Inventory.Add(held);player.Inventory.Add(neighbor);Call(player,"PublishBoard");
                yield return Wait(.15f);
                hud.SetInterfaceReviewTarget(held.InstanceId);
                var row=Property<Rect>(hud,"BagRect").position+new Vector2(22,22);
                var grip=new Vector2(5,3);
                yield return Pointer(EventType.MouseDown,button,row+grip);
                yield return TurnInGap(held.InstanceId,button,grip,false,label+"-to-field");
                var drop=Center+placement*Scale+grip;
                yield return Pointer(EventType.MouseDrag,button,drop);
                yield return Pointer(EventType.MouseUp,button,drop);
                yield return Until(()=>Acknowledged() && Get<int>(hud,"dragging")<0,4,label+"/field-release");
                Check(held.OnField && player.Build.Links.Any(l=>l.Joins(710,711)),label+" lands in contact on immediate field release");

                yield return ProjectedItemReady(710,label);
                var start=Point(710)+grip;
                float neighborX=neighbor.X;
                yield return Pointer(EventType.MouseDown,button,start);
                yield return Pointer(EventType.MouseDrag,button,start+new Vector2(-.23f,.07f)*Scale);
                yield return Wait(.32f);
                Check(button==0 ? Mathf.Abs(neighbor.X-neighborX)<.01f : neighbor.X<neighborX-.06f,
                    label+" preserves the selected link behavior inside the field");
                yield return TurnInGap(710,button,grip,true,label+"-to-storage");
                yield return Pointer(EventType.MouseDrag,button,row);
                yield return Pointer(EventType.MouseUp,button,row);
                yield return Until(()=>Acknowledged() && Get<int>(hud,"dragging")<0,4,label+"/storage-release");
                Check(!held.OnField && !held.Detached && player.Inventory.Count==2,label+" returns the same item to storage on immediate release");

                var gap=new Vector2((Property<Rect>(hud,"BagRect").xMax+Property<Rect>(hud,"BoardRect").xMin)*.5f,Center.y);
                foreach(bool fromField in new[]{false,true})
                {
                    var pickup=row+grip;
                    if(fromField)
                    {
                        player.MoveItem(held.InstanceId,.55f,-.48f,true);
                        yield return ProjectedItemReady(held.InstanceId,label+"/gap-fixture");
                        pickup=Point(held.InstanceId)+grip;
                    }
                    yield return Pointer(EventType.MouseDown,button,pickup);
                    yield return Pointer(EventType.MouseDrag,button,gap);
                    yield return Pointer(EventType.MouseUp,button,gap);
                    yield return Until(()=>Acknowledged() && Get<int>(hud,"dragging")<0,4,label+"/release-in-gap");
                    Check(held.OnField==fromField && !held.Detached && player.Inventory.Count==2,
                        label+" releases in the gap from "+(fromField ? "the field" : "storage")+" before the field spring catches up");
                }
            }
            Check(singleCapturedImage,"a single copy of the captured item is drawn on every exterior reversal");
            Check(maxGripError<=1.5f,"every exterior reversal stays within 1.5 HUD pixels of the grab point; maximum "+maxGripError);
        }
        IEnumerator Exercise()
        {
            Stage("session/start");
            Debug.developerConsoleVisible=false;
#if !UNITY_EDITOR
            while(!Application.isBatchMode && !UnityEngine.Rendering.SplashScreen.isFinished) yield return null;
            Screen.SetResolution(1438,898,FullScreenMode.Windowed);yield return Wait(.3f);
#endif
            Screen.SetResolution(1440,900,FullScreenMode.Windowed);yield return Wait(.3f);
            session=AstralSession.Instance;session.Port=port;session.Address="127.0.0.1:"+port;session.RequestedSeed=71334;
            int attempts=session.Attempts;
            if(role=="client") yield return Until(()=>Signaled("InventoryHostListening"),90,"client/host-listening");
            session.StartSession(role=="host" || role=="motion");PlayerPrefs.SetInt("Astral.Attempts",attempts);
            if(role=="host") Signal("InventoryHostListening");
            yield return Until(()=>AstralPlayer.Local && RunDirector.Instance && RunDirector.Instance.Phase.Value==RunPhase.Sanctuary,label:"session/local-player-sanctuary");
            player=AstralPlayer.Local;hud=session.GetComponent<AstralHUD>();
            yield return Until(()=>hud.InterfaceReviewRepaints>0,8,"session/visible-hud");
#if !UNITY_EDITOR
            if(nativeMouse) hud.InterfaceReviewMouseEvent+=ObserveWindowMouse;
#endif
            if(role=="motion") { yield return TransferMotion();yield break; }
            if(role=="client") Signal("InventoryClientReady");
            else
            {
                yield return Until(()=>RunDirector.Players.Length==2 && Signaled("InventoryClientReady"),90,"host/client-ready");
                var world=SectorWorld.Instance;
                foreach(var owner in RunDirector.Players)
                    owner.TeleportOwnerClientRpc(world.FindOpenPoint(world.Layout.Treasure,world.Position(world.Layout.Treasure)+Vector3.right*(int)owner.OwnerClientId*2,.55f)+Vector3.up*.2f);
            }
            yield return RewardTransfer();
            if(role=="host")
            {
                FillWithPlanets(player);FillWithPlanets(RunDirector.Players.First(p=>p!=player));
            }
            yield return CrowdedTransfer();
            Signal(role+"CrowdedDone");
            yield return Until(()=>Signaled((role=="client" ? "host" : "client")+"CrowdedDone"),label:"crowded/done");
            if(role=="client")
            {
                yield return Until(()=>Signaled("InventoryFixtures") && player.Inventory.Count==2,label:"client/fixtures-replicated");
                yield return DragPair(0,"client_lmb");Signal("InventoryClientSingle");
                yield return Until(()=>Signaled("InventoryClientGroupFixture"),label:"client/group-fixture");yield return Wait(.3f);
                yield return DragPair(1,"client_rmb");Signal("InventoryClientGroup");
                yield return Until(()=>Signaled("InventoryHostDone"),90,"client/host-done");yield break;
            }
            RunDirector.Instance.enabled=false;
            var remote=RunDirector.Players.First(p=>p!=player);Fixture(player);Fixture(remote);Signal("InventoryFixtures");
            Stage("host/fixtures-published");Trace("host_initial_fixture");Trace("remote_initial_fixture",remote);
            yield return Wait(.3f);yield return DragPair(0,"host_lmb");
            yield return Until(()=>Signaled("InventoryClientSingle"),label:"host/client-single-done");
            Check(Mathf.Abs(remote.Inventory.First(i=>i.InstanceId==601).X-.12f)<.002f,"remote LMB did not move the neighbor on the authoritative host");Trace("remote_single",remote);
            Fixture(remote);Signal("InventoryClientGroupFixture");Fixture(player);yield return Wait(.3f);yield return DragPair(1,"host_rmb");
            Fixture(player);yield return Wait(.3f);yield return ClickPair(0,"host_lmb_click");
            Fixture(player);yield return Wait(.3f);yield return ClickPair(1,"host_rmb_click");yield return Edge();
            yield return Until(()=>Signaled("InventoryClientGroup"),label:"host/client-group-done");
            Check(remote.Inventory.First(i=>i.InstanceId==601).Y>.08f && remote.Build.Links.Any(l=>l.Joins(600,601)),"remote RMB group and reciprocal bonds converge on the authoritative host");Trace("remote_group",remote);
            Signal("InventoryHostDone");yield return Wait(.5f);
        }
    }
}
#endif
