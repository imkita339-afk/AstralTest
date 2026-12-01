using System;
using System.Collections.Generic;
using Astral.Core;
using Unity.Netcode;
using UnityEngine;

namespace Astral
{
    // Cibarius, the God of Blight (see CibariusArena for the fight). The server runs the ring cycle, the
    // reflectors, the waves and the spores; every client draws the same fight from the replicated state
    // (CibariusVisual). He never moves: AstralEnemy.Update hands the whole tick to TickCibarius.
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
        double nextSporeTick;
        bool firstStruck,secondStruck,advancePending;
        int failedFirst=-1,failedSecond=-1,lastSector=-1;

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
            return true;
        }

        Vector3 CibariusCenter => transform.position+Vector3.up*CibariusArena.BodyHeight;

        // Melee reaches the bell only when it is down; shots at the raised bell connect but deal nothing.
        bool CibariusWeaponBody(out Vector3 center,out float radius)
        {
            var s=Cibarius.Value;
            radius=CibariusArena.BellRadius;
            if(CibariusBellDown(s,Now)) { center=CibariusLowBell(s);return true; }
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

        // Damage lands only in a window and stops at the next phase threshold.
        float CibariusDamage(float amount)
        {
            var s=Cibarius.Value;
            if(s.Mode!=CibariusMode.Window || advancePending) return 0;
            float cap=Mathf.Max(1,HealthCap.Value);
            float floor=s.Phase==1 ? cap*CibariusArena.Phase2At : s.Phase==2 ? cap*CibariusArena.Phase3At : 0;
            float allowed=Health.Value-floor;
            if(allowed<=0) return 0;
            if(floor>0 && amount>=allowed) { advancePending=true;return allowed; }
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
                s=new CibariusState{Phase=1,Mode=CibariusMode.Rest,ModeAt=now,Lit=7,First=CibariusState.NoSector,Second=CibariusState.NoSector,
                    PathSector=CibariusState.NoSector,DragLeg=(byte)cibariusRandom.Next(3)};
                advancePending=false;
            }
            cibariusRandom??=new System.Random((int)NetworkObjectId);
            ArmReflectors();
            byte armed=CibariusArmed.Value;
            switch(s.Mode)
            {
                case CibariusMode.Rest:
                    if(now>=s.ModeAt+(s.Serial==0 ? 1.4 : CibariusArena.Recovery)) StartRing(ref s,now);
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
                        if(advancePending && s.Phase<3)
                        {
                            s.Phase++;advancePending=false;failedFirst=failedSecond=-1;
                            if(s.Phase==3) s.DragLeg=(byte)cibariusRandom.Next(3);
                        }
                        s.Mode=CibariusMode.Rest;s.ModeAt=now;s.Lit=7;s.Cracked=0;s.Returned=s.Missed=0;
                    }
                    break;
            }
            TickSporeDamage(s,now);
            if(!s.Equals(Cibarius.Value)) Cibarius.Value=s;
        }

        void ArmReflectors()
        {
            byte mask=0;
            for(int i=0;i<3;i++)
            {
                Vector3 r=CibariusArena.Reflector(transform,i);
                foreach(var p in RunDirector.Players)
                {
                    if(!p || p.Health.Value<=0) continue;
                    Vector3 d=p.transform.position-r;
                    if(Mathf.Abs(d.y)<2.5f && new Vector2(d.x,d.z).magnitude<=CibariusArena.ReflectorReach) reflectorHeldUntil[i]=Time.time+CibariusArena.ArmHold;
                }
                if(Time.time<reflectorHeldUntil[i]) mask|=(byte)(1<<i);
            }
            if(mask!=CibariusArmed.Value) CibariusArmed.Value=mask;
        }

        void StartRing(ref CibariusState s,double now)
        {
            s.Returned=s.Missed=0;s.Cracked=0;s.Serial++;
            s.Second=CibariusState.NoSector;s.StrikeSecond=0;
            if(s.Phase==1)
            {
                int pick=PickSector(s.Lit==0 ? (byte)7 : s.Lit,lastSector);
                s.First=(byte)pick;s.StrikeFirst=now+CibariusArena.Windup1;
            }
            else if(s.Phase==2)
            {
                int a,b;
                do { a=cibariusRandom.Next(3);b=(a+1+cibariusRandom.Next(2))%3; }
                while(a==failedFirst && b==failedSecond);
                s.First=(byte)a;s.Second=(byte)b;
                s.StrikeFirst=now+CibariusArena.Windup2;s.StrikeSecond=s.StrikeFirst+CibariusArena.SeriesInterval;
            }
            else
            {
                s.First=(byte)PickSector(7,lastSector);
                s.StrikeFirst=now+CibariusArena.Windup3;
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
                firstStruck=true;
                EnemySoundClientRpc(GameSound.EnemyStrike,transform.position+Vector3.up*3,ulong.MaxValue);
                if(s.Phase==3)
                {
                    // Spores burst into the two sectors the bell does not ring over.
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
            if(s.Phase==1)
            {
                int dimmed=0;int lit=-1;
                for(int i=0;i<3;i++) { if(!s.Has(s.Lit,i)) dimmed++;else lit=i; }
                open=dimmed>=2;
                // The bell comes down between the two dimmed supports, opposite the one still glowing.
                if(open) s.WindowSector=(byte)Mathf.Max(0,lit);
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
            s.Mode=open ? CibariusMode.Sag : CibariusMode.Rest;s.ModeAt=now;
            if(open) EnemySoundClientRpc(GameSound.EnemyStrike,transform.position+Vector3.up*2,ulong.MaxValue);
        }

        // One wave: runs out through its sector from the strike, hits whoever its front crosses, and at the
        // reflector either comes back along the strip (cocked) or settles as spores (missed).
        void Wave(ref CibariusState s,int slot,int sector,double strike,double now,byte armed)
        {
            if(now<strike || s.Has((byte)(s.Returned|s.Missed),sector)) return;
            double arrival=CibariusArena.Arrival(strike);
            float front=CibariusArena.WaveStart+(float)(Math.Min(now,arrival)-strike)*CibariusArena.WaveSpeed;
            Vector3 reflector=CibariusArena.Reflector(transform,sector);
            bool cocked=(armed&(1<<sector))!=0;
            foreach(var p in RunDirector.Players)
            {
                if(!p || p.Health.Value<=0 || waveStruck[slot].Contains(p.NetworkObjectId)) continue;
                Vector3 feet=p.transform.position;
                if(CibariusArena.SectorOf(transform,feet,out float r)!=sector) continue;
                if(Mathf.Abs(r-front)>CibariusArena.WaveBand*.5f+.4f || r>CibariusArena.ReflectorRadius+1) continue;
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
                if(s.Phase==1) s.Lit&=(byte)~(1<<sector);
                if(s.Phase==3) { s.PathSector=(byte)sector;s.PathAt=arrival+CibariusArena.ReturnTravel; }
            }
            else
            {
                s.Missed|=(byte)(1<<sector);
                s.SetSpore(sector,arrival);
            }
        }

        void SporeBurst(int sector)
        {
            foreach(var p in RunDirector.Players)
            {
                if(!p || p.Health.Value<=0) continue;
                Vector3 feet=p.transform.position;
                if(CibariusArena.SectorOf(transform,feet,out float r)!=sector || r<CibariusArena.SporeInner-.4f || r>CibariusArena.SporeOuter+.4f) continue;
                p.ReceiveDamage(CibariusArena.BurstDamage,transform.position);
            }
        }

        void TickSporeDamage(in CibariusState s,double now)
        {
            if(now<nextSporeTick) return;
            nextSporeTick=now+CibariusArena.SporeTick;
            foreach(var p in RunDirector.Players)
            {
                if(!p || p.Health.Value<=0) continue;
                Vector3 feet=p.transform.position;
                int sector=CibariusArena.SectorOf(transform,feet,out float r);
                if(r<CibariusArena.SporeInner-.3f || r>CibariusArena.SporeOuter+.3f) continue;
                if(CibariusArena.SporeLevel(s,sector,now)<.3f) continue;
                if(CibariusArena.PathClear(s,sector,now) && CibariusArena.PathOffset(transform,sector,feet)<CibariusArena.PathHalfWidth) continue;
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
