using System.Collections.Generic;
using System.Linq;
using Astral.Core;
using Unity.Netcode;
using UnityEngine;

namespace Astral
{
    public enum RunPhase { Arrival, Combat, Sanctuary, Won, Lost, SliceComplete }
    public sealed partial class RunDirector : NetworkBehaviour
    {
        public static RunDirector Instance { get; private set; }
        public readonly NetworkVariable<RunFloorState> Floor=new NetworkVariable<RunFloorState>();
        readonly NetworkVariable<int> readyFloor=new NetworkVariable<int>();
        bool spawnAtBoss;
        internal static bool WaitingForFloor
        {
            get
            {
                var run=Instance;
                if(!run || !run.IsSpawned) return false;
                int revision=run.Floor.Value.Revision;
                var world=SectorWorld.Instance;
                return revision==0 || !world || world.ReadyRevision!=revision || run.readyFloor.Value!=revision;
            }
        }
        public readonly NetworkVariable<int> Seed=new NetworkVariable<int>();
        public readonly NetworkVariable<int> Sector=new NetworkVariable<int>(1);
        public readonly NetworkVariable<int> Remaining=new NetworkVariable<int>();
        public readonly NetworkVariable<bool> BossDropReady=new NetworkVariable<bool>();
        public readonly NetworkVariable<Vector3> BossDropPosition=new NetworkVariable<Vector3>();
        GameObject bossDropVisual;
        public readonly NetworkVariable<RunPhase> Phase=new NetworkVariable<RunPhase>(RunPhase.Arrival);
        public readonly NetworkVariable<int> ActiveRoom=new NetworkVariable<int>();
        public readonly NetworkVariable<int> VisitedRooms=new NetworkVariable<int>(1);
        public readonly NetworkVariable<int> ClearedRooms=new NetworkVariable<int>(1);
        public bool FloorCleared => SectorWorld.Instance && SectorWorld.Instance.Layout!=null && IsCleared(SectorWorld.Instance.Layout.End);
        public bool RewardsPending => Players.Any(p=>p.PendingReward.Value>0 || BossDropReady.Value && !p.BossRewardClaimed.Value);
        public bool IsCleared(int room) => room>=0 && (ClearedRooms.Value&(1<<room))!=0;
        public bool IsVisited(int room) => room>=0 && (VisitedRooms.Value&(1<<room))!=0;
        public readonly NetworkVariable<int> ActiveEncounters=new NetworkVariable<int>();
        public readonly NetworkVariable<bool> AdminTraining=new NetworkVariable<bool>();
        public readonly AttackCoordinator Attacks=new AttackCoordinator();
        readonly HashSet<ulong> awaitingFloorStart=new HashSet<ulong>();
        float timer;
        bool victoryRecorded;
        // Read dozens of times per frame (AI, culling, HUD): scan the scene at most once per frame.
        // Every rebuild is a fresh array, so callers that keep or iterate it are never disturbed.
        static AstralPlayer[] players=System.Array.Empty<AstralPlayer>();
        static int playersFrame=-1;
        public static AstralPlayer[] Players
        {
            get
            {
                if(playersFrame!=Time.frameCount || System.Array.Exists(players,p=>!p || !p.IsSpawned))
                {
                    players=FindObjectsByType<AstralPlayer>(FindObjectsSortMode.None).Where(p=>p.IsSpawned).ToArray();
                    playersFrame=Time.frameCount;
                }
                return players;
            }
        }
        void Awake() { Instance=this;InitializeRooms(); }
        public override void OnNetworkSpawn()
        {
            Floor.OnValueChanged+=OnFloor;
            Phase.OnValueChanged+=OnPhase;
            var session=AstralSession.Instance;
            if(IsServer) BeginRun(session.RequestedSeed ?? Random.Range(10000,99999999),session.ForcedBiome,session.RequestedMode);
            else if(Floor.Value.Revision>0) OnFloor(default,Floor.Value);
        }
        public void BeginRun(int runSeed,int forcedBiome=-1,RunMode mode=RunMode.Standard)
        {
            if(!IsServer) return;
            var choices=AstralSession.Instance.Catalog.Run.StartingBiomes;
            int index=forcedBiome>=0 ? System.Array.FindIndex(choices,b=>(int)b.Id==forcedBiome) : (int)((uint)TowerRoute.Seed(runSeed,0,0,3)%(uint)choices.Length);
            if(index<0) index=0;
            CancelFloor();
            AdminTraining.Value=false;
            var first=new RunFloorState{RunSeed=runSeed,Stage=0,LocalFloor=1,Biome=choices[index].Id,Mode=mode,Revision=Floor.Value.Revision+1};
            AssignZone(ref first,first);
            foreach(var player in Players) player.ResetRunEconomy();
            PublishFloor(first);
        }
        // Quick start (-astralBoss [karax|anomalies]): the last floor of a mycelium stage (Cibarius), of a star cemetery stage (Karax)
        // or of a waste chute stage (the three anomalies).
        internal void JumpToBossFloor() => JumpToBossFloor(BiomeId.Mycelium);
        internal void JumpToBossFloor(BiomeId biome)
        {
            if(!IsServer) return;
            CancelFloor();
            var next=new RunFloorState{RunSeed=Floor.Value.RunSeed,Stage=0,LocalFloor=TowerRoute.FloorsPerStage,Biome=biome,
                Mode=RunMode.Standard,Revision=Floor.Value.Revision+1};
            AssignZone(ref next,next);
            PublishFloor(next,true);
            foreach(var p in Players) p.Recover(1);
        }
        void PublishFloor(RunFloorState floor,bool atBoss=false)
        {
            spawnAtBoss=atBoss;
            BossDropReady.Value=false;
            awaitingFloorStart.Clear();
            foreach(var player in Players)
            {
                if(!player.IsOwner) awaitingFloorStart.Add(player.OwnerClientId);
                player.BossRewardClaimed.Value=false;
                player.PersonalRoomVisits.Value=0;
                player.TreasureStars.Clear();
                player.ResetFloorEconomy();
            }
            ResetFloorRooms();
            Attacks.MaxConcurrent=3+Mathf.Max(0,Players.Length-1);Attacks.MaxPerTarget=3;
            ActiveRoom.Value=0;ActiveEncounters.Value=0;Attacks.Clear(); VisitedRooms.Value=1; ClearedRooms.Value=1; Remaining.Value=0;
            Sector.Value=floor.GlobalFloor;Seed.Value=floor.TopologySeed;
            Phase.Value=RunPhase.Arrival;timer=1;
            Floor.Value=floor;
        }
        void OnFloor(RunFloorState old,RunFloorState value)
        {
            if(value.Revision>0) SectorWorld.Instance.StreamFloor(value,OnFloorReady);
        }
        void OnFloorReady(RunFloorState floor)
        {
            if(!IsSpawned || !IsServer || !Floor.Value.Equals(floor)) return;
            var world=SectorWorld.Instance;
            foreach(var player in Players)
            {
                Vector3 position=spawnAtBoss ? world.ApproachPoint(world.Layout.End)+Vector3.right*(player.OwnerClientId%4)*1.5f
                    : PlayerSpawnPosition(player.OwnerClientId,2);
                player.TeleportOwnerClientRpc(position);
            }
            readyFloor.Value=floor.Revision;
        }
        void CancelFloor()
        {
            ForgetTrackedEnemies(); // despawned by the floor change, not killed: no dust
            Attacks.Clear();
            foreach(var enemy in AstralEnemy.Snapshot)
                if(enemy.IsSpawned) { enemy.CancelAttack();enemy.NetworkObject.Despawn(); }
            foreach(var player in Players) player.CancelFloorEffects();
        }
        public static bool Ended(RunPhase phase) => phase==RunPhase.Won || phase==RunPhase.Lost || phase==RunPhase.SliceComplete;
        public string BiomeName
        {
            get
            {
                var catalog=AstralSession.Instance.Catalog;var world=SectorWorld.Instance;
                if(!world || !world.MixedBiomes) return catalog.Biome(Floor.Value.Biome).DisplayName;
                // The zone around the local hero, plus how many other biomes share this floor.
                var here=AstralPlayer.Local ? world.BiomeAt(AstralPlayer.Local.transform.position) : Floor.Value.Biome;
                return catalog.Biome(here).DisplayName+" +"+(world.FloorBiomes.Count()-1);
            }
        }
        public string ExitName => Floor.Value.LocalFloor==1 ? "Лифт" : "Портал";
        public bool HasNextStage => Floor.Value.Mode==RunMode.Endless || Floor.Value.Stage<AstralSession.Instance.Catalog.Run.FollowingStages.Length;
        void OnPhase(RunPhase old,RunPhase current)
        {
            if(current==RunPhase.Won && !victoryRecorded)
            {
                victoryRecorded=true;
                PlayerPrefs.SetInt("Astral.Victories",AstralSession.Instance.Victories+1); PlayerPrefs.Save();
            }
        }
        void Update()
        {
            if(AstralSession.SimulationPaused || WaitingForFloor) return;
            UpdateBossDropVisual();
            UpdateRoomVisuals();
            if(!IsSpawned || !IsServer || Ended(Phase.Value)) return;
            var players=Players;
            if(players.Length==0) return;
            if(players.All(p=>p.Health.Value<=0)) { CancelFloor(); Phase.Value=RunPhase.Lost; return; }
            if(AdminTraining.Value) { Phase.Value=RunPhase.Combat;Remaining.Value=AstralEnemy.Snapshot.Count(e=>e.IsSpawned && e.Health.Value>0);return; }
            if(Phase.Value==RunPhase.Arrival)
            {
                timer-=Time.deltaTime;
                if(timer<=0) Phase.Value=RunPhase.Sanctuary;
                return;
            }
            TickRooms(players);
            var enemies=AstralEnemy.Snapshot.Where(e=>e.IsSpawned && e.Health.Value>0).ToArray();
            var world=SectorWorld.Instance;
            for(int site=1;site<world.Layout.Rooms.Count;site++)
            {
                if((ActiveEncounters.Value&(1<<site))==0 || enemies.Any(e=>e.HomeZone.Value==site)) continue;
                if(HoldEncounter(site,players)) continue; // a trial still has waves to send
                ActiveEncounters.Value&=~(1<<site);ClearedRooms.Value|=1<<site;
                OnRoomCleared(site,players);
                if(site==world.Layout.End)
                { foreach(var p in players) p.HealLiving(.4f); }
                else foreach(var p in players) p.HealLiving(.08f);
            }
            foreach(var player in players.Where(p=>p.Health.Value>0))
            {
                // Any point inside the room's outline past its door seals: a rim walk counts too.
                int site=world.EncounterRoomAt(player.transform.position);
                if(site<0) continue;
                // While a remote owner loads the floor, its last pose still belongs to the previous one.
                if(awaitingFloorStart.Contains(player.OwnerClientId))
                {
                    if(site!=0 && (ActiveEncounters.Value&(1<<site))==0) continue;
                    awaitingFloorStart.Remove(player.OwnerClientId);
                }
                VisitedRooms.Value|=1<<site;
                player.PersonalRoomVisits.Value|=1<<site;
                bool treasure=world.Layout.Rooms[site].Kind==RoomKind.Treasure;
                if(treasure) player.RevealTreasureStars(Floor.Value,site);
                // Pending rewards no longer hold the trigger open: walking through a room starts it.
                if(IsCleared(site) || ActiveEncounters.Value!=0) continue;
                ActiveRoom.Value=site;
                EnterRoom(site,player,players);
            }
            var alive=AstralEnemy.Snapshot.Where(e=>e.IsSpawned && e.Health.Value>0).ToArray();
            Remaining.Value=alive.Length;
            Phase.Value=Remaining.Value>0 ? RunPhase.Combat : RunPhase.Sanctuary;
        }
        void StartCombat(AstralPlayer entrant,AstralPlayer[] players)
        {
            var catalog=AstralSession.Instance.Catalog;
            var world=SectorWorld.Instance;
            bool boss=ActiveRoom.Value==world.Layout.End;
            Vector3 center=world.Position(ActiveRoom.Value);
            Vector3 entry=LockRoom(ActiveRoom.Value,entrant,players);
            if(boss && (AstralEnemy.SpawnCibarius(world,ActiveRoom.Value,entry,Floor.Value) || AstralEnemy.SpawnKarax(world,ActiveRoom.Value,entry,Floor.Value))) { Remaining.Value=1;Phase.Value=RunPhase.Combat;return; }
            if(boss && AstralEnemy.SpawnAnomalies(world,ActiveRoom.Value,Floor.Value)) { Remaining.Value=AnomalyRules.Count;Phase.Value=RunPhase.Combat;return; }
            int count=boss ? 4+Mathf.Max(0,players.Length-1) : Mathf.Clamp(catalog.BaseEnemies+Sector.Value-1+players.Length-1,4,10);
            for(int i=0;i<count;i++)
            {
                float angle=Mathf.Atan2(-entry.z,-entry.x)+(i-(count-1)*.5f)*.65f;
                Vector3 p=center+new Vector3(Mathf.Cos(angle)*10,1,Mathf.Sin(angle)*10);
                var go=Instantiate(AstralSession.Instance.EnemyPrefab,p,Quaternion.identity);
                var enemy=go.GetComponent<AstralEnemy>();
                // Mixed floors: each site fights the fauna of its own biome zone.
                var spec=RoomEnemy(ActiveRoom.Value,i);
                enemy.RoleIndex=System.Array.IndexOf(catalog.Enemies,spec);
                p=world.FindOpenPoint(ActiveRoom.Value,p,spec.BodySize*.5f+.15f);
                go.transform.position=p;
                enemy.IsBoss=boss && i==0;enemy.HomeZoneIndex=ActiveRoom.Value;
                go.GetComponent<NetworkObject>().Spawn();
            }
            Remaining.Value=count;
            Phase.Value=RunPhase.Combat;
        }
        int SafeRoom => ActiveEncounters.Value!=0 ? ActiveRoom.Value : 0;
        public Vector3 SafePosition => SectorWorld.Instance.Position(SafeRoom)+Vector3.up*2;

        internal Vector3 PlayerSpawnPosition(ulong clientId,float spacing)
        {
            var world=SectorWorld.Instance;
            Vector3 slot=world.Position(SafeRoom)+Vector3.right*((clientId%4)*spacing);
            return world.FindOpenPoint(SafeRoom,slot,.55f,CharacterMotor.CapsuleSkinWidth);
        }
        public bool NextSector(AstralPlayer initiator=null)
        {
            if(!IsServer || !initiator || !initiator.IsSpawned || initiator.Health.Value<=0 ||
                Vector3.Distance(initiator.transform.position,SectorWorld.Instance.PortalPosition)>=4 ||
                Phase.Value!=RunPhase.Sanctuary || !FloorCleared || RewardsPending || AstralPlayer.AnyEvolutionPending) return false;
            Phase.Value=RunPhase.Arrival; // Close the guard before any other request can run.
            CancelFloor();
            var next=Floor.Value;
            if(next.LocalFloor<TowerRoute.FloorsPerStage) next.LocalFloor++;
            else
            {
                if(!HasNextStage) { Phase.Value=RunPhase.SliceComplete;return true; }
                var catalog=AstralSession.Instance.Catalog;
                var stages=catalog.Run.FollowingStages;
                if(next.Stage<stages.Length)
                {
                    var stage=stages[next.Stage];
                    next.Biome=stage.Biome.Id;
                    next.EndBoss=stage.EndBoss;
                }
                else
                {
                    var biomes=catalog.Biomes.Where(b=>b).Select(b=>b.Id).Distinct().ToArray();
                    int current=System.Array.IndexOf(biomes,next.Biome);
                    next.Biome=biomes[(current+1)%biomes.Length];
                    next.EndBoss=false;
                }
                next.Stage++;
                next.LocalFloor=1;
            }
            AssignZone(ref next,Floor.Value);
            next.Revision++;PublishFloor(next);
            foreach(var p in Players) { p.MergeStarsForFloor();p.HealLiving(.3f); }
            return true;
        }
        // Endless mode: the second floor of a stage previews the next biome near its exit; the
        // first floor of a new stage begins in the remains of the biome the party just left.
        static void AssignZone(ref RunFloorState next,RunFloorState previous)
        {
            next.Zoned=false;next.ZoneAtExit=false;next.ZoneBiome=next.Biome;
            if(next.Mode==RunMode.Standard)
            {
                // Standard floors mix biomes too: a seeded second zone grows from the arrival, so the
                // boss site keeps the floor's own biome; SectorWorld may add a third as a treasure pocket.
                var primary=next.Biome;
                var others=AstralSession.Instance.Catalog.Biomes.Where(b=>b && b.Id!=primary).Select(b=>b.Id).Distinct().ToArray();
                if(others.Length==0) return;
                next.Zoned=true;next.ZoneAtExit=false;
                next.ZoneBiome=others[(int)((uint)TowerRoute.Seed(next.RunSeed,next.Stage,next.LocalFloor,43)%(uint)others.Length)];
                return;
            }
            if(next.GlobalFloor<2) return;
            BiomeId zone;bool atExit=next.LocalFloor>=TowerRoute.FloorsPerStage;
            if(atExit) zone=NextStageBiome(next);
            else zone=previous.Biome;
            if(zone==next.Biome)
            {
                var primary=next.Biome;
                var biomes=AstralSession.Instance.Catalog.Biomes.Where(b=>b && b.Id!=primary).Select(b=>b.Id).Distinct().ToArray();
                if(biomes.Length==0) return;
                zone=biomes[(int)((uint)next.DressingSeed%(uint)biomes.Length)];
            }
            next.Zoned=true;next.ZoneAtExit=atExit;next.ZoneBiome=zone;
        }
        static BiomeId NextStageBiome(RunFloorState floor)
        {
            var catalog=AstralSession.Instance.Catalog;var stages=catalog.Run.FollowingStages;
            if(floor.Stage<stages.Length) return stages[floor.Stage].Biome.Id;
            var biomes=catalog.Biomes.Where(b=>b).Select(b=>b.Id).Distinct().ToArray();
            int current=System.Array.IndexOf(biomes,floor.Biome);
            return biomes[(current+1)%biomes.Length];
        }
        public void OnBossDefeated(Vector3 point)
        {
            if(!IsServer || AdminTraining.Value || BossDropReady.Value) return;
            BossDropPosition.Value=SectorWorld.Instance.SurfacePoint(point,.6f);BossDropReady.Value=true;
        }
        void UpdateBossDropVisual()
        {
            bool visible=IsSpawned && BossDropReady.Value && AstralPlayer.Local && !AstralPlayer.Local.BossRewardClaimed.Value && !Ended(Phase.Value);
            if(!visible) { if(bossDropVisual) Destroy(bossDropVisual);return; }
            if(!bossDropVisual)
            {
                bossDropVisual=GameObject.CreatePrimitive(PrimitiveType.Cube);bossDropVisual.name="Planet reward / one of five";
                bossDropVisual.transform.SetParent(SectorWorld.Instance.EffectsRoot,false);bossDropVisual.transform.localScale=Vector3.one*.8f;
                Destroy(bossDropVisual.GetComponent<Collider>());
                bossDropVisual.GetComponent<Renderer>().sharedMaterial=CosmicVisuals.Material(new Color(.48f,.8f,.91f));
            }
            bossDropVisual.transform.position=BossDropPosition.Value+Vector3.up*(.12f*Mathf.Sin(Time.time*2));
            bossDropVisual.transform.rotation=Quaternion.Euler(15,Time.time*32,15);
        }
        public override void OnNetworkDespawn()
        {
            Floor.OnValueChanged-=OnFloor; Phase.OnValueChanged-=OnPhase;
            if(SectorWorld.Instance) SectorWorld.Instance.CancelBuild();
        }
        public override void OnDestroy() { base.OnDestroy(); if(Instance==this) Instance=null; }
    }
}
