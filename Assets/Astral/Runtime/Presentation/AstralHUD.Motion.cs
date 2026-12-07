using System.Collections.Generic;
using System.Linq;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    public sealed partial class AstralHUD
    {
        float visibleHalf=215,logicalHalf=1;
        OrbitCamera orbit;
        float flightSpeed;
        internal float InventoryDepth { get; private set; }
        bool ProjectedFlight => !Gentle && orbit && orbit.isActiveAndEnabled && Player && orbit.Target==Player.transform;
        internal float MatterOpening => ProjectedFlight ? FlightEase(.07f,.56f) : 0;
        float inventoryOpacity => Gentle ? Mathf.SmoothStep(0,1,InventoryDepth) : FlightEase(.17f,.39f);
        float FieldSurfaceOpacity => Gentle ? inventoryOpacity : FlightEase(.55f,.86f);
        float FieldMarkingOpacity => Gentle ? inventoryOpacity : FlightEase(.49f,.80f);
        float InventoryChromeOpacity => Gentle ? inventoryOpacity : FlightEase(.71f,.97f);
        float FlightViewBlend => InventoryDepth>0 && InventoryDepth<.94f && ProjectedFlight ? FlightEase(.50f,.94f) : 1;
        float fieldZoom=1,targetZoom=1;
        Vector2 fieldPan,zoomAnchor,zoomPointer;
        bool zoomAnchored,panning;
        Vector2 panStart,panOrigin;
        readonly Dictionary<int,Vector2> displayVelocities=new Dictionary<int,Vector2>();
        GUIStyle centeredHeading;
        readonly Dictionary<int,bool> planetLit=new Dictionary<int,bool>();
        readonly Dictionary<int,float> planetLitAt=new Dictionary<int,float>();
        bool Gentle => Session && Session.ReducedEffects;
        Vector2 MotionFieldCenter => new Vector2(width*.5f-15,height*.5f+20);
        Rect AnimatedFieldRect => new Rect(MotionFieldCenter.x-visibleHalf,MotionFieldCenter.y-visibleHalf,visibleHalf*2,visibleHalf*2);
        float MotionPixelsPerUnit => visibleHalf/Mathf.Max(1,logicalHalf)*Mathf.Lerp(1,fieldZoom,FlightViewBlend);
        Vector2 ZoomedFieldCenter => MotionFieldCenter+fieldPan*FlightViewBlend;
        Rect PhysicalFieldRect => new Rect(ZoomedFieldCenter.x-visibleHalf*fieldZoom,ZoomedFieldCenter.y-visibleHalf*fieldZoom,visibleHalf*fieldZoom*2,visibleHalf*fieldZoom*2);
        Rect StoragePanelRect => new Rect(28,260,284,Mathf.Max(260,height-510));
        Rect StorageItemsRect => new Rect(StoragePanelRect.x+22,StoragePanelRect.y+96,StoragePanelRect.width-44,StoragePanelRect.height-120);
        void TickInterfaceMotion()
        {
            float dt=Time.unscaledDeltaTime;
            var run=RunDirector.Instance;
            bool entering=boardOpen && Player && Player.PendingReward.Value==0 && run && run.IsSpawned && !RunDirector.Ended(run.Phase.Value);
            if(!Player)
            {
                InventoryDepth=0;flightSpeed=0;boardOpen=false;worldPointer=false;previousPendingReward=0;
            }
            else if(Gentle)
            {
                InventoryDepth=Mathf.MoveTowards(InventoryDepth,entering ? 1 : 0,dt/.15f);
                flightSpeed=0;
            }
            else if(entering ? InventoryDepth<1 : InventoryDepth>0)
            {
                // Retain velocity on reversal so repeated presses brake the current flight.
                flightSpeed=Mathf.MoveTowards(flightSpeed,entering ? 1/.94f : -1/.74f,dt*18);
                InventoryDepth=Mathf.Clamp01(InventoryDepth+flightSpeed*dt);
                if(InventoryDepth==0 || InventoryDepth==1) flightSpeed=0;
            }
            logicalHalf=Player ? Player.Build.FieldHalfSize : FreeField.BaseHalfSize;
            float target=Mathf.Min(250,215*logicalHalf);
            visibleHalf=Gentle ? target : Mathf.Lerp(visibleHalf,target,1-Mathf.Exp(-8*dt));
            fieldZoom=Gentle ? targetZoom : Mathf.Lerp(fieldZoom,targetZoom,1-Mathf.Exp(-16*dt));
            if(zoomAnchored) fieldPan=zoomPointer-MotionFieldCenter-zoomAnchor*(visibleHalf/Mathf.Max(1,logicalHalf)*fieldZoom);
            float limit=visibleHalf*Mathf.Max(0,fieldZoom-1);
            fieldPan=new Vector2(Mathf.Clamp(fieldPan.x,-limit,limit),Mathf.Clamp(fieldPan.y,-limit,limit));
            if(Mathf.Abs(fieldZoom-targetZoom)<.0001f) zoomAnchored=false;
        }
        float FlightEase(float from,float to) => Mathf.SmoothStep(0,1,Mathf.InverseLerp(from,to,InventoryDepth));
        Vector2 EntranceCenter
        {
            get
            {
                Vector2 uv=orbit && orbit.isActiveAndEnabled ? orbit.CoreViewport : new Vector2(.5f,.5f);
                return new Vector2(uv.x*width,(1-uv.y)*height);
            }
        }
        Matrix4x4 FieldEntranceMatrix(Matrix4x4 normal)
        {
            if(!ProjectedFlight || InventoryDepth>=1) return normal;
            float settle=FlightEase(.48f,.92f);
            float perspective=orbit.CoreScreenRadius*height*.69f/visibleHalf;
            float size=Mathf.Lerp(perspective/Mathf.Sqrt(1+perspective*perspective),1,settle);
            Vector2 center=Vector2.Lerp(EntranceCenter,MotionFieldCenter,settle);
            return normal*Matrix4x4.TRS(center-MotionFieldCenter*size,Quaternion.identity,new Vector3(size,size,1));
        }
        float FieldItemOpacity(InventoryItem item)
        {
            if(InventoryDepth>=.54f || !ProjectedFlight) return inventoryOpacity;
            // The middle of the tilted seam clears first. Peripheral objects
            // emerge only after the gas has moved past their field position.
            float delay=.14f*Mathf.Clamp01(Mathf.Abs(item.Y*.92f+item.X*.392f)/logicalHalf);
            return FlightEase(.17f+delay,.39f+delay);
        }
        void DrawInventoryInterior()
        {
            if(Event.current.type!=EventType.Repaint) return;
            bool projected=ProjectedFlight;
            Vector2 center=projected ? EntranceCenter : MotionFieldCenter;
            float immersion=projected ? Mathf.Max(orbit.InsideShell*FlightEase(.16f,.54f),FlightEase(.58f,.76f)) : inventoryOpacity;
            if(immersion>0) Fill(new Rect(0,0,width,height),new Color(.027f,.019f,.055f,immersion));
            if(projected) DrawShellDust(center);
            if(immersion<=0) return;
            var before=GUI.color;
            float depth=Gentle ? 1 : FlightEase(.42f,1);
            center=Vector2.Lerp(center,MotionFieldCenter,depth);
            float span=Mathf.Max(height*2.15f,width*1.18f)*(1+depth*.22f);
            // A slow cosmic whirlpool turns behind the field; the nebula fragment and stars stay on top.
            var vortex=InventoryVortexVfx.Get(Gentle);
            if(vortex)
            {
                float size=Mathf.Max(width,height)*1.22f*(.92f+depth*.08f);
                GUI.color=before*new Color(1,1,1,immersion*.78f);
                GUI.DrawTexture(new Rect(center.x-size*.5f,center.y-size*.5f,size,size),vortex,ScaleMode.StretchToFill,true);
                GUI.color=before;
            }
            GUI.color=before*new Color(.46f,.40f,.62f,immersion*.40f);
            GUI.DrawTexture(new Rect(center.x-span*.67f,center.y-span*.40f,span,span),art.Fragment);
            GUI.color=before;
            for(int i=0;i<64;i++)
            {
                float angle=i*2.399963f;
                float ring=Mathf.Sqrt((i+.5f)/64);
                float drift=(i&1)==0 ? .2f : .66f;
                Vector2 offset=new Vector2(Mathf.Cos(angle)*width*.62f,Mathf.Sin(angle)*height*.61f)*ring*(1+drift*depth);
                float light=(.20f+drift*.34f)*immersion;
                Glow(center+offset,2.7f+drift*3.2f,new Color(.80f,.74f,1,light));
            }
        }
        void DrawShellDust(Vector2 center)
        {
            if(InventoryDepth<=.14f || InventoryDepth>=.84f) return;
            // Follow the same tilted seam as the arriving items. Depth also runs backwards on interruption.
            Vector2 seam=new Vector2(.92f,-.392f),normal=new Vector2(.392f,.92f);
            var color=GUI.color;
            var matrix=GUI.matrix;
            for(int i=0;i<26;i++)
            {
                float layer=Mathf.Repeat(i*.618034f,1);
                float age=Mathf.Clamp01((InventoryDepth-.14f-layer*.16f)/.54f);
                if(age<=0 || age>=1) continue;
                float travel=age*age,angle=i*2.399963f;
                Vector2 ray=seam*Mathf.Cos(angle)+normal*Mathf.Sin(angle)*Mathf.Lerp(.32f,1,age);
                float radius=height*Mathf.Lerp(.040f+layer*.035f,.58f+layer*.24f,travel);
                Vector2 point=center+ray*radius;
                float length=Mathf.Lerp(10,105+layer*56,travel);
                float opacity=Mathf.Sin(age*Mathf.PI);
                GUIUtility.RotateAroundPivot(Mathf.Atan2(ray.y,ray.x)*Mathf.Rad2Deg,point);
                GUI.color=color*new Color(Mathf.Lerp(.65f,.93f,layer),Mathf.Lerp(.46f,.81f,layer),1,opacity);
                GUI.DrawTexture(new Rect(point.x-length*.72f,point.y-4,length,8),art.Star);
                GUI.matrix=matrix;
            }
            GUI.color=color;
        }
        internal bool HandleFieldNavigation(Event evt)
        {
            if(!boardOpen) return false;
            if(evt.type==EventType.ScrollWheel && BoardRect.Contains(evt.mousePosition))
            {
                zoomAnchor=(evt.mousePosition-FieldCenter)/FieldRadius;zoomPointer=evt.mousePosition;zoomAnchored=true;
                targetZoom=Mathf.Clamp(targetZoom*Mathf.Exp(-evt.delta.y*.065f),.6f,2.5f);evt.Use();return true;
            }
            if(evt.type==EventType.MouseDown && evt.button==2 && BoardRect.Contains(evt.mousePosition))
            { panning=true;zoomAnchored=false;panStart=evt.mousePosition;panOrigin=fieldPan;evt.Use();return true; }
            if(evt.type==EventType.MouseDrag && evt.button==2 && panning)
            { fieldPan=panOrigin+evt.mousePosition-panStart;evt.Use();return true; }
            if(evt.rawType==EventType.MouseUp && evt.button==2) panning=false;
            return false;
        }
        void DrawLivingFieldBackground()
        {
            if(centeredHeading==null) centeredHeading=new GUIStyle(heading){alignment=TextAnchor.MiddleCenter};
            float breath=Gentle ? 0 : Mathf.Sin(Time.unscaledTime*.8f)*2.5f;
            float padding=visibleHalf*.63f+breath;
            var background=new Rect(BoardRect.x-padding,BoardRect.y-padding,BoardRect.width+padding*2,BoardRect.height+padding*2);
            GUI.DrawTexture(background,art.LivingField);
        }
        static Vector2 Perimeter(Rect rect,float phase)
        {
            float s=Mathf.Repeat(phase,1)*4;int edge=(int)s;float t=s-edge;
            switch(edge)
            {
                case 0:return new Vector2(Mathf.Lerp(rect.x,rect.xMax,t),rect.y);
                case 1:return new Vector2(rect.xMax,Mathf.Lerp(rect.y,rect.yMax,t));
                case 2:return new Vector2(Mathf.Lerp(rect.xMax,rect.x,t),rect.yMax);
                default:return new Vector2(rect.x,Mathf.Lerp(rect.yMax,rect.y,t));
            }
        }
        void DrawSeparateStorage(InventoryItem[] stored)
        {
            var panelRect=StoragePanelRect;
            DrawOrganicSurface(panelRect);
            Text(panelRect.x+22,panelRect.y+17,panelRect.width-44,40,"Хранилище",heading);
            string count=stored.Length==0 ? "Пусто" : "В запасе · "+stored.Length;
            Text(panelRect.x+22,panelRect.y+55,panelRect.width-44,24,count,small);
            DrawPanelDivider(panelRect.x+25,panelRect.y+85,panelRect.width-50);
            OfferTooltip(new Rect(panelRect.x+22,panelRect.y+17,panelRect.width-44,66),"storage","Хранилище","Предметы здесь не дают характеристик.\nНаграды и вытесненные с поля предметы сохраняются здесь.");
            var area=BagRect;
            storageScroll=BeginOrganicScrollView(area,storageScroll,new Rect(0,0,area.width-20,Mathf.Max(area.height-1,Mathf.Ceil(stored.Length/2f)*46)));
            int firstRow=Mathf.Max(0,Mathf.FloorToInt(storageScroll.y/46)-1);
            int lastRow=Mathf.CeilToInt((storageScroll.y+area.height)/46)+1;
            for(int i=firstRow*2;i<Mathf.Min(stored.Length,lastRow*2);i++)
            {
                Vector2 p=new Vector2(22+i%2*112,22+i/2*46);DrawStorageArrival(p,stored[i]);DrawStar(p,stored[i],true);
                Text(p.x+16,p.y-15,74,40,stored[i].Spec.Name,small);
            }
            if(stored.Length==0) Text(0,(area.height-64)*.42f,area.width,64,"Перенеси сюда предмет\nили получи награду.",centered);
            GUI.EndScrollView();
        }
        string ItemSummary(ItemSpec spec) => spec.Kind==ItemKind.Planet ? "Планета · "+spec.Rarity+"/5" : spec.FieldExpansion>0 ? "+"+(spec.FieldExpansion*100).ToString("0")+"% площади поля" : spec.Attribute+" +"+spec.Power;
        void DrawJellyNode(Vector2 p,InventoryItem item,float radius)
        {
            Color tint=StarColor(item);float pressure=0,angle=0;
            bool onBoard=item.OnField;
            if(onBoard)
            {
                foreach(var other in VisualItems)
                {
                    if(!other.OnField || other.InstanceId==item.InstanceId) continue;
                    float rest=item.Radius+other.Radius,d=FreeField.Distance(item,other);
                    float compression=Mathf.Clamp01((rest-d)/(rest*FreeField.SoftCompression));
                    if(compression>pressure) { pressure=compression;angle=Mathf.Atan2(other.Y-item.Y,other.X-item.X)*Mathf.Rad2Deg; }
                }
                float xGap=logicalHalf-Mathf.Abs(item.X),yGap=logicalHalf-Mathf.Abs(item.Y);
                float edge=Mathf.Clamp01((item.Radius-Mathf.Min(xGap,yGap))/(item.Radius*.15f));
                if(edge>pressure) { pressure=edge;angle=xGap<yGap ? 0 : 90; }
            }
            // Keep every item image circular. Pressure and breathing animate only its
            // surrounding corona; the contact solver supplies the soft physical response.
            float wave=Gentle || !onBoard || !item.IsPlanet ? 0 : Mathf.Sin(Time.unscaledTime*2.1f+item.InstanceId*1.9f)*.065f;
            float corona=1+pressure*.1f+wave;
            var matrix=GUI.matrix;
            StarContribution contribution=default;
            if(onBoard && !item.IsPlanet && Player) VisualBuild.StarContributions.TryGetValue(item.InstanceId,out contribution);
            float linkPulse=ConnectedStarPulse(contribution.Connected,Gentle,Time.unscaledTime);
            DrawItemAura(p,item,radius,onBoard,corona,linkPulse);
            if(item.IsPlanet)
            {
                Glow(p,radius*2*corona,tint*.15f);
                var before=GUI.color;
                // The atlas discs fill 76% of their tile. Standalone art fills about 83%.
                bool atlasDisc=PlanetRules.Kind(item.Spec.Id)<PlanetKind.Spatium;
                float artRadius=radius/(atlasDisc ? .76f : .83f);
                bool lit=item.OnField && Player && VisualBuild.ActivePlanets.Contains(item.InstanceId);
                float value=lit ? 1 : .73f;
                GUI.color*=new Color(value,value,value,1);
                var livingSurface=PlanetSurfaceVfx.Get(item.Spec.Id,Gentle);
                if(livingSurface) GUI.DrawTexture(new Rect(p.x-artRadius,p.y-artRadius,artRadius*2,artRadius*2),livingSurface,ScaleMode.ScaleToFit,true);
                else if(item.Spec.Id=="spatium")
                {
                    if(!spatiumTexture) spatiumTexture=Resources.Load<Texture2D>("Progression/Spatium");
                    if(spatiumTexture) GUI.DrawTexture(new Rect(p.x-artRadius,p.y-artRadius,artRadius*2,artRadius*2),spatiumTexture,ScaleMode.ScaleToFit,true);
                }
                else
                {
                    var rect=new Rect(p.x-artRadius,p.y-artRadius,artRadius*2,artRadius*2);
                    if(!DrawPlanetImage(rect,item.Spec.Id)) GUI.DrawTexture(rect,art.PlanetSurface);
                }
                GUI.color=before;
                DrawPlanetSignature(p,item,radius);
            }
            else
            {
                float value=contribution.PlanetLinks>0 ? Mathf.Lerp(.72f,1,(float)contribution.RetainedFraction) : 1;
                Glow(p,radius*(1.2f+.24f*linkPulse)*corona,tint*value);
                Glow(p,radius*(.46f+.12f*linkPulse),ink*value);
                if(item.Spec.FieldExpansion>0)
                {
                    float r=radius*.2f;CircleLine(p,r,new Color(.75f,.9f,1,.85f),1.2f);
                    for(int i=0;i<4;i++) { float a=i*Mathf.PI*.5f;Vector2 dir=new Vector2(Mathf.Cos(a),Mathf.Sin(a));Segment(p+dir*r*.8f,p+dir*r*1.6f,ink,1.2f); }
                }
            }
            GUI.matrix=matrix;
            DrawItemSparkle(p,item,radius,onBoard);
            GUI.matrix=matrix;
        }
        internal static float ConnectedStarPulse(bool connected,bool reduced,float time)
        {
            if(!connected) return 0;
            return reduced ? .5f : .5f+.5f*Mathf.Sin(time*2.35f);
        }
        // Activation belongs to the actual build. The silhouette and input geometry stay circular.
        void DrawPlanetSignature(Vector2 p,InventoryItem item,float radius)
        {
            if(!item.OnField) { planetLit.Remove(item.InstanceId);planetLitAt.Remove(item.InstanceId);return; }
            if(radius<17) return;
            bool active=Player && VisualBuild.ActivePlanets.Contains(item.InstanceId);
            if(Event.current.type==EventType.Repaint)
            {
                bool was=planetLit.TryGetValue(item.InstanceId,out var value) && value;
                if(active && !was) planetLitAt[item.InstanceId]=Time.unscaledTime;
                planetLit[item.InstanceId]=active;
            }
            if(!active) return;
            Color tint=PlanetVfxStyle.Color(PlanetVfxStyle.Identity(item.Spec.Id));
            float flash=0;
            if(!Gentle && planetLitAt.TryGetValue(item.InstanceId,out var at)) flash=Mathf.Clamp01(1-(Time.unscaledTime-at)/.3f);
            // Quiet atmosphere rather than added diagram symbols or orbiting cursor-like dots.
            Glow(p,radius*(1.12f+flash*.12f),new Color(tint.r,tint.g,tint.b,.09f+flash*.08f));
            DrawActivationWave(p,item,radius,tint);
        }



    }
}
