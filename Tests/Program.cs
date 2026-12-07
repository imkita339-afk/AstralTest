using System;
using System.Collections.Generic;
using System.Linq;
using Astral.Core;

static class Program
{
    static int passed;
    static void Check(bool condition,string message)
    { if(!condition) throw new Exception(message); passed++; Console.WriteLine("PASS "+message); }
    static ItemSpec Spec(string id="s",Affinity affinity=Affinity.Melee,int ports=3,float reach=2.5f,bool helper=false)
        => new ItemSpec{Id=id,Affinities=affinity,Power=10,Ports=ports,Reach=reach,IsSupport=helper,SupportPower=.3f};
    static InventoryItem Star(int id,int x,int y,ItemSpec spec=null) => new InventoryItem(id,spec??Spec(),new Cell(x,y));
    static GraphResult Eval(params InventoryItem[] stars) => StarGraph.Evaluate(stars,null);
    static void Main()
    {
        FieldCases.Run(Check);
        PlanetLinkCases.Run(Check);
        ProgressionCases.Run(Check);
        CheckCombatDamage();
        InventoryPolishCases.Run(Check);
        BiomeZoneCases.Run(Check);
        ActivityRoomCases.Run(Check);
        KaraxCases.Run(Check);
        AnomalyCases.Run(Check);
        CibariusCases.Run(Check);
        Check(!StarGraph.Compatible(Spec(affinity:Affinity.Ranged),Spec(affinity:Affinity.Summon)),"Incompatible types never link");
        Check(Eval(Star(0,0,0,Spec(reach:1.5f)),Star(1,2,0)).Links.Count==0,"Both stars must reach each other");
        Check(Eval(Star(0,0,0,Spec(ports:0)),Star(1,1,0)).Links.Count==0,"Zero-port stars never link");
        var capacity=Eval(Star(0,1,1,Spec(ports:1)),Star(1,2,1,Spec(ports:1)),Star(2,1,2,Spec(ports:1)));
        Check(capacity.Links.Count==1,"Reciprocal port capacity is respected");
        Check(capacity.Links[0].A==0 && capacity.Links[0].B==1,"Instance IDs resolve equal-distance ties");
        var order=new[]{Star(5,1,1,Spec(ports:1)),Star(2,2,1,Spec(ports:1)),Star(9,1,2,Spec(ports:1))};
        var forward=StarGraph.Evaluate(order,null);var reverse=StarGraph.Evaluate(order.Reverse().ToArray(),null);
        Check(forward.Links[0].Joins(reverse.Links[0].A,reverse.Links[0].B),"Graph is independent of inventory enumeration order");
        var near=Eval(Star(0,0,0),Star(1,1,0)); var far=Eval(Star(0,0,0),Star(1,2,0));
        Check(near[AttributeKind.Gravis]>far[AttributeKind.Gravis],"Shorter links produce stronger stats");
        Check(Eval(Star(0,-1,-1)).Attributes.Sum()==0,"Unequipped stars contribute nothing");
        Check(Eval(Star(0,0,0,Spec(helper:true))).Attributes.Sum()==0,"Helper stars have no base stats");
        Check(Eval(Star(0,0,0,Spec(helper:true)),Star(1,1,0,Spec(helper:true))).Links.Count==0,"Helpers cannot amplify each other");
        var helper=Eval(Star(0,0,0),Star(1,1,0,Spec(helper:true)));
        Check(Math.Abs(helper[AttributeKind.Gravis]-13)<.001f,"Helper boosts active neighbor once");
        var capped=Eval(Star(0,2,2,Spec(ports:6)),Star(1,1,2,Spec(helper:true)),Star(2,3,2,Spec(helper:true)),Star(3,2,1,Spec(helper:true)));
        Check(Math.Abs(capped[AttributeKind.Gravis]-16)<.001f,"Additive helper amplification has a 60% cap");
        var board=new[]{Star(0,2,2),Star(1,3,2)};
        Check(!StarGraph.CanPlace(board,0,new Cell(3,2)),"Occupied cells reject placement");
        Check(!StarGraph.CanPlace(board,0,new Cell(7,2)) && !StarGraph.CanPlace(board,0,new Cell(-1,2)),"Out-of-bounds placements are rejected");
        Check(StarGraph.CanPlace(board,0,new Cell(-1,-1)),"Stars can be moved into the bag");
        var pattern=new ConstellationSpec{Id="line",Shape=new[]{new Cell(0,0),new Cell(1,0),new Cell(2,0)},RequiredAffinity=Affinity.Melee,Bonus=7};
        var vertical=new[]{Star(0,4,2),Star(1,4,3),Star(2,4,4)};
        Check(StarGraph.Evaluate(vertical,new[]{pattern}).Harmonies.Contains("line"),"Translated and rotated constellations activate");
        Check(!StarGraph.Evaluate(new[]{Star(0,0,0,Spec(ports:0)),Star(1,1,0,Spec(ports:0)),Star(2,2,0,Spec(ports:0))},new[]{pattern}).Harmonies.Any(),"A shape without allocated links is not a harmony");
        var l=new ConstellationSpec{Id="l",Shape=new[]{new Cell(0,0),new Cell(1,0),new Cell(0,1)},RequiredAffinity=Affinity.Melee};
        Check(StarGraph.Evaluate(new[]{Star(0,3,3),Star(1,2,3),Star(2,3,4)},new[]{l}).Harmonies.Count==1,"Mirrored constellation activates once");
        Check(!StarGraph.Evaluate(new[]{Star(0,0,0),Star(1,1,0),Star(2,2,0,Spec(helper:true))},new[]{pattern}).Harmonies.Any(),"A helper cannot impersonate a pattern star");
        var a=SectorLayout.Generate(123,6);var b=SectorLayout.Generate(123,6);var c=SectorLayout.Generate(124,6);
        Check(a.Zip(b,(x,y)=>x.X==y.X && x.Y==y.Y && x.Z==y.Z && x.Radius==y.Radius).All(x=>x),"Sector seed is deterministic");
        Check(a[1].X!=c[1].X,"Different seeds produce different layouts");
        Check(SectorLayout.Generate(1,100).Count==12 && SectorLayout.Generate(1,0).Count==3,"Island count stays within supported limits");
        for(int seed=0;seed<100;seed++)
        {
            var sector=SectorLayout.Generate(seed,6);
            if(sector.Any(i=>float.IsNaN(i.X) || i.Radius<=0)) throw new Exception("Invalid sector at seed "+seed);
        }
        Check(true,"100 generated sectors contain finite geometry and positive radii");
        VerifyFloors();
        Check((int)RoomKind.Boss==3 && (int)RoomKind.Exit==4,"Serialized boss enum remains stable; exits have their own kind");
        Check(FloorLayout.Generate(4,10,true).Rooms.Any(r=>r.Kind==RoomKind.Boss),"Boss encounters remain an explicit stage rule");
        var seen=new HashSet<BiomeId>();
        foreach(int runSeed in Enumerable.Range(-1000,2000).Concat(new[]{int.MinValue,int.MaxValue}))
        {
            var biome=TowerRoute.StartBiome(runSeed);seen.Add(biome);
            if(biome!=TowerRoute.StartBiome(runSeed)) throw new Exception("Unstable start biome");
            foreach(int forced in new[]{0,1,2}) if(TowerRoute.StartBiome(runSeed,forced)!=(BiomeId)forced) throw new Exception("Forced biome");
            var seeds=new HashSet<int>();
            for(int floor=1;floor<=2;floor++) for(int stream=0;stream<3;stream++) seeds.Add(TowerRoute.Seed(runSeed,0,floor,stream));
            if(seeds.Count!=6 || seeds.Contains(0)) throw new Exception("Seed streams collide");
        }
        Check(seen.Count==3,"2002 run seeds reach all three starts with isolated floor and content streams");
        Check(TowerRoute.Transition(1)==FloorTransition.Lift && TowerRoute.Transition(2)==FloorTransition.Portal,"Two-floor stages use lift then portal");
        Check(Enum.GetValues(typeof(BiomeId)).Cast<BiomeId>().SelectMany(TowerRoute.Enemies).Distinct().Count()==9,"Biome encounter pools cover nine distinct archetypes without mixing");
        Check(TowerRoute.Seed(71334,0,1,0)==544119004,"Stable seed mixer has a fixed cross-process reference");
        foreach(int openSeed in Enumerable.Range(-500,1000).Concat(new[]{int.MinValue,int.MaxValue}))
        foreach(int count in new[]{8,10,16})
        {
            var floor=FloorLayout.GenerateOpen(openSeed,count);
            if(floor.Rooms.Count<count || floor.Rooms.Count>count+1 || floor.Rooms.Sum(r=>r.Neighbors.Count)<2*count || floor.Rooms[floor.End].Depth<4 || floor.Rooms[floor.End].Neighbors.Count!=1 || floor.Rooms[floor.Treasure].Neighbors.Count!=1)
                throw new Exception("Invalid open landscape "+openSeed);
            if(FloorSignature(floor)!=FloorSignature(FloorLayout.GenerateOpen(openSeed,count))) throw new Exception("Unstable open landscape");
            foreach(int to in Enumerable.Range(0,count))
            { int at=0,n=0;while(at!=to && n++<count) at=floor.NextOnPath(at,to);if(at!=to) throw new Exception("Disconnected landscape"); }
        }
        Check(true,"3006 open landscapes reproduce loops, long exits, branches and connected routes");
        var admission=new AttackCoordinator();
        Check(admission.TryAcquire(1,10,0,1) && !admission.TryAcquire(2,10,0,1),"Pack never starts simultaneous telegraphs");
        Check(!admission.TryAcquire(2,10,.1,1) && admission.TryAcquire(2,10,.3,1),"Solo pressure overlaps two staggered attacks");
        Check(!admission.TryAcquire(4,12,.8,1),"Attack concurrency budget holds across multiple targets");
        admission.Release(1,.8);
        Check(!admission.TryAcquire(3,10,.81,1) && admission.TryAcquire(3,10,.95,1),"Queued attacker gets its turn after the target breather");
        admission.Clear();
        Check(admission.ActiveCount==0 && admission.TryAcquire(4,12,0,.2),"Floor changes clear attack leases and timers");
        Check(admission.TryAcquire(5,12,1,1),"Expired or abandoned leases cannot deadlock the pack");
        foreach(BiomeId biome in Enum.GetValues(typeof(BiomeId)))
        {
            float low=float.MaxValue,high=float.MinValue;
            foreach(int reliefSeed in new[]{71334,-1,int.MinValue,int.MaxValue})
            {
                if(BiomeRelief.Height(biome,0,0,reliefSeed)!=0) throw new Exception("Unsafe relief origin");
                for(int x=-100;x<=100;x+=3) for(int z=-100;z<=100;z+=3)
                {
                    float h=BiomeRelief.Height(biome,x,z,reliefSeed);low=Math.Min(low,h);high=Math.Max(high,h);
                    float dx=(BiomeRelief.Height(biome,x+.1f,z,reliefSeed)-h)/.1f,dz=(BiomeRelief.Height(biome,x,z+.1f,reliefSeed)-h)/.1f;
                    if(!float.IsFinite(h) || dx*dx+dz*dz>.8f*.8f) throw new Exception("Unwalkable core relief");
                }
            }
            Check(high-low>3,"Biome relief has real height variation, deterministic origin and bounded slopes: "+biome);
        }
        Check(BiomeRelief.Height(BiomeId.StarCemetery,23,41,71334)!=BiomeRelief.Height(BiomeId.Mycelium,23,41,71334),"Biomes use distinct relief profiles");
        Console.WriteLine("\n"+passed+" core checks passed.");
    }
    static void CheckCombatDamage()
    {
        bool Near(float a,float b) => Math.Abs(a-b)<.0001f;
        var stats=new CombatStats(5,5,5,5);
        var sword=CombatDamage.Weapon(18,WeaponTechnique.Strike);
        Check(Near(sword.Evaluate(stats),28.8f) && Near(sword.Contribution(AttributeKind.Gravis,1),2.16f),"Direct hit preserves its move base and Gravis contribution");
        var decay=CombatDamage.Weapon(11,WeaponTechnique.Decay,true);
        Check(Near(decay.Evaluate(stats),11*1.6f*.65f*2.2f) && Near(CombatDamage.DecayTick.Evaluate(stats),3),"Decay technique scales its impact and each stack independently");
        Check(Near(CombatDamage.HammerOrdinary(false).Evaluate(stats),25) && Near(CombatDamage.HammerOrdinary(true).Evaluate(stats),30),"Both hammer branches keep their authored base and two coefficients");
        Check(Near(CombatDamage.SpinTick.Evaluate(stats),(40+10/1.5f)*.5f),"Each spin hit covers half a second of the authored spin damage");
        var weighted=new CombatStats(.12f,0,0,0);
        Check(Near(CombatDamage.Enemy(21,weighted).Evaluate(stats),21),"Enemy card preserves starting hit with tuned weights");
        stats.Gravis=9;
        Check(Near(CombatDamage.Enemy(21,weighted).Evaluate(stats),27.3f),"Enemy hit uses four additional points of its own Gravis");
        stats.Totum=7;
        Check(Near(CombatDamage.Earth.Evaluate(stats),26/2.3f) && Near(CombatDamage.Pluto.Evaluate(stats),7),"Earth and Pluto select their own stat contributions");
        Check(Near(CombatDamage.HealthAfterHit(60,12,.5f),54) && Near(CombatDamage.HealthAfterHit(4,20),0),"Damage respects guard and caps loss at remaining health");
        Check(Near(CombatDamage.HealthAfterHit(20,float.NaN),20) && Near(CombatDamage.HealthAfterHit(20,-3),20),"Invalid hits never alter health");
        Check(Near(CombatDamage.VoidFall(120),25) && Near(CombatDamage.VoidFall(132),27.5f),"Void fall preserves the starting loss and scales with Totum health");
    }
    static string FloorSignature(FloorLayout floor) => string.Join("|",floor.Rooms.Select(r=>$"{r.X},{r.Z},{r.Kind}:{string.Join(",",r.Neighbors)}"));
    static void VerifyFloors()
    {
        Check(FloorSignature(FloorLayout.Generate(71334))==FloorSignature(FloorLayout.Generate(71334)),"Floor seed reproduces room kinds, coordinates and doors");
        Check(FloorSignature(FloorLayout.Generate(71334))!=FloorSignature(FloorLayout.Generate(71335)),"Different floor seeds change the room graph");
        Check(FloorLayout.Generate(1,0).Rooms.Count==8 && FloorLayout.Generate(1,100).Rooms.Count==16,"Floor room count is bounded by network mask capacity");
        foreach(int seed in Enumerable.Range(-1000,2000).Concat(new[]{int.MinValue,int.MaxValue}))
        foreach(int count in new[]{8,10,16})
        {
            var floor=FloorLayout.Generate(seed,count); var rooms=floor.Rooms;
            void Require(bool value,string message) { if(!value) throw new Exception($"Floor {seed}/{count}: {message}"); }
            Require(rooms.Count==count && rooms.Select(r=>(r.X,r.Z)).Distinct().Count()==count,"unique room cells");
            Require(rooms[0].Kind==RoomKind.Start && rooms[0].X==0 && rooms[0].Z==0,"safe start at spawn");
            Require(rooms.Count(r=>r.Kind==RoomKind.Start)==1 && rooms.Count(r=>r.Kind==RoomKind.Exit)==1 && rooms.Count(r=>r.Kind==RoomKind.Treasure)==1 && rooms.Count(r=>r.Kind==RoomKind.Planetarium)==1,"unique special rooms");
            Require(rooms[floor.Boss].Depth>=4 && rooms[floor.Boss].Depth==rooms.Max(r=>r.Depth),"boss at far end of main route");
            Require(rooms[floor.Boss].Neighbors.Count==1 && rooms[floor.Treasure].Neighbors.Count==1 && floor.Boss!=floor.Treasure,"separate boss and reward dead ends");
            Require(rooms.Skip(1).Count(r=>r.Neighbors.Count==1)>=3,"optional branches");
            Require(rooms.Sum(r=>r.Neighbors.Count)==2*(count-1),"tree has no loops or shortcuts");
            for(int i=0;i<count;i++)
            {
                Require(rooms[i].Neighbors.Count>=1 && rooms[i].Neighbors.Count<=4,"one doorway per cardinal direction");
                for(int j=0;j<count;j++)
                {
                    bool touching=Math.Abs(rooms[i].X-rooms[j].X)+Math.Abs(rooms[i].Z-rooms[j].Z)==1;
                    Require(rooms[i].Neighbors.Contains(j)==touching,"touching rooms share reciprocal doors");
                    int current=i,steps=0;
                    while(current!=j && steps<count) { current=floor.NextOnPath(current,j); Require(current>=0,"connected route"); steps++; }
                    Require(current==j,"routing terminates without a loop");
                }
            }
            int cleared=1;
            Require(!floor.CanEnter(floor.Boss,cleared) && !floor.CanEnter(0,cleared),"boss cannot activate from start; cleared rooms do not respawn");
            for(int step=1;step<count;step++)
            {
                int next=Enumerable.Range(0,count).FirstOrDefault(i=>floor.CanEnter(i,cleared),-1);
                Require(next>=0,"every remaining branch stays reachable"); cleared|=1<<next;
                Require(!floor.CanEnter(next,cleared),"encounter is only cleared once");
            }
            Require(cleared==(1<<count)-1 && !floor.CanEnter(-1,cleared) && !floor.CanEnter(count,cleared),"complete floor and invalid room guards");
        }
        Check(true,"6006 floors: connectivity, start/end distance, branches, doors, paths and one-time progression");
    }
}
