using System;
using System.Collections.Generic;

namespace Astral.Core
{
    // Endless floors carry neighbouring biomes in contiguous zones. Every site keeps exactly one
    // biome; zones are graph balls, so each zone is connected and has few, readable borders.
    // Pure function of the layout and the replicated floor state: identical on every peer.
    public static class FloorBiomes
    {
        public const float MinShare=.3f, MaxShare=.5f;

        // anchorAtExit: the zone grows from the exit (a preview of the next biome);
        // otherwise it grows from the arrival site (the biome the players came from).
        public static BiomeId[] Assign(FloorLayout layout,BiomeId primary,BiomeId zone,bool anchorAtExit,int seed,BiomeId? pocket=null)
        {
            int count=layout.Rooms.Count;var result=new BiomeId[count];
            for(int i=0;i<count;i++) result[i]=primary;
            if(zone==primary || count<4) return result;
            int anchor=anchorAtExit ? layout.End : layout.Start;
            int keep=anchorAtExit ? layout.Start : layout.End;
            var rng=new Random(TowerRoute.Seed(seed,0,0,41));
            int limit=Math.Max(1,(int)Math.Floor(count*MaxShare));
            int target=Math.Min(limit,Math.Max(1,(int)Math.Round(count*(MinShare+(MaxShare-.06f-MinShare)*rng.NextDouble()))));
            var distance=Distances(layout,anchor);
            var inZone=new bool[count];int members=0;
            // Grow from the anchor one frontier site at a time. A site whose removal would split
            // the remaining primary takes the cut-off pieces with it, so both zones stay whole.
            bool TryAdd(int room)
            {
                if(inZone[room] || room==keep) return false;
                inZone[room]=true;
                var reach=Reachable(layout,keep,inZone);
                var absorbed=new System.Collections.Generic.List<int>();
                for(int i=0;i<count;i++) if(!inZone[i] && !reach[i]) absorbed.Add(i);
                if(members+1+absorbed.Count>limit) { inZone[room]=false;return false; }
                foreach(int i in absorbed) inZone[i]=true;
                members+=1+absorbed.Count;return true;
            }
            if(!TryAdd(anchor)) return result;
            while(members<target)
            {
                int best=-1;double bestScore=double.MaxValue;
                for(int i=0;i<count;i++)
                {
                    if(inZone[i] || i==keep) continue;
                    bool frontier=false;foreach(int n in layout.Rooms[i].Neighbors) if(inZone[n]) frontier=true;
                    if(!frontier) continue;
                    double score=distance[i]+rng.NextDouble()*.9;
                    if(score<bestScore) { bestScore=score;best=i; }
                }
                if(best<0 || !TryAdd(best)) break;
            }
            for(int i=0;i<count;i++) if(inZone[i]) result[i]=zone;
            // An optional quiet pocket: the treasure leaf, when it sits deep inside the primary zone.
            if(pocket.HasValue && pocket.Value!=primary && pocket.Value!=zone && layout.Treasure>0 && layout.Treasure<count)
            {
                int t=layout.Treasure;bool isolated=result[t]==primary && layout.Rooms[t].Neighbors.Count==1;
                foreach(int n in layout.Rooms[t].Neighbors) if(result[n]!=primary || n==layout.Start) isolated=false;
                if(isolated) result[t]=pocket.Value;
            }
            return result;
        }

        static bool[] Reachable(FloorLayout layout,int from,bool[] blocked)
        {
            var seen=new bool[layout.Rooms.Count];var queue=new Queue<int>();
            seen[from]=true;queue.Enqueue(from);
            while(queue.Count>0)
            {
                int current=queue.Dequeue();
                foreach(int n in layout.Rooms[current].Neighbors) if(!seen[n] && !blocked[n]) { seen[n]=true;queue.Enqueue(n); }
            }
            return seen;
        }

        public static int[] Distances(FloorLayout layout,int from)
        {
            var distance=new int[layout.Rooms.Count];
            for(int i=0;i<distance.Length;i++) distance[i]=int.MaxValue;
            var queue=new Queue<int>();distance[from]=0;queue.Enqueue(from);
            while(queue.Count>0)
            {
                int current=queue.Dequeue();
                foreach(int next in layout.Rooms[current].Neighbors)
                    if(distance[next]==int.MaxValue) { distance[next]=distance[current]+1;queue.Enqueue(next); }
            }
            return distance;
        }

        // Every zone must be reachable through sites of the same biome, and borders are few.
        public static bool ZonesConnected(FloorLayout layout,BiomeId[] biomes)
        {
            var seen=new bool[biomes.Length];
            var groups=new HashSet<BiomeId>();
            for(int i=0;i<biomes.Length;i++)
            {
                if(seen[i]) continue;
                if(!groups.Add(biomes[i])) return false;
                var queue=new Queue<int>();queue.Enqueue(i);seen[i]=true;
                while(queue.Count>0)
                {
                    int current=queue.Dequeue();
                    foreach(int n in layout.Rooms[current].Neighbors)
                        if(!seen[n] && biomes[n]==biomes[i]) { seen[n]=true;queue.Enqueue(n); }
                }
            }
            return true;
        }
    }
}
