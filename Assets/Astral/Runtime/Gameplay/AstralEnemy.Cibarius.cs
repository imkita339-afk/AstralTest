using System;
using System.Collections.Generic;
using System.Linq;
using Astral.Core;
using Unity.Netcode;
using UnityEngine;

namespace Astral
{
    // Cibarius, the God of Blight (see CibariusArena for the fight). The server runs the walk, the quarter-health ring
    // puzzles, the reflectors, the wave they hand on, the spores and his summons; his attacks are in
    // AstralEnemy.CibariusActs. Every client draws the same fight from the replicated state (CibariusVisual).
    // AstralEnemy.Update hands the whole tick here.
    public sealed partial class AstralEnemy
    {
        public readonly NetworkVariable<CibariusState> Cibarius=new NetworkVariable<CibariusState>();
        public readonly NetworkVariable<CibariusMoves> CibariusActing=new NetworkVariable<CibariusMoves>();
        // Reflectors cocked right now (bit per sector); bits 3-5: only the hero who has just sent the wave on stands there.
        public readonly NetworkVariable<byte> CibariusArmed=new NetworkVariable<byte>();
        internal bool IsCibarius => Spec.Archetype==EnemyArchetype.Cibarius;
        internal double ServerNow => Now;
        // What a hero sees and answers has to happen when his answer reaches the server: a remote client draws the fight
        // that much ahead (its local network time, and the server's smoothing of his movement).
        internal double CibariusNow => IsServer ? Now : NetworkManager.LocalTime.Time+.07;
        CibariusVisual cibariusVisual;
        // Who stood on each reflector, and until when that counts.
        readonly Dictionary<ulong,float>[] reflectorHeld={new Dictionary<ulong,float>(),new Dictionary<ulong,float>(),new Dictionary<ulong,float>()};
        readonly HashSet<ulong> waveStruck=new HashSet<ulong>();
        System.Random cibariusRandom;
        double nextSporeTick,nextHum,ringFailedAt;
        bool firstStruck,advancePending,gatherPending;
        int lastSector=-1,summonedFor,decoys;
        Transform cibariusAnchor;

        // RunDirector: the end site of a mycelium stage holds Cibarius alone instead of the usual pack.
        internal static bool SpawnCibarius(SectorWorld world,int room,Vector3 entry,RunFloorState floor)
        {
            if(!CibariusArena.Hosts(world,floor)) return false;
            var catalog=AstralSession.Instance.Catalog;
            int role=Array.FindIndex(catalog.Enemies,e=>e && e.Archetype==EnemyArchetype.Cibarius);
            if(role<0) return false;
            entry.y=0;if(entry.sqrMagnitude<.01f) entry=Vector3.back;
            Vector3 center=world.SurfacePoint(world.Position(room),.05f);
            // The bell side faces whoever came in.
            var go=Instantiate(AstralSession.Instance.EnemyPrefab,center,Quaternion.LookRotation(entry.normalized));
            var enemy=go.GetComponent<AstralEnemy>();
            enemy.RoleIndex=role;enemy.IsBoss=true;enemy.HomeZoneIndex=room;
            go.GetComponent<NetworkObject>().Spawn();
            return true;
        }

        bool ConfigureCibarius()
        {
            if(!IsCibarius)
            {
                if(cibariusVisual) { Destroy(cibariusVisual);cibariusVisual=null; }
                return false;
            }
            body.localScale=Vector3.one;body.localRotation=Quaternion.identity;body.localPosition=Vector3.up;
            if(!bodyRenderer) { bodyRenderer=body.GetComponent<Renderer>();bodyRenderer.material=CosmicVisuals.Material(Spec.Tint); }
            bodyRenderer.enabled=false;
            if(warning) warning.enabled=false;
            if(beam) beam.enabled=false;
            if(cemeteryVisual) cemeteryVisual.Configure(Spec.Archetype,1,0);
            if(biomeVisual) biomeVisual.Configure(Spec.Archetype,1,0);
            controller.height=7;controller.radius=1.1f;controller.center=Vector3.up*3.5f;controller.stepOffset=.3f;
            if(!cibariusVisual) cibariusVisual=gameObject.AddComponent<CibariusVisual>();
            cibariusVisual.Bind(this);
            if(IsClient) CibariusMusic.Ensure();
            return true;
        }

        Vector3 CibariusCenter => transform.position+Vector3.up*CibariusArena.BodyHeight;

        // The arena (supports' directions, strips, reflectors) belongs to the spot where he stood up, not to the
        // walking body: he walks back to it, facing the same way, for every ring puzzle.
        internal Transform CibariusAnchor
        {
            get
            {
                if(!cibariusAnchor) cibariusAnchor=new GameObject("Cibarius arena anchor"){hideFlags=HideFlags.HideAndDontSave}.transform;
                var s=Cibarius.Value;
                if(s.Phase==0) cibariusAnchor.SetPositionAndRotation(transform.position,transform.rotation);
                else cibariusAnchor.SetPositionAndRotation(s.Home,Quaternion.Euler(0,s.HomeYaw,0));
                return cibariusAnchor;
            }
        }
        void DestroyCibariusAnchor() { if(cibariusAnchor) Destroy(cibariusAnchor.gameObject);cibariusAnchor=null; }

        // Melee reaches the bell only when it is down; while he walks, his trunk and legs take hits.
        bool CibariusWeaponBody(out Vector3 center,out float radius)
        {
            var s=Cibarius.Value;
            radius=CibariusArena.BellRadius;
            if(CibariusBellDown(s,Now)) { center=CibariusLowBell(s);return true; }
            if(s.Mode==CibariusMode.Roam || s.Mode==CibariusMode.Gather)
            {
                center=transform.position+Vector3.up*(2.1f+CibariusActs.Height(CibariusActing.Value,Now));radius=1.6f;
                return true;
            }
            center=transform.position+Vector3.up*3.2f+transform.forward*.8f;
            return true;
        }
        internal static bool CibariusBellDown(in CibariusState s,double now) =>
            s.Mode==CibariusMode.Window || s.Mode==CibariusMode.Sag && now>=s.ModeAt+CibariusArena.SagTime*.6f ||
            s.Mode==CibariusMode.Rise && now<s.ModeAt+CibariusArena.RiseTime*.4f;
        // Centre of the lowered bell: between the two struck supports, or (split) on its side by the path.
        internal Vector3 CibariusLowBell(in CibariusState s)
        {
            int sector=Mathf.Min(s.WindowSector,(byte)2);
            Vector3 p;
            if(s.Cracked!=0)
            {
                Vector3 along=Quaternion.AngleAxis(22,Vector3.up)*CibariusArena.Direction(transform,sector);
                p=transform.position+along*CibariusArena.BellCrackedRadius;
                return SurfaceAt(p)+Vector3.up*CibariusArena.BellCrackedHeight;
            }
            p=transform.position-CibariusArena.Direction(transform,sector)*CibariusArena.BellLowRadius;
            return SurfaceAt(p)+Vector3.up*CibariusArena.BellLowHeight;
        }
        static Vector3 SurfaceAt(Vector3 p) => SectorWorld.Instance ? SectorWorld.Instance.SurfacePoint(p) : p;

        // Walking, he takes damage down to the next quarter, where the next ring puzzle starts. Stunned (the
        // window), the bell takes extra damage, half a quarter at most. The rings themselves are untouchable.
        float CibariusDamage(float amount)
        {
            var s=Cibarius.Value;
            float cap=Mathf.Max(1,HealthCap.Value);
            float floor;
            if(s.Mode==CibariusMode.Window)
            {
                if(advancePending) return 0;
                amount*=CibariusArena.WindowBonus;
                floor=cap*CibariusRules.WindowFloor(s.Phase);
            }
            else if(s.Mode==CibariusMode.Roam)
            {
                if(gatherPending || CibariusActs.Height(CibariusActing.Value,Now)>3) return 0;
                floor=cap*CibariusRules.RoamFloor(s.Phase);
            }
            else return 0;
            float allowed=Health.Value-floor;
            if(allowed<=0) return 0;
            if(floor>0 && amount>=allowed)
            {
                if(s.Mode==CibariusMode.Window) advancePending=true;else gatherPending=true;
                return allowed;
            }
            return amount;
        }

        // Heroes standing in his arena.
        AstralPlayer[] CibariusHeroes()
        {
            int room=HomeZone.Value;var world=SectorWorld.Instance;
            return RunDirector.Players.Where(p=>p && p.Health.Value>0 && (room<0 || world.RoomAt(p.transform.position)==room || world.EncounterRoomAt(p.transform.position)==room)).ToArray();
        }

        void TickCibarius()
        {
            if(!IsServer || Health.Value<=0 || !RunDirector.Instance || !SectorWorld.Instance) return;
            if(RunDirector.Ended(RunDirector.Instance.Phase.Value) || Spawning) return;
            double now=Now;
            var s=Cibarius.Value;
            if(s.Phase==0)
            {
                cibariusRandom=new System.Random((int)(NetworkObjectId*7919)+RunDirector.Instance.Seed.Value);
                s=new CibariusState{Phase=1,Mode=CibariusMode.Roam,ModeAt=now,First=CibariusState.NoSector,Second=CibariusState.NoSector,Third=CibariusState.NoSector,
                    PathSector=CibariusState.NoSector,DragLeg=(byte)cibariusRandom.Next(3),Home=transform.position,HomeYaw=transform.eulerAngles.y};
                advancePending=gatherPending=false;summonedFor=0;RestActs(now,2.2f);
                Cibarius.Value=s;
            }
            cibariusRandom??=new System.Random((int)NetworkObjectId);
            var heroes=CibariusHeroes();
            var acts=CibariusActing.Value;
            ArmReflectors(s,heroes);
            switch(s.Mode)
            {
                case CibariusMode.Roam:
                    TickRoam(ref s,ref acts,now,heroes);
                    break;
                case CibariusMode.Gather:
                    TickGather(ref s,now);
                    break;
                case CibariusMode.Rest:
                    if(now>=s.ModeAt+1.1) StartRing(ref s,now);
                    break;
                case CibariusMode.Ring:
                    TickRing(ref s,ref acts,now,heroes);
                    break;
                case CibariusMode.Sag:
                    if(now>=s.ModeAt+CibariusArena.SagTime) { s.Mode=CibariusMode.Window;s.ModeAt=now;nextHum=now+1.1; }
                    break;
                case CibariusMode.Window:
                    Hum(s,ref acts,now,heroes);
                    if(advancePending || now>=s.ModeAt+(s.Cracked!=0 ? CibariusArena.CrackedWindowTime : CibariusArena.WindowTime))
                    { s.Mode=CibariusMode.Rise;s.ModeAt=now; }
                    break;
                case CibariusMode.Rise:
                    if(now>=s.ModeAt+CibariusArena.RiseTime)
                    {
                        // The puzzle is solved: he gets up, calmer, and walks again toward the next quarter.
                        if(s.Phase<=CibariusArena.Puzzles) s.Phase++;
                        advancePending=false;
                        if(s.Phase==3) s.DragLeg=(byte)cibariusRandom.Next(3);
                        s.Rage=0;s.Mistakes=0;
                        s.Mode=CibariusMode.Roam;s.ModeAt=now;s.Cracked=0;ClearSeries(ref s);
                        RestActs(now,1.1f);
                    }
                    break;
            }
            TickActs(ref acts,s,now,heroes);
            TickSporeDamage(s,now);
            if(!s.Equals(Cibarius.Value)) Cibarius.Value=s;
            if(!acts.Equals(CibariusActing.Value)) CibariusActing.Value=acts;
        }
        static void ClearSeries(ref CibariusState s)
        {
            s.Returned=s.Missed=0;s.Hop=0;s.Sender=0;s.StrikeFirst=s.HopFrom=s.HopDue=0;
            s.First=s.Second=s.Third=CibariusState.NoSector;
        }

        // ------------------------------------------------------------------ walking
        void CibariusWalk(Vector3 goal,float speed,float stop,float turn=110)
        {
            Vector3 d=Flat(goal-transform.position);float distance=d.magnitude;
            if(distance>.05f)
            {
                var facing=Quaternion.LookRotation(d/distance);
                transform.rotation=Quaternion.RotateTowards(transform.rotation,facing,turn*Time.deltaTime);
            }
            if(distance<=stop) return;
            Vector3 step=d/distance*Mathf.Min(speed*MoveSpeedFactor*Time.deltaTime,distance-stop);
            var world=SectorWorld.Instance;
            Vector3 next=world.ReachablePoint(transform.position,transform.position+step,controller.radius+.1f);
            Move(Flat(next-transform.position));
        }

        void TickRoam(ref CibariusState s,ref CibariusMoves acts,double now,AstralPlayer[] heroes)
        {
            float cap=Mathf.Max(1,HealthCap.Value);
            bool raging=s.Rage!=0,busy=now<actsBusy;
            // A quarter is gone: back to the arena centre for the next ring puzzle (an enraged one walks on first).
            bool atThreshold=gatherPending || s.Phase<=CibariusArena.Puzzles && Health.Value<=cap*CibariusRules.RoamFloor(s.Phase)+.01f;
            if(atThreshold && (!raging || now>=s.RageUntil) && !busy)
            {
                gatherPending=false;chain=null;
                s.Mode=CibariusMode.Gather;s.ModeAt=now;
                EnemySoundClientRpc(GameSound.EnemyWindup,transform.position+Vector3.up*4,ulong.MaxValue);
                return;
            }
            var target=ClosestHero(heroes,transform.position);
            if(!target) return;
            ObserveTarget(target);
            if(NextStep(s,ref acts,now,heroes,target,busy) || busy) return;
            CibariusWalk(target.transform.position,raging ? CibariusArena.RageWalkSpeed : CibariusArena.WalkSpeed+(s.Phase-1)*.25f,3.2f);
        }
        static AstralPlayer ClosestHero(AstralPlayer[] heroes,Vector3 at)
        {
            AstralPlayer best=null;float d=float.MaxValue;
            foreach(var p in heroes) { float k=FlatDistance(p.transform.position,at);if(k<d) { d=k;best=p; } }
            return best;
        }

        void TickGather(ref CibariusState s,double now)
        {
            Vector3 home=s.Home;
            float distance=FlatDistance(home,transform.position);
            bool stuck=now>s.ModeAt+8;
            if(distance>.4f && !stuck) { CibariusWalk(home,CibariusArena.GatherSpeed,0,160);return; }
            var facing=Quaternion.Euler(0,s.HomeYaw,0);
            transform.rotation=Quaternion.RotateTowards(transform.rotation,facing,150*Time.deltaTime);
            if(Quaternion.Angle(transform.rotation,facing)>1.5f && !stuck) return;
            // Planted on his mark: the arena lines up with the supports again.
            controller.enabled=false;transform.SetPositionAndRotation(SurfaceAt(home)+Vector3.up*.05f,facing);controller.enabled=true;
            if(summonedFor!=s.Phase) { summonedFor=s.Phase;SummonMinions(s); }
            s.Mode=CibariusMode.Rest;s.ModeAt=now;s.Cracked=0;ClearSeries(ref s);
            EnemySoundClientRpc(GameSound.EnemyStrike,transform.position+Vector3.up*3,ulong.MaxValue);
        }

        // Each puzzle calls fauna of his biome to get in the way.
        void SummonMinions(in CibariusState s)
        {
            var world=SectorWorld.Instance;var catalog=AstralSession.Instance.Catalog;
            int room=HomeZone.Value;
            var biome=catalog.Biome(world.RoomBiome(room));
            var pool=biome ? biome.Enemies.Where(e=>e && e.Archetype!=EnemyArchetype.Cibarius).ToArray() : new EnemyAsset[0];
            if(pool.Length==0) return;
            int count=CibariusRules.Summons(s.Phase,RunDirector.Players.Length);
            var anchor=CibariusAnchor;
            for(int i=0;i<count;i++)
            {
                // Out in the gaps between the strips, where they cut across the runs between reflectors.
                Vector3 gap=CibariusArena.Gap(anchor,i%3,(i+1)%3);
                Vector3 wanted=anchor.position+Quaternion.AngleAxis((i/3)*24-12,Vector3.up)*gap*(7.5f+(i/3)*2.2f);
                var spec=pool[(i+s.Phase)%pool.Length];
                Vector3 p=world.FindOpenPoint(room,wanted,spec.BodySize*.5f+.15f);
                var go=Instantiate(AstralSession.Instance.EnemyPrefab,p,Quaternion.LookRotation(-gap));
                var minion=go.GetComponent<AstralEnemy>();
                minion.RoleIndex=Array.IndexOf(catalog.Enemies,spec);
                minion.IsBoss=false;minion.HomeZoneIndex=room;
                go.GetComponent<NetworkObject>().Spawn();
            }
        }

        // His summons fall with him.
        void DismissCibariusMinions()
        {
            int room=HomeZone.Value;
            foreach(var e in Live.ToArray())
                if(e && e!=this && e.IsSpawned && e.Health.Value>0 && !e.IsCibarius && e.HomeZone.Value==room) e.Die();
        }

        // ------------------------------------------------------------------ ring puzzle
        void ArmReflectors(in CibariusState s,AstralPlayer[] heroes)
        {
            int mask=0;
            bool puzzle=s.Mode==CibariusMode.Rest || s.Mode==CibariusMode.Ring;
            var anchor=CibariusAnchor;
            for(int i=0;i<3;i++)
            {
                if(!puzzle) { reflectorHeld[i].Clear();continue; }
                Vector3 r=CibariusArena.Reflector(anchor,i);
                foreach(var p in heroes)
                {
                    Vector3 d=p.transform.position-r;
                    if(Mathf.Abs(d.y)<2.5f && new Vector2(d.x,d.z).magnitude<=CibariusArena.ReflectorReach) reflectorHeld[i][p.NetworkObjectId]=Time.time+CibariusArena.ArmHold;
                }
                if(Holder(i,s.Sender,heroes)) mask|=1<<i;else if(Holder(i,0,heroes)) mask|=8<<i;
            }
            if(mask!=CibariusArmed.Value) CibariusArmed.Value=(byte)mask;
        }
        // Whoever can send the wave on from this reflector.
        AstralPlayer Holder(int sector,uint sender,AstralPlayer[] heroes)
        {
            foreach(var p in heroes)
                if(reflectorHeld[sector].TryGetValue(p.NetworkObjectId,out float until) && Time.time<until && CibariusRules.MaySend(p.NetworkObjectId,sender,heroes.Length)) return p;
            return null;
        }

        void StartRing(ref CibariusState s,double now)
        {
            ClearSeries(ref s);s.Cracked=0;s.Serial++;
            float hurry=s.Rage!=0 ? .8f : 1;
            s.First=(byte)PickSector(7,lastSector);
            int way=1+cibariusRandom.Next(2);
            s.Second=(byte)((s.First+way)%3);
            if(CibariusRules.Hops(s.Phase)>1) s.Third=(byte)((s.First+way*2)%3);
            s.StrikeFirst=now+(s.Phase<=1 ? CibariusArena.Windup1 : s.Phase==2 ? CibariusArena.Windup2 : CibariusArena.Windup3)*hurry;
            lastSector=s.First;
            s.Mode=CibariusMode.Ring;s.ModeAt=now;
            firstStruck=false;decoys=0;ringFailedAt=0;waveStruck.Clear();
            EnemySoundClientRpc(GameSound.EnemyWindup,transform.position+Vector3.up*4,ulong.MaxValue);
        }
        int PickSector(byte allowed,int avoid)
        {
            var choices=new List<int>();
            for(int i=0;i<3;i++) if((allowed&(1<<i))!=0 && i!=avoid) choices.Add(i);
            if(choices.Count==0) for(int i=0;i<3;i++) if((allowed&(1<<i))!=0) choices.Add(i);
            return choices[cibariusRandom.Next(choices.Count)];
        }

        void TickRing(ref CibariusState s,ref CibariusMoves acts,double now,AstralPlayer[] heroes)
        {
            if(!firstStruck && now>=s.StrikeFirst)
            {
                // The stomp toward the first reflector; the wave leaves the trunk in every direction.
                firstStruck=true;
                EnemySoundClientRpc(GameSound.EnemyStrike,transform.position+Vector3.up*3,ulong.MaxValue);
                // The last puzzle: spores burst into the two sectors he does not stomp toward.
                if(s.Phase>=3) for(int i=0;i<3;i++) if(i!=s.First) { s.SetSpore(i,s.StrikeFirst);SporeBurst(i); }
            }
            if(ringFailedAt>0) { if(now>=ringFailedAt+.6) RingMissed(ref s,now);return; }
            if(s.Hop==0)
            {
                OutgoingWave(s,now,heroes);
                if(now>=s.StrikeFirst+CibariusArena.WaveTravel) SendOn(ref s,0,now,heroes);
                return;
            }
            if(s.Hop==CibariusState.Homeward)
            {
                if(now<s.HopDue+.3) return;
                int last=s.Third!=CibariusState.NoSector ? s.Third : s.Second;
                // The bell comes down on the side the wave came home from.
                s.WindowSector=(byte)(s.Phase>=3 ? last : (last+1)%3);s.Cracked=(byte)(s.Phase>=3 ? 1 : 0);
                s.Mode=CibariusMode.Sag;s.ModeAt=now;
                EnemySoundClientRpc(GameSound.EnemyStrike,transform.position+Vector3.up*2,ulong.MaxValue);
                return;
            }
            // Somebody fell or left while the wave was on its way: whoever is left gets the time it takes them.
            if(heroes.Length<s.Team)
            {
                s.Team=(byte)heroes.Length;
                s.HopDue=Math.Max(s.HopDue,now+CibariusRules.HopTime(s.Phase,heroes.Length));
            }
            // Rings to jump on the run.
            if(decoys<CibariusRules.Decoys(s.Phase) && s.Hop>decoys && now>=s.HopFrom+.25 &&
                BeginAct(ref acts,s,CibariusAct.Toll,heroes,now,1,CibariusActs.RingReach)) decoys++;
            if(now>=s.HopDue) SendOn(ref s,s.Hop,now,heroes);
        }

        // The wave has reached a reflector of the series: somebody sends it on, or it is lost there.
        void SendOn(ref CibariusState s,int order,double now,AstralPlayer[] heroes)
        {
            int sector=s.Sector(order);
            var hero=Holder(sector,order==0 ? 0 : s.Sender,heroes);
            if(!hero)
            {
                s.Missed|=(byte)(1<<sector);s.SetSpore(sector,now);ringFailedAt=now;
                return;
            }
            s.Returned|=(byte)(1<<sector);s.Sender=(uint)hero.NetworkObjectId;s.Team=(byte)heroes.Length;
            s.HopFrom=now;
            if(order<CibariusRules.Hops(s.Phase)) { s.Hop=(byte)(order+1);s.HopDue=now+CibariusRules.HopTime(s.Phase,heroes.Length);return; }
            s.Hop=CibariusState.Homeward;s.HopDue=now+CibariusArena.ReturnTravel;
            if(s.Phase>=3) { s.PathSector=(byte)sector;s.PathAt=s.HopDue; }
        }

        // The second mistake in a row enrages him: he walks off his mark and fights, faster and harder, before he tries
        // the puzzle again.
        void RingMissed(ref CibariusState s,double now)
        {
            ringFailedAt=0;s.ModeAt=now;s.Mistakes++;
            if(s.Mistakes<2) { s.Mode=CibariusMode.Rest;return; }
            s.Mistakes=0;s.Rage=1;s.RageUntil=now+CibariusArena.RageTime;
            s.Mode=CibariusMode.Roam;ClearSeries(ref s);RestActs(now,.9f);
            EnemySoundClientRpc(GameSound.EnemyWindup,transform.position+Vector3.up*5,ulong.MaxValue);
        }

        // The ring that runs out from the trunk hits whoever its front crosses, unless they jump it or stand on the
        // reflector he stomped toward.
        void OutgoingWave(in CibariusState s,double now,AstralPlayer[] heroes)
        {
            if(now<s.StrikeFirst) return;
            var anchor=CibariusAnchor;
            float front=CibariusArena.WaveStart+(float)(now-s.StrikeFirst)*CibariusArena.WaveSpeed;
            Vector3 reflector=CibariusArena.Reflector(anchor,s.First);
            foreach(var p in heroes)
            {
                if(waveStruck.Contains(p.NetworkObjectId)) continue;
                Vector3 feet=p.transform.position;
                CibariusArena.SectorOf(anchor,feet,out float r);
                if(Mathf.Abs(r-front)>CibariusArena.WaveBand*.5f+.4f || r>CibariusArena.ReflectorRadius+1.5f) continue;
                if(Above(p)>.6f) continue;   // jumped over the front
                if(FlatDistance(feet,reflector)<=CibariusArena.ReflectorReach+.3f) continue;
                waveStruck.Add(p.NetworkObjectId);
                p.ReceiveDamage(CibariusArena.WaveDamage,transform.position);
            }
        }

        // Down, the bell still hums: rings to jump while it is beaten.
        void Hum(in CibariusState s,ref CibariusMoves acts,double now,AstralPlayer[] heroes)
        {
            float every=CibariusRules.Hum(s.Phase);
            if(every<=0 || now<nextHum || advancePending) return;
            if(now>s.ModeAt+(s.Cracked!=0 ? CibariusArena.CrackedWindowTime : CibariusArena.WindowTime)-1.2) return;
            if(BeginAct(ref acts,s,CibariusAct.Toll,heroes,now,1,CibariusArena.HumReach)) nextHum=now+every;
        }

        void SporeBurst(int sector)
        {
            var anchor=CibariusAnchor;
            foreach(var p in RunDirector.Players)
            {
                if(!p || p.Health.Value<=0) continue;
                Vector3 feet=p.transform.position;
                if(CibariusArena.SectorOf(anchor,feet,out float r)!=sector || r<CibariusArena.SporeInner-.4f || r>CibariusArena.SporeOuter+.4f) continue;
                p.ReceiveDamage(CibariusArena.BurstDamage,transform.position);
            }
        }

        void TickSporeDamage(in CibariusState s,double now)
        {
            if(now<nextSporeTick) return;
            nextSporeTick=now+CibariusArena.SporeTick;
            var anchor=CibariusAnchor;
            foreach(var p in RunDirector.Players)
            {
                if(!p || p.Health.Value<=0) continue;
                Vector3 feet=p.transform.position;
                int sector=CibariusArena.SectorOf(anchor,feet,out float r);
                if(r<CibariusArena.SporeInner-.3f || r>CibariusArena.SporeOuter+.3f) continue;
                if(CibariusArena.SporeLevel(s,sector,now)<.3f) continue;
                if(CibariusArena.PathClear(s,sector,now) && CibariusArena.PathOffset(anchor,sector,feet)<CibariusArena.PathHalfWidth) continue;
                if(Mathf.Abs(feet.y-SectorWorld.Instance.HeightAt(feet))>1.6f) continue;
                p.ReceiveDamage(CibariusArena.SporeDamage,feet);
            }
        }

        bool PresentCibariusDeath(Vector3 blow)
        {
            if(!cibariusVisual) return false;
            cibariusVisual.Die(blow);
            cibariusVisual=null;
            var local=AstralPlayer.Local;var view=Camera.main ? Camera.main.GetComponent<OrbitCamera>() : null;
            if(local && view && view.Target==local.transform && Vector3.Distance(local.transform.position,transform.position)<22)
                view.Shake(.2f,.7f,blow);
            return true;
        }
    }
}
