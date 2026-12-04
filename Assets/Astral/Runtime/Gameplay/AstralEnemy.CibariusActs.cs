using System;
using System.Collections.Generic;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    // The server's side of Cibarius's attacks (CibariusActs): which chain comes next, whom it is aimed at, whom it hits.
    public sealed partial class AstralEnemy
    {
        readonly List<int> chainBag=new List<int>();
        CibariusAct[] chain;int chainStep,chainPhase;
        double actsBusy,nextStepAt,approachBy;
        readonly HashSet<ulong>[] actCaught={new HashSet<ulong>(),new HashSet<ulong>(),new HashSet<ulong>(),new HashSet<ulong>()};
        readonly int[] actDone=new int[CibariusMoves.Slots];
        readonly double[] actTick=new double[CibariusMoves.Slots];
        readonly float[] actYaw=new float[CibariusMoves.Slots];
        readonly Dictionary<ulong,double> thorned=new Dictionary<ulong,double>();
        ulong leapPrey;

        static float Above(AstralPlayer p) => p.transform.position.y-SectorWorld.Instance.HeightAt(p.transform.position);
        void RestActs(double now,float seconds) { chain=null;chainStep=0;actsBusy=now;nextStepAt=now+seconds; }
        void CibariusFace(Vector3 toward,float rate)
        {
            toward.y=0;if(toward.sqrMagnitude<.01f) return;
            transform.rotation=Quaternion.RotateTowards(transform.rotation,Quaternion.LookRotation(toward.normalized),rate*Time.deltaTime);
        }

        // ------------------------------------------------------------------ chains
        // Begins the next attack of the chain when its time has come. True while he stands and prepares.
        bool NextStep(in CibariusState s,ref CibariusMoves acts,double now,AstralPlayer[] heroes,AstralPlayer target,bool busy)
        {
            bool raging=s.Rage!=0;
            if(chain==null || chainStep>=chain.Length || chainPhase!=s.Phase)
            {
                if(busy || now<nextStepAt) return false;
                chain=NextChain(s.Phase);chainPhase=s.Phase;chainStep=0;approachBy=now+1.8;
            }
            var step=chain[chainStep];var act=CibariusRules.Act(step);
            if(now<nextStepAt || busy && !CibariusRules.Joined(step)) return false;
            // Stomps and the swung bell need him close: he walks up first, and leaps if that takes too long.
            float distance=FlatDistance(target.transform.position,transform.position);
            if(!busy && (act==CibariusAct.Stomp && distance>CibariusActs.StompReach || act==CibariusAct.Swing && distance>8))
            {
                if(now<approachBy) return false;
                act=CibariusAct.Leap;
            }
            if(!BeginAct(ref acts,s,act,heroes,now)) return false;
            chainStep++;approachBy=now+30;
            bool joined=chainStep<chain.Length && CibariusRules.Joined(chain[chainStep]);
            nextStepAt=joined ? now+.55 : actsBusy+(chainStep<chain.Length ? CibariusRules.Gap(s.Phase,raging) : CibariusRules.Rest(s.Phase,raging)+cibariusRandom.NextDouble()*.4);
            return true;
        }
        // All chains of a phase come around before any repeats.
        CibariusAct[] NextChain(int phase)
        {
            if(chainPhase!=phase) chainBag.Clear();
            if(chainBag.Count==0)
            {
                for(int i=0;i<CibariusRules.Chains(phase);i++) chainBag.Insert(cibariusRandom.Next(chainBag.Count+1),i);
                // The first phase opens with what he always did: a plain stomp.
                if(phase==1 && chainPhase!=phase) { chainBag.Remove(0);chainBag.Insert(0,0); }
            }
            int next=chainBag[0];chainBag.RemoveAt(0);
            return CibariusRules.Chain(phase,next);
        }

        bool BeginAct(ref CibariusMoves acts,in CibariusState s,CibariusAct act,AstralPlayer[] heroes,double now,int count=0,float reach=0)
        {
            if(heroes.Length==0) return false;
            int slot=-1;for(int i=0;i<CibariusMoves.Slots && slot<0;i++) if(!acts[i].On) slot=i;
            if(slot<0) return false;
            bool raging=s.Rage!=0;int alive=heroes.Length,phase=s.Phase;
            float pace=CibariusRules.Pace(phase,raging);
            var hero=heroes[cibariusRandom.Next(alive)];
            Vector3 toward=Flat(hero.transform.position-transform.position);
            float yaw=toward.sqrMagnitude>.1f ? Quaternion.LookRotation(toward).eulerAngles.y : transform.eulerAngles.y;
            var m=new CibariusMove{Kind=act,Count=1,Aims=(byte)CibariusRules.Targets(alive),Warn=CibariusActs.Warn(act)*pace,Step=CibariusActs.Step(act),
                Hurt=raging ? CibariusRules.RageHurt : 1,From=SurfaceAt(transform.position),Turn=yaw};
            m.At=now+m.Warn;
            for(int i=0;i<4;i++) m.SetPoint(i,Vector3.up*CibariusActs.Unset);
            actCaught[slot].Clear();actDone[slot]=0;actTick[slot]=0;
            switch(act)
            {
                case CibariusAct.Stomp: m.Count=(byte)CibariusRules.Stomps(phase,raging);m.Step*=pace;break;
                case CibariusAct.Mortar: m.Count=(byte)CibariusRules.Bombs(phase,raging,alive);break;
                case CibariusAct.Roots: m.Count=(byte)CibariusRules.RootLines(phase,raging,alive);break;
                case CibariusAct.Toll:
                    m.Count=(byte)(count>0 ? count : CibariusRules.Rings(phase,raging));m.Turn=reach>0 ? reach : CibariusActs.RingReach;
                    m.Side=(sbyte)(phase>=3 ? cibariusRandom.Next(2) : 0);
                    if(s.Mode==CibariusMode.Window) { m.From=SurfaceAt(CibariusLowBell(s));m.Warn=.95f;m.At=now+m.Warn;m.Hurt=.6f; }
                    break;
                case CibariusAct.Swing: m.Count=(byte)CibariusRules.Swings(phase,raging);m.Side=(sbyte)(cibariusRandom.Next(2)*2-1);break;
                case CibariusAct.Gills: m.Count=(byte)CibariusRules.Beats(phase,raging);m.Side=(sbyte)cibariusRandom.Next(2);m.Step*=pace;m.Turn-=180f/CibariusActs.Gills;break;   // the hero is in the middle of a gill, not on a line
                case CibariusAct.Shade: m.Count=(byte)CibariusRules.Shelters(alive);m.From=s.Home;m.Turn=(float)cibariusRandom.NextDouble()*360;break;
                case CibariusAct.Bond:
                    m.Count=(byte)CibariusRules.Threads(alive);
                    for(int k=0;k<m.Count;k++)
                    {
                        var (a,b)=CibariusRules.Ends(alive,k);
                        m.SetHero(k*2,(uint)heroes[a].NetworkObjectId);m.SetHero(k*2+1,b<0 ? 0 : (uint)heroes[b].NetworkObjectId);
                        if(b<0) m.SetPoint(0,SurfaceAt(heroes[a].transform.position));
                    }
                    break;
                case CibariusAct.Leap:
                    // Whoever keeps furthest away.
                    float far=-1;foreach(var p in heroes) { float d=FlatDistance(p.transform.position,transform.position);if(d>far) { far=d;leapPrey=p.NetworkObjectId; } }
                    break;
            }
            acts[slot]=m;
            if(s.Mode==CibariusMode.Roam) actsBusy=Math.Max(actsBusy,CibariusActs.Busy(m));
            EnemySoundClientRpc(GameSound.EnemyWindup,transform.position+Vector3.up*4,hero.OwnerClientId);
            return true;
        }

        // ------------------------------------------------------------------ strikes
        void Catch(int slot,AstralPlayer p,float damage,in CibariusMove m,int part=0)
        {
            if(actCaught[slot].Add(p.NetworkObjectId*32+(ulong)part)) p.ReceiveDamage(damage*m.Hurt,m.From);
        }
        void TickActs(ref CibariusMoves acts,in CibariusState s,double now,AstralPlayer[] heroes)
        {
            for(int i=0;i<CibariusMoves.Slots;i++)
            {
                var m=acts[i];if(!m.On) continue;
                if(now>=CibariusActs.Ends(m)) { m=default;acts[i]=m;continue; }
                switch(m.Kind)
                {
                    case CibariusAct.Stomp: TickStomp(i,ref m,now,heroes);break;
                    case CibariusAct.Mortar: TickMortar(i,ref m,now,heroes);break;
                    case CibariusAct.Roots: TickRoots(i,ref m,now,heroes);break;
                    case CibariusAct.Toll: TickToll(i,m,now,heroes);break;
                    case CibariusAct.Swing: TickSwing(i,m,now,heroes);break;
                    case CibariusAct.Gills: TickGills(i,m,now,heroes);break;
                    case CibariusAct.Shade: TickShade(i,m,now,heroes);break;
                    case CibariusAct.Bond: TickBond(i,m,now,heroes);break;
                    case CibariusAct.Leap: TickLeap(i,ref m,now,heroes);break;
                }
                acts[i]=m;
            }
        }

        void TickStomp(int slot,ref CibariusMove m,double now,AstralPlayer[] heroes)
        {
            for(int k=0;k<m.Count;k++)
            {
                double at=CibariusActs.StrikeAt(m,k);
                if(!m.Aimed(k))
                {
                    if(now<at-CibariusActs.Lead(m,k) || heroes.Length==0) continue;
                    var p=heroes.Length>1 ? heroes[(k+m.Side+(int)(m.At*10)%heroes.Length)%heroes.Length] : heroes[0];
                    ObserveTarget(p);
                    Vector3 aim=PredictedFooting(p.transform.position,Forecast(p,.35f));
                    m.SetPoint(k,SurfaceAt(m.From+Vector3.ClampMagnitude(Flat(aim-m.From),CibariusActs.StompReach+1)));
                }
                if(now<at) { if(actDone[slot]==k) CibariusFace(m.Point(k)-transform.position,70);continue; }
                if(actDone[slot]!=k) continue;
                actDone[slot]++;
                foreach(var p in heroes) if(FlatDistance(p.transform.position,m.Point(k))<=CibariusActs.StompRadius && Above(p)<2.5f) Catch(slot,p,CibariusActs.StompDamage,m,k);
            }
        }

        void TickMortar(int slot,ref CibariusMove m,double now,AstralPlayer[] heroes)
        {
            if(!m.Aimed(0))
            {
                if(heroes.Length>0) CibariusFace(heroes[0].transform.position-transform.position,60);
                if(now<m.At-.04 || heroes.Length==0) return;
                for(int i=0;i<m.Aims;i++) m.SetPoint(i,SurfaceAt(heroes[i%heroes.Length].transform.position));
            }
            while(actDone[slot]<m.Count && now>=CibariusActs.BombAt(m,actDone[slot])+CibariusActs.BombFlight)
            {
                Vector3 at=CibariusActs.Bomb(m,actDone[slot]);
                foreach(var p in heroes) if(FlatDistance(p.transform.position,at)<=CibariusActs.BombRadius && Above(p)<2.4f) Catch(slot,p,CibariusActs.BombDamage,m,actDone[slot]);
                actDone[slot]++;
            }
            if(now<actTick[slot]) return;
            actTick[slot]=now+CibariusActs.CloudTick;
            foreach(var p in heroes)
                for(int i=0;i<actDone[slot];i++)
                {
                    double age=now-CibariusActs.BombAt(m,i)-CibariusActs.BombFlight;
                    if(age<.35 || age>CibariusActs.CloudTime || Above(p)>2.4f || FlatDistance(p.transform.position,CibariusActs.Bomb(m,i))>CibariusActs.CloudRadius) continue;
                    p.ReceiveDamage(CibariusActs.CloudDamage*m.Hurt,p.transform.position);break;
                }
        }

        void TickRoots(int slot,ref CibariusMove m,double now,AstralPlayer[] heroes)
        {
            if(!m.Aimed(0))
            {
                if(heroes.Length==0) return;
                CibariusFace(heroes[0].transform.position-transform.position,90);
                if(now<m.At-CibariusActs.RootLock(m)) return;
                for(int i=0;i<m.Count;i++)
                {
                    var p=heroes[i%heroes.Length];
                    if(i==0) ObserveTarget(p);
                    Vector3 aim=i==0 ? Forecast(p,.35f) : p.transform.position,d=Flat(aim-m.From);
                    int extra=i/heroes.Length;
                    if(extra>0) d=Quaternion.AngleAxis((extra&1)==1 ? 27 : -27,Vector3.up)*d;
                    m.SetPoint(i,SurfaceAt(m.From+(d.sqrMagnitude>.1f ? d.normalized : transform.forward)*6));
                }
            }
            if(now<m.At) return;
            float front=CibariusActs.RootFront(m,now),back=front-CibariusActs.RootSpeed*Time.deltaTime-.8f;bool running=front<CibariusActs.RootLength;
            for(int i=0;i<m.Count;i++)
            {
                Vector3 dir=CibariusActs.Line(m,i),side=Vector3.Cross(Vector3.up,dir);
                foreach(var p in heroes)
                {
                    Vector3 o=Flat(p.transform.position-m.From);float along=Vector3.Dot(o,dir),across=Mathf.Abs(Vector3.Dot(o,side));
                    if(along<1.4f || along>front+.4f) continue;
                    if((running || now<m.At+CibariusActs.RootLength/CibariusActs.RootSpeed+.05) && along>=back && across<=CibariusActs.RootHalf+.2f && Above(p)<2.4f) { Catch(slot,p,CibariusActs.RootDamage,m,i);thorned[p.NetworkObjectId]=now+.9; }
                    else if(across<=CibariusActs.ThornHalf && Above(p)<CibariusActs.ThornTop && (!thorned.TryGetValue(p.NetworkObjectId,out double next) || now>=next))
                    { thorned[p.NetworkObjectId]=now+.9;p.ReceiveDamage(CibariusActs.ThornDamage*m.Hurt,p.transform.position); }
                }
            }
        }

        void TickToll(int slot,in CibariusMove m,double now,AstralPlayer[] heroes)
        {
            for(int k=0;k<m.Count;k++)
            {
                float front=CibariusActs.RingFront(m,k,now);
                if(front<=0 || front>m.Turn) continue;
                foreach(var p in heroes)
                    if(Mathf.Abs(FlatDistance(p.transform.position,m.From)-front)<=CibariusActs.RingHalf+.3f && Above(p)<CibariusActs.RingTop) Catch(slot,p,CibariusActs.RingDamage,m,k);
            }
        }

        void TickSwing(int slot,in CibariusMove m,double now,AstralPlayer[] heroes)
        {
            int k=CibariusActs.SwingOf(m,now);
            if(k<0) { if(now<m.At) CibariusFace(CibariusActs.Ahead(m.Turn),120);actYaw[slot]=CibariusActs.Unset;return; }
            float yaw=CibariusActs.SwingYaw(m,k,now),before=actYaw[slot]==CibariusActs.Unset ? yaw : actYaw[slot];actYaw[slot]=yaw;
            float middle=(yaw+before)*.5f,sweep=Mathf.Abs(yaw-before)*.5f;
            foreach(var p in heroes)
            {
                Vector3 d=Flat(p.transform.position-m.From);float far=d.magnitude;
                if(far<CibariusActs.SwingIn || far>CibariusActs.SwingOut || Above(p)>3) continue;
                float off=Mathf.Abs(Mathf.DeltaAngle(middle,Mathf.Atan2(d.x,d.z)*Mathf.Rad2Deg));
                if(off<=sweep+CibariusActs.SwingHalf/far*Mathf.Rad2Deg) Catch(slot,p,CibariusActs.SwingDamage,m,k);
            }
        }

        void TickGills(int slot,in CibariusMove m,double now,AstralPlayer[] heroes)
        {
            int k=actDone[slot];
            if(k>=m.Count || now<CibariusActs.StrikeAt(m,k)) return;
            actDone[slot]++;
            foreach(var p in heroes) if(CibariusActs.InGill(m,k,p.transform.position) && Above(p)<4) Catch(slot,p,CibariusActs.GillDamage,m,k);
        }

        void TickShade(int slot,in CibariusMove m,double now,AstralPlayer[] heroes)
        {
            if(now<m.At || actDone[slot]>0) return;
            actDone[slot]=1;
            foreach(var p in heroes) if(!Sheltered(m,p,heroes) && FlatDistance(p.transform.position,m.From)<=CibariusActs.ShadeReach) Catch(slot,p,CibariusActs.ShadeDamage,m);
        }
        // In a group a mushroom covers one hero, whoever is closest to its stalk.
        internal static bool Sheltered(in CibariusMove m,AstralPlayer hero,AstralPlayer[] heroes)
        {
            for(int i=0;i<m.Count;i++)
            {
                Vector3 at=CibariusActs.Shelter(m,i);float d=FlatDistance(hero.transform.position,at);
                if(d>CibariusActs.ShelterRadius) continue;
                bool first=true;
                if(!CibariusRules.SharedShelter(heroes.Length))
                    foreach(var other in heroes) if(other && other!=hero && other.Health.Value>0 && FlatDistance(other.transform.position,at)<d) first=false;
                if(first) return true;
            }
            return false;
        }

        void TickBond(int slot,in CibariusMove m,double now,AstralPlayer[] heroes)
        {
            if(now<m.At || actDone[slot]>0) return;
            actDone[slot]=1;
            for(int k=0;k<m.Count;k++)
            {
                AstralPlayer a=null,b=null;
                foreach(var p in heroes) { if(p.NetworkObjectId==m.Hero(k*2)) a=p;if(m.Hero(k*2+1)!=0 && p.NetworkObjectId==m.Hero(k*2+1)) b=p; }
                // A thread whose other end fell or left is loose.
                if(!a || m.Hero(k*2+1)!=0 && !b) continue;
                if(FlatDistance(a.transform.position,b ? b.transform.position : m.P0)>=CibariusActs.BondBreak) continue;
                Catch(slot,a,CibariusActs.BondDamage,m,k);if(b) Catch(slot,b,CibariusActs.BondDamage,m,k);
            }
        }

        void TickLeap(int slot,ref CibariusMove m,double now,AstralPlayer[] heroes)
        {
            if(now<m.At)
            {
                // In the air he hangs over his prey; the shadow stops before he comes down.
                AstralPlayer prey=null;foreach(var p in heroes) if(p.NetworkObjectId==leapPrey) prey=p;
                if(!prey) prey=ClosestHero(heroes,m.From);
                if(prey)
                {
                    CibariusFace(prey.transform.position-transform.position,now<m.At-m.Warn+CibariusActs.LeapCrouch ? 130 : 60);
                    if(now>m.At-m.Warn+CibariusActs.LeapCrouch && now<m.At-CibariusActs.LeapLock)
                    {
                        Vector3 to=Vector3.MoveTowards(Flat(transform.position),Flat(prey.transform.position),CibariusActs.LeapSpeed*Time.deltaTime);
                        Vector3 next=SectorWorld.Instance.ReachablePoint(transform.position,new Vector3(to.x,transform.position.y,to.z),controller.radius+.1f);
                        controller.enabled=false;transform.position=SurfaceAt(next)+Vector3.up*.05f;controller.enabled=true;
                    }
                }
                m.From=SurfaceAt(transform.position);return;
            }
            float run=(float)(now-m.At)/CibariusActs.LeapRunTime*CibariusActs.LeapRun;
            foreach(var p in heroes)
            {
                float far=FlatDistance(p.transform.position,m.From);
                if(now<m.At+.15 && far<=CibariusActs.LeapRadius && Above(p)<4) Catch(slot,p,CibariusActs.LeapDamage,m);
                else if(run>CibariusActs.LeapRadius && Mathf.Abs(far-run)<=CibariusActs.RingHalf+.3f && Above(p)<CibariusActs.RingTop) Catch(slot,p,CibariusActs.LeapRing,m);
            }
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // Reviews: begin one attack now and hold the chains back meanwhile; or only hold them back.
        internal void ReviewCibariusAct(CibariusAct act)
        {
            var acts=CibariusActing.Value;var s=Cibarius.Value;chain=null;
            BeginAct(ref acts,s,act,CibariusHeroes(),Now);CibariusActing.Value=acts;nextStepAt=Now+3600;
        }
        internal void ReviewCibariusHold(double seconds) { chain=null;nextStepAt=Now+seconds; }
#endif
    }
}
