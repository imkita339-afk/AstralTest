using System;
using System.Collections.Generic;
using System.Linq;
using Astral.Core;

static class ActivityRoomCases
{
    public static void Run(Action<bool,string> check)
    {
        bool merchantLeaf=true,oneMerchant=true,activitiesSane=true,deterministic=true,specialsKept=true,connected=true;
        var seen=new HashSet<RoomKind>();
        for(int seed=1;seed<=2000;seed++)
        for(int count=8;count<=16;count+=4)
        {
            var layout=FloorLayout.GenerateOpen(seed,count);
            var rooms=layout.Rooms;
            int merchants=rooms.Count(r=>r.Kind==RoomKind.Merchant);
            if(merchants!=1) oneMerchant=false;
            if(layout.Merchant<1 || rooms[layout.Merchant].Kind!=RoomKind.Merchant || rooms[layout.Merchant].Neighbors.Count!=1) merchantLeaf=false;
            if(rooms[layout.End].Kind!=RoomKind.Exit || rooms[layout.Treasure].Kind!=RoomKind.Treasure || rooms[0].Kind!=RoomKind.Start) specialsKept=false;
            var activities=Enumerable.Range(0,rooms.Count).Where(i=>FloorLayout.IsActivity(rooms[i].Kind)).ToList();
            foreach(int i in activities) seen.Add(rooms[i].Kind);
            if(activities.Count<1 || activities.Count>5 || activities.Select(i=>rooms[i].Kind).Distinct().Count()!=activities.Count || activities.Any(i=>rooms[i].Depth<1)) activitiesSane=false;
            if(rooms.Count(r=>r.Kind==RoomKind.Planetarium)!=1 || !FloorLayout.IsPeaceful(RoomKind.Planetarium)) specialsKept=false;
            if(rooms.Count(r=>r.Kind==RoomKind.Combat)<2) activitiesSane=false;
            var again=FloorLayout.GenerateOpen(seed,count);
            if(again.Rooms.Count!=rooms.Count || Enumerable.Range(0,rooms.Count).Any(i=>again.Rooms[i].Kind!=rooms[i].Kind)) deterministic=false;
            var distance=FloorBiomes.Distances(layout,0);
            if(distance.Any(d=>d==int.MaxValue)) connected=false;
        }
        check(oneMerchant && merchantLeaf,"Every floor has exactly one star merchant, in a dead end");
        check(specialsKept,"Every open floor has one peaceful planetarium and keeps its start, exit and treasure");
        check(activitiesSane,"Activity rooms are distinct, away from the start, and leave ordinary fights");
        check(seen.SetEquals(new[]{RoomKind.Trial,RoomKind.Altar,RoomKind.Elite,RoomKind.Traps,RoomKind.Planetarium}),"All five activity rooms appear across floors");
        check(deterministic && connected,"Activity layout is deterministic and every room stays reachable");
        check(DustEconomy.SellPrice(2)<DustEconomy.BuyPrice(2) && DustEconomy.SellPrice(1)<DustEconomy.BuyPrice(1),"The merchant never buys a star back for more than it sells");
    }
}
