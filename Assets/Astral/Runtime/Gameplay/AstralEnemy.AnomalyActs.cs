using System;
using System.Collections.Generic;
using Astral.Core;
using Unity.Netcode;
using UnityEngine;

namespace Astral
{
    // The server's side of the anomalies' own attacks (AnomalyActs): which comes next, whom it is aimed at, whom it hits.
    public sealed partial class AstralEnemy
    {
        readonly List<AnomalyAct> anomalyBag=new List<AnomalyAct>();
        readonly HashSet<ulong>[] anomalyCaught={new HashSet<ulong>(),new HashSet<ulong>(),new HashSet<ulong>()};
        readonly Dictionary<ulong,Vector3> anomalyStood=new Dictionary<ulong,Vector3>();
        readonly List<(AnomalyAct act,double at)> anomalyChain=new List<(AnomalyAct,double)>();
        readonly List<(Vector3 point,double at)> anomalyStars=new List<(Vector3,double)>();
        int anomalyCuts,anomalyFired,anomalyDropped;ulong anomalyPrey;bool anomalyJudged;

        // All of them come around before any repeats, the three of them in turn.
        AnomalyAct NextAct(in AnomalyState s,bool open,AstralEnemy bent,AstralEnemy maw,AstralPlayer[] players)
        {
            for(int pass=0;pass<2;pass++)
            {
                for(int i=0;i<anomalyBag.Count;i++)
                {
                    var act=anomalyBag[i];
                    if(!Can(s,act,open,bent,maw,players)) continue;
                    anomalyBag.RemoveAt(i);return act;
                }
                anomalyBag.Clear();
                var own=new[]{new List<AnomalyAct>(),new List<AnomalyAct>(),new List<AnomalyAct>()};
                for(int a=1;a<=AnomalyRules.Acts;a++) own[AnomalyRules.Owner((AnomalyAct)a)].Add((AnomalyAct)a);
                foreach(var list in own) for(int i=list.Count-1;i>0;i--) { int j=anomalyRandom.Next(i+1);(list[i],list[j])=(list[j],list[i]); }
                int first=anomalyRandom.Next(3);
                for(int i=0;i<AnomalyRules.Acts;i++) anomalyBag.Add(own[(first+i)%3][i/3]);
            }
            return AnomalyAct.Wave;
        }
        bool Can(in AnomalyState s,AnomalyAct act,bool open,AstralEnemy bent,AstralEnemy maw,AstralPlayer[] players)
        {
            if(!AnomalyRules.Fits(act,s.Phase,open)) return false;
            if(act!=AnomalyAct.Eclipse) return true;
            // Every hero needs a shadow within reach, long enough to stand in.
            foreach(var p in players)
            {
                bool near=false;
                foreach(var body in new[]{bent,maw})
                {
                    Vector3 at=body.transform.position,d=Flat(at-transform.position);
                    if(d.magnitude<2.2f) continue;
                    d.Normalize();near|=FlatDistance(at,AnomalyArena.Along(s,at,d))>3.6f && FlatDistance(p.transform.position,at+d*1.8f)<13;
                }
                if(!near) return false;
            }
            return true;
        }

        // One attack of their own, or several that run into one another: each of them goes with all the others, and their
        // first strikes stand apart.
        AnomalyAct BeginChain(ref AnomalyState s,double now,bool open,AstralEnemy bent,AstralEnemy maw,AstralPlayer[] players)
        {
            anomalyChain.Clear();
            var first=NextAct(s,open,bent,maw,players);BeginAct(ref s,now,first,bent,maw,players);
            var taken=new List<AnomalyAct>{first};double strike=now+AnomalyActs.Warn(first),from=now;
            for(int k=AnomalyRules.Chain(s.Phase,open);k>1;k--)
            {
                var choices=new List<AnomalyAct>();
                for(int a=1;a<=AnomalyRules.Acts;a++)
                {
                    var act=(AnomalyAct)a;bool fits=Can(s,act,open,bent,maw,players);
                    foreach(var t in taken) fits&=AnomalyRules.Owner(t)!=AnomalyRules.Owner(act) && AnomalyRules.Together(t,act);
                    if(fits) choices.Add(act);
                }
                if(choices.Count==0) break;
                var next=choices[anomalyRandom.Next(choices.Count)];
                // What has not been seen this round comes first.
                foreach(var act in anomalyBag) if(choices.Contains(act)) { next=act;break; }
                anomalyBag.Remove(next);taken.Add(next);
                from=Math.Max(from+.35,strike+AnomalyRules.Gap(s.Phase)-AnomalyActs.Warn(next));strike=from+AnomalyActs.Warn(next);
                anomalyChain.Add((next,from));
            }
            return first;
        }
        void TickChain(ref AnomalyState s,double now,AstralEnemy bent,AstralEnemy maw,AstralPlayer[] players)
        {
            if(anomalyChain.Count==0) return;
            bool open=s.Mode==AnomalyMode.Open;
            if(!open && s.Mode!=AnomalyMode.Skirmish || open && now>s.Until-1 || players.Length==0) { anomalyChain.Clear();return; }
            for(int i=0;i<anomalyChain.Count;i++)
            {
                var link=anomalyChain[i];
                if(now<link.at) continue;
                int who=AnomalyRules.Owner(link.act);
                // That one is still at work: a little later.
                if(who==0 ? s.BentAct.On || s.Slashes!=0 : who==1 ? s.WatcherAct.On || s.Lines!=0 : s.MawAct.On || s.Lunge!=0 || s.Bite!=0) continue;
                anomalyChain.RemoveAt(i--);
                if(Can(s,link.act,open,bent,maw,players)) BeginAct(ref s,now,link.act,bent,maw,players);
            }
        }

        void BeginAct(ref AnomalyState s,double now,AnomalyAct act,AstralEnemy bent,AstralEnemy maw,AstralPlayer[] players)
        {
            if(players.Length==0) return;
            int who=AnomalyRules.Owner(act);
            var body=who==0 ? bent : who==1 ? this : maw;
            var hero=players[anomalyRandom.Next(players.Length)];
            Vector3 at=hero.transform.position,d=Flat(at-body.transform.position);
            float yaw=d.sqrMagnitude>.1f ? Quaternion.LookRotation(d).eulerAngles.y : body.transform.eulerAngles.y;
            var m=new AnomalyMove{Kind=act,At=now+AnomalyActs.Warn(act),From=body.transform.position,Turn=yaw,Yaw=Vector3.one*AnomalyActs.Unset};
            anomalyCaught[who].Clear();
            switch(act)
            {
                case AnomalyAct.Cage:
                    m.From=SectorWorld.Instance.SurfacePoint(at);
                    // The way out leads toward the middle of the platform or along its edge, never off it.
                    int side=anomalyRandom.Next(4);
                    for(int k=0;k<4;k++,side++) if(FlatDistance(m.From+AnomalyActs.Ahead(m.Turn+side*90)*(AnomalyActs.CageWide+2.5f),s.Center)<s.Radius-1) break;
                    m.Side=(sbyte)(side%4);break;
                case AnomalyAct.Storm: anomalyCuts=0;break;
                case AnomalyAct.Still: case AnomalyAct.Run:
                    anomalyStood.Clear();anomalyJudged=false;
                    if(AnomalyRules.Pairs(s.Phase,players.Length)) m.Other=hero.NetworkObjectId;
                    break;
                case AnomalyAct.Away: anomalyJudged=false;break;
                case AnomalyAct.Eclipse:
                    anomalyJudged=false;m.Yaw=new Vector3(bent.transform.position.x,bent.transform.position.z,maw.transform.position.x);m.Turn=maw.transform.position.z;break;
                case AnomalyAct.Halves:
                    // Through the middle of where they all are, so that everyone can make it over the line.
                    Vector3 sum=Vector3.zero;foreach(var p in players) sum+=p.transform.position;
                    m.From=SectorWorld.Instance.SurfacePoint(Vector3.Lerp(s.Center,sum/players.Length,.75f));m.Turn=(float)anomalyRandom.NextDouble()*360;
                    m.Side=(sbyte)(anomalyRandom.Next(2)*2-1);anomalyCuts=0;break;
                case AnomalyAct.Dial: m.Turn=yaw+90;m.Side=(sbyte)(anomalyRandom.Next(2)*2-1);break;
                case AnomalyAct.Shower: anomalyStars.Clear();anomalyDropped=0;break;
                case AnomalyAct.Bond: TieBond(ref m,s,hero,players);break;
                case AnomalyAct.Copies: m.Turn=(float)anomalyRandom.NextDouble()*360;anomalyFired=0;break;
                case AnomalyAct.Dive: anomalyPrey=hero.NetworkObjectId;break;
                case AnomalyAct.Breath: m.Side=(sbyte)(anomalyRandom.Next(2)*2-1);break;
            }
            if(who==0) s.BentAct=m;else if(who==1) s.WatcherAct=m;else s.MawAct=m;
            AnomalyEventClientRpc(AnomalyEvent.Act,(byte)act,m.From);
            EnemySoundClientRpc(GameSound.EnemyWindup,body.transform.position+Vector3.up*3,hero.OwnerClientId);
        }
        // A lone hero is tied to a star on the floor; in a group the two who stand farthest apart are tied together.
        void TieBond(ref AnomalyMove m,in AnomalyState s,AstralPlayer hero,AstralPlayer[] players)
        {
            m.Prey=hero.NetworkObjectId;
            if(AnomalyRules.Pairs(s.Phase,players.Length))
            {
                float far=-1;
                for(int i=0;i<players.Length;i++)
                    for(int j=0;j<i;j++)
                    {
                        float d=FlatDistance(players[i].transform.position,players[j].transform.position);
                        if(d>far) { far=d;m.Prey=players[i].NetworkObjectId;m.Other=players[j].NetworkObjectId; }
                    }
                return;
            }
            Vector3 at=hero.transform.position,best=s.Center;float score=-100;
            for(int k=0;k<24;k++)
            {
                Vector3 spot=at+AnomalyActs.Ahead(k*15+(float)anomalyRandom.NextDouble()*15)*(9+2.5f*(k%2));
                if(FlatDistance(spot,s.Center)>s.Radius-2) continue;
                // Not inside the circle Delin may be cutting, not under any of them.
                float v=(float)anomalyRandom.NextDouble()*2;
                if(s.BentAct.Kind==AnomalyAct.Storm && FlatDistance(spot,s.BentAct.From)<AnomalyActs.StormRadius+2) v-=20;
                foreach(var e in Live) if(e && e.IsAnomaly && FlatDistance(spot,e.transform.position)<3.5f) v-=5;
                if(v>score) { score=v;best=spot; }
            }
            m.From=SectorWorld.Instance.SurfacePoint(best);
        }
        void Catch(int who,AstralPlayer p,float damage,Vector3 from,ulong part=0)
        {
            if(anomalyCaught[who].Add(p.NetworkObjectId*4+part)) Wound(p,damage,from);
        }
        static float YawTo(Vector3 from,Vector3 to,float fallback) { Vector3 d=Flat(to-from);return d.sqrMagnitude>.1f ? Quaternion.LookRotation(d).eulerAngles.y : fallback; }

        void TickActs(ref AnomalyState s,double now,AstralEnemy bent,AstralEnemy maw,AstralPlayer[] players)
        {
            if(s.BentAct.On) { TickBentAct(ref s.BentAct,s,now,bent,players);Expire(ref s.BentAct,now); }
            if(s.WatcherAct.On) { TickWatcherAct(ref s.WatcherAct,s,now,players);Expire(ref s.WatcherAct,now); }
            if(s.MawAct.On) { TickMawAct(ref s.MawAct,s,now,maw,players);Expire(ref s.MawAct,now); }
            TickChain(ref s,now,bent,maw,players);
        }
        static void Expire(ref AnomalyMove m,double now) { if(now>=m.At+AnomalyActs.Lasts(m.Kind)) m.Kind=AnomalyAct.None; }

        void TickBentAct(ref AnomalyMove m,in AnomalyState s,double now,AstralEnemy bent,AstralPlayer[] players)
        {
            switch(m.Kind)
            {
                case AnomalyAct.Wave:
                    for(int k=0;k<3;k++)
                    {
                        double launch=AnomalyActs.WaveAt(m,k);
                        if(m.Yaw[k]==AnomalyActs.Unset)
                        {
                            if(now<launch-AnomalyActs.WaveLock || players.Length==0) continue;
                            m.Yaw[k]=YawTo(m.From,players[(k+anomalyRandom.Next(players.Length))%players.Length].transform.position,m.Turn);
                        }
                        if(now<launch) { bent.TurnToward(AnomalyActs.Ahead(m.Yaw[k]),360);break; }
                        float front=(float)(now-launch)*AnomalyActs.WaveSpeed,back=front-AnomalyActs.WaveSpeed*Time.deltaTime-1;
                        Vector3 dir=AnomalyActs.Ahead(m.Yaw[k]),side=Vector3.Cross(Vector3.up,dir);
                        foreach(var p in players)
                        {
                            Vector3 o=Flat(p.transform.position-m.From);float along=Vector3.Dot(o,dir);
                            if(along>=back && along<=front+.6f && Mathf.Abs(Vector3.Dot(o,side))<=AnomalyActs.WaveHalf+.2f && Clearance(p)<2.6f)
                                Catch(0,p,AnomalyActs.WaveDamage,m.From,(ulong)k);
                        }
                    }
                    break;
                case AnomalyAct.Cage:
                    bent.TurnToward(m.From-bent.transform.position,160);
                    if(now<m.At) break;
                    float half=AnomalyActs.CageHalf(m,now);bool shut=AnomalyActs.Done(m,now)>=1;
                    var turn=Quaternion.AngleAxis(-m.Turn-m.Side*90,Vector3.up);
                    foreach(var p in players)
                    {
                        // Turned so that the way out lies ahead.
                        Vector3 q=turn*Flat(p.transform.position-m.From);float x=Mathf.Abs(q.x),z=Mathf.Abs(q.z),reach=Mathf.Max(x,z);
                        if(Clearance(p)>2.6f || reach>half+.35f) continue;
                        bool way=q.z>0 && x<=AnomalyActs.CageGap && q.z>=x;
                        if(shut || reach>half-.3f && !way) Catch(0,p,AnomalyActs.CageDamage,m.From);
                    }
                    break;
                case AnomalyAct.Storm:
                    if(now<m.At || anomalyCuts>=AnomalyActs.StormCuts || now<m.At+anomalyCuts*AnomalyActs.StormStep) break;
                    anomalyCuts++;
                    foreach(var p in players)
                        if(FlatDistance(p.transform.position,m.From)<=AnomalyActs.StormRadius && Clearance(p)<5) p.ReceiveDamage(AnomalyActs.StormDamage*AnomalyRules.Might(s.Phase),m.From);
                    break;
                case AnomalyAct.Halves:
                    bent.TurnToward(m.From-bent.transform.position,160);
                    if(anomalyCuts>1 || now<m.At+anomalyCuts*AnomalyActs.HalvesFlip) break;
                    int struck=anomalyCuts++==0 ? m.Side : -m.Side;
                    foreach(var p in players)
                        if(AnomalyActs.HalfOf(m,p.transform.position)==struck && Clearance(p)<6) Catch(0,p,AnomalyActs.HalvesDamage,p.transform.position,(ulong)anomalyCuts);
                    break;
                case AnomalyAct.Dial:
                    float turned=AnomalyActs.DialYaw(m,now);
                    bent.TurnToward(AnomalyActs.Ahead(turned),now<m.At ? 200 : 900);
                    if(now<m.At) break;
                    for(int k=0;k<2;k++)
                    {
                        Vector3 dir=AnomalyActs.Ahead(turned+k*180),across=Vector3.Cross(Vector3.up,dir);
                        foreach(var p in players)
                        {
                            Vector3 o=Flat(p.transform.position-m.From);
                            if(Vector3.Dot(o,dir)>AnomalyActs.DialFrom && Mathf.Abs(Vector3.Dot(o,across))<=AnomalyActs.DialHalf+.25f && Clearance(p)<AnomalyActs.DialHop) Catch(0,p,AnomalyActs.DialDamage,m.From,(ulong)k);
                        }
                    }
                    break;
            }
        }

        void TickWatcherAct(ref AnomalyMove m,in AnomalyState s,double now,AstralPlayer[] players)
        {
            if(m.Kind==AnomalyAct.Copies)
            {
                for(int k=0;k<3;k++)
                {
                    double launch=AnomalyActs.CopyAt(m,k);Vector3 from=AnomalyActs.Copy(s,m,k);
                    if(m.Yaw[k]==AnomalyActs.Unset)
                    {
                        if(now<launch-AnomalyActs.CopyLock || players.Length==0) continue;
                        m.Yaw[k]=YawTo(from,players[(k+anomalyRandom.Next(players.Length))%players.Length].transform.position,m.Turn+k*120+180);
                    }
                    if(now<launch || anomalyFired!=k) continue;
                    anomalyFired++;
                    Vector3 to=AnomalyArena.Along(s,from,AnomalyActs.Ahead(m.Yaw[k]));
                    foreach(var p in players)
                        if(KaraxArena.SegmentDistance(p.transform.position,from,to)<=AnomalyArena.LineHalf+.35f && Clearance(p)<2.2f) Catch(1,p,AnomalyActs.CopyDamage,from,(ulong)k);
                }
                return;
            }
            if(m.Kind==AnomalyAct.Away || m.Kind==AnomalyAct.Eclipse)
            {
                if(anomalyJudged || now<m.At+.06) return;
                anomalyJudged=true;bool away=m.Kind==AnomalyAct.Away;
                foreach(var p in players)
                {
                    if(away ? Vector3.Angle(Flat(p.transform.forward),Flat(transform.position-p.transform.position))>AnomalyActs.AwayAngle : AnomalyActs.Shaded(m,p.transform.position)) continue;
                    Catch(1,p,away ? AnomalyActs.AwayDamage : AnomalyActs.EclipseDamage,transform.position);
                    AnomalyEventClientRpc(AnomalyEvent.Judged,(byte)m.Kind,p.transform.position);
                }
                return;
            }
            // The look: where everyone stood just after the eyes opened, and where they are a moment later.
            if(now<m.At+AnomalyActs.JudgeFrom || anomalyJudged) return;
            if(anomalyStood.Count==0) { foreach(var p in players) anomalyStood[p.NetworkObjectId]=p.transform.position;return; }
            if(now<m.At+AnomalyActs.JudgeFrom+AnomalyActs.JudgeFor) return;
            anomalyJudged=true;
            foreach(var p in players)
            {
                if(!anomalyStood.TryGetValue(p.NetworkObjectId,out var stood)) continue;
                float moved=Vector3.Distance(stood,p.transform.position);
                var order=AnomalyActs.Order(m,p.NetworkObjectId);
                if(order==AnomalyAct.Still ? moved<=AnomalyActs.StillSlack : moved>=AnomalyActs.RunLeast) continue;
                Catch(1,p,AnomalyActs.JudgeDamage,transform.position);
                AnomalyEventClientRpc(AnomalyEvent.Judged,(byte)order,p.transform.position);
            }
        }

        void TickMawAct(ref AnomalyMove m,in AnomalyState s,double now,AstralEnemy maw,AstralPlayer[] players)
        {
            switch(m.Kind)
            {
                case AnomalyAct.Pull:
                    var near=ClosestTo(m.From,players);
                    if(near && now<m.At) maw.TurnToward(near.transform.position-m.From,110);
                    if(now<m.At || anomalyCaught[2].Contains(ulong.MaxValue)) break;
                    anomalyCaught[2].Add(ulong.MaxValue);
                    foreach(var p in players)
                        if(FlatDistance(p.transform.position,m.From)<=AnomalyActs.PullSnap && Clearance(p)<3.5f) Catch(2,p,AnomalyActs.PullDamage,m.From);
                    break;
                case AnomalyAct.Dive:
                    if(now<m.At)
                    {
                        // Only the shadow is left on the floor; it stops before it bursts out.
                        AstralPlayer prey=null;foreach(var p in players) if(p.NetworkObjectId==anomalyPrey) prey=p;
                        if(!prey) prey=ClosestTo(m.From,players);
                        if(prey && now>m.At-AnomalyActs.Warn(m.Kind)+AnomalyActs.DiveSink && now<m.At-AnomalyActs.DiveLock)
                        {
                            Vector3 to=Vector3.MoveTowards(Flat(maw.transform.position),Flat(prey.transform.position),AnomalyActs.DiveSpeed*Time.deltaTime);
                            maw.AnomalyPlace(KaraxReach(maw.transform.position,new Vector3(to.x,maw.transform.position.y,to.z)));
                        }
                        m.From=maw.transform.position;break;
                    }
                    float run=AnomalyActs.Done(m,now)*AnomalyActs.WaveRun;
                    foreach(var p in players)
                    {
                        float far=FlatDistance(p.transform.position,m.From);
                        if(now<m.At+.15 && far<=AnomalyActs.DiveRadius && Clearance(p)<4) Catch(2,p,AnomalyActs.DiveDamage,m.From);
                        else if(run>AnomalyActs.DiveRadius && Mathf.Abs(far-run)<=AnomalyActs.RingHalf && Clearance(p)<.45f) Catch(2,p,AnomalyActs.RingDamage,m.From);
                    }
                    break;
                case AnomalyAct.Shower:
                    if(anomalyDropped<AnomalyActs.Stars && now>=m.At+anomalyDropped*AnomalyActs.StarStep)
                    {
                        anomalyDropped++;
                        foreach(var p in players)
                        {
                            Vector3 spot=SectorWorld.Instance.SurfacePoint(p.transform.position);
                            anomalyStars.Add((spot,now+AnomalyActs.StarDelay));AnomalyEventClientRpc(AnomalyEvent.Star,0,spot);
                        }
                    }
                    for(int i=anomalyStars.Count-1;i>=0;i--)
                    {
                        var star=anomalyStars[i];
                        if(now<star.at) continue;
                        anomalyStars.RemoveAt(i);
                        foreach(var p in players)
                            if(FlatDistance(p.transform.position,star.point)<=AnomalyActs.StarRadius && Clearance(p)<3) Wound(p,AnomalyActs.StarDamage,star.point);
                    }
                    break;
                case AnomalyAct.Bond:
                    if(now<m.At || anomalyCaught[2].Contains(ulong.MaxValue)) break;
                    anomalyCaught[2].Add(ulong.MaxValue);
                    AstralPlayer tied=Hero(players,m.Prey),other=m.Other!=0 ? Hero(players,m.Other) : null;
                    // Whoever is left of a pair is free.
                    if(!tied || m.Other!=0 && !other) break;
                    byte met=(byte)(FlatDistance(tied.transform.position,other ? other.transform.position : m.From)<=AnomalyActs.BondReach ? 1 : 0);
                    foreach(var p in new[]{tied,other})
                    {
                        if(!p) continue;
                        AnomalyEventClientRpc(AnomalyEvent.Bond,met,p.transform.position);
                        if(met==0) Catch(2,p,AnomalyActs.BondDamage,maw.transform.position);
                    }
                    break;
                case AnomalyAct.Breath:
                    float yaw=AnomalyActs.BreathYaw(m,now);
                    maw.TurnToward(AnomalyActs.Ahead(yaw),now<m.At ? 200 : 900);
                    if(now<m.At) break;
                    foreach(var p in players)
                    {
                        Vector3 o=Flat(p.transform.position-m.From);float far=o.magnitude;
                        if(far>AnomalyActs.BreathNear && far<AnomalyActs.BreathLength && Vector3.Angle(o,AnomalyActs.Ahead(yaw))<=AnomalyActs.BreathHalf && Clearance(p)<3.5f) Catch(2,p,AnomalyActs.BreathDamage,m.From);
                    }
                    break;
            }
        }

        // The owner of a hero adds this to its own steering.
        internal static Vector3 AnomalyDrift(Vector3 at)
        {
            var lead=AnomalyLead;
            return lead ? AnomalyActs.Pull(lead.Anomaly.Value.MawAct,at,lead.Now) : Vector3.zero;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal void ReviewPhase(int phase)
        {
            var s=Anomaly.Value;s.Phase=(byte)phase;s.Floors=0;s.Lines=s.Lunge=s.Bite=s.Slashes=0;s.BentAct=s.WatcherAct=s.MawAct=default;anomalyChain.Clear();
            ClearSeams(ref s);BeginSkirmish(ref s,Now);anomalyStrikes=1;Anomaly.Value=s;
        }
        internal void ReviewAct(AnomalyAct act)
        {
            anomalyStrikes=4;var s=Anomaly.Value;BeginAct(ref s,Now,act,AnomalyOf(AnomalyKind.Bent),AnomalyOf(AnomalyKind.Maw),KaraxPlayers());Anomaly.Value=s;
        }
#endif
    }
}
