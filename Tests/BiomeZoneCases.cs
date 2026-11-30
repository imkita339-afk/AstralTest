using System;
using System.Linq;
using Astral.Core;

static class BiomeZoneCases
{
    public static void Run(Action<bool,string> check)
    {
        int floors=0,pockets=0,minShare=100,maxShare=0;
        bool connected=true,anchored=true,deterministic=true,bounded=true;
        for(int seed=1;seed<=1500;seed++)
        for(int rooms=10;rooms<=16;rooms+=3)
        foreach(bool atExit in new[]{true,false})
        {
            var layout=FloorLayout.GenerateOpen(TowerRoute.Seed(seed,1,1,0),rooms);
            BiomeId? pocket=seed%2==0 ? BiomeId.WasteChute : (BiomeId?)null;
            var zones=FloorBiomes.Assign(layout,BiomeId.StarCemetery,BiomeId.Mycelium,atExit,seed,pocket);
            var again=FloorBiomes.Assign(layout,BiomeId.StarCemetery,BiomeId.Mycelium,atExit,seed,pocket);
            deterministic&=zones.SequenceEqual(again);
            connected&=FloorBiomes.ZonesConnected(layout,zones);
            int share=zones.Count(z=>z==BiomeId.Mycelium);
            minShare=Math.Min(minShare,share*100/rooms);maxShare=Math.Max(maxShare,share*100/rooms);
            bounded&=share>=1 && share<=rooms*FloorBiomes.MaxShare;
            if(atExit) anchored&=zones[layout.End]==BiomeId.Mycelium && zones[layout.Start]==BiomeId.StarCemetery;
            else anchored&=zones[layout.Start]==BiomeId.Mycelium && zones[layout.End]==BiomeId.StarCemetery;
            if(zones.Contains(BiomeId.WasteChute)) pockets++;
            floors++;
        }
        check(deterministic,"biome zones are a pure function of layout and seed ("+floors+" floors)");
        check(connected,"every biome zone is one contiguous region");
        check(anchored,"zones grow from the exit (next biome) or the arrival (previous biome)");
        check(bounded,"secondary zone covers 1 site to half the floor (observed "+minShare+"-"+maxShare+"%)");
        check(pockets>0,"optional third-biome pocket appears on some floors ("+pockets+")");
        var pure=FloorBiomes.Assign(FloorLayout.GenerateOpen(5,10),BiomeId.Mycelium,BiomeId.Mycelium,true,5);
        check(pure.All(z=>z==BiomeId.Mycelium),"a floor without a distinct zone biome stays pure");
    }
}
