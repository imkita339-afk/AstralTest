using System;
using System.Collections.Generic;
using System.Linq;
using Astral.Core;
using Unity.Netcode;
using UnityEngine;

namespace Astral
{
    // Cibarius, the God of Blight (see CibariusArena for the fight). The server runs the walk, the limb strikes,
    // the quarter-health ring puzzles, the reflectors, the waves, the spores and his summons; every client draws
    // the same fight from the replicated state (CibariusVisual). AstralEnemy.Update hands the whole tick here.
    public sealed partial class AstralEnemy
    {
        public readonly NetworkVariable<CibariusState> Cibarius=new NetworkVariable<CibariusState>();
        // Reflectors cocked right now (bit per sector).
        public readonly NetworkVariable<byte> CibariusArmed=new NetworkVariable<byte>();
        internal bool IsCibarius => Spec.Archetype==EnemyArchetype.Cibarius;
        internal double ServerNow => Now;
        CibariusVisual cibariusVisual;
        readonly float[] reflectorHeldUntil=new float[3];
        readonly HashSet<ulong>[] waveStruck={new HashSet<ulong>(),new HashSet<ulong>()};
        System.Random cibariusRandom;
        double nextSporeTick,nextLimbAt,nextSpecialAt;
        bool firstStruck,secondStruck,advancePending,gatherPending,limbLanded;
        int failedFirst=-1,failedSecond=-1,lastSector=-1,summonedFor;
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
                center=transform.position+Vector3.up*2.1f;radius=1.6f;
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
        // window), the bell takes extra damage down to the quarter after. The rings themselves are untouchable.
        float CibariusDamage(float amount)
        {
            var s=Cibarius.Value;
            float cap=Mathf.Max(1,HealthCap.Value);
            float floor;
            if(s.Mode==CibariusMode.Window)
            {
                if(advancePending) return 0;
                amount*=CibariusArena.WindowBonus;
                floor=s.Phase<CibariusArena.Puzzles ? cap*CibariusArena.Threshold(s.Phase+1) : 0;
            }
            else if(s.Mode==CibariusMode.Roam)
            {
                if(gatherPending) return 0;
                floor=s.Phase<=CibariusArena.Puzzles ? cap*CibariusArena.Threshold(s.Phase) : 0;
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

        void TickCibarius()
        {
            if(!IsServer || Health.Value<=0 || !RunDirector.Instance || !SectorWorld.Instance) return;
            if(RunDirector.Ended(RunDirector.Instance.Phase.Value) || Spawning) return;
            double now=Now;
            var s=Cibarius.Value;
            if(s.Phase==0)
            {
                cibariusRandom=new System.Random((int)(NetworkObjectId*7919)+RunDirector.Instance.Seed.Value);
                s=new CibariusState{Phase=1,Mode=CibariusMode.Roam,ModeAt=now,Lit=7,First=CibariusState.NoSector,Second=CibariusState.NoSector,
                    PathSector=CibariusState.NoSector,DragLeg=(byte)cibariusRandom.Next(3),Home=transform.position,HomeYaw=transform.eulerAngles.y};
                advancePending=gatherPending=false;summonedFor=0;nextLimbAt=now+2.2;nextSpecialAt=now+4.5;
                Cibarius.Value=s;
            }
            cibariusRandom??=new System.Random((int)NetworkObjectId);
            byte armed=ArmReflectors(s);
            switch(s.Mode)
            {
                case CibariusMode.Roam:
                    TickRoam(ref s,now);
                    break;
                case CibariusMode.Gather:
                    TickGather(ref s,now);
                    break;
                case CibariusMode.Rest:
                    if(now>=s.ModeAt+1.4) StartRing(ref s,now);
                    break;
                case CibariusMode.Ring:
                    TickRing(ref s,now,armed);
                    break;
                case CibariusMode.Sag:
                    if(now>=s.ModeAt+CibariusArena.SagTime) { s.Mode=CibariusMode.Window;s.ModeAt=now; }
                    break;
                case CibariusMode.Window:
                    if(advancePending || now>=s.ModeAt+(s.Cracked!=0 ? CibariusArena.CrackedWindowTime : CibariusArena.WindowTime))
                    { s.Mode=CibariusMode.Rise;s.ModeAt=now; }
                    break;
                case CibariusMode.Rise:
                    if(now>=s.ModeAt+CibariusArena.RiseTime)
                    {
                        // The puzzle is solved: he gets up, calmer, and walks again toward the next quarter.
                        if(s.Phase<=CibariusArena.Puzzles) s.Phase++;
                        advancePending=false;failedFirst=failedSecond=-1;
                        if(s.Phase==3) s.DragLeg=(byte)cibariusRandom.Next(3);
                        s.Rage=0;s.Mistakes=0;
                        s.Mode=CibariusMode.Roam;s.ModeAt=now;s.Lit=7;s.Cracked=0;s.Returned=s.Missed=0;
                        s.First=s.Second=CibariusState.NoSector;s.StrikeFirst=s.StrikeSecond=0;
                        nextLimbAt=now+1.6;nextSpecialAt=now+3;
                    }
                    break;
            }
            TickSporeDamage(s,now);
            if(!s.Equals(Cibarius.Value)) Cibarius.Value=s;
        }

        // ------------------------------------------------------------------ walking and limbs
        AstralPlayer CibariusTarget()
        {
            AstralPlayer best=null;float bestDistance=float.MaxValue;
            int room=HomeZone.Value;var world=SectorWorld.Instance;
            foreach(var p in RunDirector.Players)
            {
                if(!p || p.Health.Value<=0) continue;
                if(room>=0 && world.RoomAt(p.transform.position)!=room) continue;
                float d=FlatDistance(p.transform.position,transform.position);
                if(d<bestDistance) { bestDistance=d;best=p; }
            }
            return best;
        }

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

        void TickRoam(ref CibariusState s,double now)
        {
            float cap=Mathf.Max(1,HealthCap.Value);
            bool raging=s.Rage!=0;
            // A quarter is gone: back to the arena centre for the next ring puzzle (an enraged one walks on first).
            bool atThreshold=gatherPending || s.Phase<=CibariusArena.Puzzles && Health.Value<=cap*CibariusArena.Threshold(s.Phase)+.01f;
            if(atThreshold && (!raging || now>=s.RageUntil) && (s.LimbAt<=0 || now>=s.LimbAt+.4))
            {
                gatherPending=false;
                s.Mode=CibariusMode.Gather;s.ModeAt=now;s.LimbAt=0;s.Cast=0;s.CastAt=0;
                EnemySoundClientRpc(GameSound.EnemyWindup,transform.position+Vector3.up*4,ulong.MaxValue);
                return;
            }
            // A limb strike plants him until it lands.
            if(s.LimbAt>0 && now<s.LimbAt+(raging ? .25 : .45))
            {
                if(!limbLanded && now>=s.LimbAt)
                {
                    limbLanded=true;
                    EnemySoundClientRpc(GameSound.EnemyStrike,s.LimbPoint,ulong.MaxValue);
                }
                return;
            }
            // A special attack plants him through its windup.
            if(s.Cast!=0 && now<s.CastAt+.35) return;
            var target=CibariusTarget();
            if(!target) return;
            ObserveTarget(target);
            float distance=FlatDistance(target.transform.position,transform.position);
            float reach=CibariusArena.LimbReach+(raging ? 1 : 0);
            if(now>=nextSpecialAt && BeginSpecial(ref s,target,distance,now,raging)) return;
            if(now>=nextLimbAt && distance<=reach+1.5f) { BeginLimbStrike(ref s,target,now,raging);return; }
            CibariusWalk(target.transform.position,raging ? CibariusArena.RageWalkSpeed : CibariusArena.WalkSpeed,3.2f);
        }

        void BeginLimbStrike(ref CibariusState s,AstralPlayer target,double now,bool raging)
        {
            float windup=raging ? CibariusArena.RageLimbWindup : CibariusArena.LimbWindup;
            Vector3 toward=Flat(target.transform.position-transform.position);
            int leg=0;float best=-2;
            for(int i=0;i<3;i++) { float k=Vector3.Dot(CibariusArena.Direction(transform,i),toward.normalized);if(k>best) { best=k;leg=i; } }
            // Aimed a little ahead of the hero, never past the reach of a leg.
            Vector3 aim=PredictedFooting(target.transform.position,Forecast(target,windup*.55f));
            Vector3 offset=Vector3.ClampMagnitude(Flat(aim-transform.position),CibariusArena.LimbReach+(raging ? 1 : 0));
            Vector3 point=SurfaceAt(transform.position+offset);
            float radius=raging ? CibariusArena.RageLimbRadius : CibariusArena.LimbRadius;
            float damage=raging ? CibariusArena.RageLimbDamage : CibariusArena.LimbDamage;
            Hazard(new EnemyHazard{Kind=HazardKind.Blast,Origin=point,At=now,Delay=windup,Radius=radius,Damage=damage});
            // Enraged, the stomp also sends a ripple along the floor: jump it.
            if(raging) Hazard(new EnemyHazard{Kind=HazardKind.Wave,Origin=point,At=now+windup,Duration=.6f,Radius=7,Speed=1.1f,Damage=damage*.5f});
            s.LimbFrom=now;s.LimbAt=now+windup;s.LimbLeg=(byte)leg;s.LimbPoint=point;
            limbLanded=false;
            nextLimbAt=s.LimbAt+(raging ? CibariusArena.RageLimbRest : CibariusArena.LimbRest)+cibariusRandom.NextDouble()*.6;
            if(toward.sqrMagnitude>.01f) transform.rotation=Quaternion.RotateTowards(transform.rotation,Quaternion.LookRotation(toward.normalized),25);
            EnemySoundClientRpc(GameSound.EnemyWindup,point,target.OwnerClientId);
        }

        bool BeginSpecial(ref CibariusState s,AstralPlayer target,float distance,double now,bool raging)
        {
            var world=SectorWorld.Instance;
            CibariusCast cast;
            int crowd=0;
            foreach(var p in RunDirector.Players) if(p && p.Health.Value>0 && FlatDistance(p.transform.position,transform.position)<6) crowd++;
            if(crowd>0 && (distance<4.5f || crowd>1) && cibariusRandom.NextDouble()<.65) cast=CibariusCast.Toll;
            else if(distance>9) cast=CibariusCast.Mortar;
            else if(distance>4) cast=cibariusRandom.NextDouble()<.6 ? CibariusCast.Roots : CibariusCast.Mortar;
            else return false;
            float hurry=raging ? .75f : 1;
            float damage=raging ? 1.3f : 1;
            Vector3 feet=target.transform.position;
            switch(cast)
            {
                case CibariusCast.Mortar:
                {
                    // Spore bombs from the cap: at the hero, ahead of the hero, around the hero. Each leaves a cloud.
                    float windup=CibariusArena.MortarWindup*hurry;
                    int count=raging ? 7 : 5;
                    Vector3 origin=transform.position+Vector3.up*6.6f;
                    for(int i=0;i<count;i++)
                    {
                        float lead=windup+1.1f+(i==0 ? 0 : .35f);
                        Vector3 aim=PredictedFooting(feet,Forecast(target,lead));
                        if(i>0)
                        {
                            float a=i*2.399963f;Vector3 off=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a))*(1.8f+i*.55f);
                            aim=world.ReachablePoint(aim,aim+off,.3f);
                        }
                        Vector3 landing=SurfaceAt(aim);
                        double at=now+windup+i*.12;
                        Hazard(new EnemyHazard{Kind=HazardKind.Lob,Origin=origin,Target=landing,At=at,Duration=1.1f,Speed=5.5f,Radius=1.8f,Damage=12*damage});
                        Hazard(new EnemyHazard{Kind=HazardKind.Cloud,Origin=landing,At=at+1.1,Duration=3.5f,Delay=.55f,Radius=1.9f,Damage=3*damage});
                    }
                    s.CastAt=now+windup;s.CastPoint=feet;
                    break;
                }
                case CibariusCast.Roots:
                {
                    // Roots burst from the floor in a line through the hero (three lines when enraged).
                    float windup=CibariusArena.RootsWindup*hurry;
                    Vector3 start=SurfaceAt(transform.position);
                    Vector3 aim=PredictedFooting(feet,Forecast(target,windup+.4f));
                    Vector3 toward=Flat(aim-start);
                    if(toward.sqrMagnitude<.01f) toward=transform.forward;
                    toward.Normalize();
                    int lines=raging ? 3 : 1;
                    for(int line=0;line<lines;line++)
                    {
                        Vector3 dir=Quaternion.AngleAxis((line-(lines-1)*.5f)*24,Vector3.up)*toward;
                        float length=Mathf.Clamp(FlatDistance(start,aim)+4,8,16);
                        int count=Mathf.RoundToInt(length/1.7f);
                        for(int i=1;i<=count;i++)
                        {
                            Vector3 wanted=start+dir*(2+i*1.7f);
                            Vector3 point=world.ReachablePoint(start,wanted,.3f);
                            if(FlatDistance(point,wanted)>.8f) break;
                            Blast(point,now,windup+i*.08f,1.5f,14*damage);
                        }
                    }
                    s.CastAt=now+windup;s.CastPoint=aim;
                    // The stomp that sends them: the leg facing the hero.
                    int leg=0;float best=-2;
                    for(int i=0;i<3;i++) { float k=Vector3.Dot(CibariusArena.Direction(transform,i),toward);if(k>best) { best=k;leg=i; } }
                    s.LimbFrom=now;s.LimbAt=now+windup;s.LimbLeg=(byte)leg;s.LimbPoint=SurfaceAt(start+toward*2.4f);limbLanded=false;
                    break;
                }
                default:
                {
                    // The toll: the bell rings and a ring of blight rolls out along the floor. Jump it.
                    float windup=CibariusArena.TollWindup*hurry;
                    Vector3 center=SurfaceAt(transform.position);
                    Hazard(new EnemyHazard{Kind=HazardKind.Wave,Origin=center,At=now+windup,Duration=1,Radius=10,Speed=1.3f,Damage=14*damage});
                    if(raging) Hazard(new EnemyHazard{Kind=HazardKind.Wave,Origin=center,At=now+windup+.55,Duration=1,Radius=10,Speed=1.3f,Damage=10*damage});
                    s.CastAt=now+windup;s.CastPoint=center;
                    break;
                }
            }
            s.Cast=(byte)cast;s.CastFrom=now;
            nextSpecialAt=s.CastAt+(raging ? CibariusArena.RageSpecialRest : CibariusArena.SpecialRest)+cibariusRandom.NextDouble()*1.5;
            nextLimbAt=System.Math.Max(nextLimbAt,s.CastAt+.6);
            EnemySoundClientRpc(GameSound.EnemyWindup,transform.position+Vector3.up*5,target.OwnerClientId);
            return true;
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
            s.Mode=CibariusMode.Rest;s.ModeAt=now;s.Returned=s.Missed=0;s.Cracked=0;
            s.First=s.Second=CibariusState.NoSector;s.StrikeFirst=s.StrikeSecond=0;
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
            int count=Mathf.Clamp(1+s.Phase+(RunDirector.Players.Length-1),2,5);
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
        byte ArmReflectors(in CibariusState s)
        {
            byte mask=0;
            bool puzzle=s.Mode==CibariusMode.Rest || s.Mode==CibariusMode.Ring;
            var anchor=CibariusAnchor;
            for(int i=0;i<3;i++)
            {
                Vector3 r=CibariusArena.Reflector(anchor,i);
                if(puzzle)
                    foreach(var p in RunDirector.Players)
                    {
                        if(!p || p.Health.Value<=0) continue;
                        Vector3 d=p.transform.position-r;
                        if(Mathf.Abs(d.y)<2.5f && new Vector2(d.x,d.z).magnitude<=CibariusArena.ReflectorReach) reflectorHeldUntil[i]=Time.time+CibariusArena.ArmHold;
                    }
                else reflectorHeldUntil[i]=0;
                if(Time.time<reflectorHeldUntil[i]) mask|=(byte)(1<<i);
            }
            if(mask!=CibariusArmed.Value) CibariusArmed.Value=mask;
            return mask;
        }

        void StartRing(ref CibariusState s,double now)
        {
            s.Returned=s.Missed=0;s.Cracked=0;s.Serial++;
            s.Second=CibariusState.NoSector;s.StrikeSecond=0;
            float hurry=s.Rage!=0 ? .8f : 1;
            if(s.Phase<=1)
            {
                s.First=(byte)PickSector(7,lastSector);s.StrikeFirst=now+CibariusArena.Windup1*hurry;
            }
            else if(s.Phase==2)
            {
                int a,b;
                do { a=cibariusRandom.Next(3);b=(a+1+cibariusRandom.Next(2))%3; }
                while(a==failedFirst && b==failedSecond);
                s.First=(byte)a;s.Second=(byte)b;
                s.StrikeFirst=now+CibariusArena.Windup2*hurry;s.StrikeSecond=s.StrikeFirst+CibariusArena.SeriesInterval;
            }
            else
            {
                s.First=(byte)PickSector(7,lastSector);
                s.StrikeFirst=now+CibariusArena.Windup3*hurry;
            }
            lastSector=s.First;
            s.Mode=CibariusMode.Ring;s.ModeAt=now;
            firstStruck=secondStruck=false;
            waveStruck[0].Clear();waveStruck[1].Clear();
            EnemySoundClientRpc(GameSound.EnemyWindup,transform.position+Vector3.up*4,ulong.MaxValue);
        }
        int PickSector(byte allowed,int avoid)
        {
            var choices=new List<int>();
            for(int i=0;i<3;i++) if((allowed&(1<<i))!=0 && i!=avoid) choices.Add(i);
            if(choices.Count==0) for(int i=0;i<3;i++) if((allowed&(1<<i))!=0) choices.Add(i);
            return choices[cibariusRandom.Next(choices.Count)];
        }

        void TickRing(ref CibariusState s,double now,byte armed)
        {
            bool two=s.Second!=CibariusState.NoSector;
            if(!firstStruck && now>=s.StrikeFirst)
            {
                // The stomp toward the reflector to stand on; the wave leaves the trunk in every direction.
                firstStruck=true;
                EnemySoundClientRpc(GameSound.EnemyStrike,transform.position+Vector3.up*3,ulong.MaxValue);
                if(s.Phase>=3)
                {
                    // Spores burst into the two sectors he does not stomp toward.
                    for(int i=0;i<3;i++) if(i!=s.First) { s.SetSpore(i,s.StrikeFirst);SporeBurst(i); }
                }
            }
            if(two && !secondStruck && now>=s.StrikeSecond)
            {
                secondStruck=true;
                EnemySoundClientRpc(GameSound.EnemyStrike,transform.position+Vector3.up*3,ulong.MaxValue);
            }
            Wave(ref s,0,s.First,s.StrikeFirst,now,armed);
            if(two) Wave(ref s,1,s.Second,s.StrikeSecond,now,armed);
            byte series=(byte)((1<<s.First)|(two ? 1<<s.Second : 0));
            if(((s.Returned|s.Missed)&series)!=series) return;
            double last=CibariusArena.Arrival(two ? s.StrikeSecond : s.StrikeFirst);
            if(now<last+CibariusArena.ReturnTravel+.35) return;
            bool open;
            if(s.Phase<=1)
            {
                open=s.Has(s.Returned,s.First);
                // The bell comes down beside the struck support.
                if(open) s.WindowSector=(byte)((s.First+1)%3);
            }
            else if(s.Phase==2)
            {
                open=(s.Returned&series)==series;
                if(open) s.WindowSector=(byte)(3-s.First-s.Second);
                else { failedFirst=s.First;failedSecond=s.Second; }
            }
            else
            {
                open=s.Has(s.Returned,s.First);
                if(open) { s.WindowSector=s.First;s.Cracked=1; }
            }
            s.ModeAt=now;
            if(open)
            {
                s.Mode=CibariusMode.Sag;
                EnemySoundClientRpc(GameSound.EnemyStrike,transform.position+Vector3.up*2,ulong.MaxValue);
                return;
            }
            // Nobody stood on the right reflector. The second mistake in a row enrages him: he walks off his
            // mark and fights with his limbs, faster and harder, before he tries the puzzle again.
            s.Mistakes++;
            if(s.Mistakes>=2)
            {
                s.Mistakes=0;s.Rage=1;s.RageUntil=now+CibariusArena.RageTime;
                s.Mode=CibariusMode.Roam;s.LimbAt=0;
                s.First=s.Second=CibariusState.NoSector;s.StrikeFirst=s.StrikeSecond=0;
                nextLimbAt=now+.9;nextSpecialAt=now+2;
                EnemySoundClientRpc(GameSound.EnemyWindup,transform.position+Vector3.up*5,ulong.MaxValue);
            }
            else s.Mode=CibariusMode.Rest;
        }

        // One wave: a ring runs out from the trunk in every direction and hits whoever its front crosses, unless
        // they jump it or stand on the reflector he stomped toward. At that reflector it either comes back along
        // the strip into the support (cocked) or settles as spores on that sector (missed).
        void Wave(ref CibariusState s,int slot,int sector,double strike,double now,byte armed)
        {
            if(now<strike || s.Has((byte)(s.Returned|s.Missed),sector)) return;
            var anchor=CibariusAnchor;
            double arrival=CibariusArena.Arrival(strike);
            float front=CibariusArena.WaveStart+(float)(Math.Min(now,arrival)-strike)*CibariusArena.WaveSpeed;
            Vector3 reflector=CibariusArena.Reflector(anchor,sector);
            bool cocked=(armed&(1<<sector))!=0;
            foreach(var p in RunDirector.Players)
            {
                if(!p || p.Health.Value<=0 || waveStruck[slot].Contains(p.NetworkObjectId)) continue;
                Vector3 feet=p.transform.position;
                CibariusArena.SectorOf(anchor,feet,out float r);
                if(Mathf.Abs(r-front)>CibariusArena.WaveBand*.5f+.4f || r>CibariusArena.ReflectorRadius+1.5f) continue;
                if(Mathf.Abs(feet.y-SectorWorld.Instance.HeightAt(feet))>2.2f) continue;   // jumped over the front
                Vector3 toReflector=feet-reflector;toReflector.y=0;
                if(cocked && toReflector.magnitude<=CibariusArena.ReflectorReach+.3f) continue;
                waveStruck[slot].Add(p.NetworkObjectId);
                p.ReceiveDamage(CibariusArena.WaveDamage,transform.position);
            }
            if(now<arrival) return;
            if(cocked)
            {
                s.Returned|=(byte)(1<<sector);
                if(s.Phase>=3) { s.PathSector=(byte)sector;s.PathAt=arrival+CibariusArena.ReturnTravel; }
            }
            else
            {
                s.Missed|=(byte)(1<<sector);
                s.SetSpore(sector,arrival);
            }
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
