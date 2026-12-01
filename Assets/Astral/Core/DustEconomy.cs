using System;
using System.Collections.Generic;

namespace Astral.Core
{
    // Star dust: the run currency. Pure rules shared by server validation and the HUD.
    public static class DustEconomy
    {
        public const int EliteDust=40, TrialDust=30, TrialFlawlessDust=30, TrapChestDust=30;
        public const int AltarBlessingCost=40, AltarStarCost=75;
        public const float AltarBloodShare=.35f;
        public const float BlessingRegenPerSecond=.012f;
        public const int MerchantSlots=4;

        // Rank is the star tier: I, II, III (floor fusion advances it).
        public static int BuyPrice(int rank) => rank<=1 ? 45 : rank==2 ? 120 : 290;
        public static int SellPrice(int rank) => rank<=1 ? 15 : rank==2 ? 45 : 110;
        public static bool IsRankedStar(ItemSpec spec) => spec!=null && spec.Kind==ItemKind.Star && spec.FieldExpansion<=0 && (spec.Power==1 || spec.Power==2 || spec.Power==3);
        public static int Rank(ItemSpec spec) => IsRankedStar(spec) ? (int)spec.Power : 0;
        public static string Roman(int rank) => rank==1 ? "I" : rank==2 ? "II" : rank==3 ? "III" : "";

        // Ordinary kills: a few motes that grow slowly with the floor.
        public static int EnemyDust(int seed,int kill,int globalFloor)
        {
            uint roll=(uint)TowerRoute.Seed(seed,kill,0,17)%4u;
            return 2+(int)roll+Math.Max(0,globalFloor-1)/2;
        }

        public static int StarIndex(IReadOnlyList<ItemSpec> specs,AttributeKind attribute,int rank)
        {
            for(int i=0;i<specs.Count;i++)
                if(IsRankedStar(specs[i]) && specs[i].Attribute==attribute && (int)specs[i].Power==rank) return i;
            return -1;
        }

        // A rank I/II star by drop weight: guaranteed rewards of special rooms.
        public static int RollRewardStar(IReadOnlyList<ItemSpec> specs,Random rng,int maxRank=2)
        {
            double total=0;
            for(int i=0;i<specs.Count;i++) if(IsRankedStar(specs[i]) && specs[i].Power<=maxRank) total+=StarProgression.DropWeight(specs[i].Rarity);
            if(total<=0) return -1;
            double target=rng.NextDouble()*total;int last=-1;
            for(int i=0;i<specs.Count;i++)
            {
                if(!IsRankedStar(specs[i]) || specs[i].Power>maxRank) continue;
                last=i;target-=StarProgression.DropWeight(specs[i].Rarity);
                if(target<=0) return i;
            }
            return last;
        }

        // Identical on every peer: the merchant's wares on this floor.
        public static int[] MerchantStock(IReadOnlyList<ItemSpec> specs,int floorSeed)
        {
            var rng=new Random(TowerRoute.Seed(floorSeed,0,0,63));
            var stock=new int[MerchantSlots];
            for(int slot=0;slot<stock.Length;slot++)
            {
                int rank=slot<2 ? 1 : slot==2 ? 2 : rng.NextDouble()<.25 ? 3 : 2;
                var attribute=(AttributeKind)rng.Next(4);
                stock[slot]=StarIndex(specs,attribute,rank);
            }
            return stock;
        }
    }
}
