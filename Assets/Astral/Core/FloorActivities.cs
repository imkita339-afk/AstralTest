using System;
using System.Collections.Generic;
using System.Linq;

namespace Astral.Core
{
    // Activity rooms of an open floor: one star merchant in a dead end, plus a few special
    // encounters. Uses its own seed stream, so the topology of existing seeds is unchanged.
    public sealed partial class FloorLayout
    {
        static readonly RoomKind[] ActivityKinds={RoomKind.Trial,RoomKind.Altar,RoomKind.Elite,RoomKind.Traps};
        public static bool IsActivity(RoomKind kind) => kind==RoomKind.Trial || kind==RoomKind.Altar || kind==RoomKind.Elite || kind==RoomKind.Traps || kind==RoomKind.Planetarium;
        // Rooms without a fight on entry: the party simply walks in.
        public static bool IsPeaceful(RoomKind kind) => kind==RoomKind.Start || kind==RoomKind.Treasure || kind==RoomKind.Merchant || kind==RoomKind.Altar || kind==RoomKind.Traps || kind==RoomKind.Planetarium;

        bool IsTip(int i) => i>0 && i!=End && i!=Treasure && rooms[i].Neighbors.Count==1;

        // Whether a new site at (x,z) would still leave a dead end that no special room owns.
        bool KeepsTip(int x,int z)
        {
            int touching=0;
            foreach(var room in rooms) if(Math.Abs(room.X-x)+Math.Abs(room.Z-z)==1) touching++;
            if(touching==1) return true;
            for(int i=0;i<rooms.Count;i++) if(IsTip(i) && Math.Abs(rooms[i].X-x)+Math.Abs(rooms[i].Z-z)!=1) return true;
            return false;
        }

        // Guarantees a free dead end for the merchant. Usually one already exists; otherwise a
        // single extra site is attached where it touches exactly one ordinary room.
        void EnsureMerchantLeaf(int seed)
        {
            var rng=new Random(TowerRoute.Seed(seed,0,0,61));
            var tips=Enumerable.Range(0,rooms.Count).Where(IsTip).ToList();
            if(tips.Count==0)
            {
                var sites=new List<(int x,int z,int parent)>();
                for(int p=1;p<rooms.Count;p++)
                {
                    if(p==End || p==Treasure) continue;
                    for(int d=0;d<4;d++)
                    {
                        int x=rooms[p].X+DX[d],z=rooms[p].Z+DZ[d];
                        if(At(x,z)>=0) continue;
                        int touching=0;
                        foreach(var room in rooms) if(Math.Abs(room.X-x)+Math.Abs(room.Z-z)==1) touching++;
                        if(touching==1) sites.Add((x,z,p));
                    }
                }
                if(sites.Count==0) return;
                var site=sites[rng.Next(sites.Count)];
                int index=rooms.Count;var leaf=new FloorRoom(site.x,site.z,0);
                rooms.Add(leaf);leaf.Connect(site.parent);rooms[site.parent].Connect(index);
                tips.Add(index);
            }
            Merchant=tips[rng.Next(tips.Count)];
        }

        void AssignActivities(int seed)
        {
            if(Merchant>0 && Merchant<rooms.Count) rooms[Merchant].Kind=RoomKind.Merchant;
            var rng=new Random(TowerRoute.Seed(seed,0,0,62));
            // Main route from the arrival site to the exit.
            var route=new HashSet<int>{Start};
            for(int at=Start,guard=0;at!=End && at>=0 && guard<rooms.Count;guard++) { at=NextOnPath(at,End);if(at>=0) route.Add(at); }
            var pool=Enumerable.Range(1,rooms.Count-1).Where(i=>rooms[i].Kind==RoomKind.Combat).ToList();
            int wanted=rooms.Count<=10 ? 2 : rooms.Count<=13 ? 3 : 4;
            // Reserve a quiet site for the planetarium and at least two ordinary fights.
            wanted=Math.Min(wanted,pool.Count-3);
            var kinds=new[]{RoomKind.Planetarium}.Concat(ActivityKinds.OrderBy(_=>rng.Next()).Take(wanted)).ToArray();
            foreach(var kind in kinds)
            {
                int best=-1;double bestScore=double.MinValue;
                foreach(int i in pool)
                {
                    if(rooms[i].Kind!=RoomKind.Combat) continue;
                    var room=rooms[i];
                    bool onRoute=route.Contains(i);
                    double score=rng.NextDouble()*1.5;
                    // The first room is a plain fight; activities sit deeper in the floor.
                    if(room.Depth<2) score-=4;
                    if(room.Neighbors.Any(n=>IsActivity(rooms[n].Kind) || rooms[n].Kind==RoomKind.Merchant)) score-=2.5;
                    // Fights on the way up; quiet activities on the side branches.
                    if(kind==RoomKind.Trial || kind==RoomKind.Elite) score+=(onRoute ? 2 : 0)+room.Depth*.25;
                    else score+=(onRoute ? 0 : 2)+(room.Neighbors.Count==1 ? 1.5 : 0);
                    if(score>bestScore) { bestScore=score;best=i; }
                }
                if(best<0) break;
                rooms[best].Kind=kind;
            }
        }

        public int FirstOfKind(RoomKind kind)
        {
            for(int i=0;i<rooms.Count;i++) if(rooms[i].Kind==kind) return i;
            return -1;
        }
    }
}
