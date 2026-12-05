using System.Collections.Generic;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    public enum ActivityStation { None, Merchant, Altar, TrapChest, Trial, Planetarium }

    // Deterministic trap arena of a Traps room, laid out on the room floor itself: a chest on a dais, rings of
    // spike plates around it and two laser fences sweeping round the dais in opposite directions. The fences
    // stand taller than any jump and the spikes rise high, so the way in is timing, not hopping over.
    // Server damage and client animation read the same timeline.
    public sealed class TrapCourse
    {
        public const float Period=2.4f, ActiveTime=.95f, RowDelay=.55f, PlateHalf=1.05f, SpikeHeight=1.5f, SpikeReach=2.1f;
        public const float FenceInner=2.3f, FenceHeight=3.4f, FenceHalfWidth=.5f;
        public static readonly float[] FenceSpeed={52,-34};
        public int Room=-1;
        public Vector3 Center, Chest;
        public float FenceOuter=8.8f;
        public readonly List<(Vector3 center,int row,int column,Vector3 forward)> Plates=new List<(Vector3,int,int,Vector3)>();
        static double Phase(int row,int column,double time)
        {
            // Neighbouring plates of a ring run half a cycle apart: every ring always has a way across.
            double t=time-row*RowDelay+(column%2==1 ? Period*.5 : 0);
            return t-System.Math.Floor(t/Period)*Period;
        }
        public static bool PlateActive(int row,int column,double time) => Phase(row,column,time)<ActiveTime;
        // 0..1 while the spikes are up, -1 for the short warning before they rise.
        public static float PlateRise(int row,int column,double time)
        {
            double phase=Phase(row,column,time);
            if(phase<ActiveTime) return Mathf.Clamp01((float)phase/.12f)*Mathf.Clamp01((float)(ActiveTime-phase)/.12f);
            return phase>Period-.45f ? -1 : 0;
        }
        public static Vector3 FenceDirection(int fence,double time) => Quaternion.AngleAxis((float)(time*FenceSpeed[fence]%360+fence*180),Vector3.up)*Vector3.forward;
        // A point inside a fence's sweep (flat distance from its arm within reach, height within the fence).
        public bool InFence(int fence,Vector3 feet,double time)
        {
            Vector3 d=feet-Center;float height=d.y;d.y=0;
            if(height<-1.5f || height>FenceHeight) return false;
            Vector3 arm=FenceDirection(fence,time);
            float along=Vector3.Dot(d,arm);
            if(along<FenceInner-.3f || along>FenceOuter+.3f) return false;
            return (d-arm*along).magnitude<FenceHalfWidth+.25f;
        }
    }

    public sealed partial class SectorWorld
    {
        public TrapCourse Traps { get; private set; }=new TrapCourse();
        public Vector3 MerchantPosition { get; private set; }
        public Vector3 AltarPosition { get; private set; }
        public Vector3 PlanetariumPosition { get; private set; }
        // The trial's sigil: the waves start only when a hero activates it.
        public Vector3 TrialPosition { get; private set; }
        public int MerchantRoom => Layout==null ? -1 : Layout.Merchant;
        public int RoomOfKind(RoomKind kind) => Layout==null ? -1 : Layout.FirstOfKind(kind);
        readonly Dictionary<Color,Material> glowMaterials=new Dictionary<Color,Material>();

        public bool NearStation(ActivityStation station,Vector3 point,float reach)
        {
            if(Layout==null) return false;
            (int room,Vector3 target)=station switch
            {
                ActivityStation.Merchant => (MerchantRoom,MerchantPosition),
                ActivityStation.Altar => (RoomOfKind(RoomKind.Altar),AltarPosition),
                ActivityStation.Trial => (RoomOfKind(RoomKind.Trial),TrialPosition),
                ActivityStation.TrapChest => (Traps.Room,Traps.Chest),
                ActivityStation.Planetarium => (RoomOfKind(RoomKind.Planetarium),PlanetariumPosition),
                _ => (-1,Vector3.zero)
            };
            if(room<0) return false;
            Vector3 d=point-target;
            return Mathf.Abs(d.y)<3 && new Vector2(d.x,d.z).magnitude<reach;
        }

        // The trap arena sits in the quiet back half of its room, clear of the doors; the walk-through stays free.
        Vector3 TrapArenaCenter(int room) => SurfacePoint(Position(room)+BackDirection(room)*Mathf.Clamp(siteRadii[room]-12.5f,5,9.5f));
        const float TrapArenaRadius=12;
        // Decoration keeps off the trap arena and the trial's sigil.
        bool InActivityClearing(int room,Vector3 point)
        {
            if(InPool(point,1.2f)) return true;
            if(Layout==null || room<0 || room>=Layout.Rooms.Count) return false;
            if(InBossArena(room,point)) return true;
            var kind=Layout.Rooms[room].Kind;
            Vector3 d;
            if(kind==RoomKind.Traps) d=point-TrapArenaCenter(room);
            else if(kind==RoomKind.Trial || kind==RoomKind.Planetarium) { d=point-Position(room);d.y=0;return d.magnitude<7.5f; }
            else return false;
            d.y=0;return d.magnitude<TrapArenaRadius;
        }

        // Away from every door of the room: the quiet back of the site.
        Vector3 BackDirection(int room)
        {
            var taken=new List<float>();
            foreach(int n in Layout.Rooms[room].Neighbors)
            {
                Vector3 d=Position(n)-Position(room);taken.Add(Mathf.Atan2(d.z,d.x));
            }
            float best=0,bestGap=-1;
            for(int i=0;i<36;i++)
            {
                float a=i*Mathf.PI*2/36,gap=Mathf.PI;
                foreach(float t in taken) gap=Mathf.Min(gap,Mathf.Abs(Mathf.DeltaAngle(a*Mathf.Rad2Deg,t*Mathf.Rad2Deg))*Mathf.Deg2Rad);
                if(gap>bestGap+.001f) { bestGap=gap;best=a; }
            }
            return new Vector3(Mathf.Cos(best),0,Mathf.Sin(best));
        }

        Material Glow(Color color)
        {
            if(!glowMaterials.TryGetValue(color,out var material) || !material)
            { material=CosmicVisuals.Material(color,true);glowMaterials[color]=material;TrackWorldMaterial(material); }
            return material;
        }
        GameObject GlowPrimitive(PrimitiveType type,string label,Vector3 position,Vector3 scale,Color color) =>
            ActivityPrimitive(type,label,position,scale,Glow(color));
        GameObject ActivityPrimitive(PrimitiveType type,string label,Vector3 position,Vector3 scale,Material material,bool solid=false)
        {
            var go=GameObject.CreatePrimitive(type);go.name=label;go.transform.SetParent(generated,false);
            go.transform.localPosition=position;go.transform.localScale=scale;
            if(!solid) Destroy(go.GetComponent<Collider>());
            go.GetComponent<Renderer>().sharedMaterial=material;
            return go;
        }
        Transform ModuleRoot(int room)
        {
            foreach(var module in modules) if(module.room==room && module.root) return module.root.transform;
            return generated;
        }

        void BuildActivityRooms()
        {
            glowMaterials.Clear();Traps=new TrapCourse();
            MerchantPosition=AltarPosition=TrialPosition=PlanetariumPosition=new Vector3(0,-1000,0);
            if(Layout==null) return;
            for(int room=0;room<Layout.Rooms.Count;room++)
            {
                var kind=Layout.Rooms[room].Kind;
                if(kind!=RoomKind.Merchant && !FloorLayout.IsActivity(kind)) continue;
                Transform root=generated;generated=new GameObject("Activity / "+kind).transform;generated.SetParent(ModuleRoot(room),false);
                var saved=biome;biome=RoomBiomeAsset(room);
                if(kind==RoomKind.Merchant) BuildMerchant(room);
                else if(kind==RoomKind.Altar) BuildAltar(room);
                else if(kind==RoomKind.Trial) BuildTrialMarker(room);
                else if(kind==RoomKind.Planetarium) BuildPlanetarium(room);
                else if(kind==RoomKind.Elite) BuildEliteMarker(room);
                else if(kind==RoomKind.Traps) BuildTrapCourse(room);
                biome=saved;generated=root;
            }
            Physics.SyncTransforms();
        }

        void BuildPlanetarium(int room)
        {
            PlanetariumPosition=SurfacePoint(Position(room));
            Vector3 center=PlanetariumPosition+Vector3.up*2.35f;
            Color brass=new Color(.72f,.52f,.29f),sun=new Color(1,.79f,.43f);
            var metal=CosmicVisuals.Material(brass);metal.SetFloat("_Metallic",.62f);metal.SetFloat("_Glossiness",.65f);TrackWorldMaterial(metal);
            var stone=CosmicVisuals.Material(new Color(.16f,.14f,.21f));TrackWorldMaterial(stone);
            ActivityPrimitive(PrimitiveType.Cylinder,"Orrery foot",PlanetariumPosition+Vector3.up*.13f,new Vector3(3.1f,.13f,3.1f),stone,true);
            ActivityPrimitive(PrimitiveType.Cylinder,"Brass lip",PlanetariumPosition+Vector3.up*.29f,new Vector3(2.86f,.035f,2.86f),metal);
            ActivityPrimitive(PrimitiveType.Cylinder,"Orrery dial",PlanetariumPosition+Vector3.up*.41f,new Vector3(2.65f,.09f,2.65f),stone,true);
            ActivityPrimitive(PrimitiveType.Cylinder,"Orrery spindle",PlanetariumPosition+Vector3.up*1.33f,new Vector3(.22f,.86f,.22f),metal);
            var lamp=CosmicVisuals.Material(sun);lamp.SetColor("_EmissionColor",sun*.7f);TrackWorldMaterial(lamp);
            ActivityPrimitive(PrimitiveType.Sphere,"Orrery sun",center,Vector3.one*.73f,lamp);
            for(int i=0;i<5;i++)
            {
                var axis=new GameObject("Planet orbit "+(i+1)).transform;
                axis.SetParent(generated,false);axis.localPosition=center;axis.localRotation=Quaternion.Euler(12+i*4,i*64,0);
                float radius=1.05f+i*.53f;
                var orbit=new GameObject("Orbit").AddComponent<LineRenderer>();
                orbit.transform.SetParent(axis,false);orbit.useWorldSpace=false;orbit.sharedMaterial=metal;orbit.generateLightingData=true;
                orbit.widthMultiplier=.023f;CosmicVisuals.Ring(orbit,Vector3.zero,radius);
                var carrier=new GameObject("Planet arm").transform;carrier.SetParent(axis,false);
                carrier.localRotation=Quaternion.Euler(0,i*71,0);
                var motion=carrier.gameObject.AddComponent<ActivitySpin>();motion.Speed=20-i*3;motion.LocalAxis=true;
                var surface=KaraxArenaVisual.CreatePlanetMaterial(i);
                surface.SetVector("_Sun",generated.TransformPoint(center));TrackWorldMaterial(surface);polishResources.Own(surface.mainTexture);
                var sphere=ActivityPrimitive(PrimitiveType.Sphere,"Orbiting planet",Vector3.zero,Vector3.one*(.30f+i*.09f),surface);
                sphere.transform.SetParent(carrier,false);sphere.transform.localPosition=Vector3.right*radius;
            }
            AccentLight(center,sun,10,.85f);
        }

        void BuildMerchant(int room)
        {
            Vector3 back=BackDirection(room),center=Position(room);
            Vector3 p=SurfacePoint(center+back*5*RoomWidthScale);MerchantPosition=p;
            Quaternion facing=Quaternion.LookRotation(-back);
            Color wood=new Color(.33f,.24f,.3f),cloth=new Color(.36f,.2f,.55f),gold=new Color(1,.8f,.42f);
            Block("Merchant platform",p+Vector3.up*.1f,new Vector3(5.4f,.35f,3.6f),Wall,facing);
            Block("Merchant counter",p+facing*new Vector3(0,.75f,1.1f),new Vector3(3.6f,1.1f,.7f),wood,facing);
            foreach(int s in new[]{-1,1})
                Block("Merchant post",p+facing*new Vector3(s*2.4f,1.7f,-1.4f),new Vector3(.22f,3.4f,.22f),wood,facing);
            Block("Merchant canopy",p+facing*new Vector3(0,3.45f,-.4f),new Vector3(5.4f,.16f,3.2f),cloth,facing*Quaternion.Euler(-9,0,0),false);
            // The merchant: a hooded star-keeper with a lantern of captive stars.
            Block("Merchant body",p+facing*new Vector3(0,1.25f,-.5f),new Vector3(.9f,1.7f,.7f),cloth,facing,false);
            GlowPrimitive(PrimitiveType.Sphere,"Merchant face",p+facing*new Vector3(0,2.35f,-.45f),Vector3.one*.62f,new Color(.75f,.9f,1));
            var lantern=new GameObject("Merchant star lantern").transform;lantern.SetParent(generated,false);lantern.localPosition=p+Vector3.up*2.6f;
            for(int i=0;i<3;i++)
            {
                float a=i*Mathf.PI*2/3;
                var star=GlowPrimitive(PrimitiveType.Sphere,"Merchant ware",Vector3.zero,Vector3.one*.34f,i==0 ? gold : i==1 ? new Color(.55f,.85f,1) : new Color(.85f,.6f,1));
                star.transform.SetParent(lantern,false);star.transform.localPosition=new Vector3(Mathf.Cos(a)*1.2f,Mathf.Sin(a*2)*.2f,Mathf.Sin(a)*1.2f);
            }
            lantern.gameObject.AddComponent<ActivitySpin>().Speed=35;
            AccentLight(p+Vector3.up*3,gold,12,1.1f);
            var ring=CosmicVisuals.Line("Merchant ring",generated,gold,.08f);ring.sharedMaterial=Glow(gold);CosmicVisuals.Ring(ring,p+Vector3.up*.3f,3.6f);
        }

        void BuildAltar(int room)
        {
            Vector3 back=BackDirection(room),center=Position(room);
            Vector3 p=SurfacePoint(center+back*3*RoomWidthScale);AltarPosition=p;
            Color stone=Color.Lerp(Wall,new Color(.3f,.2f,.25f),.5f),blood=new Color(1,.28f,.32f);
            Block("Altar step",p+Vector3.up*.15f,new Vector3(4.2f,.5f,4.2f),stone,Quaternion.Euler(0,45,0));
            Block("Altar plinth",p+Vector3.up*.75f,new Vector3(2.4f,.8f,2.4f),stone,Quaternion.Euler(0,45,0));
            Block("Altar table",p+Vector3.up*1.25f,new Vector3(1.6f,.25f,1.6f),new Color(.2f,.12f,.16f));
            var orb=GlowPrimitive(PrimitiveType.Sphere,"Altar heart",p+Vector3.up*2.2f,Vector3.one*.7f,blood);
            orb.AddComponent<ActivitySpin>().Bob=.18f;
            for(int i=0;i<4;i++)
            {
                float a=i*Mathf.PI*.5f+Mathf.PI*.25f;
                Vector3 q=SurfacePoint(p+new Vector3(Mathf.Cos(a),0,Mathf.Sin(a))*3.4f);
                Block("Altar candle",q+Vector3.up*.45f,new Vector3(.3f,.9f,.3f),new Color(.85f,.8f,.7f),default,false);
                GlowPrimitive(PrimitiveType.Sphere,"Altar flame",q+Vector3.up*1.05f,Vector3.one*.18f,new Color(1,.62f,.3f));
            }
            AccentLight(p+Vector3.up*2.4f,blood,11,1.2f);
        }

        void BuildTrialMarker(int room)
        {
            Vector3 center=Position(room);Color violet=new Color(.62f,.45f,1);
            // The sigil in the middle: activating it starts the waves. Walking past it is fine.
            TrialPosition=SurfacePoint(center);
            Block("Trial sigil plinth",TrialPosition+Vector3.up*.3f,new Vector3(1.8f,.6f,1.8f),Wall,Quaternion.Euler(0,45,0));
            var sigil=GlowPrimitive(PrimitiveType.Cube,"Trial sigil",TrialPosition+Vector3.up*1.5f,new Vector3(.55f,.55f,.55f),violet);
            sigil.transform.localRotation=Quaternion.Euler(45,0,45);
            var spin=sigil.AddComponent<ActivitySpin>();spin.Speed=45;spin.Bob=.15f;
            for(int i=0;i<4;i++)
            {
                float a=i*Mathf.PI*.5f+Mathf.PI*.25f;
                Vector3 q=SurfacePoint(center+new Vector3(Mathf.Cos(a),0,Mathf.Sin(a))*7.5f*RoomWidthScale);
                Block("Trial obelisk",q+Vector3.up*1.4f,new Vector3(.8f,3.4f,.8f),Wall,Quaternion.Euler(0,i*25,0));
                GlowPrimitive(PrimitiveType.Cube,"Trial rune",q+Vector3.up*3.3f,new Vector3(.4f,.4f,.4f),violet).AddComponent<ActivitySpin>().Speed=60;
            }
            var ring=CosmicVisuals.Line("Trial circle",generated,violet,.12f);ring.sharedMaterial=Glow(violet);CosmicVisuals.Ring(ring,center+Vector3.up*.25f,5.2f);
            AccentLight(center+Vector3.up*3,violet,14,.9f);
        }

        void BuildEliteMarker(int room)
        {
            Vector3 center=Position(room);Color red=new Color(1,.35f,.22f);
            for(int i=0;i<6;i++)
            {
                float a=i*Mathf.PI/3;
                Vector3 q=SurfacePoint(center+new Vector3(Mathf.Cos(a),0,Mathf.Sin(a))*9*RoomWidthScale);
                Block("Elite warning stone",q+Vector3.up*.6f,new Vector3(.9f,1.6f,.7f),new Color(.22f,.14f,.15f),Quaternion.Euler(8,i*60,-6),false);
                GlowPrimitive(PrimitiveType.Cube,"Elite warning sigil",q+Vector3.up*1.5f,new Vector3(.3f,.3f,.3f),red);
            }
            AccentLight(center+Vector3.up*3,red,16,.8f);
        }

        void BuildTrapCourse(int room)
        {
            var course=new TrapCourse{Room=room};
            Vector3 center=Position(room),back=BackDirection(room);
            course.Center=TrapArenaCenter(room);
            float[] rings={3.7f,5.95f,8.2f};
            course.FenceOuter=rings[rings.Length-1]+1.1f;
            Color red=new Color(1,.3f,.25f),stone=Color.Lerp(Wall,new Color(.25f,.2f,.28f),.4f);
            var view=generated.gameObject.AddComponent<TrapCourseView>();
            for(int row=0;row<rings.Length;row++)
            {
                float radius=rings[row];
                int count=Mathf.Max(6,Mathf.RoundToInt(2*Mathf.PI*radius/2.45f));
                if(count%2==1) count++;
                for(int column=0;column<count;column++)
                {
                    float angle=(column+(row%2)*.5f)*Mathf.PI*2/count;
                    Vector3 radial=new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle));
                    Vector3 q=SurfacePoint(course.Center+radial*radius);
                    Quaternion facing=Quaternion.LookRotation(radial);
                    course.Plates.Add((q,row,column,radial));
                    var plate=Block("Trap plate",q+Vector3.up*.04f,new Vector3(2*TrapCourse.PlateHalf,.12f,2*TrapCourse.PlateHalf),new Color(.18f,.14f,.16f),facing,false);
                    var spikes=new GameObject("Trap spikes").transform;spikes.SetParent(generated,false);spikes.localPosition=q;spikes.localRotation=facing;
                    for(int k=0;k<4;k++)
                    {
                        var spike=GlowPrimitive(PrimitiveType.Cube,"Trap spike",Vector3.zero,new Vector3(.2f,TrapCourse.SpikeHeight,.2f),red);
                        spike.transform.SetParent(spikes,false);spike.transform.localPosition=new Vector3((k%2-.5f)*1.05f,TrapCourse.SpikeHeight*.5f,(k/2-.5f)*1.05f);spike.transform.localRotation=Quaternion.Euler(0,45,0);
                    }
                    view.AddPlate(plate.GetComponent<Renderer>(),spikes,row,column);
                }
            }
            // A low, broken curb marks the arena on the floor; it blocks nothing.
            for(int i=0;i<28;i++)
            {
                if(i%4==3) continue;
                float a=i*Mathf.PI*2/28;
                Vector3 q=SurfacePoint(course.Center+new Vector3(Mathf.Cos(a),0,Mathf.Sin(a))*(course.FenceOuter+.9f));
                Block("Trap arena curb",q+Vector3.up*.12f,new Vector3(1.5f,.24f,.45f),stone,Quaternion.LookRotation(new Vector3(-Mathf.Sin(a),0,Mathf.Cos(a))),false);
            }
            // The dais with the chest; the two fence arms turn around it.
            Block("Trap dais",course.Center+Vector3.up*.18f,new Vector3(3.6f,.36f,3.6f),stone,Quaternion.Euler(0,45,0),false);
            var fences=new Transform[2];
            for(int f=0;f<2;f++)
            {
                var arm=new GameObject("Trap laser fence "+f).transform;arm.SetParent(generated,false);arm.localPosition=course.Center;
                float length=course.FenceOuter-TrapCourse.FenceInner;
                Color beam=f==0 ? new Color(1,.55f,.2f) : new Color(1,.3f,.55f);
                for(int bar=0;bar<4;bar++)
                {
                    var line=GlowPrimitive(PrimitiveType.Cube,"Trap laser",Vector3.zero,new Vector3(.07f,.07f,length),beam);
                    line.transform.SetParent(arm,false);line.transform.localPosition=new Vector3(0,.35f+bar*(TrapCourse.FenceHeight-.5f)/3,TrapCourse.FenceInner+length*.5f);
                }
                var post=GlowPrimitive(PrimitiveType.Cube,"Trap fence emitter",Vector3.zero,new Vector3(.22f,TrapCourse.FenceHeight,.22f),beam);
                post.transform.SetParent(arm,false);post.transform.localPosition=new Vector3(0,TrapCourse.FenceHeight*.5f,course.FenceOuter);
                fences[f]=arm;
            }
            course.Chest=course.Center+Vector3.up*.36f;
            Vector3 toRoom=center-course.Center;toRoom.y=0;
            Quaternion chestFacing=Quaternion.LookRotation(toRoom.sqrMagnitude>.01f ? toRoom.normalized : -back);
            Block("Trap chest",course.Chest+Vector3.up*.45f,new Vector3(1.5f,.9f,1),new Color(.45f,.3f,.16f),chestFacing);
            var lid=new GameObject("Trap chest hinge").transform;lid.SetParent(generated,false);
            lid.localPosition=course.Chest+chestFacing*new Vector3(0,.9f,-.5f);lid.localRotation=chestFacing;
            var lidBlock=Block("Trap chest lid",Vector3.zero,new Vector3(1.55f,.3f,1.05f),new Color(.55f,.38f,.18f),default,false);
            lidBlock.transform.SetParent(lid,false);lidBlock.transform.localPosition=new Vector3(0,.15f,.5f);lidBlock.transform.localRotation=Quaternion.identity;
            var glow=GlowPrimitive(PrimitiveType.Sphere,"Trap chest glow",course.Chest+Vector3.up*1.3f,Vector3.one*.4f,new Color(1,.85f,.45f));
            AccentLight(course.Chest+Vector3.up*2.4f,new Color(1,.8f,.45f),11,1);
            AccentLight(course.Center+Vector3.up*4,red,16,.6f);
            view.Initialize(course,fences,lid,glow,chestFacing);
            Traps=course;
        }
    }

    sealed class ActivitySpin : MonoBehaviour
    {
        public float Speed=20,Bob;
        public bool LocalAxis;
        Vector3 origin;
        void Start() { origin=transform.localPosition; }
        void Update()
        {
            if(AstralSession.Instance && AstralSession.Instance.ReducedEffects) return;
            transform.Rotate(0,Speed*Time.deltaTime,0,LocalAxis ? Space.Self : Space.World);
            if(Bob>0) transform.localPosition=origin+Vector3.up*Mathf.Sin(Time.time*1.6f)*Bob;
        }
    }

    sealed class TrapCourseView : MonoBehaviour
    {
        readonly List<(Renderer plate,Transform spikes,int row,int column)> plates=new List<(Renderer,Transform,int,int)>();
        TrapCourse course;Transform[] fences;Transform lid;GameObject glow;Quaternion chestFacing;
        MaterialPropertyBlock block;
        static readonly int ColorId=Shader.PropertyToID("_Color"),EmissionId=Shader.PropertyToID("_EmissionColor");
        public void AddPlate(Renderer plate,Transform spikes,int row,int column) => plates.Add((plate,spikes,row,column));
        public void Initialize(TrapCourse source,Transform[] fenceViews,Transform lidView,GameObject glowView,Quaternion facing) { course=source;fences=fenceViews;lid=lidView;glow=glowView;chestFacing=facing; }
        // The shared trap timeline: server time on every peer.
        public static double Clock
        {
            get
            {
                var network=Unity.Netcode.NetworkManager.Singleton;
                return network && network.IsListening ? network.ServerTime.Time : Time.timeAsDouble;
            }
        }
        void Update()
        {
            if(course==null) return;
            if(block==null) block=new MaterialPropertyBlock();
            var run=RunDirector.Instance;bool armed=!(run && run.IsSpawned && run.TrapChestOpened.Value);
            double now=Clock;
            foreach(var p in plates)
            {
                if(!p.plate) continue;
                float rise=armed ? TrapCourse.PlateRise(p.row,p.column,now) : 0;
                p.spikes.gameObject.SetActive(rise>0);
                if(rise>0) p.spikes.localScale=new Vector3(1,Mathf.Max(.05f,rise),1);
                Color c=rise>0 ? new Color(.55f,.1f,.08f) : rise<0 ? new Color(.45f,.24f,.08f) : new Color(.18f,.14f,.16f);
                block.SetColor(ColorId,c);block.SetColor(EmissionId,rise!=0 ? c*.9f : Color.black);p.plate.SetPropertyBlock(block);
            }
            if(fences!=null)
                for(int f=0;f<fences.Length;f++)
                {
                    if(!fences[f]) continue;
                    fences[f].gameObject.SetActive(armed);
                    if(armed) fences[f].rotation=Quaternion.LookRotation(TrapCourse.FenceDirection(f,now));
                }
            if(lid) lid.localRotation=Quaternion.Slerp(lid.localRotation,chestFacing*Quaternion.Euler(armed ? 0 : -105,0,0),1-Mathf.Exp(-6*Time.deltaTime));
            if(glow) glow.SetActive(armed);
        }
    }
}
