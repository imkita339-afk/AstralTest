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
        for(int phase=1;phase<=AnomalyRules.Phases;phase++)
            check(AnomalyRules.Volleys(phase,false)>=AnomalyRules.SeamsIn(phase)*2 && AnomalyRules.Volleys(phase,true)*2>=AnomalyRules.SeamsIn(phase)*2,"There are lines to spare for every dark seam, phase "+phase);

        // Harder with every phase.
        for(int phase=2;phase<=AnomalyRules.Phases;phase++)
        {
            int was=phase-1;
            check(AnomalyRules.Might(phase)>AnomalyRules.Might(was) && AnomalyRules.Pause(phase)<AnomalyRules.Pause(was) && AnomalyRules.LinkAt(phase)<AnomalyRules.LinkAt(was) &&
                AnomalyRules.ChargeWarn(phase)<AnomalyRules.ChargeWarn(was) && AnomalyRules.Chain(phase,false)>=AnomalyRules.Chain(was,false) && AnomalyRules.Hunt(phase)<AnomalyRules.Hunt(was),"Phase "+phase+" is harder than the one before it");
        }
        for(int phase=1;phase<=AnomalyRules.Phases;phase++)
            check(AnomalyRules.ReleaseAt(phase)<AnomalyRules.LinkAt(phase) && AnomalyRules.Gap(phase)>AnomalyRules.Mercy && AnomalyRules.ChargeWarn(phase)>=.9f,"Phase "+phase+" keeps its warnings");
        check(AnomalyRules.Balance(false,62,50,55,4).Linked && !AnomalyRules.Balance(false,62,50,55,1).Linked,"The last phase forgives a smaller spread");
        // No blow kills a fresh hero (60 health) at once, and blows that land together do not add up.
        check(34*AnomalyRules.Might(4)<60,"The heaviest blow leaves a fresh hero standing");
        check(AnomalyRules.Blow(0,20)==20 && AnomalyRules.Blow(20,34)==14 && AnomalyRules.Blow(34,20)==0,"Only the heaviest of the blows that land together counts");

        // Their own attacks: every one belongs to one of them, overlaps are mutual and never of one body with itself.
        var own=new int[3];
        for(int a=1;a<=AnomalyRules.Acts;a++)
        {
            own[AnomalyRules.Owner((AnomalyAct)a)]++;int partners=0;
            for(int b=1;b<=AnomalyRules.Acts;b++)
            {
                bool with=AnomalyRules.Together((AnomalyAct)a,(AnomalyAct)b);
                if(with) partners++;
                check(with==AnomalyRules.Together((AnomalyAct)b,(AnomalyAct)a) && !(with && AnomalyRules.Owner((AnomalyAct)a)==AnomalyRules.Owner((AnomalyAct)b)),"Overlap of "+(AnomalyAct)a+" and "+(AnomalyAct)b);
            }
            check((partners==0)==((AnomalyAct)a==AnomalyAct.Still),(AnomalyAct)a+" has company unless it asks to stand still");
        }
        check(own[0]==5 && own[1]==5 && own[2]==5,"Each of the three has five attacks of their own");
        check(!AnomalyRules.Together(AnomalyAct.Eclipse,AnomalyAct.Storm) && !AnomalyRules.Together(AnomalyAct.Breath,AnomalyAct.Pull) && !AnomalyRules.Together(AnomalyAct.Cage,AnomalyAct.Copies),"Attacks that would leave no way out never overlap");
        check(!AnomalyRules.Fits(AnomalyAct.Dive,4,true) && !AnomalyRules.Fits(AnomalyAct.Eclipse,4,true) && AnomalyRules.Fits(AnomalyAct.Dive,1,false) && !AnomalyRules.Fits(AnomalyAct.Bond,1,false),"The common window hides nobody, the first phase is the simplest");

        // Alone and together.
        for(int phase=1;phase<=AnomalyRules.Phases;phase++)
            check(!AnomalyRules.Pairs(phase,1) && !AnomalyRules.Pairs(phase,0) && AnomalyRules.Pairs(phase,2)==(phase>1),"A lone hero is never asked for two, phase "+phase);
        check(AnomalyRules.LinesToLight(1,1)==1 && AnomalyRules.LinesToLight(1,2)==1 && AnomalyRules.LinesToLight(2,1)==2 && AnomalyRules.LinesToLight(2,2)==1,"A lone seam wants both lines of a double volley, two seams one each");
        check(AnomalyRules.Cool(2,false)==0 && AnomalyRules.Cool(3,false)>AnomalyRules.Cool(4,false) && AnomalyRules.Cool(3,true)<AnomalyRules.Cool(3,false),"A burning seam waits for a lone hero longer");
        // A lone hero needs one more volley for the second seam: the eyes follow, stroke, sink and rise again.
        check(AnomalyRules.Cool(4,false)>2*(1.7f+.9f+.55f+1.3f),"Two tries fit before a lone hero's seam goes dark");
    }
}
