using System;
using System.Collections.Generic;
using System.Linq;

namespace Astral.Core
{
    public static class StarProgression
    {
        public const float DamagePerPoint=.12f,AttackPerPoint=.06f,MovePerPoint=.04f,HealthPerPoint=12,FlowPerPoint=8;
        public static string Name(AttributeKind attribute,int tier) => attribute+(tier<=1 ? "" : " +"+(tier-1));
        // Power encodes the star rank. Only the strongest allocated star neighbour counts.
        public static int Rank(ItemSpec star) => star.Power switch {2=>2,3=>3,4=>4,_=>1};
        public static int RetainedPercentPerPlanet(int neighborRank) => 60+10*Math.Min(4,Math.Max(0,neighborRank));
        public static float DropWeight(int rarity) => rarity<=1 ? 100 : rarity==2 ? 35 : rarity==3 ? 12 : rarity==4 ? 4 : 1;
        public const int MaxTreasureStars=2;
        public static bool RoomBonusStar(int floorSeed,int room) =>
            new Random(TowerRoute.Seed(floorSeed,room,0,81)).Next(2)==0;
        public static int ActivityStarCount(int floorSeed,int room) => RoomBonusStar(floorSeed,room) ? 2 : 1;
        public static int[] RollTreasureStars(IReadOnlyList<ItemSpec> specs,Random rng)
        {
            var pool=Enumerable.Range(0,specs.Count)
                .Where(i=>specs[i] is {Kind:ItemKind.Star,Power:1 or 2 or 3,Rarity:>=1 and <=3}).ToList();
            if(pool.Count==0) return Array.Empty<int>();
            var stars=new int[rng.Next(4)==0 ? MaxTreasureStars : 1];
            for(int i=0;i<stars.Length;i++) stars[i]=DrawWeighted(specs,pool,rng);
            return stars;
        }
        static int DrawWeighted(IReadOnlyList<ItemSpec> specs,List<int> pool,Random rng)
        {
            double target=rng.NextDouble()*pool.Sum(i=>DropWeight(specs[i].Rarity));
            foreach(int index in pool)
            {
                target-=DropWeight(specs[index].Rarity);
                if(target<=0) return index;
            }
            return pool[pool.Count-1];
        }
        public static int[] Draft(IReadOnlyList<ItemSpec> specs,ItemKind kind,Random rng,int count=5,IEnumerable<string> ownedPlanets=null)
        {
            var planetIds=kind==ItemKind.Planet
                ? new HashSet<string>(ownedPlanets ?? Array.Empty<string>(),StringComparer.OrdinalIgnoreCase)
                : null;
            var pool=new List<int>();
            for(int i=0;i<specs.Count;i++)
            {
                var spec=specs[i];
                if(spec!=null && spec.Kind==kind && (planetIds==null || planetIds.Add(spec.Id))) pool.Add(i);
            }
            var result=new List<int>();
            while(pool.Count>0 && result.Count<count)
            {
                int chosen=DrawWeighted(specs,pool,rng);
                result.Add(chosen);pool.Remove(chosen);
            }
            return result.ToArray();
        }
        public static List<(int A,int B)> FusionPairs(IReadOnlyList<InventoryItem> inventory)
        {
            var stars=inventory.Where(i=>i.OnField && !i.Detached && !i.IsPlanet && i.Spec.FieldExpansion<=0 && i.Spec.Power>=1 && i.Spec.Power<3).OrderBy(i=>i.InstanceId).ToArray();
            var candidates=new List<(InventoryItem A,InventoryItem B,float Distance)>();
            for(int a=0;a<stars.Length;a++) for(int b=a+1;b<stars.Length;b++)
            {
                var u=stars[a];var v=stars[b];
                if(u.Spec.Attribute!=v.Spec.Attribute || u.Spec.Power!=v.Spec.Power || u.Spec.Rarity!=v.Spec.Rarity) continue;
                float d=FreeField.Distance(u,v);if(d<=u.Radius+v.Radius+FreeField.ContactTolerance) candidates.Add((u,v,d));
            }
            var used=new HashSet<int>();var pairs=new List<(int,int)>();
            foreach(var c in candidates.OrderBy(c=>c.Distance).ThenBy(c=>c.A.InstanceId).ThenBy(c=>c.B.InstanceId))
                if(!used.Contains(c.A.InstanceId) && !used.Contains(c.B.InstanceId)) { used.Add(c.A.InstanceId);used.Add(c.B.InstanceId);pairs.Add((c.A.InstanceId,c.B.InstanceId)); }
            return pairs;
        }
        public static int MergeForNextFloor(IList<InventoryItem> inventory,IEnumerable<ItemSpec> definitions)
        {
            var pairs=FusionPairs(inventory.ToArray());int merged=0;
            foreach(var pair in pairs)
            {
                var a=inventory.First(i=>i.InstanceId==pair.A);var b=inventory.First(i=>i.InstanceId==pair.B);
                var next=definitions.FirstOrDefault(s=>s.Kind==ItemKind.Star && s.Attribute==a.Spec.Attribute && s.Power==a.Spec.Power+1 && s.FieldExpansion<=0);
                if(next==null) continue;
                a.X=(a.X+b.X)*.5f;a.Y=(a.Y+b.Y)*.5f;a.Spec=next;a.BoundItems.Clear();inventory.Remove(b);merged++;
            }
            foreach(var item in inventory) item.Detached=false;
            // Settle larger discs once. Newly formed stars never merge recursively on this transition.
            if(merged>0)
            {
                FreeField.RememberLinks(inventory);
                foreach(var item in inventory.Where(i=>i.OnField).OrderBy(i=>i.InstanceId).ToArray()) FreeField.Move(inventory,item.InstanceId,item.X,item.Y,true);
            }
            FreeField.SettleOverflow(inventory);FreeField.RememberLinks(inventory);return merged;
        }
    }
}
