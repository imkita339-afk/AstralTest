using System;
using System.IO;
using System.Text.Json;
using Astral;
using Astral.Core;

static class Program
{
    static int checks;
    static void Check(bool value,string message) { checks++;if(!value)throw new Exception(message); }
    static int Main(string[] args)
    {
        try
        {
            string[] all={"RockCluster","Sarcophagus","CrystalCluster","StellarRemnant","GiantMushroom","MushroomCluster","MyceliumRock","BrokenDuct","WasteTank","ScrapHeap","Beacon","TowerPillar","TowerArcade"};
            foreach(BiomeId biome in Enum.GetValues<BiomeId>())
            {
                Check(WorldDecorationPolicy.IsAllowed(biome,WorldDecorationPolicy.StartLandmark(biome)),"Start landmark leaked");
                Check(WorldDecorationPolicy.IsAllowed(biome,WorldDecorationPolicy.TreasureLandmark(biome)),"Treasure landmark leaked");
                foreach(string id in all)
                {
                    string resolved=WorldDecorationPolicy.Resolve(biome,id);
                    Check(resolved==null || WorldDecorationPolicy.IsAllowed(biome,resolved),"Foreign family survived guard");
                    if(WorldDecorationPolicy.IsShared(id))Check(resolved==id,"Common tower object wrongly suppressed");
                }
                Check(WorldDecorationPolicy.Resolve(biome,"UnknownForeignVariant")==null,"Unknown variant silently accepted");
            }
            Check(WorldDecorationPolicy.Resolve(BiomeId.Mycelium,"CrystalCluster")=="MushroomCluster","Regression: cemetery start on mycelium");
            Check(WorldDecorationPolicy.Resolve(BiomeId.WasteChute,"Sarcophagus")=="ScrapHeap","Regression: coffin treasure on waste");
            int[] seeds={0,1,-1,71334,19382,int.MinValue,int.MaxValue};
            foreach(int seed in seeds)
            foreach(BiomeId previous in Enum.GetValues<BiomeId>())
            foreach(BiomeId current in Enum.GetValues<BiomeId>())
            {
                var rng=new Random(TowerRoute.Seed(seed,(int)previous,(int)current,0));
                for(int i=0;i<250;i++)
                {
                    WorldDecorationPolicy.Resolve(previous,all[rng.Next(all.Length)]);
                    string id=WorldDecorationPolicy.Decoration(current,rng.Next(-100,100));
                    Check(WorldDecorationPolicy.IsAllowed(current,id),"Seed/transition retained old biome variant");
                    Check(WorldDecorationPolicy.Resolve(current,"CrystalCluster")==WorldDecorationPolicy.StartLandmark(current),"Old shared landmark regression");
                }
            }
            var seal=new SealTransitionState();
            Check(!seal.Closed && seal.Visibility==0,"New passage is not open");
            seal.SetClosed(true,false);Check(seal.Closed && seal.Visibility==0,"Logical close must precede visual close");
            seal.Step(.09f,false);float v=seal.Visibility;Check(v>0 && v<1,"No close animation");
            seal.SetClosed(true,false);seal.Step(.09f,false);Check(seal.Visibility>v,"Repeated sync restarted animation");
            v=seal.Visibility;seal.SetClosed(false,false);Check(!seal.Closed && seal.Visibility==v,"Open must release mechanics without deleting visual");
            seal.Step(.03f,false);Check(seal.Visibility<v && seal.Visibility>0,"Open fade did not persist");
            v=seal.Visibility;seal.SetClosed(true,false);Check(seal.Visibility==v,"Rapid reversal snapped visual");
            seal.Step(3,false);Check(seal.Closed && seal.Visibility==1 && !seal.Animating,"Large delta failed bounded completion");
            seal.SetClosed(false,true);Check(!seal.Closed && seal.Visibility==0,"Reduced-effects opening not immediate");
            seal.SetClosed(true,true);Check(seal.Closed && seal.Visibility==1,"Reduced-effects closing not immediate");
            var a=new SealTransitionState();var b=new SealTransitionState();var random=new Random(71334);
            for(int i=0;i<10000;i++)
            {
                bool closed=random.Next(4)!=0,reduced=i%37==0;float dt=(float)random.NextDouble()*.13f;
                a.SetClosed(closed,reduced);b.SetClosed(closed,reduced);a.Step(dt,reduced);b.Step(dt,reduced);
                Check(a.Visibility>=0 && a.Visibility<=1 && !float.IsNaN(a.Visibility),"Transition escaped finite bounds");
                Check(a.Closed==closed && a.Visibility==b.Visibility,"State truth/determinism lost");
            }
            var report=new {status="PASS",checks,seeds,biomes=3,orderedBiomeTransitions=9,randomToggleSteps=10000,kind="independent policy/state checks, not Unity gameplay",unityStarted=false};
            string json=JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true});
            if(args.Length>0)File.WriteAllText(args[0],json+Environment.NewLine);
            Console.WriteLine("WORLD POLICY/SEAL PASS: "+checks+" checks, seven seeds, all ordered biome transitions, 10000 rapid state updates.");return 0;
        }
        catch(Exception error) { Console.Error.WriteLine(error);return 1; }
    }
}
