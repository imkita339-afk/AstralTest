using System;
using System.Collections.Generic;
using System.Linq;
using Astral.Core;
using Astral.MenuKit;
using UnityEngine;
using UnityEngine.UI;

namespace Astral
{
    public sealed partial class AstralHUD
    {
        MenuKitAssets menuArt;
        GUISkin organicScrollSkin;
        GUIStyle primaryButton,inlineBody,inlineSmall;
        bool ownsUiFont,keyboardItemFocus,paintingTooltip;
        readonly Dictionary<(GUIStyle Style,float Width,string Text),HudInlineLayout.Flow> inlineFlows=new Dictionary<(GUIStyle,float,string),HudInlineLayout.Flow>();
        readonly Dictionary<AttributeKind,float> attributeValue=new Dictionary<AttributeKind,float>();
        readonly Dictionary<AttributeKind,float> attributeChangedAt=new Dictionary<AttributeKind,float>();
        IReadOnlyList<InventoryItem> drawnItems;
        GraphResult drawnBuild;
        readonly Dictionary<int,InventoryItem> drawnById=new Dictionary<int,InventoryItem>();
        readonly Dictionary<int,int> fusionPartners=new Dictionary<int,int>();
        List<(int A,int B)> drawnFusionPairs;
        int fusionItemCount;
        float detailContentHeight=600;
        GraphResult VisualBuild => boardOpen && Player.PendingReward.Value==0 && drawnBuild!=null ? drawnBuild : Player.Build;
        IReadOnlyList<InventoryItem> VisualItems => boardOpen && Player.PendingReward.Value==0 && drawnItems!=null ? drawnItems : Player.Inventory;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        Event interfaceReviewEvent,interfaceReviewInput;
        Vector2? interfaceReviewPointer;
        Vector2 interfaceReviewScreenPointer,interfaceScopePointer,interfaceItemPoint;
        bool interfaceOverride,interfaceItemHovered,interfaceItemEnabled;
        int interfaceReviewTarget=-1,interfaceLastItem=-1;
        EventType interfaceNativeType;
        string interfaceReviewRequest,interfaceReviewInputHit,interfaceReviewLastDispatch;
        internal int InterfaceReviewRepaints { get; private set; }
        internal event Action<Event> InterfaceReviewMouseEvent;
        internal int InterfaceReviewNodeDraws { get; private set; }
        internal Vector2? InterfaceReviewNodeCenter { get; private set; }
        internal int InterfaceTooltipTitleIcons { get; private set; }
        internal void SetInterfaceReviewTarget(int id)
        {
            interfaceReviewTarget=id;
            interfaceLastItem=-1;
            interfaceItemHovered=interfaceItemEnabled=false;
            interfaceScopePointer=interfaceItemPoint=default;
        }
        internal string InterfaceReviewDiagnostic => "frame="+Time.frameCount+"; native="+interfaceNativeType+"; repaints="+InterfaceReviewRepaints+
            "; pending="+(interfaceReviewEvent!=null)+"; serial="+InterfaceReviewSerial+"; screen="+Screen.width+"x"+Screen.height+
            "; hud="+width.ToString("0.##")+"x"+height.ToString("0.##")+"; pointer="+interfaceReviewPointer+
            "; item="+interfaceLastItem+"; scope="+interfaceScopePointer+"; itemPoint="+interfaceItemPoint+
            "; hovered="+interfaceItemHovered+"; enabled="+interfaceItemEnabled+"; last-offer="+lastTooltipKey+"; dwell="+(Time.unscaledTime-tooltipSince).ToString("0.000")+
            "; board="+boardOpen+"; admin="+adminOpen+"; dragging="+dragging+"; armed="+pointerArmed+"; pan="+panning+
            "; dispatch={"+interfaceReviewLastDispatch+"}";
        internal int InterfaceReviewSerial { get; private set; }
        internal bool InterfaceReviewUsed { get; private set; }
        internal Rect? InterfaceTooltipBounds { get; private set; }
        internal string InterfaceTooltipKey { get; private set; }
        internal string InterfaceTooltipText { get; private set; }
        internal void SetInterfaceReviewPointer(Vector2? point) => interfaceReviewPointer=point;
        internal void QueueInterfaceReviewEvent(Event evt)
        {
            if(interfaceReviewEvent!=null) throw new InvalidOperationException("Previous interface review event is pending");
            interfaceReviewEvent=evt;
        }
        void BeginInterfaceReviewEvent()
        {
            interfaceNativeType=Event.current.type;
            if(Event.current.isMouse) InterfaceReviewMouseEvent?.Invoke(Event.current);
            if(interfaceNativeType!=EventType.Repaint) return;
            InterfaceReviewRepaints++;
            InterfaceReviewNodeCenter=null;InterfaceReviewNodeDraws=0;
            InterfaceTooltipBounds=null;InterfaceTooltipKey=InterfaceTooltipText=null;InterfaceTooltipTitleIcons=0;
            interfaceReviewInput=interfaceReviewEvent;
            interfaceReviewEvent=null;
            if(interfaceReviewInput==null && !interfaceReviewPointer.HasValue) return;
            Vector2 rootPointer=interfaceReviewPointer ?? interfaceReviewInput.mousePosition;
            interfaceReviewScreenPointer=GUIUtility.GUIToScreenPoint(rootPointer);
            interfaceOverride=true;
            if(interfaceReviewInput!=null)
            {
                interfaceReviewRequest=interfaceReviewInput.type+"/"+interfaceReviewInput.button+" at "+rootPointer;
                interfaceReviewInputHit="none";
            }
        }
        void EndInterfaceReviewEvent(bool completed)
        {
            if(interfaceReviewInput!=null && completed)
            {
                InterfaceReviewUsed=interfaceReviewInput.type==EventType.Used;
                InterfaceReviewSerial++;
                interfaceReviewLastDispatch=interfaceReviewRequest+"; result="+interfaceReviewInput.type+"/"+interfaceReviewInput.rawType+
                    "; itemHit={"+interfaceReviewInputHit+"}";
            }
            interfaceReviewInput=null;
            interfaceOverride=false;
        }
        void RecordInterfaceReviewNode(int id,Vector2 center)
        {
            if(id!=interfaceReviewTarget || Event.current.type!=EventType.Repaint) return;
            InterfaceReviewNodeCenter=inventoryPointer+(center-PointerInGuiScope);
            InterfaceReviewNodeDraws++;
        }
        void RecordInterfaceReviewItem(InventoryItem item,Vector2 point,Vector2 pointer,bool hovered,bool inViewport,float hitRadius,bool inBag)
        {
            if(interfaceNativeType!=EventType.Repaint || item.InstanceId!=interfaceReviewTarget) return;
            interfaceLastItem=item.InstanceId;interfaceItemPoint=point;interfaceScopePointer=pointer;
            interfaceItemHovered=hovered;interfaceItemEnabled=GUI.enabled;
            if(interfaceReviewInput!=null)
            {
                Event evt=InventoryEventInGuiScope();
                interfaceReviewInputHit="item="+item.InstanceId+"; root="+inventoryPointer+"; scope="+pointer+
                    "; event="+evt.type+"/"+evt.button+" at "+evt.mousePosition+"; point="+point+"; hitRadius="+hitRadius+
                    "; inBag="+inBag+"; inViewport="+inViewport+"; hovered="+hovered+"; enabled="+GUI.enabled+"; editable="+CanEdit;
            }
        }
#endif
        Vector2 PointerInGuiScope
        {
            get
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                if(interfaceOverride) return GUIUtility.ScreenToGUIPoint(interfaceReviewScreenPointer);
#endif
                return Event.current.mousePosition;
            }
        }
        Event InventoryEventInGuiScope()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            // Unity keeps its native Repaint. Only the HUD's inventory handlers
            // receive the queued event, with coordinates in their current clip.
            if(interfaceReviewInput!=null)
            {
                interfaceReviewInput.mousePosition=PointerInGuiScope;
                return interfaceReviewInput;
            }
#endif
            return Event.current;
        }

        GUIStyle HudButton(GameObject prefab)
        {
            var style=new GUIStyle(button){border=new RectOffset(24,24,24,24),padding=new RectOffset(14,14,5,5)};
            var source=prefab ? prefab.GetComponent<Button>() : null;
            if(!source) return style;
            var image=source.targetGraphic as Image;
            style.normal.background=image && image.sprite ? image.sprite.texture : null;
            style.hover.background=source.spriteState.highlightedSprite ? source.spriteState.highlightedSprite.texture : style.normal.background;
            style.active.background=source.spriteState.pressedSprite ? source.spriteState.pressedSprite.texture : style.hover.background;
            style.focused.background=source.spriteState.selectedSprite ? source.spriteState.selectedSprite.texture : style.hover.background;
            style.normal.textColor=style.hover.textColor=style.active.textColor=style.focused.textColor=ink;
            return style;
        }

        void CacheBoardPresentation(IReadOnlyList<InventoryItem> items,GraphResult build)
        {
            drawnItems=items;drawnBuild=build;drawnById.Clear();
            foreach(var item in items) drawnById[item.InstanceId]=item;
            drawnFusionPairs=StarProgression.FusionPairs(items);fusionPartners.Clear();
            foreach(var pair in drawnFusionPairs) { fusionPartners[pair.A]=pair.B;fusionPartners[pair.B]=pair.A; }
            fusionItemCount=drawnFusionPairs.Count;
        }

        HudInlineLayout.Flow InlineFlow(string value,float width,GUIStyle style)
        {
            var key=(style,width,value);
            if(inlineFlows.TryGetValue(key,out var flow)) return flow;
            if(inlineFlows.Count>=192) inlineFlows.Clear();
            float lineHeight=style.fontSize*1.42f;
            flow=HudInlineLayout.Layout(value,width,lineHeight,style.fontSize*1.22f+4,
                word=>style.CalcSize(new GUIContent(word)).x);
            inlineFlows[key]=flow;return flow;
        }
        float InlineHeight(string value,float width,GUIStyle style) => InlineFlow(value,width,style).Height;
        float InlineText(Rect rect,string value,GUIStyle style)
        {
            var flow=InlineFlow(value,rect.width,style);
            GUIStyle label=style==small ? inlineSmall : style==body ? inlineBody : style;
            foreach(var run in flow.Runs)
            {
                float x=rect.x+run.X,y=rect.y+run.Y,textWidth=run.Width;
                if(y+style.fontSize>rect.yMax+.5f) break;
                if(run.Attribute>=0)
                {
                    float icon=style.fontSize*1.22f;
                    var iconRect=new Rect(x,y+(style.fontSize*1.42f-icon)*.5f,icon,icon);
                    AttributeIcon(iconRect,(AttributeKind)run.Attribute);
                    if(Player && !paintingTooltip && iconRect.Contains(PointerInGuiScope))
                    {
                        var kind=(AttributeKind)run.Attribute;
                        float points=new CombatStats(VisualBuild)[kind];
                        OfferAttributeTooltip(iconRect,"inline-attribute-"+kind,kind,points,points.ToString("0.####"));
                    }
                    x+=icon+4;textWidth-=icon+4;
                    if(run.Text.Length==0) continue;
                }
                GUI.Label(new Rect(x,y,Mathf.Max(1,textWidth),style.fontSize*1.42f),run.Text,label);
            }
            return flow.Height;
        }

        void DrawOrganicSurface(Rect rect)
        {
            if(Event.current.type!=EventType.Repaint || rect.width<=0 || rect.height<=0) return;
            art.DrawPanel(rect,GUI.color);
        }
        Vector2 BeginOrganicScrollView(Rect rect,Vector2 scroll,Rect content)
        {
            if(!organicScrollSkin)
            {
                organicScrollSkin=Instantiate(GUI.skin);
                organicScrollSkin.hideFlags=HideFlags.HideAndDontSave;
                organicScrollSkin.scrollView=new GUIStyle(GUIStyle.none);
            }
            var original=GUI.skin;
            try
            {
                GUI.skin=organicScrollSkin;
                return GUI.BeginScrollView(rect,scroll,content);
            }
            finally { GUI.skin=original; }
        }

        void DrawInventoryTools()
        {
            // The authored sprite uses 24 px top/bottom borders. A 30 px
            // destination squeezes them together. Leave room for the centre too.
            var zoom=new Rect(MotionFieldCenter.x-58,MotionFieldCenter.y+visibleHalf+30,116,52);
            if(Click(zoom,(fieldZoom*100).ToString("0")+"%")) ResetFieldView();
            OfferTooltip(zoom,"zoom","Масштаб поля","Колесо — масштаб 60–250%.\nСКМ — сдвиг. Нажми число, чтобы вернуть 100%.");
            var help=new Rect(40,195,245,30);
            Text(help.x,help.y,help.width,help.height,"Как перемещать предметы",small);
            OfferTooltip(help,"controls","Управление полем","ЛКМ — отцепить и переместить один предмет.\nПКМ — переместить связанную группу.\nМожно выбрать предмет, затем щёлкнуть по месту.\nСтрелки — выбрать предмет; Enter — описание.");
        }
        void ResetFieldView() { targetZoom=1;zoomAnchored=false;fieldPan=Vector2.zero; }

        void HandleInventoryKeyboard(Event evt,IReadOnlyList<InventoryItem> items)
        {
            if(evt.type!=EventType.KeyDown || dragging>=0 || pointerArmed || !boardOpen || Player.PendingReward.Value>0) return;
            Vector2 dir=evt.keyCode==KeyCode.LeftArrow ? Vector2.left : evt.keyCode==KeyCode.RightArrow ? Vector2.right : evt.keyCode==KeyCode.UpArrow ? Vector2.down : evt.keyCode==KeyCode.DownArrow ? Vector2.up : Vector2.zero;
            if(dir!=Vector2.zero)
            {
                var current=items.FirstOrDefault(i=>i.InstanceId==selected);
                var candidates=items.Where(i=>i.OnField && BoardRect.Contains(ItemPoint(i))).OrderBy(i=>i.InstanceId).ToArray();
                if(candidates.Length==0) candidates=items.Where(i=>!i.OnField).OrderBy(i=>i.InstanceId).ToArray();
                InventoryItem next=null;
                if(current!=null && current.OnField)
                {
                    Vector2 origin=ItemPoint(current);
                    next=candidates.Where(i=>i.InstanceId!=selected && Vector2.Dot(ItemPoint(i)-origin,dir)>1)
                        .OrderBy(i=>(ItemPoint(i)-origin).sqrMagnitude/(.2f+Vector2.Dot((ItemPoint(i)-origin).normalized,dir))).FirstOrDefault();
                }
                if(next==null && candidates.Length>0) next=candidates[(Array.FindIndex(candidates,i=>i.InstanceId==selected)+1)%candidates.Length];
                if(next!=null) { selected=next.InstanceId;developmentOpen=false;detailScroll=Vector2.zero;GUIUtility.keyboardControl=0;keyboardItemFocus=true;evt.Use(); }
            }
            else if(evt.keyCode==KeyCode.Return && selected>=0 && GUIUtility.keyboardControl==0) { developmentOpen=false;keyboardItemFocus=true;evt.Use(); }
        }

        string ItemHover(InventoryItem item)
        {
            if(item.IsPlanet) return PlanetStatus(item)+"\n"+TooltipSummary(ItemDescription(item));
            drawnBuild.StarContributions.TryGetValue(item.InstanceId,out var contribution);
            string text=item.Spec.Attribute+" +"+contribution.Points.ToString("0.########");
            text+=item.OnField ? "\n"+StarLinkState(contribution) : " · в Хранилище (неактивна).";
            if(fusionPartners.TryGetValue(item.InstanceId,out _)) text+="\nГотова к слиянию на следующем этаже: "+item.Spec.Attribute+" +"+item.Spec.Power+".";
            return text;
        }
        static string StarLinkState(StarContribution contribution)
        {
            if(contribution.PlanetLinks==0) return "Полный вклад.";
            if(contribution.GeminiProtected) return "Две планеты в связке Gemini · вклад 100%.";
            var rank=contribution.StrongestNeighborRank;
            string neighbor=rank switch {1=>"Сосед I",2=>"Сосед II",3=>"Сосед III",4=>"Сосед IV",_=>"Без звезды-соседа"};
            return $"{neighbor} · {StarProgression.RetainedPercentPerPlanet(rank)}% за каждую планету.\n"+
                $"Связей с планетами — {contribution.PlanetLinks}. Осталось {contribution.RetainedFraction:0.##########%}.";
        }
        string PlanetStatus(InventoryItem item)
        {
            if(!item.OnField) return "В Хранилище · неактивна";
            bool powered=drawnBuild.PlanetRecipes.ContainsKey(item.InstanceId);
            if(!PlanetRules.NeedsNeighbors(PlanetRules.Kind(item.Spec.Id))) return powered ? "Активна" : "Нужны звёзды";
            if(!powered) return "Нужно питание · связка неактивна";
            if(!drawnBuild.ActivePlanets.Contains(item.InstanceId)) return "Питание есть · связка неактивна";
            if(drawnBuild.PlanetNeighbors.TryGetValue(item.InstanceId,out int id))
                return "Связка активна · "+drawnById[id].Spec.Name;
            if(drawnBuild.PlanetPairs.TryGetValue(item.InstanceId,out var pair))
                return "Связка активна · "+drawnById[pair.First].Spec.Name+" и "+drawnById[pair.Second].Spec.Name;
            return "Мост активен";
        }
        string ItemDescription(InventoryItem item)
        {
            if(!item.IsPlanet) return "Базовый вклад — "+item.Spec.Attribute+" +"+item.Spec.Power+
                ". За каждую питаемую планету остаётся 60%. Лучшая напрямую связанная звезда I / II / III / IV повышает эту долю до 70 / 80 / 90 / 100%.";
            string description=Session.Catalog.Star(item.Spec.Id)?.Description ?? "";
            if(Player && CombatDamage.TryPlanet(item.Spec,out var formula))
                description+="\n· Сейчас: "+formula.Evaluate(new CombatStats(VisualBuild)).ToString(CombatDamage.DisplayFormat)+" HP за попадание (до защиты цели)";
            return description;
        }
        static string TooltipSummary(string copy)
        {
            if(copy.Length<=220) return copy;
            int end=copy.LastIndexOf(' ',220);
            return copy.Substring(0,end>120 ? end : 220).TrimEnd('.',',',';')+"…";
        }
        string ItemDetailState(InventoryItem item)
        {
            if(item.IsPlanet && item.Spec.FieldExpansion<=0 && !item.OnField) return "В Хранилище · неактивна\n"+PlanetRequirements(item.Spec,new InventoryItem[0]);
            if(!item.OnField) return "В Хранилище · неактивна\nРазмести на поле, чтобы получить эффект.";
            if(item.Spec.FieldExpansion>0) return "Площадь +"+(item.Spec.FieldExpansion*100).ToString("0")+"%\nПодключения не нужны.";
            if(item.IsPlanet)
            {
                var stars=drawnBuild.Links.Where(l=>l.B==item.InstanceId && drawnById.ContainsKey(l.A)).Select(l=>drawnById[l.A]).ToArray();
                return PlanetStatus(item)+"\n"+PlanetRequirements(item.Spec,stars);
            }
            int used=drawnBuild.Links.Count(l=>l.A==item.InstanceId || l.B==item.InstanceId);
            var contribution=drawnBuild.StarContributions[item.InstanceId];
            return item.Spec.Attribute+" +"+contribution.Points.ToString("0.########")+" в характеристиках\nСвязи "+used+" / "+item.Spec.Ports+
                "\n"+StarLinkState(contribution);
        }
        float ItemDetailsHeight(InventoryItem item,float column) => item.IsPlanet ? InlineHeight(ItemDescription(item),column,body)+4 :
            InlineHeight(ItemDescription(item),column,body)+18+InlineHeight(ItemDetailState(item),column,small)+4;
        // What a planet asks for, with attribute icons: shown before its description.
        internal static string PlanetNeeds(ItemSpec spec)
        {
            var p=spec.Planet;if(spec.FieldExpansion>0 || p==null) return "Подключения не нужны";
            if(p.DistinctAttributes) return "Для питания нужны звёзды разных атрибутов — "+p.TotalRequired;
            int[] required={p.GravisRequired,p.LuxRequired,p.ResonRequired,p.TotumRequired};
            var parts=new List<string>();int named=0;
            for(int i=0;i<4;i++) if(required[i]>0) { parts.Add("{"+(AttributeKind)i+"} "+required[i]);named+=required[i]; }
            if(p.TotalRequired>named) parts.Add("любые "+(p.TotalRequired-named));
            return "Нужно: "+string.Join(" + ",parts);
        }
    }
}
