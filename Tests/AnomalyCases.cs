using System;
using Astral.Core;

static class AnomalyCases
{
    const byte Bent=1,Watcher=2,Maw=4;
    public static void Run(Action<bool,string> check)
    {
        check(Math.Abs(AnomalyRules.Floor(1)-.75f)<1e-5 && Math.Abs(AnomalyRules.Floor(2)-.5f)<1e-5 &&
            Math.Abs(AnomalyRules.Floor(3)-.25f)<1e-5 && Math.Abs(AnomalyRules.Floor(4)-.05f)<1e-5,"Anomaly phases hold at 75, 50, 25 and 5%");
        var even=AnomalyRules.Balance(false,80,70,65);
        check(!even.Linked && even.Open==0 && even.Guarded==0,"A spread of 15 points leaves the anomalies alone");
        var wide=AnomalyRules.Balance(false,67,51,55);
        check(wide.Linked && wide.Open==Bent && wide.Guarded==Watcher,"67/51/55 opens the first and guards the second");
        check(AnomalyRules.Balance(true,62,51,55).Linked && !AnomalyRules.Balance(true,61,51,55).Linked,"The link lets go at a spread of 10 points");
        check(!AnomalyRules.Balance(false,62,51,55).Linked,"The link does not form again at 11 points");
        var tied=AnomalyRules.Balance(false,100,100,75);
        check(tied.Open==(Bent|Watcher) && tied.Guarded==Maw,"Everyone tied for the top is open");
        tied=AnomalyRules.Balance(false,50,75,50);
        check(tied.Open==Watcher && tied.Guarded==(Bent|Maw),"Everyone tied for the bottom is guarded");
        check(Math.Abs(AnomalyRules.Clamp(300,340,1,500)-45)<.01f && AnomalyRules.Clamp(255,340,1,10)==0,"A hit never carries a bar past the phase's mark");
        check(AnomalyRules.AtFloor(255,340,1) && !AnomalyRules.AtFloor(256,340,1) && AnomalyRules.AtFloor(17,340,4),"The marks are recognised");
        // Charge along +z from the origin, 20 m; the seam lies across it.
        check(AnomalyRules.Crosses(0,0,0,20,-3,10,3,10,1.5f),"A charge through a seam tears it");
        check(!AnomalyRules.Crosses(0,0,0,8,-3,10,3,10,1.5f),"A double in front of the seam leaves it whole");
        check(!AnomalyRules.Crosses(0,0,20,0,5,10,11,10,1.5f),"A charge past the seam leaves it whole");
        check(AnomalyRules.Crosses(0,0,0,20,-3,8,3,8,1.5f) && AnomalyRules.Crosses(0,0,0,20,-3,13,3,13,1.5f),"One charge can tear both seams of a lane");
        check(AnomalyRules.SeamsIn(2)==1 && AnomalyRules.SeamsIn(3)==2 && AnomalyRules.ChargesIn(3)==2 && AnomalyRules.ChargesIn(4)==1,"The third phase needs two charges, the last a single one");
        check(AnomalyRules.Volleys(3)>AnomalyRules.Volleys(2) && AnomalyRules.Volleys(4)>=AnomalyRules.SeamsIn(4)*2,"There are lines to spare for every dark seam");
    }
}
