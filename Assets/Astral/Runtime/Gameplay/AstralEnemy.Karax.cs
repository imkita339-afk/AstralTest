using System;
using System.Collections.Generic;
using System.Linq;
using Astral.Core;
using Unity.Netcode;
using UnityEngine;

namespace Astral
{
    // Karax, the Orbit Devourer (see KaraxArena for the fight). The server runs his walk along the arena's edge, the
    // melody and the planets, the minion waves, the particles and the damage window; every
    // client draws the same fight from the replicated state (KaraxVisual). AstralEnemy.Update hands the tick here.
    public sealed partial class AstralEnemy
    {
        public readonly NetworkVariable<KaraxState> Karax=new NetworkVariable<KaraxState>();
        // Particles of the fight. Created in Awake (a NetworkList must exist before the spawn).
        public NetworkList<KaraxMote> KaraxMotes;
        internal bool IsKarax => Spec.Archetype==EnemyArchetype.Karax;
        internal bool IsKaraxSummon
        {
            get
            {
                var kind=Spec.Archetype;
                return kind==EnemyArchetype.KaraxHound || kind==EnemyArchetype.KaraxShield || kind==EnemyArchetype.KaraxCrystalbearer || kind==EnemyArchetype.KaraxCrystal;
            }
        }
        internal bool IsKaraxKind => IsKarax || IsKaraxSummon;
        internal static AstralEnemy KaraxBoss
        {
            get
            {
                foreach(var e in Live) if(e && e.IsSpawned && e.IsKarax && e.Health.Value>0 && !e.deathPresented) return e;
                return null;
            }
        }
        KaraxVisual karaxVisual;
        KaraxMinionVisual minionVisual;
        System.Random karaxRandom;
        double karaxMinionWaveAt,karaxWalkTurnAt;
        readonly double[] karaxFlankAt={-10,-10};
        int karaxWaveSerial;
        ushort karaxMoteSerial;
        float karaxWalkSign=1;
        bool karaxAdvance,karaxClosingAdvance;
        Vector3 karaxSpawnCenter;float karaxSpawnRadius;
        readonly HashSet<ulong> karaxDashStruck=new HashSet<ulong>();
        readonly HashSet<AstralPlayer> karaxPicked=new HashSet<AstralPlayer>();
        readonly int[] karaxOrder=new int[KaraxRules.Planets];
        readonly KaraxRune[] karaxRunes=new KaraxRune[KaraxRules.Planets];

        // RunDirector: the end site of a star cemetery stage holds Karax alone; he stands on the far edge.
        internal static bool SpawnKarax(SectorWorld world,int room,Vector3 entry,RunFloorState floor)
        {
            if(!KaraxArena.Hosts(world,floor)) return false;
            var catalog=AstralSession.Instance.Catalog;
            int role=Array.FindIndex(catalog.Enemies,e=>e && e.Archetype==EnemyArchetype.Karax);
            if(role<0) return false;
            if(KaraxBoss) return true;   // he is already here
            entry.y=0;if(entry.sqrMagnitude<.01f) entry=Vector3.back;entry.Normalize();
            Vector3 center=world.SurfacePoint(world.Position(room));
            float radius=world.KaraxArenaRadius(room);
            Vector3 at=world.SurfacePoint(center-entry*(radius-2.5f),.05f);
            var go=Instantiate(AstralSession.Instance.EnemyPrefab,at,Quaternion.LookRotation(entry));
            var enemy=go.GetComponent<AstralEnemy>();
            enemy.RoleIndex=role;enemy.IsBoss=true;enemy.HomeZoneIndex=room;
            enemy.karaxSpawnCenter=center;enemy.karaxSpawnRadius=radius;
            go.GetComponent<NetworkObject>().Spawn();
            return true;
        }

        bool ConfigureKarax()
        {
            if(!IsKaraxKind)
            {
                if(karaxVisual) { Destroy(karaxVisual);karaxVisual=null; }
                if(minionVisual) { Destroy(minionVisual);minionVisual=null; }
                return false;
            }
            body.localScale=Vector3.one;body.localRotation=Quaternion.identity;body.localPosition=Vector3.up;
            if(!bodyRenderer) { bodyRenderer=body.GetComponent<Renderer>();bodyRenderer.material=CosmicVisuals.Material(Spec.Tint); }
            bodyRenderer.enabled=false;
            if(warning) warning.enabled=false;
            if(beam) beam.enabled=false;
            if(cemeteryVisual) cemeteryVisual.Configure(Spec.Archetype,1,0);
            if(biomeVisual) biomeVisual.Configure(Spec.Archetype,1,0);
            if(IsKarax)
            {
                // A capsule never shorter than its width: radius 2.6 stands on its bottom at the feet.
                controller.radius=2.6f;controller.height=5.4f;controller.center=Vector3.up*2.7f;controller.stepOffset=.45f;
                if(!karaxVisual) karaxVisual=gameObject.AddComponent<KaraxVisual>();
                karaxVisual.Bind(this);
                if(IsClient) KaraxMusic.Ensure();
            }
            else
            {
                float size=Spec.BodySize;
                bool crystal=Spec.Archetype==EnemyArchetype.KaraxCrystal;
                controller.radius=crystal ? .55f : size*.42f;controller.height=Mathf.Max(controller.radius*2+.05f,crystal ? 1.8f : size*.7f);
                controller.center=Vector3.up*controller.height*.5f;controller.stepOffset=Mathf.Min(.3f,size*.2f);
                if(!minionVisual) minionVisual=gameObject.AddComponent<KaraxMinionVisual>();
                minionVisual.Bind(this);
            }
            return true;
        }

        // ------------------------------------------------------------------ damage
        int KaraxBodyCount => IsKarax && Karax.Value.Mode==KaraxMode.Exposed ? 2 : 1;
        bool KaraxWeaponBody(int index,out Vector3 center,out float radius)
        {
            if(IsKarax)
            {
                if(Karax.Value.Mode==KaraxMode.Exposed)
                {
                    center=KaraxArena.Flank(transform,index==0 ? -1 : 1);radius=KaraxArena.FlankRadius;
                    return true;
                }
                center=transform.position+Vector3.up*KaraxArena.BodyHeight;radius=KaraxArena.ShellRadius;
                return true;
            }
            center=transform.position+Vector3.up*.9f;radius=.75f;   // a crystal
            return true;
        }
        Vector3 KaraxCenter => transform.position+Vector3.up*KaraxArena.BodyHeight;

        // His shell takes nothing; the open core takes extra, and never past the end of the phase.
        // A group that tears at both sides at once hurts him more than one side does (KaraxCombos.Flank).
        float KaraxDamage(float amount,AstralPlayer by=null)
        {
            var s=Karax.Value;
            if(s.Mode!=KaraxMode.Exposed || karaxAdvance) return 0;
            int side=by && Vector3.Dot(by.transform.position-transform.position,transform.right)<0 ? 0 : 1;
            if(by) karaxFlankAt[side]=Now;
            amount*=KaraxCombos.Flank(KaraxPlayers().Length,Now-karaxFlankAt[1-side]);
            float cap=Mathf.Max(1,HealthCap.Value);
            float floor=cap*KaraxRules.Floor(s.Phase);
            float allowed=Health.Value-floor;
            if(allowed<=0) return 0;
            if(floor>0 && amount>=allowed) { karaxAdvance=true;return allowed; }
            return amount;
        }

        // ------------------------------------------------------------------ the tick
        AstralPlayer[] KaraxPlayers()
        {
            int room=HomeZone.Value;var world=SectorWorld.Instance;
            return RunDirector.Players.Where(p=>p && p.Health.Value>0 && (room<0 || world.RoomAt(p.transform.position)==room || world.EncounterRoomAt(p.transform.position)==room)).ToArray();
        }

        void TickKarax()
        {
            if(!IsServer || Health.Value<=0 || !RunDirector.Instance || !SectorWorld.Instance) return;
            if(RunDirector.Ended(RunDirector.Instance.Phase.Value) || Spawning) return;
            double now=Now;
            var s=Karax.Value;
            if(s.Phase==0) InitKarax(ref s,now);
            karaxRandom??=new System.Random((int)NetworkObjectId*7919+s.Seed);
            var players=KaraxPlayers();
            DropFallen();
            TickSong(ref s,now,players.Length);
            TickKaraxMotes(ref s,now,players);
            switch(s.Mode)
            {
                case KaraxMode.Gather: KaraxGather(ref s,now,players);break;
                case KaraxMode.Rally:
                    TurnToward(s.Center-transform.position,90);
                    if(now>=s.ModeAt+KaraxArena.RallyTime) BeginSwing(ref s,now,players);
                    break;
                case KaraxMode.Swing:
                    TurnToward(s.DashTo-s.DashFrom,s.Chained ? 420 : 240);
                    if(now>=s.ModeAt+KaraxArena.SwingLength(s)) { s.Mode=KaraxMode.Dash;s.ModeAt=now;s.DashAt=now; }
                    break;
                case KaraxMode.Dash: KaraxDash(ref s,now,players);break;
                case KaraxMode.Exposed:
                    KaraxRage(s,now,players);
                    if(karaxAdvance || now>=s.ExposedUntil)
                    {
                        s.Series++;
                        if(karaxAdvance) BeginClosing(ref s,now,true);
                        else if(s.Series>=3) BeginClosing(ref s,now,false);
                        else { s.Mode=KaraxMode.Recover;s.ModeAt=now; }
                    }
                    break;
                case KaraxMode.Recover:
                    if(now>=s.ModeAt+KaraxArena.RecoverTime) BeginSwing(ref s,now,players);
                    break;
                case KaraxMode.Closing: KaraxClosing(ref s,now);break;
            }
            TickStrikes(ref s,now,players);
            // A minion crushed by his black hole may have opened the melody meanwhile.
            if(s.Revealed==0 && s.Mode==KaraxMode.Gather && Karax.Value.Revealed!=0 && Karax.Value.Phase==s.Phase) { s.Revealed=1;s.MelodyAt=Karax.Value.MelodyAt; }
            Karax.Value=s;
        }

        void InitKarax(ref KaraxState s,double now)
        {
            var world=SectorWorld.Instance;
            Vector3 center=karaxSpawnRadius>0 ? karaxSpawnCenter : world.SurfacePoint(world.Position(Mathf.Max(0,HomeZone.Value)));
            float radius=karaxSpawnRadius>0 ? karaxSpawnRadius : world.KaraxArenaRadius(Mathf.Max(0,HomeZone.Value));
            int seed=unchecked(RunDirector.Instance.Seed.Value*31+(int)NetworkObjectId*7919);
            karaxRandom=new System.Random(seed);
            s=new KaraxState{Phase=1,Mode=KaraxMode.Gather,ModeAt=now,Seed=seed,Center=center,Radius=radius,WalkRadius=radius-2.5f,
                Spin=(float)(karaxRandom.NextDouble()*Math.PI*2)};
            StartMelody(ref s,1);
            karaxAdvance=false;karaxMinionWaveAt=now+2.2;karaxWalkTurnAt=now+12;
            ClearStrikes();ResetCombos(now,6.5f,true);
            ResetKaraxCarries();
        }

        void StartMelody(ref KaraxState s,int phase)
        {
            int group=RunDirector.Players.Length;
            KaraxRules.Melody(s.Seed,phase,karaxOrder,karaxRunes,group);
            int count=KaraxRules.PlanetsIn(phase,group);
            s.Song=new KaraxSong{Count=(byte)count,Order=KaraxRules.PackOrder(karaxOrder,count),Runes=KaraxRules.PackRunes(karaxRunes),
                Voices=(byte)KaraxCombos.Voices(KaraxPlayers().Length)};
            s.Revealed=0;s.Attempt=0;s.Series=0;s.Chain=0;s.Pulse=0;s.MelodyAt=0;
        }

        // Heroes fall, stand up and leave: the chords follow. An unanswered half of a chord goes out; its particles stay.
        void TickSong(ref KaraxState s,double now,int standing)
        {
            if(s.Mode!=KaraxMode.Gather) return;
            int voices=KaraxCombos.Voices(standing);
            if(standing>0 && voices!=s.Song.Voices) s.Song.SetVoices(voices);
            int lost=s.Song.Expire(now);
            if(lost<0) return;
            Vector3 at=KaraxArena.Projection(s,lost,now);
            SpawnKaraxMotes(at,s.Song.Rune(lost),KaraxRules.PerActivator);
            KaraxEventClientRpc(KaraxEvent.HalfLost,(byte)lost,0,at,0);
        }

        void TurnToward(Vector3 direction,float rate)
        {
            direction.y=0;
            if(direction.sqrMagnitude<.01f) return;
            transform.rotation=Quaternion.RotateTowards(transform.rotation,Quaternion.LookRotation(direction.normalized),rate*Time.deltaTime);
        }

        // A step of his body toward a goal, facing a given way (he walks sideways along the edge).
        void KaraxStep(Vector3 goal,float speed,Vector3 face,float turn)
        {
            TurnToward(face,turn);
            Vector3 d=Flat(goal-transform.position);float distance=d.magnitude;
            if(distance<.05f) return;
            Vector3 step=d/distance*Mathf.Min(speed*MoveSpeedFactor*Time.deltaTime,distance);
            var world=SectorWorld.Instance;
            // A giant: he strides over coffins and rocks (his legs step over them), only the landscape's edge stops him.
            Vector3 next=KaraxReach(transform.position,transform.position+step);
            if(Flat(next-transform.position).sqrMagnitude<1e-6f) { karaxWalkSign=-karaxWalkSign;return; }
            controller.enabled=false;transform.position=world.SurfacePoint(next,.05f);controller.enabled=true;
        }

        // How far along a straight line his body can go: props do not stop him, the edge of the floor does.
        static Vector3 KaraxReach(Vector3 from,Vector3 to)
        {
            var world=SectorWorld.Instance;
            Vector3 d=Flat(to-from);float length=d.magnitude;
            if(length<1e-4f) return from;
            Vector3 last=from;
            int steps=Mathf.Max(1,Mathf.CeilToInt(length/.5f));
            for(int i=1;i<=steps;i++)
            {
                Vector3 p=from+d*(i/(float)steps);
                if(!world.OnLandscape(p,1.2f) || world.SurfaceNormal(p).y<.6f) break;
                last=p;
            }
            return world.SurfacePoint(last);
        }

        // ------------------------------------------------------------------ gathering
        void KaraxGather(ref KaraxState s,double now,AstralPlayer[] players)
        {
            TickCombos(ref s,now,players);
            TrySnap(s,now,players);
            TryDevour(s,now,players);
            Vector3 toCenter=s.Center-transform.position;
            if(now<karaxStillUntil)
            {
                // He faces what he strikes at.
                Vector3 face=toCenter;double next=double.MaxValue;
                foreach(var k in KaraxStrikeList)
                {
                    if(now>k.At+.4 || k.At>next || k.Kind==KaraxAct.Comet || k.Kind==KaraxAct.Beam) continue;
                    next=k.At;
                    face=k.Kind==KaraxAct.Wave ? k.To : k.Kind==KaraxAct.Snap || k.Kind==KaraxAct.Well || k.Kind==KaraxAct.Planet ? k.To-transform.position :
                        k.Kind==KaraxAct.Devour ? KaraxArena.Projection(s,k.A,now)-transform.position : toCenter;
                }
                TurnToward(face,130);
            }
            else
            {
                if(now>=karaxWalkTurnAt) { karaxWalkSign=-karaxWalkSign;karaxWalkTurnAt=now+10+karaxRandom.NextDouble()*9; }
                Vector3 off=Flat(transform.position-s.Center);
                float angle=Mathf.Atan2(off.z,off.x)+karaxWalkSign*.45f;
                Vector3 goal=s.Center+new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle))*s.WalkRadius;
                KaraxStep(goal,KaraxArena.WalkSpeed*(.85f+.15f*s.Phase),toCenter,70);
            }
            // Minions come in waves until the window opens.
            if(now>=karaxMinionWaveAt && players.Length>0) SpawnKaraxWave(ref s,now,players);
        }

        void SpawnKaraxWave(ref KaraxState s,double now,AstralPlayer[] players)
        {
            // What the planets to light now ask for: both runes of a chord, or the next two planets.
            var song=s.Song;int first=song.Next(),second=song.Next(1);
            if(second<0 && song.Lit+song.Span<song.Count) second=song.Planet(song.Lit+song.Span);
            KaraxRune need=first>=0 ? song.Rune(first) : KaraxRune.None,later=second>=0 ? song.Rune(second) : KaraxRune.None;
            // A hero already holding that activator: ask for the next one first.
            foreach(var p in players)
            {
                var c=KaraxCarry.Unpack(p.KaraxLoad.Value);
                if(c.Activator && c.Rune==need && later!=KaraxRune.None) { need=later;later=KaraxRune.None;break; }
            }
            var wave=KaraxRules.Wave(s.Phase,players.Length,need,later,karaxWaveSerial++);
            var world=SectorWorld.Instance;int room=HomeZone.Value;
            var living=new int[4];
            int vacancies=wave.Length;
            foreach(var enemy in Live)
            {
                if(!enemy || !enemy.IsSpawned || enemy.Health.Value<=0 || enemy.HomeZone.Value!=room) continue;
                var rune=KaraxArena.RuneOf(enemy.Spec.Archetype);
                if(rune==KaraxRune.None) continue;
                living[(int)rune]++;
                vacancies--;
            }
            // Survivors count towards the wave. Even a full arena makes room for a missing melody rune.
            int arrivals=0;
            for(int i=0;i<wave.Length;i++)
            {
                int rune=(int)wave[i];
                if(living[rune]>0) { living[rune]--;continue; }
                if(vacancies<=0 && i!=0 && !(i==1 && later!=KaraxRune.None)) continue;
                wave[arrivals++]=wave[i];
                vacancies--;
            }
            Vector3 mine=Flat(transform.position-s.Center);
            float away=Mathf.Atan2(-mine.z,-mine.x);
            for(int i=0;i<arrivals;i++)
            {
                float a=away+(i-(arrivals-1)*.5f)*.55f+(float)(karaxRandom.NextDouble()-.5)*.3f;
                Vector3 wanted=s.Center+new Vector3(Mathf.Cos(a),0,Mathf.Sin(a))*(s.Radius-3.5f);
                var kind=KaraxArena.MinionOf(wave[i]);
                Vector3 p=world.FindOpenPoint(room,wanted,.8f);
                SpawnKaraxSummon(kind,p,Quaternion.LookRotation(Flat(s.Center-p).sqrMagnitude>.01f ? Flat(s.Center-p) : Vector3.forward),room);
            }
            karaxMinionWaveAt=now+6.1-.6*s.Phase;
        }

        internal static AstralEnemy SpawnKaraxSummon(EnemyArchetype kind,Vector3 at,Quaternion facing,int room)
        {
            var catalog=AstralSession.Instance.Catalog;
            int role=Array.FindIndex(catalog.Enemies,e=>e && e.Archetype==kind);
            if(role<0) return null;
            var go=Instantiate(AstralSession.Instance.EnemyPrefab,at,facing);
            var enemy=go.GetComponent<AstralEnemy>();
            enemy.RoleIndex=role;enemy.IsBoss=false;enemy.HomeZoneIndex=room;
            go.GetComponent<NetworkObject>().Spawn();
            return enemy;
        }

        // ------------------------------------------------------------------ particles
        void SpawnKaraxMotes(Vector3 at,KaraxRune rune,int count)
        {
            if(rune==KaraxRune.None) return;
            var s=Karax.Value;var world=SectorWorld.Instance;double now=Now;
            for(int i=0;i<count;i++)
            {
                float a=(float)(karaxRandom.NextDouble()*Math.PI*2),r=1.1f+(float)karaxRandom.NextDouble()*1.5f;
                Vector3 wanted=at+new Vector3(Mathf.Cos(a),0,Mathf.Sin(a))*r;
                Vector3 off=Flat(wanted-s.Center);
                if(off.magnitude>s.Radius-1.5f) wanted=s.Center+off.normalized*(s.Radius-1.5f);
                Vector3 to=world.SurfacePoint(world.ReachablePoint(at,wanted,.2f));
                KaraxMotes.Add(new KaraxMote{Id=++karaxMoteSerial,Rune=rune,State=KaraxMote.Loose,From=at+Vector3.up*1.1f,To=to,At=now+i*.06});
            }
            while(KaraxMotes.Count>KaraxArena.MaxMotes)
            {
                int oldest=-1;
                for(int i=0;i<KaraxMotes.Count;i++) if(KaraxMotes[i].State==KaraxMote.Loose) { oldest=i;break; }
                KaraxMotes.RemoveAt(oldest>=0 ? oldest : 0);
            }
        }

        void TickKaraxMotes(ref KaraxState s,double now,AstralPlayer[] players)
        {
            if(KaraxMotes==null || KaraxMotes.Count==0) return;
            karaxPicked.Clear();
            List<AstralEnemy> crystals=null;
            for(int i=KaraxMotes.Count-1;i>=0;i--)
            {
                var m=KaraxMotes[i];
                if(m.State==KaraxMote.Drawn)
                {
                    if(now>=m.At+KaraxArena.DrawTime) { m.State=KaraxMote.Held;KaraxMotes[i]=m; }
                    continue;
                }
                if(m.State!=KaraxMote.Loose || now<m.At+KaraxArena.MoteFlight) continue;
                bool taken=false;
                foreach(var p in players)
                {
                    if(karaxPicked.Contains(p)) continue;
                    Vector3 d=p.transform.position-m.To;
                    if(Mathf.Abs(d.y)>2.2f || new Vector2(d.x,d.z).magnitude>KaraxArena.MoteReach) continue;
                    var carry=KaraxCarry.Unpack(p.KaraxLoad.Value);
                    if(!KaraxRules.Pickup(ref carry,m.Rune)) continue;
                    p.KaraxLoad.Value=carry.Pack();
                    KaraxMotes.RemoveAt(i);karaxPicked.Add(p);taken=true;
                    KaraxEventClientRpc(carry.Activator ? KaraxEvent.Activator : KaraxEvent.Pickup,(byte)m.Rune,(byte)carry.Count,m.To,p.NetworkObjectId);
                    break;
                }
                if(taken) continue;
                crystals??=Live.Where(e=>e && e.IsSpawned && e.Health.Value>0 && e.Spec.Archetype==EnemyArchetype.KaraxCrystal && !e.Spawning).ToList();
                foreach(var c in crystals)
                {
                    if(FlatDistance(c.transform.position,m.To)>KaraxArena.CrystalPull) continue;
                    m.State=KaraxMote.Drawn;m.From=m.To;m.To=c.transform.position+Vector3.up*1.1f;m.At=now;m.Holder=c.NetworkObjectId;
                    KaraxMotes[i]=m;
                    break;
                }
            }
        }

        // A broken crystal gives its particles back.
        internal void ReleaseCrystal(AstralEnemy crystal)
        {
            if(KaraxMotes==null) return;
            var world=SectorWorld.Instance;double now=Now;Vector3 at=crystal.transform.position;
            for(int i=0;i<KaraxMotes.Count;i++)
            {
                var m=KaraxMotes[i];
                if(m.Holder!=crystal.NetworkObjectId || m.State==KaraxMote.Loose) continue;
                float a=(float)(karaxRandom.NextDouble()*Math.PI*2),r=1+(float)karaxRandom.NextDouble()*1.6f;
                m.State=KaraxMote.Loose;m.From=at+Vector3.up*1.2f;m.Holder=0;m.At=now+i%5*.05;
                m.To=world.SurfacePoint(world.ReachablePoint(at,at+new Vector3(Mathf.Cos(a),0,Mathf.Sin(a))*r,.2f));
                KaraxMotes[i]=m;
            }
        }

        internal void KaraxMinionFell(AstralEnemy minion)
        {
            var s=Karax.Value;
            if(s.Mode!=KaraxMode.Gather) return;
            SpawnKaraxMotes(minion.transform.position,KaraxArena.RuneOf(minion.Spec.Archetype),KaraxRules.PerMinion);
            if(s.Revealed==0)
            {
                s.Revealed=1;s.MelodyAt=Now+1.3;Karax.Value=s;
                KaraxEventClientRpc(KaraxEvent.Reveal,0,0,transform.position,0);
            }
        }

        void ResetKaraxCarries() { foreach(var p in RunDirector.Players) if(p) p.KaraxLoad.Value=0; }

        void DismissKaraxSummons()
        {
            foreach(var e in Live.ToArray())
                if(e && e.IsSpawned && e.Health.Value>0 && e.IsKaraxSummon) { e.karaxDismissed=true;e.Die(e.transform.position-transform.position); }
        }

        // ------------------------------------------------------------------ the melody's planets
        internal void KaraxDeposit(AstralPlayer player,int planet)
        {
            if(!IsServer || !IsKarax || Health.Value<=0 || planet<0 || planet>=KaraxRules.Planets) return;
            var s=Karax.Value;
            if(s.Mode!=KaraxMode.Gather) return;
            double now=Now;
            Vector3 projection=KaraxArena.Projection(s,planet,now);
            if(FlatDistance(player.transform.position,projection)>KaraxArena.ProjectionRadius+1.2f) return;
            var carry=KaraxCarry.Unpack(player.KaraxLoad.Value);
            var result=s.Song.Deposit(ref carry,planet,now,KaraxCombos.ChordTime(s.Phase));
            if(result==Astral.Core.KaraxDeposit.Lit || result==Astral.Core.KaraxDeposit.Completed || result==Astral.Core.KaraxDeposit.Half)
            {
                player.KaraxLoad.Value=carry.Pack();
                KaraxEventClientRpc(result==Astral.Core.KaraxDeposit.Half ? KaraxEvent.Half : KaraxEvent.Lit,(byte)planet,s.Song.Lit,projection,player.NetworkObjectId);
                if(result==Astral.Core.KaraxDeposit.Completed) BeginWindow(ref s,now);
                Karax.Value=s;
            }
            else if(result==Astral.Core.KaraxDeposit.WrongPlanet || result==Astral.Core.KaraxDeposit.WrongRune)
            {
                // The projection lashes out; the activator stays and lit planets keep their light.
                Hazard(new EnemyHazard{Kind=HazardKind.Wave,Origin=projection,At=now,Duration=.5f,Radius=KaraxArena.WrongWaveRadius,Speed=1.1f,Damage=KaraxArena.WrongDamage});
                KaraxEventClientRpc(KaraxEvent.Wrong,(byte)planet,(byte)result,projection,player.NetworkObjectId);
            }
        }

        internal void KaraxScatter(AstralPlayer player)
        {
            if(!IsServer) return;
            var carry=KaraxCarry.Unpack(player.KaraxLoad.Value);
            var rune=carry.Rune;
            if(KaraxRules.Scatter(ref carry)==0) return;
            player.KaraxLoad.Value=carry.Pack();
            KaraxEventClientRpc(KaraxEvent.Scatter,(byte)rune,0,player.transform.position+Vector3.up,player.NetworkObjectId);
        }

        [ClientRpc] void KaraxEventClientRpc(KaraxEvent kind,byte a,byte b,Vector3 point,ulong hero)
        {
            if(karaxVisual) karaxVisual.OnEvent(kind,a,b,point,hero);
        }

        // ------------------------------------------------------------------ the window
        void BeginWindow(ref KaraxState s,double now)
        {
            s.Mode=KaraxMode.Rally;s.ModeAt=now;s.Series=0;s.Chain=0;s.Pulse=0;
            ClearStrikes();
            karaxAdvance=false;
            DismissKaraxSummons();
            KaraxMotes.Clear();
            KaraxEventClientRpc(KaraxEvent.Window,0,0,transform.position,0);
            EnemySoundClientRpc(GameSound.EnemyWindup,transform.position+Vector3.up*4,ulong.MaxValue);
        }

        // Series 0..2; from the second phase several dashes run in a row, each at another hero.
        void BeginSwing(ref KaraxState s,double now,AstralPlayer[] players,bool chained=false)
        {
            s.Chain=(byte)(chained ? s.Chain+1 : 0);
            Vector3 pos=transform.position;
            AstralPlayer target=null;
            if(players.Length>0)
            {
                // The first swing of the window goes at the nearest hero, later ones at anyone.
                target=s.Series==0 && !chained ? players.OrderBy(p=>FlatDistance(p.transform.position,pos)).First() : players[karaxRandom.Next(players.Length)];
            }
            Vector3 to=target ? Flat(target.transform.position-pos) : Flat(s.Center-pos);
            float d=to.magnitude;Vector3 dir=d>.1f ? to/d : transform.forward;
            float length=Mathf.Clamp(d+1.5f,KaraxArena.DashMin,KaraxArena.DashMax);
            Vector3 end=pos+dir*length;
            Vector3 off=Flat(end-s.Center);
            if(off.magnitude>s.Radius-3.5f) end=s.Center+off.normalized*(s.Radius-3.5f);
            var world=SectorWorld.Instance;
            end=world.SurfacePoint(KaraxReach(pos,end),.05f);
            s.DashFrom=pos;s.DashTo=end;s.Mode=KaraxMode.Swing;s.ModeAt=now;s.DashAt=0;
            karaxDashStruck.Clear();
            if(s.Phase>=4 && !chained) PlanBeams(s,now);
            EnemySoundClientRpc(GameSound.EnemyWindup,pos+Vector3.up*4,target ? target.OwnerClientId : ulong.MaxValue);
        }

        void KaraxDash(ref KaraxState s,double now,AstralPlayer[] players)
        {
            float t=KaraxArena.DashProgress(s,now);
            Vector3 p=KaraxArena.DashPoint(s,t);
            if(t<1)
            {
                controller.enabled=false;transform.position=SectorWorld.Instance.SurfacePoint(p,.05f);controller.enabled=true;
                foreach(var hero in players)
                {
                    if(karaxDashStruck.Contains(hero.NetworkObjectId)) continue;
                    if(FlatDistance(hero.transform.position,transform.position)>KaraxArena.DashHalfWidth+.4f) continue;
                    karaxDashStruck.Add(hero.NetworkObjectId);
                    KaraxHurt(s,hero,KaraxArena.DashDamage,transform.position,true);
                }
                // Through a lit planet's projection: that planet answers with a pulse (once a window).
                if(s.Pulse==0)
                    for(int i=0;i<KaraxRules.Planets;i++)
                    {
                        if(!s.IsLit(i)) continue;
                        Vector3 proj=KaraxArena.Projection(s,i,now);
                        if(FlatDistance(proj,transform.position)>KaraxArena.DashHalfWidth*.75f+KaraxArena.ProjectionRadius*.5f) continue;
                        s.Pulse=1;s.PulsePlanet=(byte)i;
                        KaraxEventClientRpc(KaraxEvent.Pulse,(byte)i,0,proj,0);
                        break;
                    }
            }
            if(s.Chain+1<s.Dashes)
            {
                // He does not sink yet: the next strip is shown at once.
                if(now>=s.DashAt+KaraxArena.DashTime+KaraxArena.ChainPause) BeginSwing(ref s,now,players,true);
                return;
            }
            if(now<s.DashAt+KaraxArena.DashTime+KaraxArena.BrakeTime) return;
            float open=KaraxCombos.Open(s.Phase);
            if(s.Pulse==1) { open+=KaraxArena.PulseBonus;s.Pulse=2; }
            s.Mode=KaraxMode.Exposed;s.ModeAt=now;s.ExposedUntil=now+open;karaxRage=0;
            EnemySoundClientRpc(GameSound.EnemyStrike,transform.position+Vector3.up*2,ulong.MaxValue);
        }

        // Open, he still strikes: a ring when he falls, from the third phase comets on those who stand still.
        int karaxRage;
        void KaraxRage(in KaraxState s,double now,AstralPlayer[] players)
        {
            if(KaraxIdle || s.Phase<2 || players.Length==0) return;
            if(karaxRage==0)
            {
                karaxRage=1;karaxRings=0;
                LaunchKarax(s,KaraxAct.Ring,now,players);
            }
            if(karaxRage==1 && s.Phase>=3 && now>s.ModeAt+1.1)
            {
                karaxRage=2;
                foreach(var p in players) karaxComets[p.NetworkObjectId]=(now,s.Phase-1);
            }
        }

        void BeginClosing(ref KaraxState s,double now,bool advance)
        {
            s.Mode=KaraxMode.Closing;s.ModeAt=now;karaxComets.Clear();
            karaxClosingAdvance=advance;
        }

        void KaraxClosing(ref KaraxState s,double now)
        {
            Vector3 off=Flat(transform.position-s.Center);
            Vector3 ring=s.Center+(off.sqrMagnitude>.01f ? off.normalized : Vector3.forward)*s.WalkRadius;
            bool settled=now>=s.ModeAt+1.2 && (FlatDistance(ring,transform.position)<.8f || now>s.ModeAt+5);
            if(now>=s.ModeAt+1.2 && !settled) KaraxStep(ring,KaraxArena.ClosingSpeed,s.Center-transform.position,120);
            if(!settled) return;
            if(karaxClosingAdvance && s.Phase<KaraxRules.Phases)
            {
                s.Phase++;
                StartMelody(ref s,s.Phase);
                karaxAdvance=false;
                ResetKaraxCarries();
                KaraxMotes.Clear();
                KaraxEventClientRpc(KaraxEvent.Phase,s.Phase,s.Song.Count,transform.position,0);
            }
            else
            {
                // Three openings and the quarter still stands: the same melody again, half of it still lit.
                s.Attempt++;s.Song.Half=0;s.Song.Lit=(byte)KaraxCombos.Kept(s.Song.Count,s.Song.Voices);s.Series=0;s.Chain=0;s.Pulse=0;s.Revealed=1;s.MelodyAt=now+1.5;
                KaraxEventClientRpc(KaraxEvent.Retry,s.Phase,s.Song.Lit,transform.position,0);
            }
            s.Mode=KaraxMode.Gather;s.ModeAt=now;
            karaxMinionWaveAt=now+2;ClearStrikes();ResetCombos(now,5.5f-.5f*s.Phase,karaxClosingAdvance);
        }

        // Last phase: beams between projections during the swing and the dash. Never across the spot where he
        // will open, so the way to both of his sides is free when the shell opens.
        void PlanBeams(in KaraxState s,double now)
        {
            double until=now+KaraxArena.SwingLength(s)+KaraxArena.DashTime+KaraxArena.BrakeTime;
            int dashes=s.Dashes-1;
            until+=dashes*(KaraxCombos.Swing(s.Phase,true)+KaraxArena.DashTime+KaraxArena.ChainPause);
            var pairs=new List<(int,int)>();
            for(int a=0;a<KaraxRules.Planets;a++)
            for(int b=a+1;b<KaraxRules.Planets;b++)
            {
                Vector3 pa=KaraxArena.Projection(s,a,until),pb=KaraxArena.Projection(s,b,until);
                Vector3 qa=KaraxArena.Projection(s,a,now),qb=KaraxArena.Projection(s,b,now);
                float length=FlatDistance(pa,pb);
                if(length<5 || length>20) continue;
                if(KaraxArena.SegmentDistance(s.DashTo,pa,pb)<6.5f || KaraxArena.SegmentDistance(s.DashTo,qa,qb)<6.5f) continue;
                pairs.Add((a,b));
            }
            int count=Mathf.Min(3,pairs.Count);
            for(int i=0;i<count;i++)
            {
                int k=karaxRandom.Next(pairs.Count);var (a,b)=pairs[k];pairs.RemoveAt(k);
                KaraxStrikeList.Add(new KaraxStrike{Id=++karaxStrikeSerial,Kind=KaraxAct.Beam,A=(byte)a,B=(byte)b,Born=now,At=now+KaraxStrikes.BeamWarn,Until=until});
            }
        }

        // ------------------------------------------------------------------ death
        bool PresentKaraxDeath(Vector3 blow)
        {
            if(karaxVisual)
            {
                karaxVisual.Die(blow);karaxVisual=null;
                var local=AstralPlayer.Local;var view=Camera.main ? Camera.main.GetComponent<OrbitCamera>() : null;
                if(local && view && view.Target==local.transform && Vector3.Distance(local.transform.position,transform.position)<30) view.Shake(.25f,.9f,blow);
                return true;
            }
            if(minionVisual)
            {
                minionVisual.Die(blow);minionVisual=null;
                return true;
            }
            return false;
        }

        void OnKaraxDeath()
        {
            if(IsKarax) { DismissKaraxSummons();ResetKaraxCarries();ClearStrikes();return; }
            if(karaxDismissed) return;
            var boss=KaraxBoss;
            if(!boss) return;
            if(Spec.Archetype==EnemyArchetype.KaraxCrystal) boss.ReleaseCrystal(this);
            else boss.KaraxMinionFell(this);
        }
    }
}
