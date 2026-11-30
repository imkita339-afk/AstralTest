using System.Collections.Generic;
using UnityEngine;

namespace Astral
{
    // Client-side record of confirmed hits: floating numbers, health-bar reactions and the
    // local hero's statistics for the end-of-run report.
    internal static class DamageFeed
    {
        internal sealed class Number
        {
            public ulong Enemy,Owner;
            public DamageSource Source;
            public float Amount,Born,Bumped,Seed,Weight;
            public int Stack;
            public Vector3 World;
            public bool Lethal,Guarded,Own;
        }
        internal struct BarState { public float Shown,Trail,TrailHoldUntil,HitAt; }

        internal static readonly List<Number> Numbers=new List<Number>();
        internal static readonly Dictionary<ulong,BarState> Bars=new Dictionary<ulong,BarState>();
        const int MaxNumbers=48;
        const float MergeWindow=.14f,MergeAge=.42f;

        internal static float Lifetime(Number n) => n.Lethal ? 1.2f : .95f;

        internal static void Report(AstralEnemy enemy,float dealt,Vector3 point,ulong owner,DamageSource source,byte flags)
        {
            if(!enemy || !(dealt>0) || !float.IsFinite(dealt)) return;
            float now=Time.unscaledTime;
            bool lethal=(flags&1)!=0,guarded=(flags&2)!=0;
            EnemyBloodVfx.Hit(enemy,dealt,owner,source,lethal);
            var local=AstralPlayer.Local;
            bool own=local && local.NetworkObjectId==owner;
            if(own) RunDamageLog.Record(dealt,source,lethal);

            if(Bars.TryGetValue(enemy.NetworkObjectId,out var bar)) { bar.HitAt=now;bar.TrailHoldUntil=now+.32f;Bars[enemy.NetworkObjectId]=bar; }

            float cap=Mathf.Max(1,Mathf.Max(enemy.HealthCap.Value,enemy.Health.Value+dealt));
            // Rapid hits of one source on one enemy (decay stacks, multi-contact sweeps) count up in one number.
            for(int i=Numbers.Count-1;i>=0;i--)
            {
                var n=Numbers[i];
                if(n.Enemy!=enemy.NetworkObjectId || n.Owner!=owner || !n.Source.Equals(source) || n.Lethal) continue;
                if(now-n.Bumped>MergeWindow || now-n.Born>MergeAge) continue;
                n.Amount+=dealt;n.Bumped=now;n.Lethal|=lethal;n.Weight=Mathf.Clamp01(n.Amount/cap);
                if(lethal) n.Born=now; // a killing blow restarts its longer flight
                return;
            }
            if(Numbers.Count>=MaxNumbers) Numbers.RemoveAt(0);
            // Numbers born together on one enemy take separate rows and alternate sides.
            int stack=0;
            foreach(var n in Numbers) if(n.Enemy==enemy.NetworkObjectId && now-n.Born<.3f) stack=Mathf.Max(stack,n.Stack+1);
            float seed=Random.value*.5f+(stack%2==0 ? .5f : 0);
            Numbers.Add(new Number{Stack=stack,Enemy=enemy.NetworkObjectId,Owner=owner,Source=source,Amount=dealt,Born=now,Bumped=now,
                Seed=seed,World=point,Lethal=lethal,Guarded=guarded,Own=own || owner==ulong.MaxValue,Weight=Mathf.Clamp01(dealt/cap)});
        }

        internal static void Prune(float now)
        {
            for(int i=Numbers.Count-1;i>=0;i--) if(now-Numbers[i].Born>Lifetime(Numbers[i])) Numbers.RemoveAt(i);
        }

        // Displayed health eases toward the real value; the pale trail waits, then drains.
        internal static BarState Bar(AstralEnemy enemy,float ratio,float now,float dt)
        {
            if(!Bars.TryGetValue(enemy.NetworkObjectId,out var bar)) bar=new BarState{Shown=ratio,Trail=ratio,HitAt=-10};
            bar.Shown=Mathf.Lerp(bar.Shown,ratio,1-Mathf.Exp(-28*dt));
            if(ratio>bar.Trail) bar.Trail=ratio;
            else if(now>=bar.TrailHoldUntil) bar.Trail=Mathf.MoveTowards(bar.Trail,ratio,dt*(.35f+(bar.Trail-ratio)*2.2f));
            if(bar.Shown>bar.Trail) bar.Trail=bar.Shown;
            Bars[enemy.NetworkObjectId]=bar;
            return bar;
        }
        internal static void ForgetMissingBars()
        {
            if(Bars.Count==0) return;
            List<ulong> stale=null;
            foreach(var id in Bars.Keys)
            {
                bool alive=false;
                foreach(var e in AstralEnemy.Live) if(e && e.NetworkObjectId==id) { alive=true;break; }
                if(!alive) (stale??=new List<ulong>()).Add(id);
            }
            if(stale!=null) foreach(var id in stale) Bars.Remove(id);
        }
        internal static void Clear() { Numbers.Clear();Bars.Clear(); }
    }

    // The local hero's damage over one run. Kept on the client from confirmed hits.
    internal static class RunDamageLog
    {
        internal sealed class Line
        {
            public DamageSource Key;
            public float Total,Best;
            public int Hits;
            public readonly List<(DamageMove Move,float Total)> Moves=new List<(DamageMove,float)>();
            public void AddMove(DamageMove move,float amount)
            {
                for(int i=0;i<Moves.Count;i++) if(Moves[i].Move==move) { Moves[i]=(move,Moves[i].Total+amount);return; }
                Moves.Add((move,amount));
            }
        }
        static RunDirector owner;
        static int runSeed=int.MinValue,lastFloor;
        internal static float Started,Ended=-1;
        internal static float Total,Best,Other;
        internal static DamageSource BestSource;
        internal static int Hits,Kills;
        internal static readonly List<float> PerSecond=new List<float>();
        internal static readonly List<Line> Items=new List<Line>();
        internal static readonly List<Line> Weapons=new List<Line>();
        internal static readonly List<(float At,int Floor)> Floors=new List<(float,int)>();
        static float Now => Time.time;
        internal static float Duration => Mathf.Max(1,(Ended>=0 ? Ended : Now)-Started);

        internal static void Sync()
        {
            var run=RunDirector.Instance;
            if(!run || !run.IsSpawned) return;
            var floor=run.Floor.Value;
            if(run!=owner || floor.RunSeed!=runSeed) Reset(run,floor.RunSeed);
            if(floor.Revision>0 && floor.GlobalFloor!=lastFloor)
            {
                if(lastFloor>0 && Ended<0) Floors.Add((Now-Started,floor.GlobalFloor));
                lastFloor=floor.GlobalFloor;
            }
            bool ended=RunDirector.Ended(run.Phase.Value);
            if(ended && Ended<0) Ended=Now;
            else if(!ended && Ended>=0) Ended=-1;
        }
        static void Reset(RunDirector run,int seed)
        {
            owner=run;runSeed=seed;lastFloor=0;Started=Now;Ended=-1;
            Total=Best=Other=0;Hits=Kills=0;BestSource=default;
            PerSecond.Clear();Items.Clear();Weapons.Clear();Floors.Clear();
            DamageFeed.Clear();
        }
        internal static void Record(float amount,DamageSource source,bool lethal)
        {
            Sync();
            if(!owner || Ended>=0) return;
            int second=Mathf.Max(0,Mathf.FloorToInt(Now-Started));
            while(PerSecond.Count<=second) PerSecond.Add(0);
            PerSecond[second]+=amount;
            Total+=amount;Hits++;if(lethal) Kills++;
            if(amount>Best) { Best=amount;BestSource=source; }
            if(source.Origin==DamageOrigin.Weapon) Add(Weapons,source.Upgrade,amount).AddMove(source.Move,amount);
            else if(source.Origin==DamageOrigin.Item) Add(Items,new DamageSource{Origin=DamageOrigin.Item,Item=source.Item},amount);
            else Other+=amount;
        }
        static Line Add(List<Line> lines,DamageSource key,float amount)
        {
            Line line=null;
            foreach(var l in lines) if(l.Key.Equals(key)) { line=l;break; }
            if(line==null) { line=new Line{Key=key};lines.Add(line); }
            line.Total+=amount;line.Hits++;line.Best=Mathf.Max(line.Best,amount);
            return line;
        }
    }
}
