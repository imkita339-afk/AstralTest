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
        double anomalyNextStrike,anomalySinkSwap,anomalyHeard;
        Vector3 anomalySinkTo,anomalyAnchor;
        int anomalyStrikes,anomalySeam,anomalyEnd=1,anomalyCross;
        // A miss leaves the same seam (I, II) or has the same pair cut again (IV).
        bool anomalyKeepSeams,anomalyRestore,anomalyFalling;
        ulong anomalyLastHero=ulong.MaxValue;
        readonly HashSet<ulong> anomalyStruck=new HashSet<ulong>();
        readonly Dictionary<ulong,double> anomalyStung=new Dictionary<ulong,double>();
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
                    center=s.HandPoint+up*.4f;radius=.85f;return s.Hand!=0;
                case AnomalyKind.Watcher:
                    if(AnomalyArena.Sunk(s,Now)>.6f) return false;
                    center=p+up*(index==0 ? 2.4f : 1f);radius=index==0 ? 1.15f : 1;return index<2;
                default:
                    float low=s.Mode==AnomalyMode.Open || s.Mode==AnomalyMode.Rest ? .9f : 1.75f;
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
                    view.Mode==AnomalyMode.Open || view.Mode==AnomalyMode.Rest || view.Mode==AnomalyMode.Skirmish && view.Strike!=AnomalyStrike.Lunge :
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
            TickBars(ref s,bent,maw);
            TickSink(now);
            StingSeams(s,now,players);
            switch(s.Mode)
            {
                case AnomalyMode.Intro: AnomalyIntro(ref s,now,bent,maw,players);break;
                case AnomalyMode.Skirmish: AnomalySkirmish(ref s,now,bent,maw,players);break;
                case AnomalyMode.Carve: AnomalyCarve(ref s,now,bent,maw,players);break;
                case AnomalyMode.Mark: AnomalyMark(ref s,now,maw,players);break;
                case AnomalyMode.Charge: AnomalyCharge(ref s,now,maw,players);break;
                case AnomalyMode.Rest: AnomalyRest(ref s,now,maw,players);break;
                case AnomalyMode.Open:
                    if(now>=s.Until) { ClearSeams(ref s);BeginSkirmish(ref s,now); }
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
        void AnomalyHit(AstralPlayer p,float damage,Vector3 from) { if(anomalyStruck.Add(p.NetworkObjectId)) p.ReceiveDamage(damage,from); }

        // ------------------------------------------------------------------ the bars
        void TickBars(ref AnomalyState s,AstralEnemy bent,AstralEnemy maw)
        {
            var balance=AnomalyRules.Balance(s.Linked!=0,Percent(bent),Percent(this),Percent(maw));
            if(balance.Linked!=(s.Linked!=0)) AnomalyEventClientRpc(balance.Linked ? AnomalyEvent.Link : AnomalyEvent.Release,balance.Open,transform.position);
            s.Linked=(byte)(balance.Linked ? 1 : 0);s.OpenMask=balance.Open;s.GuardMask=balance.Guarded;
            int floors=(OnMark(bent,s.Phase) ? 1 : 0)|(OnMark(this,s.Phase) ? 2 : 0)|(OnMark(maw,s.Phase) ? 4 : 0);
            if((floors&~s.Floors)!=0) AnomalyEventClientRpc(AnomalyEvent.Floor,(byte)floors,transform.position);
            s.Floors=(byte)floors;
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
            s.Strike=AnomalyStrike.None;s.Locked=0;
            // All three on the mark and no attack running: the next phase (the last one ends with a charge).
            if(s.Floors==7 && s.Phase<AnomalyRules.Phases)
            {
                ClearSeams(ref s);
                s.Mode=AnomalyMode.Turn;s.ModeAt=now;s.Until=now+AnomalyArena.TurnTime;
                AnomalyEventClientRpc(AnomalyEvent.Phase,(byte)(s.Phase+1),transform.position);
                return;
            }
            s.Mode=AnomalyMode.Skirmish;s.ModeAt=now;
            anomalyStrikes=anomalyKeepSeams || anomalyRestore ? 1 : s.Phase>=3 ? 3 : 2;
            anomalyNextStrike=now+1.3;
        }

        void AnomalySkirmish(ref AnomalyState s,double now,AstralEnemy bent,AstralEnemy maw,AstralPlayer[] players)
        {
            if(s.Strike!=AnomalyStrike.None) RunStrike(ref s,now,maw,players);
            var hero=ClosestTo(transform.position,players);
            if(!hero) return;
            Vector3 at=hero.transform.position;
            if(s.Strike!=AnomalyStrike.Line) TurnToward(at-transform.position,140);
            // The Maw keeps itself between the Watcher and the nearest hero; the Bent walks up and looms.
            if(s.Strike!=AnomalyStrike.Lunge)
            {
                Vector3 to=Flat(at-transform.position);float far=to.magnitude;to=far>.1f ? to/far : transform.forward;
                Vector3 sway=Vector3.Cross(Vector3.up,to)*Mathf.Sin((float)(now%1000)*.9f)*2.6f;
                maw.AnomalyStep(transform.position+to*Mathf.Clamp(far-4.5f,2.6f,5.5f)+sway,4.6f,at-maw.transform.position,130);
            }
            if(s.Hand==0)
            {
                var prey=ClosestTo(bent.transform.position,players);
                Vector3 off=Flat(bent.transform.position-prey.transform.position);
                off=off.sqrMagnitude>.1f ? off.normalized : -bent.transform.forward;
                Vector3 goal=prey.transform.position+off*7;
                if(FlatDistance(goal,transform.position)<3.2f) goal+=Vector3.Cross(Vector3.up,off)*4;
                bent.AnomalyStep(goal,FlatDistance(goal,bent.transform.position)>1 ? 2.5f : 0,prey.transform.position-bent.transform.position,100);
            }
            if(s.Strike!=AnomalyStrike.None || now<anomalyNextStrike) return;
            if(anomalyStrikes>0)
            {
                bool lunge=anomalyStrikes%2==0;
                anomalyStrikes--;
                if(lunge) BeginLunge(ref s,now,maw,hero);else BeginLine(ref s,now,players[anomalyRandom.Next(players.Length)]);
            }
            else if(anomalyKeepSeams) BeginMark(ref s,now,players);
            else BeginCarve(ref s,now);
        }

        void BeginLine(ref AnomalyState s,double now,AstralPlayer target)
        {
            // The eyes flash and the line is fixed at once.
            Vector3 d=Flat(target.transform.position-transform.position);d=d.sqrMagnitude>.1f ? d.normalized : Flat(transform.forward).normalized;
            s.Strike=AnomalyStrike.Line;s.StrikeFrom=transform.position;s.StrikeAt=now+AnomalyArena.LineWindup;
            s.StrikeTo=KaraxReach(s.StrikeFrom,s.StrikeFrom+d*AnomalyArena.LineLength);
            transform.rotation=Quaternion.LookRotation(d);anomalyStruck.Clear();
            EnemySoundClientRpc(GameSound.EnemyWindup,transform.position+Vector3.up*4,target.OwnerClientId);
        }
        void BeginLunge(ref AnomalyState s,double now,AstralEnemy maw,AstralPlayer target)
        {
            Vector3 from=maw.transform.position,d=Flat(target.transform.position-from);
            float length=Mathf.Clamp(d.magnitude+1.5f,4,AnomalyArena.LungeMax);d=d.sqrMagnitude>.1f ? d.normalized : Flat(maw.transform.forward).normalized;
            s.Strike=AnomalyStrike.Lunge;s.StrikeFrom=from;s.StrikeTo=KaraxReach(from,from+d*length);s.StrikeAt=now+AnomalyArena.LungeWindup;
            anomalyStruck.Clear();
            EnemySoundClientRpc(GameSound.EnemyWindup,from+Vector3.up*2,target.OwnerClientId);
        }
        void RunStrike(ref AnomalyState s,double now,AstralEnemy maw,AstralPlayer[] players)
        {
            if(s.Strike==AnomalyStrike.Lunge) maw.TurnToward(s.StrikeTo-s.StrikeFrom,360);
            if(now<s.StrikeAt) return;
            if(s.Strike==AnomalyStrike.Line)
            {
                foreach(var p in players)
                    if(KaraxArena.SegmentDistance(p.transform.position,s.StrikeFrom,s.StrikeTo)<=AnomalyArena.LineHalf+.35f && Clearance(p)<2.2f)
                        AnomalyHit(p,AnomalyArena.LineDamage,s.StrikeFrom);
                AnomalyEventClientRpc(AnomalyEvent.Line,0,s.StrikeTo);
                s.Strike=AnomalyStrike.None;anomalyNextStrike=now+.9;
                return;
            }
            if(anomalyHeard!=s.StrikeAt) { anomalyHeard=s.StrikeAt;AnomalyEventClientRpc(AnomalyEvent.Lunge,0,s.StrikeFrom); }
            float t=Mathf.Clamp01((float)(now-s.StrikeAt)/AnomalyArena.LungeTime);
            Vector3 before=maw.transform.position;
            maw.AnomalyPlace(Vector3.Lerp(s.StrikeFrom,s.StrikeTo,t*(2-t)));
            SweepMaw(maw,before,AnomalyArena.LungeHalf,AnomalyArena.LungeDamage,players);
            if(t>=1) { s.Strike=AnomalyStrike.None;anomalyNextStrike=now+1; }
        }
        void SweepMaw(AstralEnemy maw,Vector3 before,float half,float damage,AstralPlayer[] players)
        {
            Vector3 ahead=maw.transform.position+maw.transform.forward*1.4f;
            foreach(var p in players)
                if(KaraxArena.SegmentDistance(p.transform.position,before,ahead)<=half+.35f && Clearance(p)<3) AnomalyHit(p,damage,before);
        }

        // ------------------------------------------------------------------ seams
        void ClearSeams(ref AnomalyState s) { s.Seams=s.Shown=s.Torn=0;s.Hand=0;s.Locked=0;s.Charge=0;anomalyKeepSeams=anomalyRestore=false; }

        void StingSeams(in AnomalyState s,double now,AstralPlayer[] players)
        {
            if(s.Shown==0 || s.Mode==AnomalyMode.Open || s.Mode==AnomalyMode.Finale || now<s.ShownAt+.35) return;
            for(int i=0;i<s.Seams;i++)
            {
                if(!s.Whole(i)) continue;
                foreach(var p in players)
                {
                    Vector3 feet=p.transform.position;
                    if(KaraxArena.SegmentDistance(feet,s.A(i),s.B(i))>AnomalyArena.SeamReach || Clearance(p)>.45f) continue;   // jumped it
                    if(anomalyStung.TryGetValue(p.NetworkObjectId,out double until) && now<until) continue;
                    anomalyStung[p.NetworkObjectId]=now+AnomalyArena.SeamRest;
                    p.ReceiveDamage(AnomalyArena.SeamDamage,feet);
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
            // He works from the walkway beside the lanes.
            float lane=anomalySeamLane[0];
            float walk=s.Phase==3 ? side*g*.5f : lane==0 ? side*g*.55f : Mathf.Sign(lane)*g*.45f;
            anomalyAnchor=AnomalyArena.At(s,s.Phase==4 ? 0 : anomalySeamAlong[0],walk);
        }
        void LaySeams(ref AnomalyState s)
        {
            s.Seams=(byte)AnomalyRules.SeamsIn(s.Phase);s.Shown=s.Torn=0;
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
            SendWatcherAside(ref s,now);
        }

        // The Watcher takes a free lane, away from the Bent and the coming charge.
        void SendWatcherAside(ref AnomalyState s,double now)
        {
            float best=-1;Vector3 spot=transform.position;
            for(int lane=-1;lane<=1;lane++)
            {
                float v=lane*s.Gap;bool used=false;
                for(int i=0;i<s.Seams;i++) used|=Mathf.Abs(anomalySeamLane[i]-v)<1;
                if(used) continue;
                for(int u=-4;u<=4;u+=4)
                {
                    Vector3 p=AnomalyArena.At(s,u,v);float d=Mathf.Min(FlatDistance(p,anomalyAnchor),9);
                    if(d>best) { best=d;spot=p; }
                }
            }
            Sink(ref s,now,spot);
        }

        void AnomalyCarve(ref AnomalyState s,double now,AstralEnemy bent,AstralEnemy maw,AstralPlayer[] players)
        {
            var hero=ClosestTo(transform.position,players);
            if(hero) TurnToward(hero.transform.position-transform.position,140);
            MawToLane(s,maw,anomalySeamLane[0]);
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
                s.Shown|=(byte)(1<<i);s.ShownAt=now;
                // The hand stays in the far end of the seam.
                Vector3 b=bent.transform.position;
                s.HandPoint=FlatDistance(b,s.A(i))>FlatDistance(b,s.B(i)) ? s.A(i) : s.B(i);s.Hand=1;
                foreach(var p in players)
                {
                    if(KaraxArena.SegmentDistance(p.transform.position,s.A(i),s.B(i))>AnomalyArena.CarveHalfWidth+.3f || Clearance(p)>1.4f) continue;
                    AnomalyHit(p,AnomalyArena.CarveDamage,b);
                    anomalyStung[p.NetworkObjectId]=now+AnomalyArena.SeamRest;
                }
                AnomalyEventClientRpc(AnomalyEvent.Seam,(byte)i,mid);
            }
            if(now<s.SlamAt+AnomalyArena.CarveRest) return;
            if(i+1<s.Seams) { s.Carving++;s.SlamAt=0;s.ModeAt=now;return; }
            BeginMark(ref s,now,players);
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
            s.Mode=AnomalyMode.Mark;s.ModeAt=now;s.Locked=0;s.Strike=AnomalyStrike.None;
            s.LockAt=now+AnomalyArena.MarkTime+(s.Charge>0 ? .8 : 0);
            anomalySeam=0;
            for(int i=s.Seams-1;i>=0;i--) if(s.Whole(i)) anomalySeam=i;
            // The Maw reaches the end of its lane before the eyes go out, and the heroes see where it will run from.
            var maw=AnomalyOf(AnomalyKind.Maw);float run=anomalySeamLane[anomalySeam];
            if(maw) s.LockAt=Math.Max(s.LockAt,now+FlatDistance(maw.transform.position,AnomalyArena.At(s,anomalyEnd*AnomalyArena.LaneHalf(s,run),run))/MawWalk+1.5);
            if(players.Length==0) return;
            var choices=players.Where(p=>p.NetworkObjectId!=anomalyLastHero).ToArray();
            if(choices.Length==0) choices=players;
            var hero=choices[anomalyRandom.Next(choices.Length)];
            anomalyLastHero=s.Hero=hero.NetworkObjectId;s.Mark=hero.transform.position;
            EnemySoundClientRpc(GameSound.EnemyWindup,transform.position+Vector3.up*4,hero.OwnerClientId);
        }

        void AnomalyMark(ref AnomalyState s,double now,AstralEnemy maw,AstralPlayer[] players)
        {
            float lane=anomalySeamLane[anomalySeam];
            MawToLane(s,maw,lane);
            AstralPlayer hero=null;
            foreach(var p in players) if(p.NetworkObjectId==s.Hero) hero=p;
            if(!hero)
            {
                if(players.Length==0) { s.LockAt=now+AnomalyArena.MarkTime;return; }
                hero=ClosestTo(s.Mark,players);s.Hero=hero.NetworkObjectId;
            }
            TurnToward(s.Mark-transform.position,200);
            // The first phase shows the trick by itself: the ring settles behind the seam.
            Vector3 goal=s.Phase==1 ? AnomalyArena.At(s,anomalySeamAlong[0]-anomalyEnd*4.2f,lane) : hero.transform.position;
            float pace=s.Phase==1 ? Mathf.Max(7,FlatDistance(s.Mark,goal)/Mathf.Max(.1f,(float)(s.LockAt-now)-.7f)) : 14;
            s.Mark=SectorWorld.Instance.SurfacePoint(Vector3.MoveTowards(Flat(s.Mark),Flat(goal),Time.deltaTime*pace));
            if(now<s.LockAt) return;
            // The eyes go out: the ring stops, the double stands, the Maw turns its head.
            s.Locked=1;s.Mode=AnomalyMode.Charge;s.ModeAt=now;s.RushAt=now+AnomalyArena.ChargeWarn;
            Vector3 from=maw.transform.position,d=Flat(s.Mark-from);float length=d.magnitude;d=length>.1f ? d/length : Flat(maw.transform.forward).normalized;
            Vector3 to=from+d*(length+AnomalyArena.Overshoot);
            anomalyCross=0;
            for(int i=0;i<s.Seams;i++)
                if(s.Whole(i) && AnomalyRules.Crosses(from.x,from.z,to.x,to.z,s.A(i).x,s.A(i).z,s.B(i).x,s.B(i).z,1)) anomalyCross|=1<<i;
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
            s.Charge++;s.Locked=0;s.ModeAt=now;
            if(s.Torn==(1<<s.Seams)-1)
            {
                s.Hand=0;
                if(s.Phase>=AnomalyRules.Phases && s.Floors==7)
                {
                    s.Mode=AnomalyMode.Finale;s.Until=now+AnomalyArena.FinaleTime;
                    AnomalyEventClientRpc(AnomalyEvent.Finale,0,s.Center);
                    return;
                }
                s.Mode=AnomalyMode.Open;s.Until=now+(s.Phase>=AnomalyRules.Phases ? AnomalyArena.LastOpenTime : AnomalyArena.OpenTime);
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
                BeginMark(ref s,now,players);return;
            }
            s.Charge=0;
            if(s.Phase<=2) anomalyKeepSeams=true;
            else if(s.Phase==3) ClearSeams(ref s);
            else { anomalyRestore=true;s.Shown=s.Torn=0;s.Hand=0;AnomalyEventClientRpc(AnomalyEvent.Restore,0,transform.position); }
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
