using System;
using System.Collections.Generic;

namespace Astral.Core
{
    // Activity rooms follow the original kinds so existing ordinals stay stable.
    public enum RoomKind { Start, Combat, Treasure, Boss, Exit, Merchant, Trial, Altar, Elite, Traps, Planetarium }

    public sealed class FloorRoom
    {
        public int X { get; }
        public int Z { get; }
        public int Depth { get; internal set; }
        public RoomKind Kind { get; internal set; }
        public IReadOnlyList<int> Neighbors => neighbors;
        readonly List<int> neighbors = new List<int>();
        internal FloorRoom(int x, int z, int depth) { X=x; Z=z; Depth=depth; Kind=RoomKind.Combat; }
        internal void Connect(int room) => neighbors.Add(room);
    }

    // A grid tree: touching rooms always share a door, with no accidental shortcuts.
    public sealed partial class FloorLayout
    {
        public const int MinRooms=8, MaxRooms=16;
        public const float RoomSize=24, Spacing=32, DoorWidth=6;
        public IReadOnlyList<FloorRoom> Rooms => rooms;
        public int Start => 0;
        public int End { get; private set; }
        public int Boss => End; // Legacy address; encounter type is determined by Kind.
        public int Treasure { get; private set; }
        public int Merchant { get; private set; }=-1;
        readonly List<FloorRoom> rooms = new List<FloorRoom>();
        static readonly int[] DX={0,1,0,-1}, DZ={1,0,-1,0};

        public static FloorLayout Generate(int seed, int count=10, bool endBoss=false)
        {
            count=Math.Max(MinRooms,Math.Min(MaxRooms,count));
            var rng=new Random(seed);
            for(int attempt=0;attempt<128;attempt++)
            {
                var floor=new FloorLayout();
                floor.rooms.Add(new FloorRoom(0,0,0));
                while(floor.rooms.Count<count)
                {
                    var candidates=new List<(int x,int z,int parent)>();
                    for(int p=0;p<floor.rooms.Count;p++)
                    for(int d=0;d<4;d++)
                    {
                        int x=floor.rooms[p].X+DX[d], z=floor.rooms[p].Z+DZ[d];
                        if(floor.At(x,z)>=0) continue;
                        int touching=0;
                        foreach(var room in floor.rooms)
                            if(Math.Abs(room.X-x)+Math.Abs(room.Z-z)==1) touching++;
                        if(touching==1) candidates.Add((x,z,p));
                    }
                    var next=candidates[rng.Next(candidates.Count)];
                    floor.Add(next.x,next.z,next.parent);
                }
                int leaves=0, deepest=0;
                for(int i=1;i<count;i++)
                    if(floor.rooms[i].Neighbors.Count==1) { leaves++; deepest=Math.Max(deepest,floor.rooms[i].Depth); }
                if(leaves>=3 && deepest>=4) { floor.AssignSpecialRooms(rng,endBoss); return floor; }
            }
            // Bounded fallback preserves the route and branch guarantees even for unusual seeds.
            var fallback=new FloorLayout();
            fallback.rooms.Add(new FloorRoom(0,0,0));
            for(int i=1;i<count-3;i++) fallback.Add(i,0,i-1);
            fallback.Add(0,1,0); fallback.Add(0,-1,0); fallback.Add(-1,0,0);
            fallback.AssignSpecialRooms(rng,endBoss);
            return fallback;
        }
        // An open landscape graph: a guaranteed loop, a long ascent and optional branches.
        public static FloorLayout GenerateOpen(int seed,int count=10,bool endBoss=false)
        {
            count=Math.Max(MinRooms,Math.Min(MaxRooms,count));var rng=new Random(seed);
            var floor=new FloorLayout();int rotation=rng.Next(4),mirror=rng.Next(2)==0 ? -1 : 1;
            (int x,int z) Transform(int x,int z)
            {
                x*=mirror;for(int i=0;i<rotation;i++) { int old=x;x=-z;z=old; }return (x,z);
            }
            void Cell(int x,int z)
            {
                var c=Transform(x,z);int index=floor.rooms.Count;
                var room=new FloorRoom(c.x,c.z,0);floor.rooms.Add(room);
                for(int i=0;i<index;i++) if(Math.Abs(floor.rooms[i].X-c.x)+Math.Abs(floor.rooms[i].Z-c.z)==1)
                { room.Connect(i);floor.rooms[i].Connect(index); }
            }
            Cell(0,0);Cell(1,0);Cell(1,1);Cell(0,1);Cell(2,0);Cell(3,0);Cell(4,0);Cell(-1,1);
            floor.End=6;floor.Treasure=7;
            while(floor.rooms.Count<count)
            {
                var candidates=new List<(int x,int z)>();
                foreach(var room in floor.rooms)
                for(int d=0;d<4;d++)
                {
                    int x=room.X+DX[d],z=room.Z+DZ[d];
                    if(floor.At(x,z)>=0 || candidates.Contains((x,z))) continue;
                    // Preserve two distinct optional/main-route tips; all other neighboring sites connect.
                    if(Math.Abs(floor.rooms[floor.End].X-x)+Math.Abs(floor.rooms[floor.End].Z-z)==1 || Math.Abs(floor.rooms[floor.Treasure].X-x)+Math.Abs(floor.rooms[floor.Treasure].Z-z)==1) continue;
                    candidates.Add((x,z));
                }
                // The last site keeps a free dead end for the star merchant whenever it can.
                if(floor.rooms.Count==count-1)
                {
                    var keep=candidates.FindAll(c=>floor.KeepsTip(c.x,c.z));
                    if(keep.Count>0) candidates=keep;
                }
                var next=candidates[rng.Next(candidates.Count)];int inverseX=next.x,inverseZ=next.z;
                for(int i=0;i<rotation;i++) { int old=inverseX;inverseX=inverseZ;inverseZ=-old; }
                Cell(inverseX*mirror,inverseZ);
            }
            floor.EnsureMerchantLeaf(seed);
            var queue=new Queue<int>();var visited=new HashSet<int>{0};queue.Enqueue(0);
            while(queue.Count>0)
            {
                int current=queue.Dequeue();foreach(int next in floor.rooms[current].Neighbors)
                    if(visited.Add(next)) { floor.rooms[next].Depth=floor.rooms[current].Depth+1;queue.Enqueue(next); }
            }
            floor.rooms[0].Kind=RoomKind.Start;floor.rooms[floor.End].Kind=endBoss ? RoomKind.Boss : RoomKind.Exit;
            floor.rooms[floor.Treasure].Kind=RoomKind.Treasure;
            floor.AssignActivities(seed);return floor;
        }
        void Add(int x,int z,int parent)
        {
            int index=rooms.Count;
            var room=new FloorRoom(x,z,rooms[parent].Depth+1);
            room.Connect(parent); rooms[parent].Connect(index); rooms.Add(room);
        }
        void AssignSpecialRooms(Random rng,bool endBoss)
        {
            rooms[0].Kind=RoomKind.Start;
            var leaves=new List<int>();
            for(int i=1;i<rooms.Count;i++) if(rooms[i].Neighbors.Count==1) leaves.Add(i);
            End=leaves[0];
            foreach(int i in leaves) if(rooms[i].Depth>rooms[End].Depth) End=i;
            rooms[End].Kind=endBoss ? RoomKind.Boss : RoomKind.Exit;
            leaves.Remove(End);
            Treasure=leaves[rng.Next(leaves.Count)];
            rooms[Treasure].Kind=RoomKind.Treasure;
            leaves.Remove(Treasure);
            rooms[leaves[rng.Next(leaves.Count)]].Kind=RoomKind.Planetarium;
        }
        public int At(int x,int z)
        {
            for(int i=0;i<rooms.Count;i++) if(rooms[i].X==x && rooms[i].Z==z) return i;
            return -1;
        }
        public bool CanEnter(int room,int clearedMask)
        {
            if(room<0 || room>=rooms.Count || (clearedMask&(1<<room))!=0) return false;
            foreach(int neighbor in rooms[room].Neighbors) if((clearedMask&(1<<neighbor))!=0) return true;
            return false;
        }
        public int NextOnPath(int from,int to)
        {
            if(from<0 || to<0 || from>=rooms.Count || to>=rooms.Count) return -1;
            if(from==to) return to;
            var parent=new int[rooms.Count];
            for(int i=0;i<parent.Length;i++) parent[i]=-1;
            var queue=new Queue<int>(); queue.Enqueue(from); parent[from]=from;
            while(queue.Count>0)
            {
                int current=queue.Dequeue();
                foreach(int neighbor in rooms[current].Neighbors)
                {
                    if(parent[neighbor]>=0) continue;
                    parent[neighbor]=current;
                    if(neighbor==to)
                    {
                        int step=to;
                        while(parent[step]!=from) step=parent[step];
                        return step;
                    }
                    queue.Enqueue(neighbor);
                }
            }
            return -1;
        }
    }
}
