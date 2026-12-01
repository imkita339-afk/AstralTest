using System;
using System.Collections.Generic;
using System.Linq;
using Astral.Core;
using Unity.Netcode;
using UnityEngine;

namespace Astral
{
    public struct DustDrop : INetworkSerializable,IEquatable<DustDrop>
    {
        public int Id,Amount;
        public Vector3 Position;
        public double At;
        public void NetworkSerialize<T>(BufferSerializer<T> s) where T:IReaderWriter
        { s.SerializeValue(ref Id);s.SerializeValue(ref Amount);s.SerializeValue(ref Position);s.SerializeValue(ref At); }
        public bool Equals(DustDrop other) => Id==other.Id && Amount==other.Amount && Position.Equals(other.Position) && At.Equals(other.At);
    }

    // Trial room: timed waves; finishing in time and without a hit earn more.
    public struct TrialState : INetworkSerializable,IEquatable<TrialState>
    {
        public int Room,Wave,Waves;
        public double StartedAt,Deadline,WaveAt,FinishedAt;
        public bool Active,Finished,Flawless,InTime;
        public void NetworkSerialize<T>(BufferSerializer<T> s) where T:IReaderWriter
        {
            s.SerializeValue(ref Room);s.SerializeValue(ref Wave);s.SerializeValue(ref Waves);
            s.SerializeValue(ref StartedAt);s.SerializeValue(ref Deadline);s.SerializeValue(ref WaveAt);s.SerializeValue(ref FinishedAt);
            s.SerializeValue(ref Active);s.SerializeValue(ref Finished);s.SerializeValue(ref Flawless);s.SerializeValue(ref InTime);
        }
        public bool Equals(TrialState o) => Room==o.Room && Wave==o.Wave && Waves==o.Waves && StartedAt.Equals(o.StartedAt) && Deadline.Equals(o.Deadline) &&
            WaveAt.Equals(o.WaveAt) && FinishedAt.Equals(o.FinishedAt) && Active==o.Active && Finished==o.Finished && Flawless==o.Flawless && InTime==o.InTime;
    }

    public sealed partial class RunDirector
    {
        public const int TrialWaves=3;
        public const float TrialTimeLimit=75, TrialWavePressure=24, EliteHealthMultiplier=5;
        const float DustReach=4.2f, TrapDamageShare=.14f, TrapCooldown=.8f;
        public NetworkList<DustDrop> DustDrops;
        public readonly NetworkVariable<TrialState> Trial=new NetworkVariable<TrialState>();
        public readonly NetworkVariable<ulong> EliteEnemy=new NetworkVariable<ulong>(ulong.MaxValue);
        public readonly NetworkVariable<bool> EliteDefeated=new NetworkVariable<bool>();
        public readonly NetworkVariable<bool> TrapChestOpened=new NetworkVariable<bool>();
        readonly Dictionary<ulong,(Vector3 position,int room,bool elite)> trackedEnemies=new Dictionary<ulong,(Vector3,int,bool)>();
        readonly HashSet<ulong> aliveEnemies=new HashSet<ulong>();
        readonly List<ulong> fallenEnemies=new List<ulong>();
        readonly Dictionary<ulong,float> trapHitAt=new Dictionary<ulong,float>();
        readonly Dictionary<ulong,float> trialHealth=new Dictionary<ulong,float>();
        int dustSerial,killSerial;
        double ServerNow => NetworkManager ? NetworkManager.ServerTime.Time : Time.timeAsDouble;

        void InitializeRooms() { DustDrops=new NetworkList<DustDrop>(); }

        void ResetFloorRooms()
        {
            trackedEnemies.Clear();trapHitAt.Clear();trialHealth.Clear();
            if(!IsServer) return;
            DustDrops.Clear();
            Trial.Value=new TrialState{Room=-1};
            EliteEnemy.Value=ulong.MaxValue;EliteDefeated.Value=false;TrapChestOpened.Value=false;
        }
        void ForgetTrackedEnemies() => trackedEnemies.Clear();

        void EnterRoom(int site,AstralPlayer entrant,AstralPlayer[] players)
        {
            var kind=SectorWorld.Instance.Layout.Rooms[site].Kind;
            if(kind==RoomKind.Treasure)
            {
                ClearedRooms.Value|=1<<site;
                foreach(var p in players) p.Recover(.15f);
            }
            else if(kind==RoomKind.Merchant || kind==RoomKind.Altar || kind==RoomKind.Traps) ClearedRooms.Value|=1<<site;
            else if(kind==RoomKind.Trial) StartTrial(site,entrant,players);
            else if(kind==RoomKind.Elite) StartElite(site,entrant,players);
            else StartCombat(entrant,players);
        }

        // The room's own biomes weigh double; single-biome rooms now and then admit a stray.
        EnemyAsset MixedEnemy(int room,int slot,int count)
        {
            var catalog=AstralSession.Instance.Catalog;var world=SectorWorld.Instance;
            var biomes=world.RoomBiomes(room).Distinct().ToList();
            int seed=Floor.Value.EncounterSeed;
            var sequence=new List<BiomeId>{biomes[0],biomes[0]};sequence.AddRange(biomes.Skip(1));
            if(biomes.Count==1 && count>=4)
            {
                var others=catalog.Biomes.Where(b=>b && b.Id!=biomes[0] && b.Enemies!=null && b.Enemies.Length>0).Select(b=>b.Id).Distinct().ToList();
                if(others.Count>0 && (uint)TowerRoute.Seed(seed,room,0,18)%2u==0)
                    sequence.Add(others[(int)((uint)TowerRoute.Seed(seed,room,0,19)%(uint)others.Count)]);
                else sequence.Add(biomes[0]);
                sequence.Add(biomes[0]);
            }
            int offset=(int)((uint)TowerRoute.Seed(seed,room,0,20)%(uint)sequence.Count);
            bool boss=room==world.Layout.End;
            var biome=boss && slot==0 ? biomes[0] : sequence[(slot+offset)%sequence.Count];
            var pool=catalog.Biome(biome).Enemies;
            if(pool==null || pool.Length==0) pool=catalog.Biome(biomes[0]).Enemies;
            int choice=(TowerRoute.EncounterChoice(seed,room,0,pool.Length)+slot)%pool.Length;
            return pool[choice];
        }

        Vector3 LockRoom(int site,AstralPlayer entrant,AstralPlayer[] players)
        {
            var world=SectorWorld.Instance;
            Vector3 center=world.Position(site);
            Vector3 entry=entrant.transform.position-center;entry.y=0;
            if(entry.sqrMagnitude<1) entry=Vector3.back;
            ActiveEncounters.Value|=1<<site;
            if(!world.InsideSeals(site,entrant.transform.position)) entrant.TeleportOwnerClientRpc(world.InnerPoint(site,entrant.transform.position));
            foreach(var companion in players.Where(p=>p!=entrant && !world.InsideSeals(site,p.transform.position)))
            {
                Vector3 offset=Vector3.Cross(Vector3.up,entry.normalized)*((companion.OwnerClientId%3)-1)*1.8f;
                companion.TeleportOwnerClientRpc(world.FindOpenPoint(site,center+entry.normalized*6+offset,.55f)+Vector3.up*.2f);
            }
            world.SyncCombatSeals();Physics.SyncTransforms();
            return entry.normalized;
        }

        List<AstralEnemy> SpawnPack(int site,int count,Vector3 entry,int wave=0)
        {
            var catalog=AstralSession.Instance.Catalog;var world=SectorWorld.Instance;
            Vector3 center=world.Position(site);var spawned=new List<AstralEnemy>();
            float baseAngle=Mathf.Atan2(-entry.z,-entry.x)+wave*1.9f;
            for(int i=0;i<count;i++)
            {
                float angle=baseAngle+(i-(count-1)*.5f)*.65f;
                Vector3 p=center+new Vector3(Mathf.Cos(angle)*10,1,Mathf.Sin(angle)*10);
                var spec=MixedEnemy(site,i+wave*7,count);
                var go=Instantiate(AstralSession.Instance.EnemyPrefab,p,Quaternion.identity);
                var enemy=go.GetComponent<AstralEnemy>();
                enemy.RoleIndex=Array.IndexOf(catalog.Enemies,spec);
                go.transform.position=world.FindOpenPoint(site,p,spec.BodySize*.5f+.15f);
                enemy.IsBoss=false;enemy.HomeZoneIndex=site;
                go.GetComponent<NetworkObject>().Spawn();
                spawned.Add(enemy);
            }
            Remaining.Value+=count;Phase.Value=RunPhase.Combat;
            return spawned;
        }

        int TrialWaveSize(int players) => Mathf.Clamp(AstralSession.Instance.Catalog.BaseEnemies-2+Sector.Value/2+players-1,3,7);

        void StartTrial(int site,AstralPlayer entrant,AstralPlayer[] players)
        {
            Vector3 entry=LockRoom(site,entrant,players);
            double now=ServerNow;
            Trial.Value=new TrialState{Room=site,Wave=1,Waves=TrialWaves,StartedAt=now,Deadline=now+TrialTimeLimit,WaveAt=now,Active=true,Flawless=true};
            trialHealth.Clear();
            foreach(var p in players) trialHealth[p.NetworkObjectId]=p.Health.Value;
            SpawnPack(site,TrialWaveSize(players.Length),entry);
        }

        void NextTrialWave(AstralPlayer[] players)
        {
            var trial=Trial.Value;
            if(!trial.Active || trial.Wave>=trial.Waves) return;
            trial.Wave++;trial.WaveAt=ServerNow;Trial.Value=trial;
            SpawnPack(trial.Room,TrialWaveSize(players.Length),Vector3.forward,trial.Wave);
        }

        // Keeps the trial room sealed while waves remain.
        bool HoldEncounter(int site,AstralPlayer[] players)
        {
            var trial=Trial.Value;
            if(!trial.Active || trial.Room!=site || trial.Wave>=trial.Waves) return false;
            NextTrialWave(players);
            return true;
        }

        void OnRoomCleared(int site,AstralPlayer[] players)
        {
            var trial=Trial.Value;
            if(!trial.Active || trial.Room!=site) return;
            double now=ServerNow;
            trial.Active=false;trial.Finished=true;trial.FinishedAt=now;trial.InTime=now<=trial.Deadline;Trial.Value=trial;
            foreach(var p in players)
            {
                if(p.Health.Value<=0) continue;
                int dust=DustEconomy.TrialDust+(trial.Flawless ? DustEconomy.TrialFlawlessDust : 0);
                p.AddDust(dust);
                if(trial.InTime) p.GrantRewardStar(trial.Flawless ? 3 : 2,site*31+1);
                if(trial.Flawless) p.Recover(.3f);
            }
        }

        void StartElite(int site,AstralPlayer entrant,AstralPlayer[] players)
        {
            Vector3 entry=LockRoom(site,entrant,players);
            var elite=SpawnPack(site,1,entry).FirstOrDefault();
            if(!elite) return;
            // One hardened foe: far more health, marked for every peer.
            elite.Health.Value*=EliteHealthMultiplier;elite.HealthCap.Value=elite.Health.Value;
            EliteEnemy.Value=elite.NetworkObjectId;EliteDefeated.Value=false;
            trackedEnemies[elite.NetworkObjectId]=(elite.transform.position,site,true);
        }

        void TickRooms(AstralPlayer[] players)
        {
            if(!IsServer) return;
            TrackKills(players);
            CollectDust(players);
            TickTrial(players);
            TickTraps(players);
            foreach(var p in players) p.TickBlessing(Time.deltaTime);
        }

        void TrackKills(AstralPlayer[] players)
        {
            aliveEnemies.Clear();
            foreach(var e in AstralEnemy.Snapshot)
            {
                if(!e || !e.IsSpawned || e.Health.Value<=0 || e.TrainingTarget.Value) continue;
                aliveEnemies.Add(e.NetworkObjectId);
                bool elite=e.NetworkObjectId==EliteEnemy.Value;
                trackedEnemies[e.NetworkObjectId]=(e.transform.position,e.HomeZone.Value,elite);
            }
            fallenEnemies.Clear();
            foreach(var tracked in trackedEnemies) if(!aliveEnemies.Contains(tracked.Key)) fallenEnemies.Add(tracked.Key);
            foreach(ulong id in fallenEnemies)
            {
                var fallen=trackedEnemies[id];trackedEnemies.Remove(id);
                if(fallen.elite)
                {
                    EliteEnemy.Value=ulong.MaxValue;EliteDefeated.Value=true;
                    SpawnDust(fallen.position,DustEconomy.EliteDust,6);
                    foreach(var p in players) if(p.Health.Value>0) p.GrantRewardStar(2,fallen.room*31+2);
                }
                else SpawnDust(fallen.position,DustEconomy.EnemyDust(Floor.Value.EncounterSeed,killSerial++,Floor.Value.GlobalFloor),1);
            }
        }

        void SpawnDust(Vector3 point,int amount,int pieces)
        {
            var world=SectorWorld.Instance;
            pieces=Mathf.Clamp(pieces,1,Mathf.Max(1,amount));
            int left=amount;double now=ServerNow;
            for(int i=0;i<pieces;i++)
            {
                int share=i==pieces-1 ? left : amount/pieces;left-=share;
                float angle=(dustSerial*2.399963f)%(Mathf.PI*2),radius=pieces==1 ? .3f : .6f+.25f*(i%3);
                Vector3 p=point+new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle))*radius;
                p=world ? world.SurfacePoint(p,.55f) : p;
                DustDrops.Add(new DustDrop{Id=++dustSerial,Amount=share,Position=p,At=now});
            }
        }

        void CollectDust(AstralPlayer[] players)
        {
            double now=ServerNow;
            for(int i=DustDrops.Count-1;i>=0;i--)
            {
                var drop=DustDrops[i];
                if(now-drop.At<.45) continue;
                AstralPlayer best=null;float bestDistance=DustReach*DustReach;
                foreach(var p in players)
                {
                    if(p.Health.Value<=0) continue;
                    Vector3 d=p.transform.position+Vector3.up*.6f-drop.Position;
                    if(Mathf.Abs(d.y)>3) continue;d.y=0;
                    if(d.sqrMagnitude<bestDistance) { bestDistance=d.sqrMagnitude;best=p; }
                }
                if(!best) continue;
                best.AddDust(drop.Amount);DustDrops.RemoveAt(i);
            }
        }

        void TickTrial(AstralPlayer[] players)
        {
            var trial=Trial.Value;
            if(!trial.Active) return;
            bool changed=false;
            foreach(var p in players)
            {
                float before=trialHealth.TryGetValue(p.NetworkObjectId,out float h) ? h : p.Health.Value;
                if(p.Health.Value<before-.01f && trial.Flawless) { trial.Flawless=false;changed=true; }
                trialHealth[p.NetworkObjectId]=p.Health.Value;
            }
            if(changed) Trial.Value=trial;
            // Waves do not wait forever: lingering enemies get company.
            if(trial.Wave<trial.Waves && ServerNow-trial.WaveAt>TrialWavePressure) NextTrialWave(players);
        }

        void TickTraps(AstralPlayer[] players)
        {
            var world=SectorWorld.Instance;var course=world.Traps;
            if(course==null || course.Room<0 || TrapChestOpened.Value || !IsVisited(course.Room)) return;
            double now=TrapCourseView.Clock;
            Vector3 beam=course.BeamDirection(now);
            foreach(var p in players)
            {
                if(p.Health.Value<=0 || world.RoomAt(p.transform.position)!=course.Room) continue;
                if(trapHitAt.TryGetValue(p.NetworkObjectId,out float last) && Time.time-last<TrapCooldown) continue;
                Vector3 feet=p.transform.position;bool hit=false;
                foreach(var plate in course.Plates)
                {
                    Vector3 d=feet-plate.center;
                    if(d.y>.9f || d.y<-1.5f) continue;
                    if(Mathf.Abs(Vector3.Dot(d,course.Axis))>TrapCourse.PlateHalf+.2f || Mathf.Abs(Vector3.Dot(d,course.Side))>TrapCourse.PlateHalf+.2f) continue;
                    if(TrapCourse.PlateActive(plate.row,plate.column,now)) { hit=true;break; }
                }
                if(!hit)
                {
                    Vector3 d=feet-course.BeamPivot;float height=d.y;d.y=0;
                    float along=Mathf.Clamp(Vector3.Dot(d,beam),-TrapCourse.BeamLength,TrapCourse.BeamLength);
                    hit=(d-beam*along).magnitude<.6f && height<TrapCourse.BeamHeight+.7f && height>-1.5f;
                }
                if(!hit) continue;
                trapHitAt[p.NetworkObjectId]=Time.time;
                p.ReceiveDamage(p.MaxHealth*TrapDamageShare,feet+Vector3.up*.4f);
            }
        }

        // Chest of the trap gallery: one opening rewards the whole party.
        internal bool OpenTrapChest(AstralPlayer opener)
        {
            var world=SectorWorld.Instance;
            if(!IsServer || TrapChestOpened.Value || !opener || opener.Health.Value<=0 || world.Traps.Room<0 ||
                !world.NearStation(ActivityStation.TrapChest,opener.transform.position,2.8f)) return false;
            TrapChestOpened.Value=true;
            foreach(var p in Players)
            {
                if(p.Health.Value<=0) continue;
                p.AddDust(DustEconomy.TrapChestDust);
                p.GrantRewardStar(2,world.Traps.Room*31+3);
            }
            return true;
        }

        // ---- Presentation (every peer) ----
        readonly Dictionary<int,Transform> dustViews=new Dictionary<int,Transform>();
        readonly HashSet<int> liveDust=new HashSet<int>();
        readonly List<int> staleDust=new List<int>();
        static Material dustMaterial,auraMaterial;
        Transform eliteAura;

        void UpdateRoomVisuals()
        {
            if(!IsSpawned || DustDrops==null) return;
            var world=SectorWorld.Instance;
            liveDust.Clear();
            var local=AstralPlayer.Local;
            foreach(var drop in DustDrops)
            {
                liveDust.Add(drop.Id);
                if(!dustViews.TryGetValue(drop.Id,out var view) || !view)
                {
                    if(!dustMaterial) dustMaterial=CosmicVisuals.Material(new Color(.72f,.9f,1),true);
                    var go=GameObject.CreatePrimitive(PrimitiveType.Sphere);go.name="Star dust";
                    Destroy(go.GetComponent<Collider>());go.GetComponent<Renderer>().sharedMaterial=dustMaterial;
                    if(world && world.EffectsRoot) go.transform.SetParent(world.EffectsRoot,false);
                    float size=Mathf.Clamp(.16f+drop.Amount*.025f,.18f,.42f);
                    go.transform.localScale=Vector3.one*size;go.transform.position=drop.Position;
                    dustViews[drop.Id]=view=go.transform;
                }
                Vector3 target=drop.Position+Vector3.up*(.12f*Mathf.Sin(Time.time*3+drop.Id));
                // Within reach the mote streams to the local hero before the server books it.
                if(local && local.Health.Value>0)
                {
                    Vector3 hero=local.transform.position+Vector3.up*.9f,d=hero-drop.Position;
                    if(Mathf.Abs(d.y)<3 && new Vector2(d.x,d.z).magnitude<DustReach) target=hero;
                }
                view.position=Vector3.Lerp(view.position,target,1-Mathf.Exp(-9*Time.deltaTime));
                view.Rotate(0,180*Time.deltaTime,0);
            }
            staleDust.Clear();
            foreach(var pair in dustViews) if(!liveDust.Contains(pair.Key)) staleDust.Add(pair.Key);
            foreach(int id in staleDust)
            {
                var view=dustViews[id];
                if(view) { CosmicVisuals.Burst(view.position,new Color(.72f,.9f,1),.35f);Destroy(view.gameObject); }
                dustViews.Remove(id);
            }
            UpdateEliteAura();
        }

        void UpdateEliteAura()
        {
            AstralEnemy elite=null;
            if(EliteEnemy.Value!=ulong.MaxValue)
                foreach(var e in AstralEnemy.Snapshot) if(e && e.IsSpawned && e.NetworkObjectId==EliteEnemy.Value) { elite=e;break; }
            if(!elite) { if(eliteAura) Destroy(eliteAura.gameObject);eliteAura=null;return; }
            if(!eliteAura || eliteAura.parent!=elite.transform)
            {
                if(eliteAura) Destroy(eliteAura.gameObject);
                if(!auraMaterial) auraMaterial=CosmicVisuals.Material(new Color(1,.55f,.18f),true);
                eliteAura=new GameObject("Elite aura").transform;eliteAura.SetParent(elite.transform,false);
                float size=elite.Spec.BodySize;
                for(int i=0;i<2;i++)
                {
                    var ring=CosmicVisuals.Line("Elite ring",eliteAura,new Color(1,.55f,.18f),.09f);
                    Destroy(ring.sharedMaterial);ring.sharedMaterial=auraMaterial;ring.useWorldSpace=false;
                    CosmicVisuals.Ring(ring,Vector3.up*(.08f+i*.05f),size*(.85f+i*.3f)+.4f);
                }
                var crown=GameObject.CreatePrimitive(PrimitiveType.Cube);crown.name="Elite crown";Destroy(crown.GetComponent<Collider>());
                crown.GetComponent<Renderer>().sharedMaterial=auraMaterial;crown.transform.SetParent(eliteAura,false);
                crown.transform.localPosition=Vector3.up*(size*1.6f+elite.Spec.HoverHeight+.6f);crown.transform.localScale=Vector3.one*.32f;crown.transform.localRotation=Quaternion.Euler(45,0,45);
                var light=new GameObject("Elite glow").AddComponent<Light>();light.transform.SetParent(eliteAura,false);light.transform.localPosition=Vector3.up*1.2f;
                light.type=LightType.Point;light.color=new Color(1,.55f,.2f);light.range=6+size*2;light.intensity=1.6f;light.shadows=LightShadows.None;
            }
            eliteAura.localRotation=Quaternion.Euler(0,Time.time*40,0);
        }
    }
}
