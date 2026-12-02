using System.Collections.Generic;
using Astral.Core;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Rendering;

namespace Astral
{
    internal enum PlanetCueShape : byte
    {
        Glint, Ember, Mist, Fan, Rift, Arc, Orbit, Veil, Rebirth, Vortex, Magma,
        Trail, Shard, Tether, Frost, Shear, Downburst, Collapse, Edge, Motes, Ascension, Spatial
    }

    internal struct PlanetCuePacket : INetworkSerializeByMemcpy
    {
        public Vector3 Point,End;
        public ulong FromEnemy,ToEnemy;
        public float Radius,Duration;
        public int Token,Item,Floor;
        public short CatalogIndex;
        public PlanetKind Kind;
        public PlanetCueShape Shape;
        public byte Flags;
        public bool Follow => (Flags&1)!=0;
        public bool Linger => (Flags&2)!=0;
    }

    // One room-space renderer. Gameplay never instantiates particles, physics objects or
    // lights for hits. Ground, ribbon and spark layers share two instanced draw batches.
    internal sealed class PlanetBattleVfx : MonoBehaviour
    {
        const int Capacity=96, BatchSize=480;
        const CameraEvent RenderStage=CameraEvent.BeforeForwardAlpha;
        static readonly int TimelineId=Shader.PropertyToID("_PlanetTimeline");
        static readonly int TintId=Shader.PropertyToID("_PlanetTint");
        static readonly int SoftDepthId=Shader.PropertyToID("_AstralSoftDepth");
        static PlanetBattleVfx instance;

        struct Cue
        {
            public AstralPlayer Owner;
            public PlanetCuePacket Packet;
            public Vector3 Point,End,OwnerOffset;
            public Color Tint;
            public float Start,Cancel;
        }

        sealed class Batch
        {
            public readonly Matrix4x4[] Transforms=new Matrix4x4[BatchSize];
            public readonly Vector4[] Settings=new Vector4[BatchSize];
            public readonly Vector4[] Colors=new Vector4[BatchSize];
            public readonly MaterialPropertyBlock Properties=new MaterialPropertyBlock();
            public int Count;

            public void Push(Vector3 position,Quaternion rotation,Vector3 size,Color tint,Vector4 parameters)
            {
                if(Count>=BatchSize || tint.a<=.003f) return;
                Transforms[Count]=Matrix4x4.TRS(position,rotation,size);
                Settings[Count]=parameters;
                Colors[Count]=(Vector4)tint;
                Count++;
            }

            public void Draw(Mesh mesh,Material material,CommandBuffer commands)
            {
                if(Count==0) return;
                if(SystemInfo.supportsInstancing)
                {
                    Properties.SetVectorArray(TimelineId,Settings);
                    Properties.SetVectorArray(TintId,Colors);
                    commands.DrawMeshInstanced(mesh,0,material,0,Transforms,Count,Properties);
                }
                else
                {
                    // This path is only for devices without hardware instancing.
                    for(int i=0;i<Mathf.Min(Count,80);i++)
                    {
                        Properties.SetVector(TimelineId,Settings[i]);Properties.SetVector(TintId,Colors[i]);
                        commands.DrawMesh(mesh,Transforms[i],material,0,0,Properties);
                    }
                }
                Count=0;
            }
        }

        readonly Cue[] cues=new Cue[Capacity];
        Batch sheets,shards;
        int count;
        Mesh quad,crystal;
        Material material;
        Camera viewCamera;
        CommandBuffer commands;
        static readonly Quaternion Ground=Quaternion.Euler(90,0,0);

        void Awake()
        {
            sheets=new Batch();
            shards=new Batch();
            commands=new CommandBuffer{name="Planet battle effects"};
        }

        internal static void Emit(AstralPlayer owner,PlanetCuePacket packet)
        {
            if(!owner || !Application.isPlaying || RunDirector.Instance && packet.Floor!=RunDirector.Instance.Floor.Value.Revision) return;
            if(!instance)
            {
                var asset=Resources.Load<Material>("PlanetBattleMaterial");
                if(!asset || !asset.shader.isSupported) return;
                var root=new GameObject("Planet battle effects"){hideFlags=HideFlags.DontSave,layer=2};
                instance=root.AddComponent<PlanetBattleVfx>();
                instance.material=asset;
                instance.quad=MakeQuad();
                instance.crystal=MakeCrystal();
            }
            instance.Add(owner,packet);
        }

        void Add(AstralPlayer owner,PlanetCuePacket packet)
        {
            if(PlanetVfxStyle.Reduced && count>=36 && (byte)packet.Shape<=2) return;
            int slot=count;
            if(count>=Capacity)
            {
                float lowest=float.PositiveInfinity;slot=-1;
                for(int i=0;i<count;i++)
                {
                    float rank=Importance(cues[i].Packet.Shape)-(Time.time-cues[i].Start)/Mathf.Max(.08f,cues[i].Packet.Duration);
                    if(rank>=lowest) continue;
                    lowest=rank;slot=i;
                }
                if(slot<0 || Importance(packet.Shape)<lowest) return;
            }
            else count++;
            var assets=AstralSession.Instance ? AstralSession.Instance.Catalog.Stars : null;
            Color tint=assets!=null && packet.CatalogIndex>=0 && packet.CatalogIndex<assets.Length && assets[packet.CatalogIndex]
                ? assets[packet.CatalogIndex].Tint : new Color(.65f,.82f,1);
            tint.a=PlanetVfxStyle.Opacity(owner);
            cues[slot]=new Cue{Owner=owner,Packet=packet,Point=packet.Point,End=packet.End,Start=Time.time,Cancel=-1,
                Tint=tint,OwnerOffset=packet.Point-owner.transform.position};
        }

        static int Importance(PlanetCueShape shape) => shape switch
        {
            PlanetCueShape.Edge or PlanetCueShape.Magma or PlanetCueShape.Vortex or PlanetCueShape.Trail => 4,
            PlanetCueShape.Rebirth or PlanetCueShape.Ascension or PlanetCueShape.Veil or PlanetCueShape.Tether or PlanetCueShape.Shard => 3,
            PlanetCueShape.Arc or PlanetCueShape.Downburst or PlanetCueShape.Collapse => 2,
            _ => 1
        };

        internal static void Stop(AstralPlayer owner,int token)
        {
            if(!instance || token==0) return;
            for(int i=0;i<instance.count;i++)
                if(instance.cues[i].Owner==owner && instance.cues[i].Packet.Token==token) instance.cues[i].Cancel=Time.time;
        }

        internal static void ClearOwner(AstralPlayer owner)
        {
            if(!instance) return;
            for(int i=0;i<instance.count;i++)
                if(instance.cues[i].Owner==owner) instance.cues[i].Cancel=Time.time;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal static bool HasCue(AstralPlayer owner,PlanetKind kind)
        {
            if(!instance) return false;
            for(int i=0;i<instance.count;i++)
                if(instance.cues[i].Owner==owner && instance.cues[i].Packet.Kind==kind) return true;
            return false;
        }

        internal static void SetVisibleForReview(Camera camera,bool visible)
        {
            if(!instance || instance.viewCamera!=camera) return;
            if(visible) camera.AddCommandBuffer(RenderStage,instance.commands);
            else camera.RemoveCommandBuffer(RenderStage,instance.commands);
        }
#endif

        void LateUpdate()
        {
            commands.Clear();
            if(!viewCamera || !viewCamera.isActiveAndEnabled)
            {
                if(viewCamera) viewCamera.RemoveCommandBuffer(RenderStage,commands);
                viewCamera=Camera.main;
                if(viewCamera) viewCamera.AddCommandBuffer(RenderStage,commands);
            }
            float now=Time.time;
            // Soft contact with the terrain needs the camera depth texture (BiomeAtmosphere enables it).
            Shader.SetGlobalFloat(SoftDepthId,viewCamera && (viewCamera.depthTextureMode&DepthTextureMode.Depth)!=0 ? 1 : 0);
            int floor=RunDirector.Instance ? RunDirector.Instance.Floor.Value.Revision : -1;
            bool reduced=PlanetVfxStyle.Reduced;
            for(int i=count-1;i>=0;i--)
            {
                ref var cue=ref cues[i];
                var p=cue.Packet;
                float age=now-cue.Start,fade=cue.Cancel<0 ? 1 : 1-Mathf.Clamp01((now-cue.Cancel)/.12f);
                if(!cue.Owner || !cue.Owner.IsSpawned || p.Floor!=floor || age>=p.Duration || fade<=0 ||
                    !p.Linger && (cue.Owner.Health.Value<=0 || age>.28f && !cue.Owner.HasPlanetVisualSource(p.Item)))
                {
                    cue=cues[--count];cues[count]=default;
                    continue;
                }
                if(!viewCamera) continue;
                Vector3 point=p.Follow ? cue.Owner.transform.position+cue.OwnerOffset : cue.Point;
                Vector3 end=cue.End;
                if(p.FromEnemy!=0 && LocateEnemy(cue.Owner,p.FromEnemy,out var first)) cue.Point=point=first;
                if(p.ToEnemy!=0 && LocateEnemy(cue.Owner,p.ToEnemy,out var second)) cue.End=end=second;
                bool linear=p.Shape==PlanetCueShape.Trail || p.Shape==PlanetCueShape.Tether || p.Shape==PlanetCueShape.Arc ||
                    p.Shape==PlanetCueShape.Shard || p.Shape==PlanetCueShape.Rift || p.Shape==PlanetCueShape.Shear;
                Vector3 center=linear ? (point+end)*.5f : point;
                float distance=(viewCamera.transform.position-center).sqrMagnitude;
                if(distance>92*92) continue;
                int lod=reduced || distance>44*44 ? 0 : distance>21*21 ? 1 : 2;
                DrawCue(cue,point,end,age,age/Mathf.Max(.02f,p.Duration),fade,lod,reduced);
            }
            if(!viewCamera || !material) return;
            sheets.Draw(quad,material,commands);
            shards.Draw(crystal,material,commands);
        }

        static bool LocateEnemy(AstralPlayer source,ulong id,out Vector3 point)
        {
            point=default;
            if(!source.NetworkManager || !source.NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(id,out var obj) ||
                !obj.TryGetComponent<AstralEnemy>(out var enemy) || enemy.Health.Value<=0) return false;
            point=enemy.ClosestDamageCenter(source.transform.position);
            return true;
        }

        void DrawCue(Cue cue,Vector3 point,Vector3 end,float age,float progress,float cancel,int lod,bool reduced)
        {
            float radius=cue.Packet.Radius;
            float attack=Mathf.Clamp01(age*23),decay=Mathf.Clamp01((1-progress)*(cue.Packet.Duration>2 ? 10 : 3.8f));
            Color tint=cue.Tint;tint.a*=attack*decay*cancel;
            float seed=(cue.Packet.Token&255)*.113f+(int)cue.Packet.Kind*.241f;
            float time=reduced ? 0 : age;
            switch(cue.Packet.Shape)
            {
                case PlanetCueShape.Magma:
                case PlanetCueShape.Vortex:
                case PlanetCueShape.Edge:
                    point=GroundPoint(point,.085f);
                    GroundDisc(point,radius,tint,cue.Packet.Shape==PlanetCueShape.Magma ? 3 : cue.Packet.Shape==PlanetCueShape.Vortex ? 4 : 7,time,seed);
                    if(lod>0 && cue.Packet.Shape!=PlanetCueShape.Edge)
                        OrbitFragments(point,radius*.98f,tint,time,seed,lod==2 ? 8 : 4,.24f);
                    break;
                case PlanetCueShape.Trail:
                    GroundRibbon(point,end,radius,tint,10,time,seed);
                    if(lod>0) FlashAlong(point,end,radius*.45f,tint,time,seed,lod*3);
                    break;
                case PlanetCueShape.Mist:
                case PlanetCueShape.Collapse:
                    point=GroundPoint(point,.1f);
                    GroundDisc(point,radius*Mathf.Lerp(.48f,1,Ease(progress*2)),tint,5,time,seed);
                    if(lod>0)
                    {
                        Core(point+Vector3.up*.27f,radius*1.1f,tint,.32f,time,seed);
                        OrbitFragments(point,radius*.75f,tint,time,seed,lod*5,.44f);
                    }
                    break;
                case PlanetCueShape.Veil:
                    Shield(point,radius,tint,time,seed,lod);
                    break;
                case PlanetCueShape.Orbit:
                case PlanetCueShape.Motes:
                    if(lod==0) Core(point,radius,tint,.74f,time,seed);
                    else
                    {
                        GroundDisc(GroundPoint(point,.09f),radius,tint,7,time,seed);
                        OrbitFragments(point,radius,tint,time,seed,lod*4,.44f);
                    }
                    break;
                case PlanetCueShape.Arc:
                case PlanetCueShape.Tether:
                    Bolt(point,end,radius,tint,time,seed,lod,cue.Packet.Shape==PlanetCueShape.Tether);
                    break;
                case PlanetCueShape.Shard:
                    Vector3 head=Vector3.Lerp(point,end,progress);
                    Vector3 trail=Vector3.Lerp(point,end,Mathf.Max(0,progress-.19f/Mathf.Max(.15f,cue.Packet.Duration)));
                    Ribbon(trail,head,radius*.48f,tint,1,time,seed);
                    Crystal(head,Quaternion.LookRotation((end-point).sqrMagnitude>.001f ? end-point : Vector3.forward),radius*.46f,radius*1.6f,tint,time,seed);
                    Core(head,radius*.86f,tint,.8f,time,seed);
                    break;
                case PlanetCueShape.Rift:
                case PlanetCueShape.Shear:
                    Ribbon(point,end,radius,tint,cue.Packet.Shape==PlanetCueShape.Rift ? 9 : 1,time,seed);
                    if(lod>0) FlashAlong(point,end,radius*.7f,tint,time,seed,lod*3);
                    break;
                case PlanetCueShape.Fan:
                case PlanetCueShape.Frost:
                    Fan(point,end,radius,tint,time,progress,seed,lod,cue.Packet.Shape==PlanetCueShape.Frost);
                    break;
                case PlanetCueShape.Downburst:
                    Ribbon(end,point+Vector3.up*.12f,radius*.35f,tint,11,time,seed);
                    GroundDisc(GroundPoint(point,.08f),radius,tint,5,time,seed);
                    if(lod>0) OrbitFragments(point,radius*.8f,tint,time,seed,lod*4,.55f);
                    break;
                case PlanetCueShape.Rebirth:
                    GroundDisc(GroundPoint(point,.09f),radius*Ease(.35f+progress*2),tint,4,time,seed);
                    Core(point,radius*(1.15f-.4f*progress),tint,.94f,time,seed);
                    if(lod>0)
                    {
                        Ribbon(point-Vector3.up*.5f,point+Vector3.up*radius*1.35f,radius*.34f,tint,11,time,seed);
                        OrbitFragments(point,radius*.82f,tint,time,seed,6*lod,.75f);
                    }
                    break;
                case PlanetCueShape.Ascension:
                    Vector3 feet=GroundPoint(point,.1f);
                    Vector3 summit=feet+Vector3.up*Mathf.Lerp(.7f,3.8f,Ease(progress));
                    GroundDisc(feet,radius,tint,7,time,seed);
                    Ribbon(feet,summit,radius*.14f,tint,11,time,seed);
                    Crystal(summit,Quaternion.Euler(90,progress*230,0),radius*.26f,radius*.4f,tint,time,seed);
                    Core(summit,radius*.55f,tint,.8f,time,seed);
                    if(lod>0) OrbitFragments(feet+Vector3.up*progress,radius*.83f,tint,time,seed,lod*4,.55f);
                    break;
                case PlanetCueShape.Spatial:
                    float reach=radius*Mathf.Lerp(.27f,1,Ease(progress*1.35f));
                    GroundDisc(GroundPoint(point,.1f),reach,tint,7,time,seed);
                    if(lod>0) OrbitFragments(point,reach*.92f,tint,time,seed,lod*4,.3f);
                    break;
                default:
                    Core(point,radius*(.8f+progress*.58f),tint,.86f,time,seed);
                    if(lod>0) OrbitFragments(point,radius*.9f,tint,time,seed,lod*3,.32f);
                    break;
            }
        }

        // Ground sheets lie on the actual slope (not a flat plane cutting into hillsides); the
        // shader also fades them softly where they meet the terrain.
        void GroundDisc(Vector3 point,float radius,Color tint,float mode,float time,float seed)
            => sheets.Push(point,Quaternion.FromToRotation(Vector3.up,GroundNormal(point,radius))*Ground,new Vector3(radius*2,radius*2,1),tint,new Vector4(mode,time,seed,1));

        void GroundRibbon(Vector3 from,Vector3 to,float width,Color tint,float mode,float time,float seed)
        {
            Vector3 axis=Vector3.ProjectOnPlane(to-from,Vector3.up);
            if(axis.sqrMagnitude<.01f) return;
            Vector3 middle=GroundPoint((from+to)*.5f,.09f);
            Vector3 normal=GroundNormal(middle,width);
            Quaternion turn=Quaternion.LookRotation(normal,Vector3.ProjectOnPlane(axis,normal));
            sheets.Push(middle,turn,new Vector3(width*2,axis.magnitude,1),tint,new Vector4(mode,time,seed,1));
        }

        void Ribbon(Vector3 from,Vector3 to,float width,Color tint,float mode,float time,float seed)
        {
            Vector3 axis=to-from;
            if(axis.sqrMagnitude<.0001f) return;
            Vector3 center=(from+to)*.5f;
            Vector3 look=(viewCamera.transform.position-center).normalized;
            Vector3 side=Vector3.Cross(axis,look);
            if(side.sqrMagnitude<.0001f) side=viewCamera.transform.right;
            Vector3 normal=Vector3.Cross(side,axis);
            sheets.Push(center,Quaternion.LookRotation(normal,axis),new Vector3(width,axis.magnitude,1),tint,new Vector4(mode,time,seed,1));
        }

        void Core(Vector3 point,float size,Color tint,float strength,float time,float seed)
        {
            tint.a*=strength;
            sheets.Push(point,viewCamera.transform.rotation,new Vector3(size*2,size*2,1),tint,new Vector4(2,time,seed,1));
        }

        void Shield(Vector3 point,float radius,Color tint,float time,float seed,int lod)
        {
            sheets.Push(point,viewCamera.transform.rotation,new Vector3(radius*2.35f,radius*2.35f,1),tint,new Vector4(6,time,seed,1));
            tint.a*=.44f;
            GroundDisc(GroundPoint(point,.09f),radius*1.1f,tint,7,time,seed);
            if(lod>0) OrbitFragments(point,radius*.95f,tint,time,seed,lod*4,.38f);
        }

        void Bolt(Vector3 point,Vector3 end,float radius,Color tint,float time,float seed,int lod,bool tether)
        {
            Vector3 axis=end-point;
            if(axis.sqrMagnitude<.006f) { Core(point,radius,tint,.8f,time,seed);return; }
            int segments=lod==0 ? 1 : tether ? 3 : 6;
            Vector3 side=Vector3.Cross(Vector3.up,axis.normalized),previous=point;
            for(int i=1;i<=segments;i++)
            {
                float t=i/(float)segments;
                Vector3 next=Vector3.Lerp(point,end,t)+side*(Mathf.Sin(t*Mathf.PI)*Mathf.Sin(i*2.63f+seed+time*19)*radius*.76f);
                Ribbon(previous,next,radius*(tether ? .54f : .91f),tint,tether ? 1 : 9,time,seed+i*.39f);
                previous=next;
            }
            if(lod>0) { Core(point,radius*1.12f,tint,.71f,time,seed);Core(end,radius*1.36f,tint,.88f,time,seed+.2f); }
        }

        void Fan(Vector3 point,Vector3 end,float radius,Color tint,float time,float progress,float seed,int lod,bool frost)
        {
            Vector3 forward=end-point;
            if(forward.sqrMagnitude<.01f) { Core(point,radius,tint,1,time,seed);return; }
            GroundRibbon(point,end,radius,tint,frost ? 12 : 8,time,seed);
            Core(point+Vector3.up*.07f,radius*.57f,tint,.74f,time,seed);
            if(lod==0) return;
            Vector3 side=Vector3.Cross(Vector3.up,forward.normalized);
            int number=lod==2 ? 12 : 6;
            for(int i=0;i<number;i++)
            {
                float u=Hash(seed+i*11.37f),v=Hash(seed+i*4.97f+.2f),spread=(v*2-1)*radius;
                Vector3 direction=forward*(.39f+.61f*u)+side*spread;
                Vector3 position=point+direction*Ease(progress)+Vector3.up*(Mathf.Sin(progress*Mathf.PI)*(.26f+u*.44f));
                Quaternion rotation=Quaternion.LookRotation(direction.normalized,Vector3.up)*Quaternion.Euler(i*19,time*220,i*53);
                Crystal(position,rotation,.06f+u*.095f,.28f+u*.36f,tint,time,seed+i);
            }
        }

        void FlashAlong(Vector3 point,Vector3 end,float radius,Color tint,float time,float seed,int number)
        {
            Vector3 span=end-point;
            for(int i=0;i<number;i++)
            {
                float t=Mathf.Repeat(i/(float)number+time*1.8f,1);
                Core(point+span*t+Vector3.up*Mathf.Sin(t*Mathf.PI)*.11f,radius*(.3f+.6f*Hash(seed+i)),tint,.57f,time,seed+i);
            }
        }

        void OrbitFragments(Vector3 center,float radius,Color tint,float time,float seed,int number,float height)
        {
            for(int i=0;i<number;i++)
            {
                float angle=i*2.399963f+seed+time*(.8f+Hash(seed+i)*.9f);
                Vector3 radial=new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle));
                float drift=.38f+.62f*Hash(seed+i*.75f);
                Vector3 point=center+radial*(radius*drift)+Vector3.up*(height*(.18f+.82f*Hash(seed+i*.5f))+time*.33f);
                Crystal(point,Quaternion.Euler(i*77,time*100+i*36,i*39),.035f+drift*.045f,.09f+drift*.16f,tint,time,seed+i);
                if((i&1)==0) Core(point,.12f*drift,tint,.47f,time,seed+i);
            }
        }

        void Crystal(Vector3 point,Quaternion turn,float width,float height,Color tint,float time,float seed)
            => shards.Push(point,turn,new Vector3(width,width,height),tint,new Vector4(13,time,seed,1));

        // Averaged over the sheet's footprint so a bump under the centre does not tip it.
        static Vector3 GroundNormal(Vector3 p,float radius)
        {
            var world=SectorWorld.Instance;if(!world) return Vector3.up;
            float d=Mathf.Clamp(radius*.5f,.3f,2.5f);
            float hx=world.HeightAt(p+Vector3.right*d)-world.HeightAt(p-Vector3.right*d);
            float hz=world.HeightAt(p+Vector3.forward*d)-world.HeightAt(p-Vector3.forward*d);
            var n=new Vector3(-hx,2*d,-hz).normalized;
            return n.y<.6f ? Vector3.Slerp(Vector3.up,n,.6f) : n;
        }
        static Vector3 GroundPoint(Vector3 p,float offset) =>
            SectorWorld.Instance ? SectorWorld.Instance.SurfacePoint(p,offset) : p+Vector3.up*offset;
        static float Ease(float value) { float t=1-Mathf.Clamp01(value);return 1-t*t*t; }
        static float Hash(float value) => Mathf.Repeat(Mathf.Sin(value*12.9898f)*43758.5453f,1);

        static Mesh MakeQuad()
        {
            var mesh=new Mesh{name="Planet battle sheet",hideFlags=HideFlags.HideAndDontSave};
            mesh.vertices=new[]{new Vector3(-.5f,-.5f),new Vector3(.5f,-.5f),new Vector3(.5f,.5f),new Vector3(-.5f,.5f)};
            mesh.uv=new[]{Vector2.zero,Vector2.right,Vector2.one,Vector2.up};
            mesh.triangles=new[]{0,2,1,0,3,2};mesh.RecalculateNormals();
            mesh.UploadMeshData(true);return mesh;
        }

        static Mesh MakeCrystal()
        {
            var points=new[]{Vector3.right*.5f,Vector3.up*.5f,Vector3.left*.5f,Vector3.down*.5f,Vector3.forward*.7f,Vector3.back*.45f};
            var faces=new[]{4,0,1,4,1,2,4,2,3,4,3,0,5,1,0,5,2,1,5,3,2,5,0,3};
            var vertices=new Vector3[faces.Length];
            var uv=new Vector2[faces.Length];
            var indices=new int[faces.Length];
            for(int i=0;i<faces.Length;i++)
            {
                vertices[i]=points[faces[i]];indices[i]=i;uv[i]=i%3==0 ? new Vector2(.5f,1) : i%3==1 ? Vector2.zero : Vector2.right;
            }
            var mesh=new Mesh{name="Planet battle prism",hideFlags=HideFlags.HideAndDontSave};
            mesh.vertices=vertices;mesh.uv=uv;mesh.triangles=indices;
            mesh.RecalculateNormals();mesh.UploadMeshData(true);return mesh;
        }

        void OnDestroy()
        {
            if(instance==this) instance=null;
            if(viewCamera) viewCamera.RemoveCommandBuffer(RenderStage,commands);
            commands?.Release();
            if(quad) Destroy(quad);
            if(crystal) Destroy(crystal);
        }
    }

    public sealed partial class AstralPlayer
    {
        readonly List<PlanetCuePacket> battleBursts=new List<PlanetCuePacket>(18);
        int battleCueSerial;

        int BattleCue(BattlePlanet state,PlanetCueShape shape,Vector3 point,Vector3 end,float radius,float duration,
            bool linger=false,bool follow=false,ulong fromEnemy=0,ulong toEnemy=0)
        {
            if(state==null || !IsServer || !IsSpawned || !RunDirector.Instance) return 0;
            bool durable=shape==PlanetCueShape.Tether || shape==PlanetCueShape.Shard || shape==PlanetCueShape.Edge ||
                shape==PlanetCueShape.Vortex || shape==PlanetCueShape.Magma || shape==PlanetCueShape.Trail ||
                shape==PlanetCueShape.Veil && duration>=1 || linger;
            var packet=new PlanetCuePacket{Token=durable ? ++battleCueSerial : 0,Item=state.Item.InstanceId,
                CatalogIndex=state.Credit.Item,Kind=state.Kind,Shape=shape,Point=point,End=end,Radius=radius,Duration=duration,
                Floor=RunDirector.Instance.Floor.Value.Revision,FromEnemy=fromEnemy,ToEnemy=toEnemy,Flags=(byte)((follow ? 1 : 0)|(linger ? 2 : 0))};
            if(durable) PlanetMarkerClientRpc(packet);
            else if(battleBursts.Count<18) battleBursts.Add(packet);
            return packet.Token;
        }

        void FlushBattleCues()
        {
            if(battleBursts.Count==0) return;
            PlanetBurstsClientRpc(battleBursts.ToArray());
            battleBursts.Clear();
        }

        void StopBattleCue(int token)
        {
            if(token!=0 && IsServer && IsSpawned) StopPlanetMarkerClientRpc(token);
        }

        [ClientRpc] void PlanetMarkerClientRpc(PlanetCuePacket packet) => PlanetBattleVfx.Emit(this,packet);
        [ClientRpc] void StopPlanetMarkerClientRpc(int token) => PlanetBattleVfx.Stop(this,token);
        [ClientRpc(Delivery=RpcDelivery.Unreliable)] void PlanetBurstsClientRpc(PlanetCuePacket[] packets)
        {
            foreach(var packet in packets) PlanetBattleVfx.Emit(this,packet);
        }
    }
}
