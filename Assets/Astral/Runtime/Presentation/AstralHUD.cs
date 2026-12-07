using System;
using System.Linq;
using System.Collections.Generic;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    [DefaultExecutionOrder(-20)]
    public sealed partial class AstralHUD : MonoBehaviour
    {
        public static bool CapturesInput { get; private set; }=true;
        bool boardOpen, pauseOpen, stylesReady, developmentOpen, pointerArmed, adminOpen, worldPointer;
        int previousPendingReward;
        GUIStyle body, small, title, heading, button, field;
        int selected=-1, dragging=-1, replacement=-1;
        Vector2 pressPosition;
        int pressedStar=-1;
        Vector2 pressedItemPoint,pressUIPoint;
        GuidedDrag guidedDrag;
        Vector2 detailScroll;
        Vector2 inventoryPointer;
        InventoryItem pointerItem;
        Vector2 pointerItemCenter;
        Vector2 adminScroll,storageScroll;
        List<InventoryItem> pendingPreview;
        int pendingRevision;
        readonly Dictionary<int,Vector2> displayedPoints=new Dictionary<int,Vector2>();
        int displayFrame=-1;
        float lastDragSend=-1;
        readonly Dictionary<int,Vector2> previousFieldPositions=new Dictionary<int,Vector2>();
        readonly List<(InventoryItem Item,Vector2 From,float At)> flights=new List<(InventoryItem,Vector2,float)>();
        string adminSearch="", adminMessage="";
        int adminTab;
        CosmicUI art;
        float width=1440, height=900, healthTrail=1;
        string placementMessage="";
        float messageUntil;
        GUIStyle centered, numeric;
        Font uiFont;
        internal const float BoardCell=60;
        Rect FragmentRect => new Rect(width*.5f-420,height*.5f-342,810,684);
        Rect BoardRect => AnimatedFieldRect;
        // Field items are drawn in this clip: the board plus room for planet halos, which reach several radii out.
        // Everything measured inside the clip (hits, links) starts from its corner, not the board's.
        Rect BoardClip
        {
            get { float m=visibleHalf*.55f;return new Rect(BoardRect.x-m,BoardRect.y-m,BoardRect.width+m*2,BoardRect.height+m*2); }
        }
        Rect BagRect => StorageItemsRect;
        bool CanEdit => Player && Player.CanEditField;
        readonly Color ink=new Color(.9f,.96f,.96f), muted=new Color(.62f,.76f,.8f), panel=new Color(.035f,.065f,.1f,.98f);
        AstralSession Session => AstralSession.Instance;
        AstralPlayer Player => AstralPlayer.Local;
        float scale;
        HeroMenuPreview heroPreview;
        AstralMenu menu;
        void Start()
        {
            menu=GetComponent<AstralMenu>() ?? gameObject.AddComponent<AstralMenu>();
            if(Camera.main) orbit=Camera.main.GetComponent<OrbitCamera>();
        }
        internal void SetPauseOpen(bool value)
        {
            pauseOpen=value;worldPointer=false;
            if(Session) Session.SetPauseMenuOpen(value);
            RefreshInput();
        }
        void Update()
        {
            if(RunDirector.WaitingForFloor || (menu && menu.TravelVisible)) { RefreshInput();return; }
            if(Player)
            {
                if(Player.PendingReward.Value>0 && previousPendingReward==0 && (!menu || !menu.IsOpen)) SetBoardOpen(true);
                previousPendingReward=Player.PendingReward.Value;
            }
            if(Input.GetKeyDown(KeyCode.F1) && Player && (!menu || !menu.IsOpen)) SetAdminOpen(!adminOpen);
            if((Input.GetKeyDown(KeyCode.LeftAlt) || Input.GetKeyDown(KeyCode.RightAlt)) && Player && !FloorMapLayerVisible && !boardOpen && InventoryDepth==0 && !adminOpen && !pauseOpen && (!menu || !menu.IsOpen)) worldPointer=!worldPointer;
            TickCombatInventoryLock();TickEvolutionModal();
            if(Input.GetKeyDown(KeyCode.Tab) && Player && (!menu || !menu.IsOpen)) RequestBoardToggle();
            if(Input.GetKeyDown(KeyCode.Escape)) HandleEscape();
            TickFloorMap();
            RunDamageLog.Sync();
            TickInterfaceMotion();TickGuidedDrag();RefreshInput();
        }
        internal void HandleEscape()
        {
            if(RunDirector.WaitingForFloor || (menu && menu.TravelVisible)) return;
            if(FloorMapLayerVisible) { SetFloorMapOpen(false);return; }
            if(CloseEvolutionModal()) return;
            if(EconomyOpen) CloseStation();
            else if(adminOpen) SetAdminOpen(false);
            else if(boardOpen || InventoryDepth>0) SetBoardOpen(false);
            else if(worldPointer) worldPointer=false;
            else if(menu && menu.enabled) menu.Escape();
            else if(Player) SetPauseOpen(!pauseOpen);
        }
        internal void SetBoardOpen(bool value)
        {
            if(value && !boardOpen && Player) GameplayAudio.Play(GameSound.Inventory,Player.NetworkObjectId,Player.transform.position,true);
            FinishGuidedDrag();
            boardOpen=value; adminOpen=false; ResetInventoryPointer(); placementMessage="";
            panning=false;keyboardItemFocus=false;ResetHudTooltip();
            developmentOpen=value && Player && Player.PendingReward.Value>0;
            SetPauseOpen(false);
        }
        internal void SetAdminOpen(bool value)
        {
            FinishGuidedDrag();adminOpen=value && Player && Player.CanUseAdminPanel;
            boardOpen=false;ResetInventoryPointer();
            panning=false;keyboardItemFocus=false;ResetHudTooltip();
            SetPauseOpen(false);
        }
        void RefreshInput()
        {
            bool ended=RunDirector.Instance && RunDirector.Instance.IsSpawned && RunDirector.Ended(RunDirector.Instance.Phase.Value);
            CapturesInput=!Session || !Session.Connected || !Player || boardOpen || InventoryDepth>0 || pauseOpen || adminOpen || ended ||
                RunDirector.WaitingForFloor || (menu && (menu.IsOpen || menu.TravelVisible)) || FloorMapLayerVisible || worldPointer || WeaponChoiceOpen || EvolutionModalVisible || EconomyOpen;
            if(CapturesInput) { Cursor.lockState=CursorLockMode.None; Cursor.visible=true; }
        }
        void SetupStyles()
        {
            if(stylesReady) return;
            menuArt=Resources.Load<Astral.MenuKit.MenuKitAssets>("UI/MenuKit");
            var font=menuArt && menuArt.Body ? menuArt.Body : Font.CreateDynamicFontFromOSFont(new[]{"Segoe UI","Arial","DejaVu Sans"},20);
            ownsUiFont=!(menuArt && menuArt.Body);
            uiFont=font; art=new CosmicUI();
            body=new GUIStyle(GUI.skin.label){font=font,fontSize=19,wordWrap=true}; body.normal.textColor=ink;
            small=new GUIStyle(body){fontSize=15}; small.normal.textColor=muted;
            title=new GUIStyle(body){font=menuArt && menuArt.Heading ? menuArt.Heading : font,fontSize=56,fontStyle=FontStyle.Normal};
            heading=new GUIStyle(body){font=title.font,fontSize=28,fontStyle=FontStyle.Normal};
            button=new GUIStyle(GUI.skin.button){font=font,fontSize=18,alignment=TextAnchor.MiddleCenter,wordWrap=true};
            field=new GUIStyle(GUI.skin.textField){font=font,fontSize=20,padding=new RectOffset(12,12,8,8)};
            centered=new GUIStyle(small){alignment=TextAnchor.MiddleCenter};
            numeric=new GUIStyle(body){alignment=TextAnchor.MiddleRight,wordWrap=false};
            // A run's label is exactly one line high: clipping it would cut the tails of letters.
            inlineBody=new GUIStyle(body){wordWrap=false,clipping=TextClipping.Overflow};inlineSmall=new GUIStyle(small){wordWrap=false,clipping=TextClipping.Overflow};
            if(menuArt) { primaryButton=HudButton(menuArt.Primary);button=HudButton(menuArt.Secondary); }
            stylesReady=true;
        }
        void OnGUI()
        {
            if(RunDirector.WaitingForFloor || (menu && menu.enabled && (menu.IsOpen || menu.TravelVisible))) return;
            SetupStyles();
            scale=Mathf.Min(Screen.width/1440f,Screen.height/900f);
            width=Screen.width/scale; height=Screen.height/scale;
            if(Player && Event.current.type==EventType.Repaint)
            {
                float now=Time.unscaledTime, hp=Player.Health.Value, maximum=Mathf.Max(1,Player.MaxHealth);
                art.Animate(now,Gentle,boardOpen || InventoryDepth>0,hp/maximum,
                    Player.Flow.Value/Mathf.Max(1,Player.MaxFlow),1-Mathf.Clamp01(Player.DashRemaining/Mathf.Max(.01f,Session.Catalog.DashCooldown)),
                    Player.IncomingDamage.TrailHealth(hp,now)/maximum,Player.IncomingDamage.Impact(now));
            }
            var old=GUI.matrix;
            GUI.matrix=Matrix4x4.Scale(Vector3.one*scale);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            bool completed=false;
#endif
            try
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                BeginInterfaceReviewEvent();
#endif
                DrawHudFrame();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                completed=true;
#endif
            }
            finally
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                EndInterfaceReviewEvent(completed);
#endif
                GUI.matrix=old;
            }
        }
        void DrawHudFrame()
        {
            BeginHudTooltip();
            if(!Session || !Session.Connected)
            {
                GUI.matrix=Matrix4x4.TRS(new Vector3((Screen.width-1440*scale)*.5f,(Screen.height-900*scale)*.5f,0),Quaternion.identity,Vector3.one*scale);
                if(Session && (!menu || !menu.enabled)) DrawMenu();
                return;
            }
            if(!Player)
            {
                if(!menu || !menu.enabled)
                {
                    Text(64,100,700,80,"Подключение к экспедиции…",heading);
                    if(Click(new Rect(64,200,220,48),"Отменить")) Session.Leave();
                }
                return;
            }
            var phase=RunDirector.Instance.Phase.Value;
            if(FloorMapLayerVisible)
            {
                DrawCombatHUD();
                DrawLivingFloorMap();
                return;
            }
            // Give the toggle a stable IMGUI control ID even as field controls appear in flight.
            if(!adminOpen && !pauseOpen && !RunDirector.Ended(phase) &&
                GUI.Button(new Rect(28,40,264,75),GUIContent.none,GUIStyle.none)) RequestBoardToggle();
            if(!adminOpen && !pauseOpen) DrawCombatOverlay();
            if(InventoryDepth>0) DrawInventoryInterior();
            if(inventoryOpacity>0 && !adminOpen && Player.PendingReward.Value==0 && !RunDirector.Ended(phase)) DrawBoard();
            DrawCombatHUD();
            if(!adminOpen && !pauseOpen && !RunDirector.Ended(phase)) DrawZoneBanner();
            if(!adminOpen && !pauseOpen && !RunDirector.Ended(phase)) DrawBossHud();
            if(!adminOpen && !pauseOpen && !RunDirector.Ended(phase)) DrawEconomy();
            if(boardOpen && Player.PendingReward.Value>0) DrawRewardDraft();
            if(RunDirector.Ended(phase)) DrawEnd(phase==RunPhase.Won);
            else if(adminOpen) DrawAdminPanel();
            else if(pauseOpen) { if(!menu || !menu.enabled) DrawPause(); }
            else if(!boardOpen && phase==RunPhase.Sanctuary) DrawSanctuaryPrompt();
            if(!RunDirector.Ended(phase)) { DrawWeaponChoice();DrawEvolutionModal(); }
            if(!adminOpen && !pauseOpen && !RunDirector.Ended(phase)) DrawInventoryDenied();
            DrawHudTooltip();
        }
        void DrawMenu()
        {
            if(!heroPreview) heroPreview=GetComponent<HeroMenuPreview>() ?? gameObject.AddComponent<HeroMenuPreview>();
            if(heroPreview.Portrait) GUI.DrawTexture(new Rect(690,118,670,596),heroPreview.Portrait,ScaleMode.ScaleToFit,true);
            Fill(new Rect(0,0,650,900),new Color(.025f,.045f,.075f,.96f));
            Text(72,110,540,96,"Astral",title);
            Text(76,218,490,105,"Собери своё небо.\nИзмени правила боя.",heading);
            Text(76,354,485,90,"Кооперативный 3D-рогалик. Звёзды в твоей карте образуют связи, созвездия и новый стиль игры.",body);
            if(Click(new Rect(76,482,480,58),"Начать экспедицию",true)) Session.StartSolo();
            if(Click(new Rect(76,552,480,58),"Бесконечный забег")) Session.StartSolo(RunMode.Endless);
            Text(76,635,480,28,"Подключение к другу · IP или IP:порт",small);
            Session.Address=GUI.TextField(new Rect(76,670,292,48),Session.Address,64,field);
            if(Click(new Rect(384,670,172,48),"Подключиться")) Session.StartSession(false);
            Text(76,735,480,68,Session.Status,small);
            Text(76,815,490,60,"WASD — движение   Space — двойной прыжок\nCtrl — рывок   Tab — карта звёзд",small);
            Text(1060,818,320,35,"ПРОТОТИП · LAN · 1–4 ИГРОКА",small);
        }
        void DrawCombatHUD()
        {
            var run=RunDirector.Instance;
            GUI.DrawTexture(new Rect(24,35,94,86),art.Fragment);
            var a=new Vector2(51,79);var b=new Vector2(76,61);var c=new Vector2(91,89);
            Segment(a,b,ink,1);Segment(b,c,ink,1);
            foreach(var point in new[]{a,b,c}) Glow(point,16,ink);
            if(!Gentle && InventoryDepth>0 && InventoryDepth<1)
            {
                float t=InventoryDepth;
                Vector2 spark=t<.5f ? Vector2.Lerp(a,b,t*2) : Vector2.Lerp(b,c,t*2-1);
                Glow(spark,25,new Color(.78f,.90f,1,Mathf.Sin(t*Mathf.PI)));
            }
            LabelShadow(new Rect(126,49,170,30),"Инвентарь",body);
            LabelShadow(new Rect(126,82,205,25),InventoryHint,small);
            if(!FloorMapLayerVisible) DrawFloorMap();
            float y=330;
            foreach(var p in RunDirector.Players.Where(p=>p!=Player))
            {
                if(boardOpen && (selected>=0 || developmentOpen)) break;
                Fill(new Rect(width-290,y-2,262,51),new Color(.025f,.018f,.06f,.94f));
                Text(width-278,y,245,28,"Путник "+(p.OwnerClientId+1)+(p.Health.Value<=0 ? " · ранен" : ""),small);
                Bar(new Rect(width-278,y+32,230,6),p.Health.Value/p.MaxHealth,CosmicVisuals.Mint); y+=58;
            }
            DrawResourceFragments();
            if(!CapturesInput)
            {
                DrawHammerReadiness();
                DrawSwordReadiness();
                DrawImprintReadiness();
                DrawFirearmReadiness();
                DrawBowReadiness();
                float cx=width*.5f,cy=height*.5f;
                Fill(new Rect(cx-7,cy-2,14,4),Color.black);Fill(new Rect(cx-2,cy-7,4,14),Color.black);
                Fill(new Rect(cx-5,cy-1,10,2),ink); Fill(new Rect(cx-1,cy-5,2,10),ink);
                DrawRevivalPrompt();
            }
        }
        void ResourceRow(float y,string name,float value,float max,Color color,float trail)
        {
            Fill(new Rect(43,y-3,365,37),new Color(.018f,.013f,.045f,.98f));
            Text(52,y,72,30,name,body);
            var r=new Rect(130,y+7,157,16);Bar(r,trail,new Color(.61f,.34f,.72f));
            var fill=r;fill.width*=Mathf.Clamp01(value/Mathf.Max(1,max));Fill(fill,color);
            Outline(r,new Color(.48f,.37f,.65f),1);
            GUI.Label(new Rect(291,y,108,30),Mathf.CeilToInt(value)+" / "+Mathf.CeilToInt(max),numeric);
        }
        void DrawSanctuaryPrompt()
        {
            var run=RunDirector.Instance;
            if(Player.Health.Value<=0 || Player.NearbyDownedAlly()) return;
            int slot=Player.NearbyTreasureSlot();
            if(slot>=0)
            {
                var spec=Session.Catalog.Stars[Player.TreasureStars[slot].Definition].Spec;
                LabelShadow(new Rect(width*.5f-230,height*.68f,460,36),"E · Забрать "+spec.Name+" · "+TreasureStarVisual.QualityMark(spec),centered);
                return;
            }
            if(DrawEvolutionGatePrompt()) return;
            if(!run.RewardsPending && (!run.FloorCleared || Vector3.Distance(Player.transform.position,SectorWorld.Instance.PortalPosition)>5)) return;
            Fill(new Rect(430,170,580,139),panel);
            bool cube=run.BossDropReady.Value && !Player.BossRewardClaimed.Value;
            Text(454,185,535,42,cube ? "Награда босса" : run.RewardsPending ? "Выбор награды" : "Этаж пройден · выход открыт",heading);
            string exit=run.Floor.Value.LocalFloor==1 ? " на второй этаж." : run.HasNextStage ? " ведёт в следующий биом." : " завершит доступный участок.";
            Text(454,236,535,56,cube ? "Подойди к кубу и выбери новую планету." : run.RewardsPending ? "Tab — выбрать один предмет. Остальные варианты исчезнут." : "Tab — поле и эволюция оружия. E · "+run.ExitName+exit,body);
        }
        void DrawFloorMap() => DrawLivingFloorMap();
        Vector2 FieldCenter => ZoomedFieldCenter;
        float FieldRadius => MotionPixelsPerUnit;
        Vector2 ItemPoint(InventoryItem item)
        {
            if(item.InstanceId==dragging && HoldingOutsideField) return DragGripPoint;
            return displayedPoints.TryGetValue(item.InstanceId,out var point) ? point : FieldCenter+new Vector2(item.X,item.Y)*FieldRadius;
        }
        bool PointerOnField(Vector2 p) => BoardRect.Contains(p) && PhysicalFieldRect.Contains(p);
        List<InventoryItem> PreviewItems(Vector2 pointer) => PreviewInventoryItems(pointer);
        void DrawBoard()
        {
            pointerItem=null;
            bool interactive=boardOpen && InventoryDepth>=1;
            // Hit testing resumes at the normal projection. Tab and the corner toggle stay live throughout.
            if(!interactive && Event.current.type!=EventType.Repaint) return;
            if(interactive) HandleFieldNavigation(InventoryEventInGuiScope());
            var boardColor=GUI.color;bool boardEnabled=GUI.enabled;
            var pointer=PointerInGuiScope;inventoryPointer=pointer;var items=PreviewItems(pointer);var build=FreeField.Evaluate(items,Player.Build);
            CacheBoardPresentation(items,build);
            if(interactive) HandleInventoryKeyboard(InventoryEventInGuiScope(),items);
            if(displayFrame!=Time.frameCount)
            {
                displayFrame=Time.frameCount;
                foreach(var item in items.Where(i=>i.OnField))
                {
                    Vector2 target=FieldCenter+new Vector2(item.X,item.Y)*FieldRadius;
                    if(interactive && displayedPoints.TryGetValue(item.InstanceId,out var old) && item.InstanceId!=dragging && !zoomAnchored && !panning)
                    {
                        var velocity=displayVelocities.TryGetValue(item.InstanceId,out var v) ? v : Vector2.zero;
                        displayedPoints[item.InstanceId]=Vector2.SmoothDamp(old,target,ref velocity,Gentle ? .04f : .18f,Mathf.Infinity,Time.unscaledDeltaTime);
                        displayVelocities[item.InstanceId]=velocity;
                    }
                    else { displayedPoints[item.InstanceId]=target;displayVelocities[item.InstanceId]=Vector2.zero; }
                }
            }
            var normalProjection=GUI.matrix;
            GUI.color=boardColor*new Color(1,1,1,FieldSurfaceOpacity);
            GUI.matrix=FieldEntranceMatrix(normalProjection);
            DrawLivingFieldBackground();
            DrawOpeningBloom(items);
            float markings=FieldMarkingOpacity;
            GUI.color=boardColor*new Color(1,1,1,markings);
            var clip=BoardClip;
            GUI.BeginClip(clip);
            Vector2 offset=clip.position;
            if(markings>0) foreach(var link in build.Links)
            {
                if(!drawnById.TryGetValue(link.A,out var a) || !drawnById.TryGetValue(link.B,out var b)) continue;
                Vector2 start=ItemPoint(a)-offset,end=ItemPoint(b)-offset,dir=(end-start).normalized;
                if(a.IsPlanet) start+=dir*NodeRadius(a)*.95f;
                if(b.IsPlanet) end-=dir*NodeRadius(b)*.95f;
                DrawConnection(start,end,StarColor(a),StarColor(b),link.A==selected || link.B==selected);
                DrawLinkFlow(start,end,a,b,link.A*7919+link.B,markings);
            }
            if(dragging>=0) Outline(new Rect(PhysicalFieldRect.position-offset,PhysicalFieldRect.size),new Color(.72f,.59f,1,.2f),1);
            foreach(var item in items.Where(i=>i.OnField))
            {
                float opacity=FieldItemOpacity(item)*BoardEdgeFade(ItemPoint(item),NodeRadius(item));
                if(opacity<=0) continue;
                GUI.color=boardColor*new Color(1,1,1,opacity);
                DrawIgnition(ItemPoint(item)-offset,item,offset);
                DrawStar(ItemPoint(item)-offset,item,markings:markings);
            }
            GUI.color=boardColor*new Color(1,1,1,markings);
            if(markings>0) DrawFusionParticles(items,offset);
            GUI.EndClip();
            GUI.matrix=normalProjection;
            if(InventoryChromeOpacity<=0) { GUI.color=boardColor;return; }
            GUI.color=boardColor*new Color(1,1,1,InventoryChromeOpacity);
            DrawAttributeOverview(build);
            LabelShadow(new Rect(MotionFieldCenter.x-215,153,430,40),"Твоё поле",centeredHeading);
            var fieldInfo=new Rect(MotionFieldCenter.x-235,196,470,27);
            LabelShadow(fieldInfo,(build.Fill*100).ToString("0")+"% поля · "+build.ActivePlanets.Count+" активных планет"+(build.SpaceBonus>0 ? " · площадь +"+(build.SpaceBonus/FreeField.BaseArea*100).ToString("0")+"%" : ""),centered);
            OfferTooltip(fieldInfo,"field-info","Поле созвездия","Предметы на поле дают характеристики. В Хранилище они неактивны.\nКрай можно продавить: вытесненный предмет вернётся в Хранилище."+(fusionItemCount>0 ? "\nПодготовлено пар к слиянию: "+fusionItemCount+"." : ""));
            DrawInventoryTools();
            if(Click(new Rect(28,141,260,40),developmentOpen ? "Вернуться к полю" : "Награды и развитие")) { developmentOpen=!developmentOpen;detailScroll=Vector2.zero; }
            var inventory=Player.InventoryPreview;
            foreach(var old in previousFieldPositions.ToArray())
            {
                var item=inventory.FirstOrDefault(i=>i.InstanceId==old.Key);
                if(item!=null && !item.OnField && item.InstanceId!=dragging)
                    flights.Add((item.Clone(),FieldCenter+old.Value*FieldRadius,Time.unscaledTime));
            }
            previousFieldPositions.Clear();foreach(var item in inventory.Where(i=>i.OnField)) previousFieldPositions[item.InstanceId]=new Vector2(item.X,item.Y);
            var bag=BagRect;var stored=items.Where(i=>!i.OnField).ToArray();DrawSeparateStorage(stored);
            DrawStorageLanding(bag);
            foreach(var flight in flights.ToArray())
            {
                float t=(Time.unscaledTime-flight.At)/.45f;if(t>=1) { flights.Remove(flight);storageLandingAt=Time.unscaledTime;storageLandingTint=StarColor(flight.Item);continue; }
                DrawNode(Vector2.Lerp(flight.From,bag.center,1-(1-t)*(1-t)),flight.Item,Mathf.Lerp(flight.Item.Radius*FieldRadius,8,t));
            }
            var chosen=items.FirstOrDefault(i=>i.InstanceId==selected);
            if(developmentOpen || chosen!=null) DrawContextPanel(developmentOpen,chosen);
            if(dragging>=0 && BagRect.Contains(pointer)) Text(FieldCenter.x-235,BoardRect.yMax+3,470,25,"Отпусти — переместить в Хранилище",centered);
            if(interactive && Player.PendingReward.Value==0) HandleBoardPointer(InventoryEventInGuiScope());
            if(dragging>=0 && guidedDrag!=null)
            {
                var held=items.FirstOrDefault(i=>i.InstanceId==dragging);
                bool outside=HoldingOutsideField;
                if(held!=null && (outside || !held.OnField && !Player.InventoryDragState.Overflowed))
                {
                    var point=outside ? DragGripPoint : new Vector2(guidedDrag.X,guidedDrag.Y);
                    var tint=GUI.color;GUI.color*=new Color(1,1,1,.65f);
                    float radius=NodeRadius(held);
                    DrawNode(point,held,dragStartedInStorage ? Mathf.Min(45,radius) : radius);GUI.color=tint;
                }
            }
            GUI.color=boardColor;GUI.enabled=boardEnabled;
        }
        // Items only leave the board square while the field is zoomed; fade them out over
        // one radius instead of cutting them, so the widened halo clip never shows strays.
        float BoardEdgeFade(Vector2 point,float radius)
        {
            float dx=Mathf.Max(0,Mathf.Max(BoardRect.x-point.x,point.x-BoardRect.xMax));
            float dy=Mathf.Max(0,Mathf.Max(BoardRect.y-point.y,point.y-BoardRect.yMax));
            return 1-Mathf.Clamp01(Mathf.Max(dx,dy)/Mathf.Max(8,radius));
        }
        Vector2 StarPoint(InventoryItem star) => ItemPoint(star);
        float NodeRadius(InventoryItem item) => item.Radius*FieldRadius;
        Color StarColor(InventoryItem star)
        {
            var asset=Session.Catalog.Star(star.Spec.Id);return asset ? asset.Tint : CosmicVisuals.Mint;
        }
        void DrawNode(Vector2 p,InventoryItem item,float radius)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            RecordInterfaceReviewNode(item.InstanceId,p);
#endif
            DrawJellyNode(p,item,radius);
        }
        void DrawStar(Vector2 p,InventoryItem item,bool inBag=false,float markings=1)
        {
            if(item.InstanceId==dragging && (inBag || HoldingOutsideField)) return;
            float radius=inBag ? item.IsPlanet ? 11 : 8+3*(item.Spec.Power-1) : NodeRadius(item);
            if(!inBag && !item.IsPlanet && !Gentle && markings<1)
            {
                var starlight=Color.Lerp(StarColor(item),ink,.28f);
                starlight.a=.88f*(1-markings);
                Glow(p,radius*2.5f,starlight);
            }
            DrawNode(p,item,radius);
            if(!inBag && item.IsPlanet && PlanetRules.NeedsNeighbors(PlanetRules.Kind(item.Spec.Id)))
                DrawNeighborMark(p,radius,drawnBuild.ActivePlanets.Contains(item.InstanceId),markings);
            float hitRadius=inBag ? 20 : radius;
            bool inViewport=inBag ? BagRect.Contains(inventoryPointer) : BoardRect.Contains(inventoryPointer);
            // The board item and cursor share the same root HUD projection.
            // Storage rows also have a scroll offset, so use its GUI scope.
            Vector2 localPointer=inBag ? PointerInGuiScope : inventoryPointer-BoardClip.position;
            bool hovered=boardOpen && InventoryDepth>=1 && inViewport && (inBag ? new Rect(p.x-20,p.y-20,108,40).Contains(localPointer) : Vector2.Distance(localPointer,p)<hitRadius);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            RecordInterfaceReviewItem(item,p,localPointer,hovered,inViewport,hitRadius,inBag);
#endif
            if(!inBag && !item.IsPlanet)
            {
                var tint=Color.Lerp(StarColor(item),Color.white,.08f);tint.a=selected==item.InstanceId || hovered ? 1 : .9f;
                tint.a*=markings;
                if(tint.a>0) DashedCircle(p,radius,tint);
            }
            else if(markings>0 && (selected==item.InstanceId || hovered)) DashedCircle(p,radius+5,new Color(.8f,.75f,1,.7f*markings));
            if(hovered || keyboardItemFocus && selected==item.InstanceId)
            {
                var source=inBag ? new Rect(p.x-20,p.y-20,108,40) : new Rect(p.x-radius,p.y-radius,2*radius,2*radius);
                SetHudTooltip(source,"item-"+item.InstanceId,item.Spec.Name,ItemHover(item),visible:inBag ? BagRect : BoardRect);
            }
            if(GUI.enabled && hovered && pointerItem==null)
            {
                pointerItem=item;
                var grip=localPointer-p;
                // The storage label also takes a drag. An icon press keeps its exact grip.
                pointerItemCenter=inBag && grip.sqrMagnitude>radius*radius ? inventoryPointer : inventoryPointer-grip;
            }
        }
        internal bool TryBoardCell(Vector2 p,out Cell cell) { cell=default;return PointerOnField(p); }
        internal bool TryMoveStar(int id,Vector2 pointer) => TryPlaceInventoryItem(id,pointer);
        void HandleBoardPointer(Event evt)
        {
            // Hit-test in the clip that drew the item, then capture the gesture in
            // root HUD coordinates so both panels share the same press, drag and release.
            if(pointerItem!=null && evt.type==EventType.MouseDown &&
                ArmInventoryItem(pointerItem,pointerItemCenter,inventoryPointer,evt))
            {
                keyboardItemFocus=false;evt.Use();
            }
            HandleInventoryPointer(evt);
        }
        void DrawContextPanel(bool development,InventoryItem item)
        {
            var rect=new Rect(width-332,327,304,height-355);
            var close=new Rect(rect.xMax-56,rect.y+15,38,38);
            float left=rect.x+22,top=rect.y+17,column=rect.width-44;
            string name=development ? "Награды" : item.Spec.Name;
            float titleWidth=close.x-left-7;
            float titleHeight=Mathf.Max(40,heading.CalcHeight(new GUIContent(name),titleWidth));
            bool showTransfer=!development && item.OnField;
            detailContentHeight=development ? 1340 : ItemDetailsHeight(item,column);
            // A planet's requirements sit right under its name, before the description.
            string status=!development && item.IsPlanet ? ItemDetailState(item) : null;
            float statusHeight=status!=null ? InlineHeight(status,column,small)+10 : 0;
            if(!development)
            {
                float headerHeight=17+titleHeight+26+statusHeight+20;
                rect.height=Mathf.Min(rect.height,headerHeight+detailContentHeight+(showTransfer ? 84 : 22));
            }
            DrawOrganicSurface(rect);
            if(ClosePanelButton(close)) { selected=-1;developmentOpen=false;keyboardItemFocus=false;return; }

            Text(left,top,titleWidth,titleHeight,name,heading);
            float y=top+titleHeight;
            if(!development)
            {
                Text(left,y,column,25,(item.IsPlanet ? "Планета" : "Звезда")+" · "+item.Spec.Rarity+"/5",small);
                y+=26;
                if(status!=null) { InlineText(new Rect(left,y+4,column,statusHeight),status,small);y+=statusHeight; }
            }
            DrawPanelDivider(left+3,y+6,column-6);
            var footer=new Rect(left,rect.yMax-72,column,50);
            float bottom=showTransfer ? footer.y-12 : rect.yMax-22;
            var scroll=Rect.MinMaxRect(left,y+20,left+column,bottom);
            bool scrolls=detailContentHeight>scroll.height+.5f;
            float textWidth=column;
            if(scrolls)
            {
                textWidth-=20;
                if(!development) detailContentHeight=ItemDetailsHeight(item,textWidth);
                detailScroll=BeginOrganicScrollView(scroll,detailScroll,new Rect(0,0,textWidth,detailContentHeight));
            }
            else { detailScroll=Vector2.zero;GUI.BeginGroup(scroll); }
            if(development) DrawRewardsAndWeapon();else DrawStarDetails(item,textWidth);
            if(scrolls) GUI.EndScrollView();else GUI.EndGroup();
            if(showTransfer && Click(footer,"В Хранилище",false,CanEdit && dragging<0 && !pointerArmed))
            { FinishGuidedDrag();Player.MoveItem(item.InstanceId,0,0,false); }
        }
        GUIStyle closePanelStyle;
        bool ClosePanelButton(Rect hit)
        {
            if(closePanelStyle==null)
            {
                closePanelStyle=new GUIStyle(body){alignment=TextAnchor.MiddleCenter,fontSize=22,wordWrap=false,padding=new RectOffset()};
                closePanelStyle.normal.textColor=new Color(.84f,.79f,.93f);
                closePanelStyle.hover.textColor=closePanelStyle.active.textColor=closePanelStyle.focused.textColor=ink;
            }
            bool lit=hit.Contains(PointerInGuiScope) || GUI.GetNameOfFocusedControl()=="InventoryDetailsClose";
            CircleLine(hit.center,15,lit ? new Color(.86f,.77f,1,.9f) : new Color(.65f,.53f,.8f,.55f),1);
            GUI.SetNextControlName("InventoryDetailsClose");
            return GUI.Button(hit,"×",closePanelStyle);
        }
        void DrawStarDetails(InventoryItem item,float column)
        {
            string copy=ItemDescription(item);
            float copyHeight=InlineHeight(copy,column,body);
            InlineText(new Rect(0,0,column,copyHeight),copy,body);
            if(item.IsPlanet) return;   // its state is in the header
            string state=ItemDetailState(item);
            InlineText(new Rect(0,copyHeight+18,column,InlineHeight(state,column,small)),state,small);
        }
        void DrawAttributes()
        {
            Text(0,410,242,36,"Характеристики",body);
            string[] names={"Gravis · сила ударов","Lux · Поток и техники","Reson · темп и движение","Totum · здоровье"};
            for(int i=0;i<4;i++) InlineText(new Rect(0,454+i*29,242,29),names[i]+"   "+Player.Stats[(AttributeKind)i].ToString("0.0"),small);
            Text(0,585,242,44,"Поле: "+(VisualBuild.Fill*100).ToString("0")+"% · планет: "+VisualBuild.ActivePlanets.Count,small);
        }
        void DrawRewardsAndWeapon()
        {
            bool sanctuary=RunDirector.Instance.Phase.Value==RunPhase.Sanctuary;
            float y=0;
            if(Player.PendingReward.Value>0)
            {
                Text(0,y,242,28,"Осталось выбрать: "+Player.PendingReward.Value,small);y+=36;
                foreach(int index in Player.RewardIndices)
                {
                    var star=Session.Catalog.Stars[index];
                    if(Click(new Rect(0,y,242,63),star.Spec.Name+"\n"+ItemSummary(star.Spec),false,sanctuary))
                    {
                        Player.TakeReward(index);
                    }
                    y+=72;
                }

            }
            else { Text(0,y,231,78,sanctuary ? "Новых наград пока нет." : "Награды — после зачистки комнаты.",body);y+=90; }
            y+=26;Text(0,y,242,65,"Эволюция оружия",heading);y+=79;
            if(Player.HasSword) { DrawSwordDevelopment(y);return; }
            if(Player.CanChooseSwordAtStart && !RunDirector.Instance.FloorCleared)
            {
                if(Click(new Rect(0,y,242,48),"I · Одноручный меч",true)) Player.ChooseForm(WeaponForm.Sword);
                Text(0,y+58,240,82,"ЛКМ — серия из трёх ударов. Удержи и отпусти ПКМ для выпада.",small);
                return;
            }
            if(Player.HasFirearm) { DrawFirearmDevelopment(y);return; }
            if(Player.HasBow) { DrawBowDevelopment(y);return; }
            if(Player.HasImprint) { DrawImprintDevelopment(y,Player.EvolutionPending);return; }
            if(Player.Form.Value==WeaponForm.Heavy && Player.Evolution.Value>=1) { DrawHammerDevelopment(y,Player.EvolutionPending);return; }
            if(!sanctuary || !RunDirector.Instance.FloorCleared && !Player.EvolutionPending) { Text(0,y,231,120,"Развитие откроется после зачистки этажа.",body);return; }
            if(Player.Evolution.Value==0)
            {
                foreach(var w in Session.Catalog.Weapons.Where(w=>AstralPlayer.StartingForm(w.Form)))
                {
                    bool unlocked=Session.Victories>=w.UnlockVictories;
                    if(Click(new Rect(0,y,242,48),unlocked ? w.DisplayName : w.DisplayName+" · побед: "+w.UnlockVictories,false,unlocked)) Player.ChooseForm(w.Form);
                    y+=57;
                }
            }
            else if(Player.Evolution.Value==1 && Player.EvolutionPending)
            {
                if(Click(new Rect(0,y,242,48),"Прямой удар · Gravis")) Player.ChooseTechnique(WeaponTechnique.Strike);
                if(Click(new Rect(0,y+57,242,48),"Фокусировка · Lux")) Player.ChooseTechnique(WeaponTechnique.Focus);
                if(Click(new Rect(0,y+114,242,48),"Распад · Lux, урон со временем")) Player.ChooseTechnique(WeaponTechnique.Decay);
            }
            else if(Player.Evolution.Value==2 && Player.EvolutionPending)
            { if(Click(new Rect(0,y,242,52),"Пробудить технику",true)) Player.MasterWeapon(); }
            else Text(0,y,242,120,Player.Evolution.Value>=3 ? "ПКМ · усиленная атака за 24 Потока." : "Следующий этап откроется после следующего этажа.",body);
        }
        void DrawHammerDevelopment(float y,bool canEvolve)
        {
            var spec=Player.HammerSpec;int tier=Player.Evolution.Value;
            var branch=Player.HammerSpecialization.Value;var mastery=Player.HammerTechnique.Value;
            y=WeaponShowcase(y,WeaponPortraits.Hammer(spec,branch,mastery),Roman(tier),Player.HammerBranchName,
                "Удар "+Player.HammerOrdinaryDamage.ToString(CombatDamage.DisplayFormat)+" · "+HammerSpecialSummary,HammerHue);
            string controls="ЛКМ — два встречных удара. "+HammerSecondaryHint+(mastery==HammerMastery.Airburst ? "\nЕщё ПКМ в полёте — взрыв." : "");
            if(branch==HammerBranch.Vibration) controls=VibrationDetail(mastery)+" "+HammerSecondaryHint;
            float h=InlineHeight(controls,238,small);
            InlineText(new Rect(0,y,238,h),controls,small);y+=h+12;
            if(!canEvolve) { Text(0,y,238,60,"Развитие откроется после зачистки этажа.",small);return; }
            if(tier==1)
            {
                if(WeaponOption(new Rect(0,y,WeaponArtWidth,96),WeaponPortraits.Hammer(spec,HammerBranch.ChargedThrow,HammerMastery.None),"II · бросок","Бумеранг",
                    "Заряженный бросок с возвратом",HammerHue,"hammer-boomerang","Ведёт к «Взрыву в полёте» или «Рикошету»."))
                    Player.ChooseHammerBranch(HammerBranch.ChargedThrow);
                if(WeaponOption(new Rect(0,y+104,WeaponArtWidth,96),WeaponPortraits.Hammer(spec,HammerBranch.Axe,HammerMastery.None),"II · сила","Топор",
                    "Больший размах и круговой удар",HammerHue,"hammer-axe","Ведёт к «Вращению»."))
                    Player.ChooseHammerBranch(HammerBranch.Axe);
                if(WeaponOption(new Rect(0,y+208,WeaponArtWidth,96),WeaponPortraits.Hammer(spec,HammerBranch.Vibration,HammerMastery.None),"II · волна","Вибрация",
                    "Прямой удар задевает соседей",HammerHue,"hammer-vibration",VibrationDetail(HammerMastery.None)))
                    Player.ChooseHammerBranch(HammerBranch.Vibration);
            }
            else if(tier==2)
            {
                if(branch==HammerBranch.Vibration)
                {
                    if(WeaponOption(new Rect(0,y,WeaponArtWidth,96),WeaponPortraits.Hammer(spec,branch,HammerMastery.Irritation),"III · заряды","Раздражение",
                        "ПКМ взрывает заряды",HammerHue,"hammer-irritation",VibrationDetail(HammerMastery.Irritation)))
                        Player.ChooseHammerMastery(HammerMastery.Irritation);
                    if(WeaponOption(new Rect(0,y+104,WeaponArtWidth,96),WeaponPortraits.Hammer(spec,branch,HammerMastery.Carapace),"III · защита","Панцирь",
                        "Щит от попадания ЛКМ",HammerHue,"hammer-carapace",VibrationDetail(HammerMastery.Carapace)))
                        Player.ChooseHammerMastery(HammerMastery.Carapace);
                }
                else if(Player.HammerIsAxe)
                {
                    if(WeaponOption(new Rect(0,y,WeaponArtWidth,96),WeaponPortraits.Hammer(spec,HammerBranch.Axe,HammerMastery.Spin),"III · пробудить","Вращение",
                        "Держи ПКМ — вихрь ударов",HammerHue,"hammer-spin",null,true))
                        Player.ChooseHammerMastery(HammerMastery.Spin);
                }
                else
                {
                    if(WeaponOption(new Rect(0,y,WeaponArtWidth,96),WeaponPortraits.Hammer(spec,HammerBranch.ChargedThrow,HammerMastery.Airburst),"III · пробудить","Взрыв в полёте",
                        "ПКМ в полёте — взрыв",HammerHue,"hammer-airburst",null,true))
                        Player.ChooseHammerMastery(HammerMastery.Airburst);
                    if(WeaponOption(new Rect(0,y+104,WeaponArtWidth,96),WeaponPortraits.Hammer(spec,HammerBranch.ChargedThrow,HammerMastery.Ricochet),"III · пробудить","Рикошет ×4",
                        "До четырёх целей за бросок",HammerHue,"hammer-ricochet",null))
                        Player.ChooseHammerMastery(HammerMastery.Ricochet);
                }
            }
            else if(tier<3) Text(0,y,238,60,"Следующий этап откроется после следующего этажа.",small);
        }
        internal int[] AdminCatalogIndices() => Enumerable.Range(0,Session.Catalog.Stars.Length)
            .Where(i=>Session.Catalog.Stars[i] && Session.Catalog.Stars[i].Spec!=null &&
                (string.IsNullOrWhiteSpace(adminSearch) || (Session.Catalog.Stars[i].Spec.Name+" "+Session.Catalog.Stars[i].Spec.Id+" "+Session.Catalog.Stars[i].Spec.Attribute)
                    .IndexOf(adminSearch.Trim(),StringComparison.OrdinalIgnoreCase)>=0)).ToArray();
        static string AdminItemMeta(ItemSpec spec)
        {
            string kind=spec.Kind==ItemKind.Planet ? "Планета" : spec.FieldExpansion>0 ? "Расширение поля" : "Звезда";
            string ports=spec.Kind==ItemKind.Planet ? "" : " · связей "+spec.Ports;
            return kind+" · редкость "+spec.Rarity+" / 5"+ports;
        }
        // Full admin description: requirements, the effect with its numbers, and the
        // damage it would deal right now with the host's current attributes.
        string AdminItemCopy(StarAsset asset)
        {
            var spec=asset.Spec;
            if(spec.FieldExpansion>0) return "Площадь поля +"+(spec.FieldExpansion*100).ToString("0")+"% базовой. Подключения не нужны."+(string.IsNullOrWhiteSpace(asset.Description) ? "" : "\n"+asset.Description);
            if(spec.Kind!=ItemKind.Planet) return "Даёт {"+spec.Attribute+"} +"+spec.Power+". "+AttributeBonus(spec.Attribute,spec.Power);
            string copy=PlanetNeeds(spec)+".\n"+asset.Description;
            var planet=spec.Planet;
            if(planet!=null && (planet.GravisDamage>0 || planet.LuxDamage>0))
            {
                var terms=new List<string>();
                if(planet.GravisDamage>0) terms.Add(planet.GravisDamage.ToString("0.##")+" × {Gravis}");
                if(planet.LuxDamage>0) terms.Add(planet.LuxDamage.ToString("0.##")+" × {Lux}");
                copy+="\n· Урон: "+string.Join(" + ",terms);
            }
            if(Player && CombatDamage.TryPlanet(spec,out var formula))
                copy+="\n· Сейчас: "+formula.Evaluate(Player.Stats).ToString(CombatDamage.DisplayFormat)+" HP за попадание";
            return copy;
        }
        void GiveAdminStar(int index,int count,bool replace=false)
        {
            Player.TryAdminGiveStar(index,count,replace ? selected : -1,out adminMessage);
        }
        void DrawAdminPanel()
        {
            Fill(new Rect(0,0,width,height),new Color(.008f,.006f,.025f,.7f));
            var rect=new Rect(width*.5f-430,height*.5f-350,860,700);
            Fill(rect,panel);Outline(rect,CosmicUI.Violet,1);
            GUI.BeginGroup(rect);
            Text(28,20,650,49,"Админ-панель",heading);
            if(Click(new Rect(692,25,140,40),"F1 · закрыть")) SetAdminOpen(false);
            if(Click(new Rect(28,78,154,40),"Предметы",adminTab==0)) adminTab=0;
            if(Click(new Rect(190,78,154,40),"Гравимолот",adminTab==1)) adminTab=1;
            if(Click(new Rect(352,78,154,40),"Меч и катаны",adminTab==2)) { adminTab=2;adminMessage=""; }
            if(Click(new Rect(514,78,154,40),"Печатник",adminTab==3)) { adminTab=3;adminMessage=""; }
            if(Click(new Rect(676,78,156,40),"Луки",adminTab==4)) { adminTab=4;adminMessage=""; }
            if(adminTab==4) { DrawFirearmAdmin();GUI.EndGroup();return; }
            if(adminTab==3) { DrawImprintAdmin();GUI.EndGroup();return; }
            if(adminTab==1) { DrawHammerAdmin();GUI.EndGroup();return; }
            if(adminTab==2) { DrawSwordAdmin();GUI.EndGroup();return; }
            Text(28,130,800,33,"Выдача себе в запас · инвентарь "+Player.Inventory.Count+" предметов",body);
            Text(28,176,90,30,"Поиск",small);
            string query=GUI.TextField(new Rect(110,170,722,42),adminSearch,80,field);
            if(query!=adminSearch) { adminSearch=query;adminScroll=Vector2.zero; }
            string hint="Предметы появятся в Хранилище. Размещай их на поле через Tab.";
            Text(28,220,800,33,hint,small);
            var indices=AdminCatalogIndices();
            const float copyX=96,copyWidth=366;
            var copies=new string[indices.Length];var tops=new float[indices.Length+1];
            for(int row=0;row<indices.Length;row++)
            {
                copies[row]=AdminItemCopy(Session.Catalog.Stars[indices[row]]);
                tops[row+1]=tops[row]+Mathf.Max(104,58+InlineHeight(copies[row],copyWidth,small)+16);
            }
            adminScroll=GUI.BeginScrollView(new Rect(28,258,804,320),adminScroll,new Rect(0,0,780,Mathf.Max(310,tops[indices.Length])));
            for(int row=0;row<indices.Length;row++)
            {
                float y=tops[row],rowHeight=tops[row+1]-tops[row];
                if(y>adminScroll.y+330 || y+rowHeight<adminScroll.y-10) continue;
                int index=indices[row];var asset=Session.Catalog.Stars[index];var spec=asset.Spec;
                // Icon well: the same living planet / star art the field uses.
                var well=new Rect(4,y+8,76,76);
                Fill(well,new Color(.03f,.024f,.06f,.95f));Outline(well,new Color(asset.Tint.r,asset.Tint.g,asset.Tint.b,.35f),1);
                if(spec.Kind==ItemKind.Planet || spec.FieldExpansion>0) DrawNode(well.center,new InventoryItem(-200-row,spec,new Cell(-1,-1)),24);
                else
                {
                    float icon=Mathf.Min(62,40+spec.Power*7);
                    Glow(well.center,44,new Color(asset.Tint.r,asset.Tint.g,asset.Tint.b,.3f));
                    AttributeIcon(new Rect(well.center.x-icon*.5f,well.center.y-icon*.5f,icon,icon),spec.Attribute);
                }
                Text(copyX,y+2,copyWidth,30,spec.Name,body);
                Text(copyX,y+31,copyWidth,24,AdminItemMeta(spec),small);
                InlineText(new Rect(copyX,y+58,copyWidth,rowHeight-60),copies[row],small);
                if(Click(new Rect(478,y+8,140,48),"Выдать 1")) GiveAdminStar(index,1);
                if(Click(new Rect(632,y+8,140,48),"Выдать 5")) GiveAdminStar(index,5);
                Fill(new Rect(0,y+rowHeight-4,772,1),new Color(.16f,.23f,.3f));
            }
            if(indices.Length==0) Text(0,20,760,60,"Ничего не найдено. Попробуй другое название, ID или атрибут.",body);
            GUI.EndScrollView();
            Text(28,597,800,64,adminMessage,body);
            Text(28,665,800,25,"Esc · закрыть    Tab · поле    Доступно хозяину экспедиции",small);
            GUI.EndGroup();
        }
        void DrawPause()
        {
            Fill(new Rect(430,220,580,480),panel); Text(470,250,500,60,"Передышка",heading);
            Text(470,310,500,65,AstralSession.SimulationPaused ? "Экспедиция на паузе" : "Сетевая игра продолжается",body);
            Text(470,362,500,24,$"Порт экспедиции: {Session.Port} · подключение IP:{Session.Port}",small);
            bool reduced=GUI.Toggle(new Rect(470,390,500,35),Session.ReducedEffects," Сократить визуальные эффекты",body);
            if(reduced!=Session.ReducedEffects) Session.SetReducedEffects(reduced);
            if(Click(new Rect(470,455,500,50),"Продолжить",true)) SetPauseOpen(false);
            if(Click(new Rect(470,525,500,50),"Админ-панель · F1",false,Player.CanUseAdminPanel)) SetAdminOpen(true);
            if(Click(new Rect(470,595,500,50),"Покинуть экспедицию")) Session.Leave();
        }
        void Text(float x,float y,float w,float h,string value,GUIStyle style) => GUI.Label(new Rect(x,y,w,h),value,style);
        void OnDestroy() { DisposeCombatOverlay();art?.Dispose();if(organicScrollSkin) Destroy(organicScrollSkin);if(ownsUiFont && uiFont) Destroy(uiFont);CapturesInput=true; }
        void Glow(Vector2 point,float size,Color color)
        {
            var before=GUI.color;GUI.color=before*color;GUI.DrawTexture(new Rect(point.x-size*.5f,point.y-size*.5f,size,size),art.Star);GUI.color=before;
        }
        static void Outline(Rect r,Color color,float thickness)
        {
            Fill(new Rect(r.x,r.y,r.width,thickness),color);Fill(new Rect(r.x,r.yMax-thickness,r.width,thickness),color);
            Fill(new Rect(r.x,r.y,thickness,r.height),color);Fill(new Rect(r.xMax-thickness,r.y,thickness,r.height),color);
        }
        void DashedCircle(Vector2 center,float radius,Color tint)
        {
            var before=GUI.color;GUI.color*=tint;radius/=.96f;
            GUI.DrawTexture(new Rect(center.x-radius,center.y-radius,radius*2,radius*2),art.DashedRing);GUI.color=before;
        }
        void CircleLine(Vector2 center,float radius,Color tint,float thickness)
        {
            var before=GUI.color;GUI.color*=tint;radius/=.94f;
            GUI.DrawTexture(new Rect(center.x-radius,center.y-radius,radius*2,radius*2),art.Ring);GUI.color=before;
        }
        static void Fill(Rect rect,Color color) { var old=GUI.color; GUI.color=old*color; GUI.DrawTexture(rect,Texture2D.whiteTexture); GUI.color=old; }
        void Bar(Rect r,float ratio,Color color) { Fill(r,new Color(.12f,.19f,.23f)); r.width*=Mathf.Clamp01(ratio); Fill(r,color); }
        bool Click(Rect r,string text,bool primary=false,bool enabled=true)
        {
            bool old=GUI.enabled; GUI.enabled=old && enabled;
            Color before=GUI.backgroundColor;GUI.backgroundColor=menuArt ? Color.white : primary ? new Color(.42f,.9f,.77f) : new Color(.2f,.32f,.39f);
            bool clicked=GUI.Button(r,text,primary && primaryButton!=null ? primaryButton : button); GUI.backgroundColor=before; GUI.enabled=old; return clicked;
        }
        static void Segment(Vector2 a,Vector2 b,Color color,float width)
        {
            Matrix4x4 old=GUI.matrix; Vector2 delta=b-a;
            GUI.matrix=old*Matrix4x4.TRS(new Vector3(a.x,a.y,0),Quaternion.Euler(0,0,Mathf.Atan2(delta.y,delta.x)*Mathf.Rad2Deg),Vector3.one);
            Fill(new Rect(0,-width*.5f,delta.magnitude,width),color); GUI.matrix=old;
        }
    }
}
