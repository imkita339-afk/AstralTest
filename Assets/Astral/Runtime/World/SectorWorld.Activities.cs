using System.Collections.Generic;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    public enum ActivityStation { None, Merchant, Altar, TrapChest }

    // Deterministic trap gauntlet of a Traps room: a walled lane of spike plates and a sweeping
    // beam leading to a chest. Server damage and client animation read the same timeline.
    public sealed class TrapCourse
    {
        public const float Period=2.4f, ActiveTime=.95f, RowDelay=.42f, PlateHalf=1.05f, BeamLength=3.3f, BeamHeight=.55f, BeamSpeed=100;
        public int Room=-1;
        public Vector3 Axis, Side, Chest, BeamPivot;
        public readonly List<(Vector3 center,int row,int column)> Plates=new List<(Vector3,int,int)>();
        static double Phase(int row,int column,double time)
        {
            // The middle column runs half a cycle out of step: switching lanes is part of the route.
            double t=time-row*RowDelay+(column==1 ? Period*.5 : 0);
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
        public Vector3 BeamDirection(double time) => Quaternion.AngleAxis((float)(time*BeamSpeed%360),Vector3.up)*Axis;
    }

    public sealed partial class SectorWorld
    {
        public TrapCourse Traps { get; private set; }=new TrapCourse();
        public Vector3 MerchantPosition { get; private set; }
        public Vector3 AltarPosition { get; private set; }
        public int MerchantRoom => Layout==null ? -1 : Layout.Merchant;
        public int RoomOfKind(RoomKind kind) => Layout==null ? -1 : Layout.FirstOfKind(kind);
        readonly Dictionary<Color,Material> glowMaterials=new Dictionary<Color,Material>();

        public bool NearStation(ActivityStation station,Vector3 point,float reach)
        {
            if(Layout==null) return false;
            Vector3 target=station==ActivityStation.Merchant ? MerchantPosition : station==ActivityStation.Altar ? AltarPosition : Traps.Chest;
            int room=station==ActivityStation.Merchant ? MerchantRoom : station==ActivityStation.Altar ? RoomOfKind(RoomKind.Altar) : Traps.Room;
            if(room<0) return false;
            Vector3 d=point-target;
            return Mathf.Abs(d.y)<3 && new Vector2(d.x,d.z).magnitude<reach;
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
        GameObject GlowPrimitive(PrimitiveType type,string label,Vector3 position,Vector3 scale,Color color)
        {
            var go=GameObject.CreatePrimitive(type);go.name=label;go.transform.SetParent(generated,false);
            go.transform.localPosition=position;go.transform.localScale=scale;
            Destroy(go.GetComponent<Collider>());go.GetComponent<Renderer>().sharedMaterial=Glow(color);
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
            MerchantPosition=AltarPosition=new Vector3(0,-1000,0);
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
                else if(kind==RoomKind.Elite) BuildEliteMarker(room);
                else if(kind==RoomKind.Traps) BuildTrapCourse(room);
                biome=saved;generated=root;
            }
            Physics.SyncTransforms();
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
            Vector3 center=Position(room),axis=BackDirection(room),side=Vector3.Cross(Vector3.up,axis);
            course.Axis=axis;course.Side=side;
            float start=3.5f,end=siteRadii[room]-4.5f,chest=end-2.2f;
            const float halfLane=3.6f,wallHeight=7;
            Color wall=Color.Lerp(Wall,new Color(.25f,.2f,.28f),.4f),red=new Color(1,.3f,.25f);
            Quaternion along=Quaternion.LookRotation(axis);
            // Segmented walls follow the relief; the entrance stays open towards the room centre.
            for(float r=start;r<end;r+=2.5f)
                foreach(int s in new[]{-1,1})
                {
                    Vector3 q=SurfacePoint(center+axis*(r+1.25f)+side*s*(halfLane+.5f));
                    Block("Trap gallery wall",q+Vector3.up*(wallHeight*.5f-1.5f),new Vector3(1,wallHeight,2.6f),wall,along);
                }
            Vector3 backWall=SurfacePoint(center+axis*(end+.5f));
            Block("Trap gallery end",backWall+Vector3.up*(wallHeight*.5f-1.5f),new Vector3(2*halfLane+2,wallHeight,1),wall,along);
            for(float r=start;r<end;r+=5)
                foreach(int s in new[]{-1,1})
                    GlowPrimitive(PrimitiveType.Cube,"Trap gallery lamp",SurfacePoint(center+axis*r+side*s*halfLane,2.6f),new Vector3(.15f,.5f,.5f),red);
            var view=generated.gameObject.AddComponent<TrapCourseView>();
            int row=0;
            for(float r=start+2;r<chest-1.6f;r+=2.4f,row++)
                for(int column=0;column<3;column++)
                {
                    Vector3 q=SurfacePoint(center+axis*r+side*((column-1)*2.3f));
                    course.Plates.Add((q,row,column));
                    var plate=Block("Trap plate",q+Vector3.up*.04f,new Vector3(2*TrapCourse.PlateHalf,.12f,2*TrapCourse.PlateHalf),new Color(.18f,.14f,.16f),along,false);
                    var spikes=new GameObject("Trap spikes").transform;spikes.SetParent(generated,false);spikes.localPosition=q;spikes.localRotation=along;
                    for(int k=0;k<4;k++)
                    {
                        var spike=GlowPrimitive(PrimitiveType.Cube,"Trap spike",Vector3.zero,new Vector3(.18f,.9f,.18f),red);
                        spike.transform.SetParent(spikes,false);spike.transform.localPosition=new Vector3((k%2-.5f)*1.05f,.45f,(k/2-.5f)*1.05f);spike.transform.localRotation=Quaternion.Euler(0,45,0);
                    }
                    view.AddPlate(plate.GetComponent<Renderer>(),spikes,row,column);
                }
            course.BeamPivot=SurfacePoint(center+axis*((start+2+chest-1.6f)*.5f));
            Block("Trap beam pivot",course.BeamPivot+Vector3.up*.5f,new Vector3(.5f,1,.5f),wall,default,false);
            var beam=GlowPrimitive(PrimitiveType.Cube,"Trap sweeping beam",course.BeamPivot+Vector3.up*TrapCourse.BeamHeight,new Vector3(.16f,.16f,TrapCourse.BeamLength*2),new Color(1,.55f,.2f));
            course.Chest=SurfacePoint(center+axis*chest);
            Quaternion chestFacing=Quaternion.LookRotation(-axis);
            Block("Trap chest",course.Chest+Vector3.up*.45f,new Vector3(1.5f,.9f,1),new Color(.45f,.3f,.16f),chestFacing);
            var lid=new GameObject("Trap chest hinge").transform;lid.SetParent(generated,false);
            lid.localPosition=course.Chest+chestFacing*new Vector3(0,.9f,-.5f);lid.localRotation=chestFacing;
            var lidBlock=Block("Trap chest lid",Vector3.zero,new Vector3(1.55f,.3f,1.05f),new Color(.55f,.38f,.18f),default,false);
            lidBlock.transform.SetParent(lid,false);lidBlock.transform.localPosition=new Vector3(0,.15f,.5f);lidBlock.transform.localRotation=Quaternion.identity;
            var glow=GlowPrimitive(PrimitiveType.Sphere,"Trap chest glow",course.Chest+Vector3.up*1.3f,Vector3.one*.4f,new Color(1,.85f,.45f));
            AccentLight(course.Chest+Vector3.up*2,new Color(1,.8f,.45f),8,.9f);
            view.Initialize(course,beam.transform,lid,glow);
            Traps=course;
        }
    }

    sealed class ActivitySpin : MonoBehaviour
    {
        public float Speed=20,Bob;
        Vector3 origin;
        void Start() { origin=transform.localPosition; }
        void Update()
        {
            if(AstralSession.Instance && AstralSession.Instance.ReducedEffects) return;
            transform.Rotate(0,Speed*Time.deltaTime,0,Space.World);
            if(Bob>0) transform.localPosition=origin+Vector3.up*Mathf.Sin(Time.time*1.6f)*Bob;
        }
    }

    sealed class TrapCourseView : MonoBehaviour
    {
        readonly List<(Renderer plate,Transform spikes,int row,int column)> plates=new List<(Renderer,Transform,int,int)>();
        TrapCourse course;Transform beam,lid;GameObject glow;
        MaterialPropertyBlock block;
        static readonly int ColorId=Shader.PropertyToID("_Color"),EmissionId=Shader.PropertyToID("_EmissionColor");
        public void AddPlate(Renderer plate,Transform spikes,int row,int column) => plates.Add((plate,spikes,row,column));
        public void Initialize(TrapCourse source,Transform beamView,Transform lidView,GameObject glowView) { course=source;beam=beamView;lid=lidView;glow=glowView; }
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
            if(beam)
            {
                beam.gameObject.SetActive(armed);
                if(armed) beam.rotation=Quaternion.LookRotation(course.BeamDirection(now));
            }
            if(lid) lid.localRotation=Quaternion.Slerp(lid.localRotation,Quaternion.LookRotation(-course.Axis)*Quaternion.Euler(armed ? 0 : -105,0,0),1-Mathf.Exp(-6*Time.deltaTime));
            if(glow) glow.SetActive(armed);
        }
    }
}
