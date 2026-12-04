using System;
using System.Collections.Generic;
using System.Linq;
using Astral.Core;
using Unity.Netcode;
using UnityEngine;

namespace Astral
{
    // The Bent, the Watcher and the Maw (see AnomalyArena for the fight). The Watcher leads: on the server it runs the
    // whole fight and moves all three; every client draws it from the Watcher's replicated state (AnomalyVisual).
    public sealed partial class AstralEnemy
    {
        public readonly NetworkVariable<AnomalyState> Anomaly=new NetworkVariable<AnomalyState>();
        internal bool IsAnomaly => Spec.Archetype>=EnemyArchetype.AnomalyBent && Spec.Archetype<=EnemyArchetype.AnomalyMaw;
        internal bool LeadsAnomalies => Spec.Archetype==EnemyArchetype.AnomalyWatcher;
        internal int AnomalyIndex => (int)Spec.Archetype-(int)EnemyArchetype.AnomalyBent;
        internal static AstralEnemy AnomalyOf(AnomalyKind kind)
        {
            var archetype=EnemyArchetype.AnomalyBent+(int)kind;
            foreach(var e in Live) if(e && e.IsSpawned && e.Spec.Archetype==archetype && e.Health.Value>0 && !e.deathPresented) return e;
            return null;
        }
        internal static AstralEnemy AnomalyLead => AnomalyOf(AnomalyKind.Watcher);

        AnomalyVisual anomalyVisual;
        System.Random anomalyRandom;
        Vector3 anomalyCenter,anomalyAxis;float anomalyRadius;
        double anomalyNextStrike,anomalySinkSwap,anomalyHeard,anomalyNextHunt,anomalyNextMend;
        Vector3 anomalySinkTo,anomalyAnchor;
        int anomalyStrikes,anomalyBeat,anomalySeam,anomalyEnd=1,anomalyCross;
        // A miss leaves the same seam (I, II) or has the same pair cut again (IV).
        bool anomalyKeepSeams,anomalyRestore,anomalyFalling,anomalyShift,anomalyOwn;
        ulong anomalyLastHero=ulong.MaxValue;
        readonly HashSet<ulong> anomalyStruck=new HashSet<ulong>(),anomalyBitten=new HashSet<ulong>();
        readonly Dictionary<ulong,double> anomalyStung=new Dictionary<ulong,double>();
        readonly Dictionary<ulong,(double until,float taken)> anomalyWounds=new Dictionary<ulong,(double,float)>();
        readonly float[] anomalySeamLane=new float[2],anomalySeamAlong=new float[2];

        // RunDirector: the end site of a waste chute stage holds the three of them.
        internal static bool SpawnAnomalies(SectorWorld world,int room,RunFloorState floor)
        {
            if(!AnomalyArena.Hosts(world,floor)) return false;
            var catalog=AstralSession.Instance.Catalog;
            if(AnomalyLead) return true;   // they are already here
            for(int i=0;i<AnomalyRules.Count;i++)
                if(Array.FindIndex(catalog.Enemies,e=>e && e.Archetype==EnemyArchetype.AnomalyBent+i)<0) return false;
            Vector3 entry=-world.SortingAxis(room);
            var s=new AnomalyState{Center=world.SurfacePoint(world.Position(room)),Axis=-entry,Radius=world.KaraxArenaRadius(room)};
            // The Watcher already stands in the middle; the Bent rises behind the rail, the Maw comes in from the side.
            Vector3[] spots={AnomalyArena.At(s,s.Radius*.35f,-(s.Radius-2.5f)),AnomalyArena.At(s,2.5f,0),AnomalyArena.At(s,s.Radius*.45f,s.Radius*.75f)};
            for(int i=0;i<AnomalyRules.Count;i++)
            {
                var go=Instantiate(AstralSession.Instance.EnemyPrefab,spots[i]+Vector3.up*.05f,Quaternion.LookRotation(entry));
                var enemy=go.GetComponent<AstralEnemy>();
                enemy.RoleIndex=Array.FindIndex(catalog.Enemies,e=>e && e.Archetype==EnemyArchetype.AnomalyBent+i);
                enemy.IsBoss=true;enemy.HomeZoneIndex=room;
                enemy.anomalyCenter=s.Center;enemy.anomalyRadius=s.Radius;enemy.anomalyAxis=s.Axis;
                go.GetComponent<NetworkObject>().Spawn();
            }
            return true;
        }

        bool ConfigureAnomaly()
        {
            if(!IsAnomaly)
            {
                if(anomalyVisual) { Destroy(anomalyVisual);anomalyVisual=null; }
                return false;
            }
            body.localScale=Vector3.one;body.localRotation=Quaternion.identity;body.localPosition=Vector3.up;
            if(!bodyRenderer) { bodyRenderer=body.GetComponent<Renderer>();bodyRenderer.material=CosmicVisuals.Material(Spec.Tint); }
            bodyRenderer.enabled=false;
            if(warning) warning.enabled=false;
            if(beam) beam.enabled=false;
            if(cemeteryVisual) cemeteryVisual.Configure(Spec.Archetype,1,0);
            if(biomeVisual) biomeVisual.Configure(Spec.Archetype,1,0);
            bool maw=Spec.Archetype==EnemyArchetype.AnomalyMaw;
            controller.radius=maw ? 1.1f : .85f;controller.height=maw ? 2.6f : 4.6f;controller.center=Vector3.up*controller.height*.5f;controller.stepOffset=.4f;
            if(!anomalyVisual) anomalyVisual=gameObject.AddComponent<AnomalyVisual>();
            anomalyVisual.Bind(this);
            if(IsClient && LeadsAnomalies) AnomalyMusic.Ensure();
            return true;
        }

        // ------------------------------------------------------------------ bodies and damage
        Vector3 AnomalyCenterPoint => transform.position+Vector3.up*(Spec.Archetype==EnemyArchetype.AnomalyMaw ? 1.8f : 2.4f);
        const int AnomalyBodyCount=3;
        bool AnomalyWeaponBody(int index,out Vector3 center,out float radius)
        {
            center=AnomalyCenterPoint;radius=1.2f;
            var lead=AnomalyLead;if(!lead) return index==0;
            var s=lead.Anomaly.Value;
            Vector3 p=transform.position,up=Vector3.up,fwd=transform.forward;
            switch((AnomalyKind)AnomalyIndex)
            {
                case AnomalyKind.Bent:
                    if(index==0) { center=p+up*(s.Mode==AnomalyMode.Open ? 1.7f : 2.3f);radius=1.35f;return true; }
                    if(index==1) { center=p+up*.9f;radius=.95f;return true; }
                    return false;
                case AnomalyKind.Watcher:
                    if(AnomalyArena.Sunk(s,Now)>.6f) return false;
                    center=p+up*(index==0 ? 2.4f : 1f);radius=index==0 ? 1.15f : 1;return index<2;
                default:
                    if(AnomalyActs.Under(s.MawAct,Now)>.5f) return false;
                    float low=s.Mode==AnomalyMode.Rest ? .9f : s.Mode==AnomalyMode.Open ? 1.25f : 1.75f;
                    center=p+up*low+fwd*(index==0 ? 1.9f : index==1 ? 0 : -1.8f);radius=index==2 ? .95f : 1.4f;return true;
            }
        }

        // What a hit leaves on the bar: covered, bare or guarded; never past the phase's mark.
        float AnomalyDamage(float amount,AstralPlayer attacker,Vector3? origin,out bool covered)
        {
            covered=false;
            var lead=AnomalyLead;
            if(!lead) return 0;
            var s=lead.Anomaly.Value;
            if(s.Phase==0) return 0;
            if(!origin.HasValue && attacker) origin=attacker.transform.position;
            var maw=AnomalyOf(AnomalyKind.Maw);
            float share=AnomalyArena.Share(s,AnomalyIndex,transform.position,lead.transform.position,maw ? maw.transform.position : lead.transform.position,origin,Now);
            covered=share<.5f;
            return AnomalyRules.Clamp(Health.Value,Mathf.Max(1,HealthCap.Value),s.Phase,amount*share);
        }

        // ------------------------------------------------------------------ the tick
        void TickAnomalyKind()
        {
            var lead=LeadsAnomalies ? this : AnomalyLead;
            if(lead && lead.Anomaly.Value.Phase>0)
            {
                // Nobody is held by a body that rushes past or sinks away.
                var view=lead.Anomaly.Value;
                bool solid=Spec.Archetype==EnemyArchetype.AnomalyMaw ?
                    view.Lunge==0 && view.MawAct.Kind!=AnomalyAct.Dive && (view.Mode==AnomalyMode.Open || view.Mode==AnomalyMode.Rest || view.Mode==AnomalyMode.Skirmish || view.Mode==AnomalyMode.Ignite) :
                    !LeadsAnomalies || AnomalyArena.Sunk(view,Now)<.05f;
                if(controller.enabled!=solid) controller.enabled=solid;
            }
            if(!IsServer || Health.Value<=0 || !RunDirector.Instance || !SectorWorld.Instance) return;
            if(RunDirector.Ended(RunDirector.Instance.Phase.Value) || Spawning) return;
            TickDecay(Time.time);
            if(!IsSpawned || Health.Value<=0 || !LeadsAnomalies) return;
            var bent=AnomalyOf(AnomalyKind.Bent);var maw=AnomalyOf(AnomalyKind.Maw);
            if(!bent || !maw) return;
            double now=Now;
            var s=Anomaly.Value;
            if(s.Phase==0) InitAnomalies(ref s,now);
            var players=KaraxPlayers();
            TickBars(ref s,now,bent,maw);
            TickSink(now);
            StingSeams(s,now,players);
            TickAttacks(ref s,now,maw,players);
            TickActs(ref s,now,bent,maw,players);
            switch(s.Mode)
            {
                case AnomalyMode.Intro: AnomalyIntro(ref s,now,bent,maw,players);break;
                case AnomalyMode.Skirmish: AnomalySkirmish(ref s,now,bent,maw,players);break;
                case AnomalyMode.Carve: AnomalyCarve(ref s,now,bent,maw,players);break;
                case AnomalyMode.Ignite: AnomalyIgnite(ref s,now,maw,players);break;
                case AnomalyMode.Mark: AnomalyMark(ref s,now,maw,players);break;
                case AnomalyMode.Charge: AnomalyCharge(ref s,now,maw,players);break;
                case AnomalyMode.Rest: AnomalyRest(ref s,now,maw,players);break;
                case AnomalyMode.Open:
                    if(now>=s.Until && !s.Busy && anomalyChain.Count==0) { ClearSeams(ref s);BeginSkirmish(ref s,now); }
                    else OpenFight(ref s,now,bent,maw,players);
                    break;
                case AnomalyMode.Turn:
                    foreach(var e in new[]{this,bent,maw}) e.TurnToward(s.Center-e.transform.position,60);
                    if(now>=s.Until) { s.Phase++;s.Floors=0;BeginSkirmish(ref s,now); }
                    break;
                case AnomalyMode.Finale:
                    if(now>=s.Until) { Anomaly.Value=s;BreakBond(bent,maw);return; }
                    break;
            }
            Anomaly.Value=s;
        }

        void InitAnomalies(ref AnomalyState s,double now)
        {
            var world=SectorWorld.Instance;int room=Mathf.Max(0,HomeZone.Value);
            anomalyRandom=new System.Random(unchecked(RunDirector.Instance.Seed.Value*31+(int)NetworkObjectId*7919));
            float radius=anomalyRadius>0 ? anomalyRadius : world.KaraxArenaRadius(room);
            s=new AnomalyState{Phase=1,Mode=AnomalyMode.Intro,ModeAt=now,Until=now+AnomalyArena.IntroTime,
                Center=anomalyRadius>0 ? anomalyCenter : world.SurfacePoint(world.Position(room)),
                Axis=anomalyRadius>0 ? anomalyAxis : Flat(transform.forward).normalized,Radius=radius,Gap=AnomalyArena.LaneGap(radius),SinkAt=-100};
            anomalyKeepSeams=anomalyRestore=anomalyFalling=false;
        }

        // A step of one of them: props do not stop it, the edge of the floor does.
        void AnomalyStep(Vector3 goal,float speed,Vector3 face,float turn)
        {
            TurnToward(face,turn);
            Vector3 d=Flat(goal-transform.position);float distance=d.magnitude;
            if(distance<.06f || speed<=0) return;
            AnomalyPlace(KaraxReach(transform.position,transform.position+d/distance*Mathf.Min(speed*Time.deltaTime,distance)));
        }
        void AnomalyPlace(Vector3 point)
        {
            bool on=controller.enabled;
            controller.enabled=false;transform.position=SectorWorld.Instance.SurfacePoint(point,.05f);controller.enabled=on;
        }
        static AstralPlayer ClosestTo(Vector3 point,AstralPlayer[] players)
        {
            AstralPlayer best=null;float d=float.MaxValue;
            foreach(var p in players) { float k=FlatDistance(p.transform.position,point);if(k<d) { d=k;best=p; } }
            return best;
        }
        static float Clearance(AstralPlayer p) => p.transform.position.y-SectorWorld.Instance.HeightAt(p.transform.position);
        void AnomalyHit(AstralPlayer p,float damage,Vector3 from) { if(anomalyStruck.Add(p.NetworkObjectId)) Wound(p,damage,from); }
        // Every blow of the three grows with the phase; of those that land together only the heaviest counts.
        void Wound(AstralPlayer p,float damage,Vector3 from)
        {
            bool fresh=!anomalyWounds.TryGetValue(p.NetworkObjectId,out var last) || Now>=last.until;
            float blow=AnomalyRules.Blow(fresh ? 0 : last.taken,damage*AnomalyRules.Might(Anomaly.Value.Phase)),before=p.Health.Value;
            if(blow<=0) return;
            p.ReceiveDamage(blow,from);
            if(p.Health.Value<before) anomalyWounds[p.NetworkObjectId]=fresh ? (Now+AnomalyRules.Mercy,blow) : (last.until,last.taken+blow);
        }
        // A hero to turn to; another one than this, if there is one.
        AstralPlayer Prey(AstralPlayer[] players,ulong not=0)
        {
            var others=players.Where(p=>p.NetworkObjectId!=not).ToArray();
            return others.Length>0 ? others[anomalyRandom.Next(others.Length)] : players[anomalyRandom.Next(players.Length)];
        }
        static AstralPlayer Hero(AstralPlayer[] players,ulong id) { foreach(var p in players) if(p.NetworkObjectId==id) return p;return null; }

        // ------------------------------------------------------------------ the bars
        void TickBars(ref AnomalyState s,double now,AstralEnemy bent,AstralEnemy maw)
        {
            var balance=AnomalyRules.Balance(s.Linked!=0,Percent(bent),Percent(this),Percent(maw),s.Phase);
            if(balance.Linked!=(s.Linked!=0)) AnomalyEventClientRpc(balance.Linked ? AnomalyEvent.Link : AnomalyEvent.Release,balance.Open,transform.position);
            s.Linked=(byte)(balance.Linked ? 1 : 0);s.OpenMask=balance.Open;s.GuardMask=balance.Guarded;
            int floors=(OnMark(bent,s.Phase) ? 1 : 0)|(OnMark(this,s.Phase) ? 2 : 0)|(OnMark(maw,s.Phase) ? 4 : 0);
            if((floors&~s.Floors)!=0) AnomalyEventClientRpc(AnomalyEvent.Floor,(byte)floors,transform.position);
            s.Floors=(byte)floors;
            // Under a borrowed guard wounds close.
            float mend=AnomalyRules.Mend(s.Phase);
            if(s.Linked==0 || mend<=0 || s.Mode==AnomalyMode.Turn || now<anomalyNextMend) return;
            anomalyNextMend=now+.5;
            foreach(var e in new[]{bent,this,maw})
                if((s.GuardMask&(1<<e.AnomalyIndex))!=0) e.Health.Value=Mathf.Min(e.HealthCap.Value,e.Health.Value+e.HealthCap.Value*mend*.005f);
        }
        static float Percent(AstralEnemy e) => 100*e.Health.Value/Mathf.Max(1,e.HealthCap.Value);
        static bool OnMark(AstralEnemy e,int phase) => AnomalyRules.AtFloor(e.Health.Value,Mathf.Max(1,e.HealthCap.Value),phase);

        // ------------------------------------------------------------------ the Watcher's shadow walk
        void Sink(ref AnomalyState s,double now,Vector3 to)
        {
            if(now<s.SinkAt+AnomalyArena.SinkTime || FlatDistance(to,transform.position)<1.5f) return;
            s.SinkAt=now;anomalySinkSwap=now+AnomalyArena.SinkTime*.5;anomalySinkTo=to;
        }
        void TickSink(double now)
        {
            if(anomalySinkSwap<=0 || now<anomalySinkSwap) return;
            anomalySinkSwap=0;AnomalyPlace(anomalySinkTo);
        }

        // ------------------------------------------------------------------ entrance and single attacks
        void AnomalyIntro(ref AnomalyState s,double now,AstralEnemy bent,AstralEnemy maw,AstralPlayer[] players)
        {
            var hero=ClosestTo(s.Center,players);
            Vector3 at=hero ? hero.transform.position : s.Center-s.Axis*s.Radius;
            TurnToward(at-transform.position,90);
            double age=now-s.ModeAt;
            if(age>1.2) bent.AnomalyStep(AnomalyArena.At(s,3.5f,-s.Gap),3.4f,at-bent.transform.position,120);
            // It glides over the grating and turns across the way in.
            if(age>.5) maw.AnomalyStep(AnomalyArena.At(s,-1.5f,3),6,age<2.8 ? AnomalyArena.At(s,-1.5f,-9)-maw.transform.position : at-maw.transform.position,150);
            if(now>=s.Until) BeginSkirmish(ref s,now);
        }

        void BeginSkirmish(ref AnomalyState s,double now)
        {
            s.Locked=0;
            // All three on the mark and no attack running: the next phase (the last one ends with a charge).
            if(s.Floors==7 && s.Phase<AnomalyRules.Phases)
            {
                ClearSeams(ref s);
                s.Mode=AnomalyMode.Turn;s.ModeAt=now;s.Until=now+AnomalyArena.TurnTime;
                AnomalyEventClientRpc(AnomalyEvent.Phase,(byte)(s.Phase+1),transform.position);
                return;
            }
            s.Mode=AnomalyMode.Skirmish;s.ModeAt=now;
            anomalyStrikes=anomalyKeepSeams || anomalyRestore ? 1 : 4;
            anomalyNextStrike=now+AnomalyRules.Pause(s.Phase)+.3;
        }

        void AnomalySkirmish(ref AnomalyState s,double now,AstralEnemy bent,AstralEnemy maw,AstralPlayer[] players)
        {
            var hero=ClosestTo(transform.position,players);
            if(!hero) return;
            Vector3 at=hero.transform.position;
            if(s.Lines==0) TurnToward(at-transform.position,140);
            MawProwls(s,now,maw,hero);
            if(s.Hand==0 && s.Slashes==0 && !s.BentAct.On && s.WatcherAct.Kind!=AnomalyAct.Eclipse)
            {
                var prey=ClosestTo(bent.transform.position,players);
                Vector3 off=Flat(bent.transform.position-prey.transform.position);
                off=off.sqrMagnitude>.1f ? off.normalized : -bent.transform.forward;
                Vector3 goal=prey.transform.position+off*7;
                if(FlatDistance(goal,transform.position)<3.2f) goal+=Vector3.Cross(Vector3.up,off)*4;
                bent.AnomalyStep(goal,FlatDistance(goal,bent.transform.position)>1 ? 3.2f : 0,prey.transform.position-bent.transform.position,100);
            }
            if(s.Busy || anomalyChain.Count>0) { anomalyNextStrike=now+AnomalyRules.Pause(s.Phase);return; }
            if(now<anomalyNextStrike) return;
            if(anomalyStrikes>0)
            {
                // The Watcher's line, a chain of their own attacks, the Maw's lunge, another chain. From the second phase
                // they strike two at a time, at different heroes if there are any; in the last one Delin's cuts join in.
                bool line=anomalyStrikes==4,pair=s.Phase>=2;
                if(anomalyStrikes--%2==1) { BeginChain(ref s,now,false,bent,maw,players);return; }
                var first=Prey(players);
                if(line || s.Phase>=4) BeginLine(ref s,now,first,s.Phase>=4 ? 5 : s.Phase>=2 ? 3 : 1);
                if(!line || pair) BeginLunge(ref s,now,maw,(players.Length>1 ? Prey(players,first.NetworkObjectId) : hero).transform.position);
                // One after another, so that every blow has its own way out.
                if(s.Lines>0 && s.Lunge!=0) s.LungeAt=s.LineAt+.5;
                if(s.Phase>=4 && !line) { BeginSlashes(ref s,now,players);s.SlashAt=s.LungeAt+.6; }
            }
            else if(anomalyKeepSeams) { if(s.Dark) BeginIgnite(ref s,now);else BeginMark(ref s,now,players); }
            else BeginCarve(ref s,now);
        }
        // The Maw keeps itself between the Watcher and the nearest hero.
        void MawProwls(in AnomalyState s,double now,AstralEnemy maw,AstralPlayer hero)
        {
            if(s.Lunge!=0 || s.Bite!=0 || s.MawAct.On || s.WatcherAct.Kind==AnomalyAct.Eclipse) return;
            Vector3 at=hero.transform.position,to=Flat(at-transform.position);float far=to.magnitude;to=far>.1f ? to/far : transform.forward;
            Vector3 sway=Vector3.Cross(Vector3.up,to)*Mathf.Sin((float)(now%1000)*1.1f)*3;
            maw.AnomalyStep(transform.position+to*Mathf.Clamp(far-4.5f,2.6f,7)+sway,6.2f,at-maw.transform.position,170);
        }

        // ------------------------------------------------------------------ attacks; any of them may run together
        // Two lines, each at its own hero.
        void BeginTwin(ref AnomalyState s,double now,AstralPlayer first,AstralPlayer second)
        {
            BeginLine(ref s,now,first,2);
            Vector3 d=Flat(second.transform.position-transform.position);
            s.Twin=1;s.LineDir2=d.sqrMagnitude>.1f ? d.normalized : s.LineDir;
            Vector3 between=s.LineDir+s.LineDir2;
            if(between.sqrMagnitude>.1f) transform.rotation=Quaternion.LookRotation(between);
        }
        void BeginLine(ref AnomalyState s,double now,AstralPlayer target,int count)
        {
            // The eyes flash and the lines are fixed at once.
            s.Twin=0;
            Vector3 d=Flat(target.transform.position-transform.position);d=d.sqrMagnitude>.1f ? d.normalized : Flat(transform.forward).normalized;
            s.LineFrom=transform.position;s.LineDir=d;s.Lines=(byte)count;s.LineAt=now+AnomalyArena.LineWindup;
            transform.rotation=Quaternion.LookRotation(d);
            EnemySoundClientRpc(GameSound.EnemyWindup,transform.position+Vector3.up*4,target.OwnerClientId);
        }
        void BeginLunge(ref AnomalyState s,double now,AstralEnemy maw,Vector3 target)
        {
            Vector3 from=maw.transform.position,d=Flat(target-from);
            float length=Mathf.Clamp(d.magnitude+1.5f,4,AnomalyArena.LungeMax);d=d.sqrMagnitude>.1f ? d.normalized : Flat(maw.transform.forward).normalized;
            s.Lunge=1;s.LungeFrom=from;s.LungeTo=KaraxReach(from,from+d*length);s.LungeAt=now+AnomalyArena.LungeWindup;
            anomalyStruck.Clear();
            EnemySoundClientRpc(GameSound.EnemyWindup,from+Vector3.up*2,ulong.MaxValue);
        }
        void BeginBite(ref AnomalyState s,double now,AstralEnemy maw,Vector3 target)
        {
            Vector3 d=Flat(target-maw.transform.position);float far=d.magnitude;d=far>.1f ? d/far : Flat(maw.transform.forward).normalized;
            s.Bite=1;s.BitePoint=SectorWorld.Instance.SurfacePoint(maw.transform.position+d*Mathf.Clamp(far,1.6f,3.4f));s.BiteAt=now+AnomalyArena.BiteWindup;
            EnemySoundClientRpc(GameSound.EnemyWindup,maw.transform.position+Vector3.up*2,ulong.MaxValue);
        }
        // One cut under each of two heroes, or a cross under a single one.
        void BeginSlashes(ref AnomalyState s,double now,AstralPlayer[] players)
        {
            int first=anomalyRandom.Next(players.Length);float turn=(float)anomalyRandom.NextDouble()*180;
            Vector3 a=players[first].transform.position,b=players[(first+1)%players.Length].transform.position;
            Cut(a,turn,out s.SlashA0,out s.SlashB0);Cut(b,turn+90,out s.SlashA1,out s.SlashB1);
            s.Slashes=2;s.SlashAt=now+AnomalyArena.SlashWindup;
            EnemySoundClientRpc(GameSound.EnemyWindup,a+Vector3.up*2,players[first].OwnerClientId);
        }
        static void Cut(Vector3 at,float turn,out Vector3 a,out Vector3 b)
        {
            Vector3 d=Quaternion.AngleAxis(turn,Vector3.up)*Vector3.forward*AnomalyArena.SlashReach;
            a=SectorWorld.Instance.SurfacePoint(at-d);b=SectorWorld.Instance.SurfacePoint(at+d);
        }

        void TickAttacks(ref AnomalyState s,double now,AstralEnemy maw,AstralPlayer[] players)
        {
            if(s.Lines>0 && now>=s.LineAt)
            {
                anomalyBitten.Clear();
                int through0=0,through1=0;
                // A line loosed while the seam was still being drawn only keeps the heroes busy.
                bool lights=s.Mode!=AnomalyMode.Carve && (s.Mode!=AnomalyMode.Ignite || s.LineAt-AnomalyArena.LineWindup>=s.ModeAt-.01);
                for(int k=0;k<s.Lines;k++)
                {
                    Vector3 to=AnomalyArena.LineEnd(s,k,s.Lines);
                    foreach(var p in players)
                        if(KaraxArena.SegmentDistance(p.transform.position,s.LineFrom,to)<=AnomalyArena.LineHalf+.35f && Clearance(p)<2.2f && anomalyBitten.Add(p.NetworkObjectId))
                            Wound(p,AnomalyArena.LineDamage,s.LineFrom);
                    for(int i=0;i<s.Seams;i++)
                        if(lights && s.Whole(i) && !s.IsLit(i) && AnomalyArena.Lights(s,i,s.LineFrom,to)) { if(i==0) through0++;else through1++; }
                }
                // A dark seam the line runs through catches fire; a lone one asks for both lines of a double volley.
                int wanted=AnomalyRules.LinesToLight(s.Twin!=0 ? 2 : 1,s.Seams),caught=0;
                for(int i=0;i<s.Seams;i++)
                {
                    int through=i==0 ? through0 : through1;Vector3 mid=(s.A(i)+s.B(i))*.5f;
                    if(through==0) continue;
                    if(through<wanted) { AnomalyEventClientRpc(AnomalyEvent.Half,(byte)i,mid);continue; }
                    caught++;s.Lit|=(byte)(1<<i);s.LitAt=now;
                    AnomalyEventClientRpc(AnomalyEvent.Lit,(byte)i,mid);
                }
                float cool=AnomalyRules.Cool(s.Phase,AnomalyRules.Pairs(s.Phase,players.Length));
                if(caught>0) s.CoolAt=cool>0 && s.Dark ? now+cool : 0;
                AnomalyEventClientRpc(AnomalyEvent.Line,s.Lines,s.LineFrom+s.LineDir*6);
                s.Lines=0;
            }
            if(s.Slashes>0 && now>=s.SlashAt)
            {
                foreach(var p in players)
                    if(Mathf.Min(KaraxArena.SegmentDistance(p.transform.position,s.SlashA0,s.SlashB0),KaraxArena.SegmentDistance(p.transform.position,s.SlashA1,s.SlashB1))<=AnomalyArena.SlashHalf+.25f && Clearance(p)<1.4f)
                        Wound(p,AnomalyArena.SlashDamage,p.transform.position);
                AnomalyEventClientRpc(AnomalyEvent.Slash,0,(s.SlashA0+s.SlashB0)*.5f);
                s.Slashes=0;
            }
            if(s.Bite!=0)
            {
                maw.TurnToward(s.BitePoint-maw.transform.position,420);
                if(now>=s.BiteAt)
                {
                    foreach(var p in players)
                        if(FlatDistance(p.transform.position,s.BitePoint)<=AnomalyArena.BiteRadius && Clearance(p)<3) Wound(p,AnomalyArena.BiteDamage,maw.transform.position);
                    AnomalyEventClientRpc(AnomalyEvent.Bite,0,s.BitePoint);
                    s.Bite=0;
                }
            }
            if(s.Lunge==0) return;
            maw.TurnToward(s.LungeTo-s.LungeFrom,360);
            if(now<s.LungeAt) return;
            if(anomalyHeard!=s.LungeAt) { anomalyHeard=s.LungeAt;AnomalyEventClientRpc(AnomalyEvent.Lunge,0,s.LungeFrom); }
            float t=Mathf.Clamp01((float)(now-s.LungeAt)/AnomalyArena.LungeTime);
            Vector3 before=maw.transform.position;
            maw.AnomalyPlace(Vector3.Lerp(s.LungeFrom,s.LungeTo,t*(2-t)));
            SweepMaw(maw,before,AnomalyArena.LungeHalf,AnomalyArena.LungeDamage,players);
            if(t>=1) s.Lunge=0;
        }
        void SweepMaw(AstralEnemy maw,Vector3 before,float half,float damage,AstralPlayer[] players)
        {
            Vector3 ahead=maw.transform.position+maw.transform.forward*1.4f;
            foreach(var p in players)
                if(KaraxArena.SegmentDistance(p.transform.position,before,ahead)<=half+.35f && Clearance(p)<3) AnomalyHit(p,damage,before);
        }

        // The common window: their weak spots are bare and they fight for their lives. Four beats in turn, the last one
        // (from the third phase every second one) is struck by two of them at once.
        void OpenFight(ref AnomalyState s,double now,AstralEnemy bent,AstralEnemy maw,AstralPlayer[] players)
        {
            if(players.Length==0) return;
            var close=ClosestTo(maw.transform.position,players);
            if(s.Lines==0) TurnToward(ClosestTo(transform.position,players).transform.position-transform.position,90);
            if(s.Lunge==0 && s.Bite==0 && !s.MawAct.On) maw.TurnToward(close.transform.position-maw.transform.position,100);
            if(!s.BentAct.On) bent.TurnToward(ClosestTo(bent.transform.position,players).transform.position-bent.transform.position,70);
            if(s.Busy || anomalyChain.Count>0) { anomalyNextStrike=now+AnomalyRules.Pause(s.Phase)*.7;return; }
            if(now<anomalyNextStrike || now>s.Until-1.1) return;
            var hero=players[anomalyRandom.Next(players.Length)];
            if(players.Length>1) close=Prey(players,hero.NetworkObjectId);   // the Maw takes somebody else
            // Every second beat is one of their own attacks; from the second phase somebody else strikes into it.
            if((anomalyOwn=!anomalyOwn) && now<s.Until-2.6)
            {
                var act=BeginChain(ref s,now,true,bent,maw,players);
                if(s.Phase<2 || anomalyChain.Count>0) return;
                if(act==AnomalyAct.Wave || act==AnomalyAct.Copies) BeginBite(ref s,now,maw,close.transform.position);
                else if(act==AnomalyAct.Storm || act==AnomalyAct.Breath) BeginLine(ref s,now,hero,3);
                return;
            }
            int beat=anomalyBeat++%4;
            bool pair=beat==3 || s.Phase>=2 && beat==1 || s.Phase>=3;
            if(pair && anomalyBeat%8<4)
            {
                // A fan with the hero on its middle line, and the Maw leaps into one of the gaps beside it.
                BeginLine(ref s,now,hero,s.Phase>=3 ? 5 : 3);
                if(close!=hero) { BeginLunge(ref s,now,maw,close.transform.position);return; }
                Vector3 off=hero.transform.position-transform.position;
                BeginLunge(ref s,now,maw,transform.position+Quaternion.AngleAxis(AnomalyArena.LineSpread*.5f*(anomalyRandom.Next(2)*2-1),Vector3.up)*off);
                return;
            }
            if(beat==1 || pair) BeginSlashes(ref s,now,players);
            if(beat==2 && !pair) BeginLine(ref s,now,hero,s.Phase>=3 ? 5 : 3);
            if(beat==0 || pair)
            {
                if(FlatDistance(close.transform.position,maw.transform.position)<4.5f) BeginBite(ref s,now,maw,close.transform.position);
                else BeginLunge(ref s,now,maw,close.transform.position);
            }
        }

        // ------------------------------------------------------------------ seams
        void ClearSeams(ref AnomalyState s) { s.Seams=s.Shown=s.Torn=s.Lit=0;s.Hand=0;s.Locked=0;s.Charge=s.Turned=0;s.CoolAt=0;anomalyKeepSeams=anomalyRestore=false; }

        void StingSeams(in AnomalyState s,double now,AstralPlayer[] players)
        {
            if(s.Shown==0 || s.Mode==AnomalyMode.Open || s.Mode==AnomalyMode.Finale || now<s.ShownAt+.35) return;
            for(int i=0;i<s.Seams;i++)
            {
                if(!s.Whole(i) || !s.IsLit(i)) continue;   // a dark one is cold
                foreach(var p in players)
                {
                    Vector3 feet=p.transform.position;
                    if(KaraxArena.SegmentDistance(feet,s.A(i),s.B(i))>AnomalyArena.SeamReach || Clearance(p)>.45f) continue;   // jumped it
                    if(anomalyStung.TryGetValue(p.NetworkObjectId,out double until) && now<until) continue;
                    anomalyStung[p.NetworkObjectId]=now+AnomalyArena.SeamRest;
                    Wound(p,AnomalyArena.SeamDamage,feet);
                    AnomalyEventClientRpc(AnomalyEvent.Sting,(byte)i,feet);
                }
            }
        }

        void PlanSeams(ref AnomalyState s)
        {
            float g=s.Gap,along=(float)anomalyRandom.NextDouble()*3-1.5f;
            int side=anomalyRandom.Next(2)*2-1;
            anomalyEnd=anomalyRandom.Next(2)*2-1;
            switch(s.Phase)
            {
                case 1: anomalySeamLane[0]=0;anomalySeamAlong[0]=along;break;
                case 2: anomalySeamLane[0]=side*g;anomalySeamAlong[0]=along;break;
                case 3:
                    anomalySeamLane[0]=0;anomalySeamLane[1]=side*g;
                    anomalySeamAlong[0]=along;anomalySeamAlong[1]=along*.5f;break;
                default:
                    anomalySeamLane[0]=anomalySeamLane[1]=anomalyRandom.Next(3)*g-g;
                    anomalySeamAlong[0]=-2.4f;anomalySeamAlong[1]=2.4f;break;
            }
            // He draws from the next lane; between two seams he stands on the walkway.
            float lane=anomalySeamLane[0];
            float walk=s.Phase==3 ? side*g*.5f : lane==0 ? side*g*.9f : Mathf.Sign(lane)*g*.1f;
            anomalyAnchor=AnomalyArena.At(s,s.Phase==4 ? 0 : anomalySeamAlong[0],walk);
        }
        void LaySeams(ref AnomalyState s)
        {
            s.Seams=(byte)AnomalyRules.SeamsIn(s.Phase);s.Shown=s.Torn=s.Lit=0;s.CoolAt=0;
            for(int i=0;i<s.Seams;i++)
            {
                float v=anomalySeamLane[i],u=anomalySeamAlong[i];
                Vector3 a=AnomalyArena.At(s,u,v-AnomalyArena.SeamHalf),b=AnomalyArena.At(s,u,v+AnomalyArena.SeamHalf);
                if(i==0) { s.A0=a;s.B0=b; } else { s.A1=a;s.B1=b; }
            }
        }

        // ------------------------------------------------------------------ the Bent carves
        void BeginCarve(ref AnomalyState s,double now)
        {
            if(!anomalyRestore) PlanSeams(ref s);
            anomalyRestore=false;
            LaySeams(ref s);
            s.Mode=AnomalyMode.Carve;s.ModeAt=now;s.Carving=0;s.SlamAt=0;s.Hand=0;s.Charge=0;s.Locked=0;
            SendWatcherAside(ref s,now);anomalyNextStrike=now+AnomalyArena.SinkTime+.4;
        }

        // The Watcher takes a free lane, off to one end of it: from there its line can run across a seam.
        void SendWatcherAside(ref AnomalyState s,double now)
        {
            float best=-1;Vector3 spot=transform.position;
            for(int lane=-1;lane<=1;lane++)
            {
                float v=lane*s.Gap;bool used=false;
                for(int i=0;i<s.Seams;i++) used|=Mathf.Abs(anomalySeamLane[i]-v)<1;
                if(used) continue;
                for(int u=-9;u<=9;u+=3)
                {
                    if(Mathf.Abs(u)<6) continue;
                    Vector3 p=AnomalyArena.At(s,u,v);
                    float d=Mathf.Min(FlatDistance(p,anomalyAnchor),9)+Mathf.Min(FlatDistance(p,transform.position),5)+(float)anomalyRandom.NextDouble();
                    if(d>best) { best=d;spot=p; }
                }
            }
            Sink(ref s,now,spot);
        }

        // ------------------------------------------------------------------ lighting the seams
        void BeginIgnite(ref AnomalyState s,double now)
        {
            s.Mode=AnomalyMode.Ignite;s.ModeAt=now;s.Aim=s.Aim2=0;s.AimAt=0;
            s.Volleys=(byte)AnomalyRules.Volleys(s.Phase,AnomalyRules.Pairs(s.Phase,KaraxPlayers().Length));
            anomalyNextStrike=now+.7;anomalyNextHunt=now+(s.Phase==1 ? 6 : 3);
        }
        void AnomalyIgnite(ref AnomalyState s,double now,AstralEnemy maw,AstralPlayer[] players)
        {
            var near=ClosestTo(transform.position,players);
            if(!near) return;
            // One seam alone does not burn for long.
            if(s.CoolAt>0 && now>=s.CoolAt && s.Lines==0)
            {
                if(s.Dark) { s.Lit=0;AnomalyEventClientRpc(AnomalyEvent.Cooled,0,(s.A0+s.B0)*.5f); }
                s.CoolAt=0;
            }
            bool dark=s.Dark;
            MawProwls(s,now,maw,near);
            if(s.Lines==0 && s.AimAt<=0)
            {
                TurnToward(near.transform.position-transform.position,140);
                if(!dark || s.Volleys==0)
                {
                    if(s.Busy || now<anomalyNextStrike || now<s.LitAt+.6) return;
                    if(dark) AnomalyEventClientRpc(AnomalyEvent.Dark,0,transform.position);
                    BeginMark(ref s,now,players);return;
                }
            }
            // The Maw does not wait for the line.
            if(dark && s.Lunge==0 && now>=anomalyNextHunt)
            {
                // Whoever the eyes do not follow has the Maw to deal with.
                ulong one=s.Aim,two=s.Aim2;var free=players.Where(p=>p.NetworkObjectId!=one && p.NetworkObjectId!=two).ToArray();
                var prey=Prey(free.Length>0 ? free : players);
                if(FlatDistance(prey.transform.position,maw.transform.position)<4) BeginBite(ref s,now,maw,prey.transform.position);
                else BeginLunge(ref s,now,maw,prey.transform.position);
                anomalyNextHunt=now+AnomalyRules.Hunt(s.Phase);
            }
            if(s.Lines>0) { anomalyNextStrike=now+.55;return; }
            if(s.AimAt<=0)
            {
                if(now<anomalyNextStrike || now<s.SinkAt+AnomalyArena.SinkTime) return;
                // From the third phase it aims from a new place every time.
                if(anomalyShift && s.Phase>=3) { anomalyShift=false;SendWatcherAside(ref s,now);return; }
                // Two heroes are followed at once; a lone one is followed every time.
                s.Aim=Prey(players,s.Aim).NetworkObjectId;s.AimAt=now+AnomalyArena.AimTime;
                s.Aim2=AnomalyRules.Pairs(s.Phase,players.Length) ? Prey(players,s.Aim).NetworkObjectId : 0;
                return;
            }
            AstralPlayer hero=Hero(players,s.Aim),second=s.Aim2!=0 ? Hero(players,s.Aim2) : null;
            if(!hero) { hero=second ? second : near;second=null;s.Aim=hero.NetworkObjectId; }
            if(!second) s.Aim2=0;
            TurnToward((second ? (hero.transform.position+second.transform.position)*.5f : hero.transform.position)-transform.position,400);
            if(now<s.AimAt) return;
            s.AimAt=0;s.Volleys--;anomalyShift=true;
            if(second) BeginTwin(ref s,now,hero,second);else BeginLine(ref s,now,hero,1);
            // Delin cuts where they stood for the line, a moment after it.
            if(s.Phase>=3) { BeginSlashes(ref s,now,players);s.SlashAt=s.LineAt+.45; }
        }

        void AnomalyCarve(ref AnomalyState s,double now,AstralEnemy bent,AstralEnemy maw,AstralPlayer[] players)
        {
            var hero=ClosestTo(transform.position,players);
            if(hero && s.Lines==0) TurnToward(hero.transform.position-transform.position,140);
            MawToLane(s,maw,anomalySeamLane[0]);
            // The Watcher lets nobody strike the Bent in peace while he draws.
            float harass=AnomalyRules.Harass(s.Phase);
            if(harass>0 && hero && s.Lines==0 && now>=anomalyNextStrike && now>=s.SinkAt+AnomalyArena.SinkTime)
            { BeginLine(ref s,now,Prey(players),s.Phase>=4 ? 3 : 1);anomalyNextStrike=now+harass; }
            int i=s.Carving;
            Vector3 mid=(s.A(i)+s.B(i))*.5f;
            if(s.SlamAt<=0)
            {
                float far=FlatDistance(bent.transform.position,anomalyAnchor);
                bent.AnomalyStep(anomalyAnchor,6,far>2 ? anomalyAnchor-bent.transform.position : mid-bent.transform.position,220);
                bool ready=far<.4f && Vector3.Angle(Flat(bent.transform.forward),Flat(mid-bent.transform.position))<25;
                if(!ready && now<s.ModeAt+6) return;
                s.SlamAt=now+AnomalyArena.CarveWindup;s.Hand=0;anomalyStruck.Clear();
                EnemySoundClientRpc(GameSound.EnemyWindup,bent.transform.position+Vector3.up*3,hero ? hero.OwnerClientId : ulong.MaxValue);
                return;
            }
            bent.TurnToward(mid-bent.transform.position,160);
            if(now<s.SlamAt) return;
            if(!s.IsShown(i))
            {
                s.Shown|=(byte)(1<<i);s.ShownAt=now;s.HandPoint=mid;s.Hand=1;
                AnomalyEventClientRpc(AnomalyEvent.Seam,(byte)i,mid);
            }
            // The floor opens after the finger, from one end to the other.
            float drawn=Mathf.Clamp01((float)(now-s.SlamAt)/AnomalyArena.CarveDraw);
            if(now<s.SlamAt+AnomalyArena.CarveDraw+.1)
                foreach(var p in players)
                    if(KaraxArena.SegmentDistance(p.transform.position,s.A(i),Vector3.Lerp(s.A(i),s.B(i),drawn))<=AnomalyArena.CarveHalfWidth+.3f && Clearance(p)<=1.4f)
                        AnomalyHit(p,AnomalyArena.CarveDamage,bent.transform.position);
            if(now<s.SlamAt+AnomalyArena.CarveDraw+AnomalyArena.CarveRest) return;
            if(i+1<s.Seams) { s.Carving++;s.SlamAt=0;s.ModeAt=now;return; }
            BeginIgnite(ref s,now);
        }

        // The Maw waits at the end of the lane it will run.
        const float MawWalk=10.5f;
        void MawToLane(in AnomalyState s,AstralEnemy maw,float lane)
        {
            Vector3 end=AnomalyArena.At(s,anomalyEnd*AnomalyArena.LaneHalf(s,lane),lane),d=Flat(end-maw.transform.position);
            maw.AnomalyStep(end,MawWalk,d.magnitude<1.5f ? AnomalyArena.At(s,0,lane)-maw.transform.position : d,260);
        }

        // ------------------------------------------------------------------ the Watcher's mark
        void BeginMark(ref AnomalyState s,double now,AstralPlayer[] players)
        {
            s.Mode=AnomalyMode.Mark;s.ModeAt=now;s.Locked=s.Turned=0;s.Aim=s.Aim2=s.Hero2=0;s.AimAt=0;s.CoolAt=0;
            s.LockAt=now+AnomalyArena.MarkTime+(s.Charge>0 ? .8 : 0);
            anomalySeam=0;
            for(int i=s.Seams-1;i>=0;i--) if(s.Whole(i)) anomalySeam=i;
            for(int i=s.Seams-1;i>=0;i--) if(s.Whole(i) && s.IsLit(i)) anomalySeam=i;
            // The Maw reaches the end of its lane before the eyes go out, and the heroes see where it will run from.
            var maw=AnomalyOf(AnomalyKind.Maw);float run=anomalySeamLane[anomalySeam];
            if(maw) s.LockAt=Math.Max(s.LockAt,now+FlatDistance(maw.transform.position,AnomalyArena.At(s,anomalyEnd*AnomalyArena.LaneHalf(s,run),run))/MawWalk+1.5);
            if(players.Length==0) return;
            var choices=players.Where(p=>p.NetworkObjectId!=anomalyLastHero).ToArray();
            if(choices.Length==0) choices=players;
            var hero=choices[anomalyRandom.Next(choices.Length)];
            anomalyLastHero=s.Hero=hero.NetworkObjectId;s.Mark=hero.transform.position;
            if(AnomalyRules.Pairs(s.Phase,players.Length)) s.Hero2=Prey(players,s.Hero).NetworkObjectId;
            if(s.Phase>=3 && s.Slashes==0) BeginSlashes(ref s,now,players);
            EnemySoundClientRpc(GameSound.EnemyWindup,transform.position+Vector3.up*4,hero.OwnerClientId);
        }

        void AnomalyMark(ref AnomalyState s,double now,AstralEnemy maw,AstralPlayer[] players)
        {
            float lane=anomalySeamLane[anomalySeam];
            MawToLane(s,maw,lane);
            AstralPlayer hero=Hero(players,s.Hero),partner=s.Hero2!=0 ? Hero(players,s.Hero2) : null;
            if(!hero && partner) { hero=partner;partner=null;s.Hero=hero.NetworkObjectId; }
            if(!partner) s.Hero2=0;
            if(!hero)
            {
                if(players.Length==0) { s.LockAt=now+AnomalyArena.MarkTime;return; }
                hero=ClosestTo(s.Mark,players);s.Hero=hero.NetworkObjectId;
            }
            TurnToward(s.Mark-transform.position,200);
            // The first phase shows the trick by itself: the ring settles behind the seam.
            Vector3 goal=s.Phase==1 ? AnomalyArena.At(s,anomalySeamAlong[0]-anomalyEnd*4.2f,lane) :
                partner ? (hero.transform.position+partner.transform.position)*.5f : hero.transform.position;
            float pace=s.Phase==1 ? Mathf.Max(7,FlatDistance(s.Mark,goal)/Mathf.Max(.1f,(float)(s.LockAt-now)-.7f)) : 14;
            s.Mark=SectorWorld.Instance.SurfacePoint(Vector3.MoveTowards(Flat(s.Mark),Flat(goal),Time.deltaTime*pace));
            if(now<s.LockAt) return;
            // The eyes go out: the ring stops, the double stands, the Maw turns its head.
            s.Locked=1;s.Mode=AnomalyMode.Charge;s.ModeAt=now;s.RushAt=now+AnomalyRules.ChargeWarn(s.Phase);
            Vector3 from=maw.transform.position,d=Flat(s.Mark-from);float length=d.magnitude;d=length>.1f ? d/length : Flat(maw.transform.forward).normalized;
            Vector3 to=from+d*(length+AnomalyArena.Overshoot);
            anomalyCross=0;
            for(int i=0;i<s.Seams;i++)
                if(s.Whole(i) && s.IsLit(i) && AnomalyRules.Crosses(from.x,from.z,to.x,to.z,s.A(i).x,s.A(i).z,s.B(i).x,s.B(i).z,1)) anomalyCross|=1<<i;
            // A torn seam carries it on toward the far end of the lane; the platform's edge stops it.
            if(anomalyCross!=0) to+=d*AnomalyArena.TearRun;
            if(FlatDistance(to,s.Center)>s.Radius)
            {
                Vector3 o=Flat(from-s.Center);float b=Vector3.Dot(o,d),c=o.sqrMagnitude-s.Radius*s.Radius;
                to=from+d*Mathf.Max(length,-b+Mathf.Sqrt(Mathf.Max(0,b*b-c)));
            }
            s.From=from;s.To=KaraxReach(from,to);
            s.RushTime=Mathf.Max(.35f,FlatDistance(s.From,s.To)/AnomalyArena.ChargeSpeed);
            anomalyStruck.Clear();
            AnomalyEventClientRpc(AnomalyEvent.Eyes,0,s.Mark);
        }

        // ------------------------------------------------------------------ the Maw's charge
        void AnomalyCharge(ref AnomalyState s,double now,AstralEnemy maw,AstralPlayer[] players)
        {
            TurnToward(s.Mark-transform.position,200);
            maw.TurnToward(s.To-s.From,now<s.RushAt ? 200 : 720);
            if(now<s.RushAt) return;
            if(anomalyHeard!=s.RushAt) { anomalyHeard=s.RushAt;AnomalyEventClientRpc(AnomalyEvent.Rush,0,s.From); }
            float t=AnomalyArena.RushProgress(s,now);
            Vector3 before=maw.transform.position;
            maw.AnomalyPlace(Vector3.Lerp(s.From,s.To,t));
            SweepMaw(maw,before,AnomalyArena.ChargeHalf,AnomalyArena.ChargeDamage,players);
            float run=FlatDistance(s.From,maw.transform.position);
            for(int i=0;i<s.Seams;i++)
            {
                Vector3 mid=(s.A(i)+s.B(i))*.5f;
                if((anomalyCross&(1<<i))==0 || s.IsTorn(i) || run+1.2f<FlatDistance(s.From,mid) && t<1) continue;
                s.Torn|=(byte)(1<<i);s.TornAt=now;
                AnomalyEventClientRpc(AnomalyEvent.Tear,(byte)i,mid);
            }
            if(t<1) return;
            bool last=s.Torn==(1<<s.Seams)-1 && s.Phase>=AnomalyRules.Phases && s.Floors==7;
            if(AnomalyRules.Returns(s.Phase) && s.Turned==0 && !last && players.Length>0)
            {
                // It turns round and runs at whoever did not hold the ring.
                Vector3 start=maw.transform.position,way=Flat(Prey(players,s.Hero).transform.position-start);
                way=way.sqrMagnitude>.1f ? way.normalized : -Flat(maw.transform.forward).normalized;
                s.Turned=1;s.From=start;s.To=KaraxReach(start,AnomalyArena.Along(s,start,way)-way*1.2f);
                s.RushAt=now+AnomalyArena.ReturnWarn;s.RushTime=Mathf.Max(.35f,FlatDistance(s.From,s.To)/AnomalyArena.ChargeSpeed);
                anomalyCross=0;anomalyStruck.Clear();
                AnomalyEventClientRpc(AnomalyEvent.Return,0,start);
                return;
            }
            s.Charge++;s.Locked=s.Turned=0;s.ModeAt=now;
            if(s.Torn==(1<<s.Seams)-1)
            {
                s.Hand=0;
                if(last)
                {
                    s.Mode=AnomalyMode.Finale;s.Until=now+AnomalyArena.FinaleTime;
                    AnomalyEventClientRpc(AnomalyEvent.Finale,0,s.Center);
                    return;
                }
                anomalyNextStrike=now+1.1;
                s.Mode=AnomalyMode.Open;s.Until=now+AnomalyRules.OpenTime(s.Phase);
                AnomalyEventClientRpc(AnomalyEvent.Open,0,maw.transform.position);
                return;
            }
            s.Mode=AnomalyMode.Rest;s.Until=now+AnomalyArena.RestTime;
            if(anomalyCross==0 || s.Charge>=AnomalyRules.ChargesIn(s.Phase)) AnomalyEventClientRpc(AnomalyEvent.Miss,s.Phase,maw.transform.position);
        }

        void AnomalyRest(ref AnomalyState s,double now,AstralEnemy maw,AstralPlayer[] players)
        {
            var hero=ClosestTo(transform.position,players);
            if(hero) TurnToward(hero.transform.position-transform.position,120);
            if(now<s.Until) return;
            if(s.Floors==7 && s.Phase<AnomalyRules.Phases) { BeginSkirmish(ref s,now);return; }
            if(s.Charge<AnomalyRules.ChargesIn(s.Phase) && players.Length>0)
            {
                // The second charge of the third phase runs the lane of the seam that still stands.
                anomalyEnd=Vector3.Dot(maw.transform.position-s.Center,s.Axis)>0 ? 1 : -1;
                if(s.Dark) BeginIgnite(ref s,now);else BeginMark(ref s,now,players);
                return;
            }
            s.Charge=0;
            if(s.Phase<=2) anomalyKeepSeams=true;
            else if(s.Phase==3) ClearSeams(ref s);
            else { anomalyRestore=true;s.Shown=s.Torn=s.Lit=0;s.Hand=0;AnomalyEventClientRpc(AnomalyEvent.Restore,0,transform.position); }
            BeginSkirmish(ref s,now);
        }

        // ------------------------------------------------------------------ the end: all three at one moment
        void BreakBond(AstralEnemy bent,AstralEnemy maw)
        {
            if(anomalyFalling) return;
            anomalyFalling=true;
            foreach(var e in new[]{bent,maw,this}) { e.Health.Value=0;e.Die(Flat(e.transform.position-anomalyCenter)); }
        }

        [ClientRpc] void AnomalyEventClientRpc(AnomalyEvent kind,byte value,Vector3 point)
        {
            if(anomalyVisual) anomalyVisual.OnEvent(kind,value,point);
        }

        bool PresentAnomalyDeath(Vector3 blow)
        {
            if(!anomalyVisual) return false;
            anomalyVisual.Die(blow);anomalyVisual=null;
            return true;
        }
    }
}
