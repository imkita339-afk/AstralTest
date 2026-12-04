using System;
using System.Linq;
using Astral.Core;

static class CibariusCases
{
    public static void Run(Action<bool,string> check)
    {
        var phases=Enumerable.Range(1,CibariusRules.Phases).ToArray();
        check(CibariusRules.Threshold(1)==.75f && CibariusRules.Threshold(2)==.5f && CibariusRules.Threshold(3)==.25f,"Cibarius goes back to his mark at 75, 50 and 25%");
        check(CibariusRules.WindowFloor(1)==.625f && CibariusRules.WindowFloor(3)==.125f && CibariusRules.WindowFloor(4)==0,"The bell gives up half a quarter, the rest is won on foot");
        check(Enumerable.Range(1,2).All(p=>CibariusRules.WindowFloor(p)>CibariusRules.RoamFloor(p+1)),"Some of every quarter is fought on foot");

        // Chains: whatever overlaps can be answered together, and every attack is used.
        bool paired=true,first=true;
        foreach(int phase in phases)
            for(int i=0;i<CibariusRules.Chains(phase);i++)
            {
                var chain=CibariusRules.Chain(phase,i);first&=!CibariusRules.Joined(chain[0]);
                for(int k=1;k<chain.Length;k++)
                    if(CibariusRules.Joined(chain[k])) paired&=CibariusRules.Pairs(CibariusRules.Act(chain[k-1]),CibariusRules.Act(chain[k])) && !CibariusRules.Joined(chain[k-1]);
            }
        check(first && paired,"Only attacks with a common way out run together, and never three at once");
        int Longest(int p) => Enumerable.Range(0,CibariusRules.Chains(p)).Max(i=>CibariusRules.Chain(p,i).Length);
        check(phases.Skip(1).All(p=>Longest(p)>=Longest(p-1)) && Longest(4)>Longest(1),"Chains grow longer from phase to phase");
        var used=phases.Select(p=>Enumerable.Range(0,CibariusRules.Chains(p)).SelectMany(i=>CibariusRules.Chain(p,i)).Select(CibariusRules.Act).Distinct().Count()).ToArray();
        check(used[0]<9 && used[3]==9,"The first phase teaches, the last one uses all nine attacks");
        check(!CibariusRules.Pairs(CibariusAct.Shade,CibariusAct.Mortar) && !CibariusRules.Pairs(CibariusAct.Swing,CibariusAct.Toll),"The shelters and the swung bell are never spoiled by another attack");
        check(phases.Skip(1).All(p=>CibariusRules.Rest(p,false)<CibariusRules.Rest(p-1,false) && CibariusRules.Pace(p,false)<CibariusRules.Pace(p-1,false)) &&
            phases.All(p=>CibariusRules.Rest(p,true)<CibariusRules.Rest(p,false) && CibariusRules.Pace(p,true)>=CibariusRules.ShortestPace && CibariusRules.Gap(p,true)>0),"He speeds up with every phase and in rage, warnings keep a floor");

        // The relay: possible for one hero on foot, too fast for one hero in a group, possible for two.
        foreach(int phase in new[]{1,2,3})
        {
            float run=CibariusRules.HopRun(phase)/CibariusRules.HeroRun;
            check(CibariusRules.HopTime(phase,1)>run+.3f,"Phase "+phase+": alone, a hero outruns the wave without sprinting");
            check(CibariusRules.HopTime(phase,2)<run && CibariusRules.HopTime(phase,2)*2>run+.3f,"Phase "+phase+": two heroes must share the reflectors and have time to");
            check(CibariusRules.HopTime(phase,4)<=CibariusRules.HopTime(phase,2),"Phase "+phase+": a full group gets the fastest wave");
        }
        check(CibariusRules.MaySend(5,5,1) && !CibariusRules.MaySend(5,5,2) && CibariusRules.MaySend(6,5,2),"The last hero standing may send the wave on again; in a group somebody else must");

        // One hero or several.
        for(int alive=1;alive<=4;alive++)
        {
            check(CibariusRules.Shelters(alive)>=alive,alive+" standing: there is a mushroom for everybody");
            int tied=0;
            for(int k=0;k<CibariusRules.Threads(alive);k++)
            {
                var ends=CibariusRules.Ends(alive,k);
                if(ends.a>=0 && ends.a<alive && (alive==1 ? ends.b<0 : ends.b<alive && ends.b!=ends.a)) tied++;
            }
            check(tied==CibariusRules.Threads(alive),alive+" standing: every thread has its ends");
        }
        check(CibariusRules.SharedShelter(1) && !CibariusRules.SharedShelter(2),"In a group a mushroom covers one hero");
        check(CibariusRules.RootLines(1,false,4)==4 && CibariusRules.RootLines(1,false,1)==1 && CibariusRules.RootLines(3,false,1)==3,"Roots fan out at one hero and go for each of several");
    }
}
