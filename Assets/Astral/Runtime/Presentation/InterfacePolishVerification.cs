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
    // Opt-in final-player review. No editor/import/build is launched here.
    // Synthetic IMGUI events traverse the shipped OnGUI path and its real RPCs;
    // they do not claim to replace the integrator's physical mouse/keyboard pass.
    internal sealed partial class InterfacePolishVerification : MonoBehaviour
    {
        const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
        string output;
        int checks;
        bool running,previousReduced,interactionsOnly;
        string stage="startup";
        float deadline;
        readonly Stack<IEnumerator> jobs=new Stack<IEnumerator>();
        AstralSession session;
        AstralPlayer player;
        AstralHUD hud;
        RunDirector run;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Initialize()
        {
            var args=Environment.GetCommandLineArgs();int at=Array.IndexOf(args,"-astral-interface-polish-review");
            if(at<0 || at+1>=args.Length) return;
            var review=new GameObject("Interface polish review").AddComponent<InterfacePolishVerification>();
            review.output=args[at+1];review.interactionsOnly=args.Contains("-astral-interface-polish-interactions-only");Directory.CreateDirectory(review.output);
            File.WriteAllText(Path.Combine(review.output,"interface-verification.txt"),"");
            File.WriteAllText(Path.Combine(review.output,"interface-stages.tsv"),"time\tstage\tdiagnostic\n");
            File.WriteAllText(Path.Combine(review.output,"interface-frames.csv"),"file,time,width,height,zoom,pairs,links,tooltip,dragging\n");
            review.jobs.Push(review.Exercise());review.deadline=Time.realtimeSinceStartup+240;review.running=true;
        }
        void Update()
        {
            if(!running) return;
            try
            {
                if(Time.realtimeSinceStartup>deadline) throw new Exception("Interface review timeout");
                if(jobs.Count==0) { Finish(0);return; }
                var job=jobs.Peek();if(!job.MoveNext()) jobs.Pop();else if(job.Current is IEnumerator nested) jobs.Push(nested);
            }
            catch(Exception error)
            { File.AppendAllText(Path.Combine(output,"interface-verification.txt"),"FAIL stage="+stage+"; "+(hud ? hud.InterfaceReviewDiagnostic : "no HUD")+"\n"+error+"\n");Debug.LogException(error);Finish(1); }
        }
        void Finish(int result)
        {
            running=false;
            if(hud) hud.SetInterfaceReviewPointer(null);
            if(session) session.SetReducedEffects(previousReduced);
            File.AppendAllText(Path.Combine(output,"interface-verification.txt"),"RESULT "+result+" / checks "+checks+"\n"+(result==0 ? "COMPLETE\n" : ""));
            Application.Quit(result);
        }
        void Stage(string value)
        {
            stage=value;
            File.AppendAllText(Path.Combine(output,"interface-stages.tsv"),Time.realtimeSinceStartup.ToString("0.000",System.Globalization.CultureInfo.InvariantCulture)+"\t"+stage+"\t"+(hud ? hud.InterfaceReviewDiagnostic : "no HUD")+"\n");
        }
        void Check(bool pass,string label)
        { if(!pass) throw new Exception(label);checks++;File.AppendAllText(Path.Combine(output,"interface-verification.txt"),"PASS "+label+"\n"); }
        T Get<T>(string field) => (T)typeof(AstralHUD).GetField(field,Hidden).GetValue(hud);
        void Set(string field,object value) => typeof(AstralHUD).GetField(field,Hidden).SetValue(hud,value);
        T Property<T>(string property) => (T)typeof(AstralHUD).GetProperty(property,Hidden).GetValue(hud);
        object Call(string method,params object[] args) => typeof(AstralHUD).GetMethod(method,Hidden).Invoke(hud,args);
        static IEnumerator Wait(float seconds)
        { float until=Time.realtimeSinceStartup+seconds;while(Time.realtimeSinceStartup<until) yield return null; }
        static IEnumerator Until(Func<bool> condition,float seconds=15)
        { float until=Time.realtimeSinceStartup+seconds;while(!condition()) { if(Time.realtimeSinceStartup>until) throw new Exception("Interface condition timeout");yield return null; } }
        void Fixture(int storage)
        {
            hud.SetBoardOpen(false);
            typeof(AstralPlayer).GetMethod("ResetInventoryDragState",Hidden).Invoke(player,null);
            player.Inventory.Clear();
            void Add(int id,string definition,float x,float y,bool active)
            { player.Inventory.Add(new InventoryItem(id,session.Catalog.Star(definition).Spec,new Cell(-1,-1)){OnField=active,X=x,Y=y}); }
            Add(1,"anchor",-.5f,-.2f,true);Add(2,"anchor",-.26f,-.2f,true);
            Add(3,"lumen",.24f,-.44f,true);Add(4,"pulse",-.42f,.42f,true);
            Add(5,"earth",.47f,.38f,true);
            var definitions=session.Catalog.Stars.Where(a=>a && a.Spec!=null).ToArray();
            for(int i=0;i<storage;i++) Add(100+i,definitions[i%definitions.Length].Spec.Id,0,0,false);
            typeof(AstralPlayer).GetMethod("PublishBoard",Hidden).Invoke(player,null);
            Set("storageScroll",Vector2.zero);Set("selected",-1);Set("developmentOpen",false);
            Set("targetZoom",1f);Set("fieldZoom",1f);Set("fieldPan",Vector2.zero);Set("zoomAnchored",false);
            hud.SetBoardOpen(true);
        }
        Vector2 Point(int id) => (Vector2)Call("ItemPoint",player.InventoryPreview.First(i=>i.InstanceId==id));
        IEnumerator Input(EventType type,Vector2 pointer,int button=0,KeyCode key=KeyCode.None,Vector2 delta=default)
        {
            Stage("input/"+type+"/button-"+button);
            hud.SetInterfaceReviewPointer(pointer);int serial=hud.InterfaceReviewSerial;
            hud.QueueInterfaceReviewEvent(new Event{type=type,mousePosition=pointer,button=button,keyCode=key,delta=delta});
            yield return Until(()=>hud.InterfaceReviewSerial>serial,3);
            Stage("input/completed/"+type);
        }
        IEnumerator Viewport(int w,int h)
        {
            Stage("viewport/"+w+"x"+h);
            Screen.SetResolution(w,h,FullScreenMode.Windowed);
            yield return Until(()=>Screen.width==w && Screen.height==h,5);
            int repaint=hud.InterfaceReviewRepaints;
            float scale=Mathf.Min(w/1440f,h/900f);
            yield return Until(()=>hud.InterfaceReviewRepaints>repaint &&
                Mathf.Abs(Get<float>("width")-w/scale)<.05f && Mathf.Abs(Get<float>("height")-h/scale)<.05f,3);
        }
        IEnumerator WaitForProjectedItem(int id,bool visible)
        {
            yield return Until(()=>
            {
                var item=player.InventoryPreview.First(i=>i.InstanceId==id);
                Vector2 target=Property<Vector2>("FieldCenter")+new Vector2(item.X,item.Y)*Property<float>("FieldRadius");
                Vector2 point=Point(id);
                return Vector2.Distance(point,target)<.5f && Property<Rect>("BoardRect").Contains(point)==visible;
            },3);
        }
        IEnumerator HoverItem(int id,string contains)
        {
            Stage("hover-item/"+id+"/settle");hud.SetInterfaceReviewTarget(id);
            yield return WaitForProjectedItem(id,true);
            Stage("hover-item/"+id+"/settled");
            yield return Hover(Point(id),contains,"item-"+id);hud.SetInterfaceReviewTarget(-1);
        }
        IEnumerator Hover(Vector2 pointer,string contains,string expectedKey=null)
        {
            Stage("hover/"+contains+"/"+pointer);
            hud.SetInterfaceReviewPointer(pointer);Set("keyboardItemFocus",false);
            int repaint=hud.InterfaceReviewRepaints;
            yield return Until(()=>hud.InterfaceReviewRepaints>repaint,3);
            yield return Wait(.32f);
            Stage("hover/assert/"+contains);
            Check(hud.InterfaceTooltipBounds.HasValue,"Hover opens a real HUD tooltip");
            if(expectedKey!=null) Check(hud.InterfaceTooltipKey==expectedKey,"Tooltip belongs to the hovered control "+expectedKey);
            if(contains=="Удар") Check(hud.InterfaceTooltipTitleIcons>0,"Attribute tooltip title contains its inline emblem");
            if(contains!=null) Check(hud.InterfaceTooltipText.Contains(contains),"Tooltip reflects live item/attribute state: "+contains);
            var rect=hud.InterfaceTooltipBounds.Value;
            Check(rect.x>=12 && rect.y>=12 && rect.xMax<=Get<float>("width")-11 && rect.yMax<=Get<float>("height")-11,"Tooltip stays inside the current logical viewport");
            Check(!rect.Contains(pointer),"Tooltip does not cover its hovered point");
        }
        IEnumerator Capture(string name)
        {
            yield return Wait(.08f);
            ScreenCapture.CaptureScreenshot(Path.Combine(output,name+".png"));
            File.AppendAllText(Path.Combine(output,"interface-frames.csv"),name+".png,"+Time.unscaledTime.ToString("0.000",System.Globalization.CultureInfo.InvariantCulture)+","+Screen.width+","+Screen.height+","+
                Get<float>("fieldZoom").ToString("0.000",System.Globalization.CultureInfo.InvariantCulture)+","+StarProgression.FusionPairs(player.InventoryPreview).Count+","+FreeField.Evaluate(player.InventoryPreview).Links.Count+","+hud.InterfaceTooltipBounds.HasValue+","+Get<int>("dragging")+"\n");
            yield return Wait(.12f);
        }
        IEnumerator Exercise()
        {
            Debug.developerConsoleVisible=false;while(!UnityEngine.Rendering.SplashScreen.isFinished) yield return null;
            session=AstralSession.Instance;previousReduced=session.ReducedEffects;session.SetReducedEffects(false);
            Screen.SetResolution(1438,898,FullScreenMode.Windowed);yield return Wait(.3f);
            Screen.SetResolution(1440,900,FullScreenMode.Windowed);yield return Wait(.3f);
            int attempts=session.Attempts;session.Port=7896;session.RequestedSeed=71334;session.ForcedBiome=0;session.StartSession(true);PlayerPrefs.SetInt("Astral.Attempts",attempts);
            yield return Until(()=>AstralPlayer.Local && RunDirector.Instance && RunDirector.Instance.IsSpawned);
            player=AstralPlayer.Local;run=RunDirector.Instance;hud=session.GetComponent<AstralHUD>();
            if(Environment.GetCommandLineArgs().Contains("-astral-star-links"))
            {
                yield return VerifyStarLinks();
                yield break;
            }
            run.enabled=false;run.Phase.Value=RunPhase.Combat;
            player.Form.Value=WeaponForm.Heavy;player.HammerSpecialization.Value=HammerBranch.Universal;
            Fixture(0);yield return Wait(.6f);
            Check(AstralHUD.CapturesInput && player.CanEditField && Time.timeScale==1,"Inventory remains interactive during real combat without pausing game time");
            Check(StarProgression.FusionPairs(player.InventoryPreview).Count==1,"Fixture has one real prepared fusion pair");
            yield return Capture("Storage-empty");
            if(interactionsOnly)
            {
                // Keep the exact transition that preceded the Build2 failure.
                yield return Viewport(2560,1080);
                Set("targetZoom",2.5f);Set("fieldZoom",2.5f);Set("fieldPan",Vector2.zero);
                Stage("targeted/recreate-wide-250-before-fusion-hover");
                yield return WaitForProjectedItem(1,false);
            }
            else foreach(var size in new[]{new Vector2Int(1280,720),new Vector2Int(1440,900),new Vector2Int(1920,1080),new Vector2Int(2560,1080)})
            {
                yield return Viewport(size.x,size.y);
                foreach(float zoom in new[]{.6f,1f,2.5f})
                {
                    Set("targetZoom",zoom);Set("fieldZoom",zoom);Set("fieldPan",Vector2.zero);yield return Wait(.22f);
                    var bag=Property<Rect>("BagRect");var board=Property<Rect>("BoardRect");
                    Check(bag.x>=0 && bag.y>=0 && bag.xMax<Get<float>("width") && bag.yMax<Get<float>("height"),"Storage fits "+size+" at "+zoom);
                    Check(board.x>=bag.xMax && board.xMax<Get<float>("width")-316,"Field hit viewport remains separate from both side panels at "+zoom);
                    Vector2 overview=new Vector2(Property<Vector2>("MotionFieldCenter").x-310,67);
                    yield return Hover(overview,"Удар");
                    yield return Capture("Layout-"+size.x+"-zoom-"+(zoom*100).ToString("0"));
                }
            }
            yield return Viewport(1440,900);Fixture(80);
            yield return HoverItem(1,"слиянию");yield return Capture("Fusion-hover");
            yield return Hover((Point(1)+Point(2))*.5f,"следующем этаже","fusion-1");
            yield return Capture("Fusion-pair-hover");
            if(interactionsOnly)
            {
                Stage("targeted/native-visual-fixes");
                yield return Hover(new Vector2(Property<Vector2>("MotionFieldCenter").x-310,67),"Удар");
                yield return Capture("Attribute-title-inline-and-clean-HUD");
            }
            var body=Get<GUIStyle>("body");
            string longCopy=string.Join(" ",Enumerable.Repeat("Gravis +1, Lux +2, Reson +3 и Totum +1 — подробное описание предмета.",18));
            Check((float)Call("InlineHeight",longCopy,231f,body)>Get<float>("height")-400,"Long inline descriptions compute scrollable content height");
            var description=session.Catalog.Star("earth");string originalDescription=description.Description;
            description.Description=longCopy;Set("selected",5);Set("detailScroll",Vector2.zero);
            yield return Capture("Details-long-inline");
            Check(Get<float>("detailContentHeight")>Get<float>("height")-355,"Actual selected-item panel scrolls its full long description");
            Set("detailScroll",new Vector2(0,10000));yield return Capture("Details-long-scrolled");
            description.Description=originalDescription;Set("selected",-1);
            Set("storageScroll",new Vector2(0,10000));yield return Wait(.25f);yield return Capture("Storage-full-bottom");
            Set("storageScroll",Vector2.zero);

            // Keyboard selection goes through the same OnGUI path, not a direct
            // mutation of selected. Native IMGUI buttons retain Return activation.
            yield return Input(EventType.KeyDown,Vector2.zero,key:KeyCode.RightArrow);
            Check(Get<int>("selected")>=0 && Get<bool>("keyboardItemFocus"),"Arrow key selects a real item and exposes its focus");
            yield return Input(EventType.KeyDown,Vector2.zero,key:KeyCode.Return);
            yield return Capture("Keyboard-focus");

            foreach(var entry in new[]{(Zoom:.6f,Button:0,Mode:InventoryDragMode.Single),(Zoom:1f,Button:1,Mode:InventoryDragMode.Group),(Zoom:2.5f,Button:0,Mode:InventoryDragMode.Single)})
            {
                Fixture(80);Set("targetZoom",entry.Zoom);Set("fieldZoom",entry.Zoom);yield return Wait(.35f);
                if(entry.Zoom>1.4f)
                { Set("fieldPan",new Vector2(.5f,.2f)*Property<float>("FieldRadius")); }
                Stage("drag/"+entry.Mode+"/zoom-"+entry.Zoom);
                yield return WaitForProjectedItem(1,true);
                Vector2 start=Point(1);Vector2 target=start+new Vector2(22,18);
                hud.SetInterfaceReviewTarget(1);
                yield return Input(EventType.MouseDown,start,entry.Button);
                Check(hud.InterfaceReviewUsed && Get<int>("selected")==1,"MouseDown passes the real item hit area at zoom "+entry.Zoom);
                hud.SetInterfaceReviewTarget(-1);
                yield return Input(EventType.MouseDrag,target,entry.Button);yield return Wait(.22f);
                Check(player.InventoryDragState.ItemId==1 && player.InventoryDragState.Mode==entry.Mode,"Actual drag mode matches button "+entry.Button);
                Check(!hud.InterfaceTooltipBounds.HasValue,"Tooltip is suppressed while dragging");
                yield return Capture("Drag-"+entry.Button+"-zoom-"+(entry.Zoom*100).ToString("0"));
                yield return Input(EventType.MouseUp,target,entry.Button);yield return Wait(.65f);
                hud.SetBoardOpen(false);yield return Wait(.2f);
                Check(player.Inventory.All(i=>!i.Detached),"Closing inventory ends single/group drag and clears Detached");
            }

            Fixture(80);yield return Until(()=>hud.InventoryDepth==1,3);
            var storage=Property<Rect>("BagRect");Vector2 storedPoint=storage.position+new Vector2(22,22);
            hud.SetInterfaceReviewTarget(100);
            yield return Input(EventType.MouseDown,storedPoint,0);
            Check(hud.InterfaceReviewUsed && Get<int>("selected")==100,"Scrollable storage hit area selects its actual first item");
            hud.SetInterfaceReviewTarget(-1);
            yield return Input(EventType.MouseUp,storedPoint,0);
            Vector2 destination=Property<Vector2>("MotionFieldCenter")+new Vector2(70,-30);
            yield return Input(EventType.MouseDown,destination,0);yield return Input(EventType.MouseUp,destination,0);yield return Wait(.2f);
            Check(player.Inventory.First(i=>i.InstanceId==100).OnField,"Two-click placement uses real inventory commands");
            yield return Capture("Two-click-placement");
            player.HammerSpecialization.Value=HammerBranch.ChargedThrow;player.HammerTechnique.Value=HammerMastery.Airburst;
            Check(((string)Call("AttributeBonus",AttributeKind.Gravis,player.Stats[AttributeKind.Gravis],true)).Contains("За проход "+player.HammerPassFormula.Evaluate(player.HammerStats).ToString(CombatDamage.DisplayFormat)+" HP"),"Boomerang hover reports the damage of each pass");
            player.HammerSpecialization.Value=HammerBranch.Axe;player.HammerTechnique.Value=HammerMastery.Spin;
            Check(((string)Call("AttributeBonus",AttributeKind.Reson,player.Stats[AttributeKind.Reson],true)).Contains(player.HammerRate.ToString("0.###")),"Axe hover reports actual hammer tempo");

            Fixture(0);session.SetReducedEffects(true);yield return Wait(.2f);
            yield return HoverItem(1,"слиянию");yield return Capture("Reduced-fusion-hover");
            Check(Get<int>("fusionItemCount")==StarProgression.FusionPairs(player.InventoryPreview).Count,"Reduced effects retain the actual prepared-pair state");
            hud.SetInterfaceReviewPointer(Vector2.zero);
            session.SetReducedEffects(false);
            for(int i=0;i<12;i++) yield return Capture("Motion-"+i.ToString("D3"));
        }
    }
}
#endif
