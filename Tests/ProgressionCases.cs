using System;
using System.Collections.Generic;
using System.Linq;
using Astral.Core;

static class ProgressionCases
{
    static ItemSpec Spec(AttributeKind kind,int tier) => new ItemSpec{Id=kind+"_"+tier,Name=StarProgression.Name(kind,tier),Attribute=kind,Power=tier,Rarity=tier,Radius=.12f+.04f*(tier-1),Ports=4};
    static InventoryItem Item(int id,ItemSpec spec,float x,float y,bool active=true) => new InventoryItem(id,spec,new Cell(-1,-1)){X=x,Y=y,OnField=active};
    public static void Run(Action<bool,string> check)
    {
        var one=Spec(AttributeKind.Gravis,1);var two=Spec(AttributeKind.Gravis,2);var three=Spec(AttributeKind.Gravis,3);
        var defs=new[]{one,two,three,Spec(AttributeKind.Lux,1)};
        check(one.Name=="Gravis" && two.Name=="Gravis +1" && three.Name=="Gravis +2","Star names express the three additive attribute tiers");
        var stars=new List<InventoryItem>{Item(1,one,0,0),Item(2,one,.24f,0),Item(3,one,-.8f,0,false)};
        check(StarProgression.FusionPairs(stars).Count==1 && stars.Count==3,"Contact previews fusion without consuming or upgrading stars");
        check(StarProgression.MergeForNextFloor(stars,defs)==1 && stars.Count==2 && stars[0].Spec==two && stars[1].InstanceId==3,"Next-floor fusion consumes exactly the prepared pair and preserves storage");
        var mixed=new List<InventoryItem>{Item(1,one,0,0),Item(2,two,.27f,0),Item(3,defs[3],-.24f,0)};
        check(StarProgression.FusionPairs(mixed).Count==0,"Fusion rejects different attributes and qualities");
        var max=new List<InventoryItem>{Item(1,three,0,0),Item(2,three,.4f,0)};
        check(StarProgression.FusionPairs(max).Count==0,"Highest-tier stars never prepare another upgrade");
        var separated=new List<InventoryItem>{Item(1,one,0,0),Item(2,one,.27f,0)};
        check(StarProgression.FusionPairs(separated).Count==0,"Moving a pair beyond contact cancels fusion");
        var four=new List<InventoryItem>{Item(1,one,-.12f,-.12f),Item(2,one,.12f,-.12f),Item(3,one,-.12f,.12f),Item(4,one,.12f,.12f)};
        check(StarProgression.MergeForNextFloor(four,defs)==2 && four.Count==2 && four.All(s=>s.Spec==two),"Four stars form two pairs without recursive same-floor fusion");
        var detached=new List<InventoryItem>{Item(1,one,0,0),Item(2,one,.24f,0)};
        FreeField.RememberLinks(detached);check(FreeField.Evaluate(detached).Links.Count==1,"Detach fixture starts with a real reciprocal link");
        FreeField.Detach(detached,1);float oldX=detached[1].X;
        check(FreeField.Evaluate(detached).Links.Count==0 && StarProgression.FusionPairs(detached).Count==0,"Single-item disconnection suppresses immediate links and fusion");
        FreeField.Move(detached,1,-.6f,0,true);
        check(Math.Abs(detached[1].X-oldX)<.00001f,"Dragging a detached star leaves its former neighbor in place");
        var planet=new ItemSpec{Id="earth",Kind=ItemKind.Planet,Power=0,Radius=.28f,Planet=new PlanetSpec{GravisRequired=1,LuxRequired=1,ResonRequired=1,TotumRequired=1,TotalRequired=4}};
        var linkedPowers=new[]
        {
            (Star:one,Single:.6,Double:.36,Triple:.216),
            (Star:two,Single:1.2,Double:.72,Triple:.432),
            (Star:three,Single:1.8,Double:1.08,Triple:.648)
        };
        foreach(var sample in linkedPowers)
        {
            float contact=sample.Star.Radius+planet.Radius;
            float offsetY=contact*(float)Math.Sqrt(3)/2;
            var field=new List<InventoryItem>
            {
                Item(1,sample.Star,0,0),Item(2,planet,contact,0,false),
                Item(3,planet,-contact/2,offsetY,false),Item(4,planet,-contact/2,-offsetY,false)
            };
            void CheckPoints(int links,double points)
            {
                var result=FreeField.Evaluate(field);
                var star=result.StarContributions[1];
                check(star.PlanetLinks==links && Math.Abs(star.Points-points)<.000001 &&
                    Math.Abs(result[AttributeKind.Gravis]-points)<.000001,
                    $"{sample.Star.Name} with {links} direct planet links contributes {points} to the field");
            }
            CheckPoints(0,sample.Star.Power);
            FreeField.Move(field,2,contact,0,true);CheckPoints(1,sample.Single);
            FreeField.Move(field,3,-contact/2,offsetY,true);CheckPoints(2,sample.Double);
            FreeField.Move(field,4,-contact/2,-offsetY,true);CheckPoints(3,sample.Triple);
            FreeField.Move(field,4,0,0,false);CheckPoints(2,sample.Double);
            FreeField.Move(field,2,0,0,false);CheckPoints(1,sample.Single);
            FreeField.Detach(field,1);CheckPoints(0,sample.Star.Power);
        }
        var earth=new List<InventoryItem>{Item(0,planet,0,0)};
        for(int a=0;a<4;a++) earth.Add(Item(a+1,Spec((AttributeKind)a,3),a<2 ? (a==0 ? .48f : -.48f) : 0,a>=2 ? (a==2 ? .48f : -.48f) : 0));
        check(FreeField.Evaluate(earth).ActivePlanets.Contains(0),"Earth activates from one distinct linked star of each attribute");
        earth[4].OnField=false;check(!FreeField.Evaluate(earth).ActivePlanets.Contains(0),"A high-tier star cannot replace a missing activation attribute");
        var space=new ItemSpec{Id="spatium",Kind=ItemKind.Planet,Rarity=5,Radius=.3f,Power=0,FieldExpansion=.25f,Planet=new PlanetSpec{GravisRequired=0,TotalRequired=0}};
        var sp=new List<InventoryItem>{Item(0,space,0,0),Item(1,one,.42f,0)};var b=FreeField.Evaluate(sp);
        check(b.ActivePlanets.Contains(0) && b.Links.Count==0 && Math.Abs(b.SpaceBonus-.25f)<.0001f && b[AttributeKind.Gravis]==1,"Spatium is an autonomous planet that expands area without discounting stars");
        RewardRules(check);
    }
    public static void RewardRules(Action<bool,string> check)
    {
        var pool=new List<ItemSpec>();
        for(int a=0;a<4;a++) for(int tier=1;tier<=3;tier++) pool.Add(Spec((AttributeKind)a,tier));
        for(int i=0;i<9;i++) pool.Add(new ItemSpec{Id="planet"+i,Kind=ItemKind.Planet,Rarity=1+i%5});
        for(int seed=0;seed<300;seed++) foreach(var kind in new[]{ItemKind.Star,ItemKind.Planet})
        {
            var draft=StarProgression.Draft(pool,kind,new Random(seed));
            if(draft.Length!=5 || draft.Distinct().Count()!=5 || draft.Any(i=>pool[i].Kind!=kind)) throw new Exception("Invalid reward draft at seed "+seed);
        }
        check(true,"Six hundred reward drafts each contain five unique choices from the correct pool");
        var owned=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var planets=pool.Where(p=>p.Kind==ItemKind.Planet).ToArray();
        var catalog=pool.Concat(new[]{planets[0]}).ToArray();
        for(int remaining=planets.Length;remaining>=0;remaining--)
        {
            var fresh=StarProgression.Draft(catalog,ItemKind.Planet,new Random(42),ownedPlanets:owned);
            var ids=fresh.Select(i=>catalog[i].Id).ToArray();
            if(ids.Length!=Math.Min(5,remaining) || ids.Distinct().Count()!=ids.Length || ids.Any(owned.Contains))
                throw new Exception("Planet draft repeated a collection entry or did not shrink");
            if(ids.Length>0) owned.Add(ids[0]);
        }
        check(owned.Count==planets.Length && StarProgression.Draft(catalog,ItemKind.Planet,new Random(42)).Length==5,
            "Planet drafts exhaust one player's collection without starving another player's pool");
        var treasurePool=pool.Concat(new[]{new ItemSpec{Kind=ItemKind.Star,Power=1,Rarity=4},new ItemSpec{Kind=ItemKind.Star,Power=1,Rarity=0},
            new ItemSpec{Kind=ItemKind.Star,Power=4,Rarity=1},null}).ToArray();
        var treasureCounts=new int[4];var treasureQualities=new int[4];
        for(int seed=0;seed<1000;seed++)
        {
            var finds=StarProgression.RollTreasureStars(treasurePool,new Random(seed));
            if(finds.Length<1 || finds.Length>2 || !finds.SequenceEqual(StarProgression.RollTreasureStars(treasurePool,new Random(seed))))
                throw new Exception("Invalid or unstable treasure count at seed "+seed);
            treasureCounts[finds.Length]++;
            foreach(int index in finds)
            {
                var find=treasurePool[index];
                if(find.Kind!=ItemKind.Star || find.Power<1 || find.Power>3 || find.Rarity<1 || find.Rarity>3) throw new Exception("Invalid treasure definition");
                treasureQualities[find.Rarity]++;
            }
        }
        check(treasureCounts[2]>=225 && treasureCounts[2]<=275 && treasureQualities[1]>treasureQualities[2] && treasureQualities[2]>treasureQualities[3] && treasureQualities[3]>0,
            "Personal treasure rolls give one star plus a 25% chance of a second, weighted across qualities I–III");
        var activityCounts=Enumerable.Range(1,10000).Select(seed=>StarProgression.ActivityStarCount(seed,4)).ToArray();
        int bonus=activityCounts.Count(n=>n==2);
        check(activityCounts.All(n=>n>=1 && n<=2) && bonus>4800 && bonus<5200,
            "Every successful star activity awards at least one star and half the seeded rewards award two");
        var weighted=Enumerable.Range(1,5).Select(r=>new ItemSpec{Rarity=r}).ToArray();var counts=new int[5];
        for(int seed=0;seed<10000;seed++) counts[StarProgression.Draft(weighted,ItemKind.Star,new Random(seed),1)[0]]++;
        check(counts[0]>counts[1] && counts[1]>counts[2] && counts[2]>counts[3] && counts[3]>counts[4],"Increasing rarity lowers the measured drop chance across ten thousand seeded draws");
    }
}
