using System;

namespace Astral.Core
{
    // Cibarius's attacks (CibariusActs holds their shapes). Each asks for its own way out:
    //   Stomp   step out of the circle           Mortar  keep moving, clouds stay behind
    //   Roots   step aside, then jump the thorns Toll    jump the ring
    //   Swing   under the cap, far away or dash  Gills   step to the neighbouring gill on every beat
    //   Shade   stand under a mushroom           Bond    run until the thread snaps
    //   Leap    leave the shadow, then jump
    public enum CibariusAct : byte { None, Stomp, Mortar, Roots, Toll, Swing, Gills, Shade, Bond, Leap }

    // The rules of his fight that need no engine: what comes in each phase, how fast, and how the fight changes with
    // the number of heroes standing (alive). AstralEnemy.Cibarius runs them.
    public static class CibariusRules
    {
        // Three ring puzzles, at 75, 50 and 25%; phase 4 is what is left after the last one.
        public const int Puzzles=3,Phases=4;
        public const float Quarter=.25f,WindowDepth=.125f;
        public static float Threshold(int puzzle) => 1-Quarter*Math.Max(0,Math.Min(Puzzles,puzzle));
        // The bell gives up half a quarter at most: the other half is won on foot.
        public static float WindowFloor(int phase) => phase>Puzzles ? 0 : Threshold(phase)-WindowDepth;
        public static float RoamFloor(int phase) => phase>Puzzles ? 0 : Threshold(phase);

        // ------------------------------------------------------------------ chains of attacks
        // A step marked With begins while the one before it is still running.
        public const CibariusAct With=(CibariusAct)64;
        public static CibariusAct Act(CibariusAct step) => step&~With;
        public static bool Joined(CibariusAct step) => (step&With)!=0;
        const CibariusAct Stomp=CibariusAct.Stomp,Mortar=CibariusAct.Mortar,Roots=CibariusAct.Roots,Toll=CibariusAct.Toll,Swing=CibariusAct.Swing,
            Gills=CibariusAct.Gills,Shade=CibariusAct.Shade,Bond=CibariusAct.Bond,Leap=CibariusAct.Leap;
        static readonly CibariusAct[][][] chains=
        {
            new[]{ new[]{Stomp},new[]{Mortar,Stomp},new[]{Toll,Roots},new[]{Swing},new[]{Gills},new[]{Leap} },
            new[]{ new[]{Stomp,Toll|With,Swing},new[]{Mortar,Stomp|With,Toll},new[]{Roots,Toll|With,Leap},new[]{Gills,Stomp},new[]{Bond,Mortar|With,Toll},new[]{Shade,Leap} },
            new[]{ new[]{Stomp,Toll|With,Swing},new[]{Mortar,Stomp|With,Leap},new[]{Roots,Toll|With,Stomp},new[]{Gills,Toll|With,Roots},new[]{Bond,Mortar|With,Swing},new[]{Shade,Leap,Toll} },
            new[]{ new[]{Stomp,Toll|With,Roots,Swing},new[]{Mortar,Stomp|With,Leap,Toll},new[]{Gills,Toll|With,Bond,Stomp},new[]{Bond,Mortar|With,Swing,Roots},new[]{Shade,Leap,Gills},new[]{Roots,Toll|With,Leap,Swing} }
        };
        public static int Chains(int phase) => chains[Slot(phase)].Length;
        public static CibariusAct[] Chain(int phase,int index) => chains[Slot(phase)][index];
        static int Slot(int phase) => Math.Max(1,Math.Min(Phases,phase))-1;

        // Two attacks may run together only when the answer to one does not spoil the answer to the other.
        public static bool Pairs(CibariusAct first,CibariusAct second) => (first,second) switch
        {
            (Stomp,Toll) => true,(Roots,Toll) => true,(Gills,Toll) => true,
            (Mortar,Toll) => true,(Mortar,Stomp) => true,(Bond,Mortar) => true,
            _ => false
        };

        // ------------------------------------------------------------------ tempo
        // Warnings shrink by the phase and in rage, never below ShortestPace of the full warning.
        public const float ShortestPace=.74f;
        public static float Pace(int phase,bool rage) => Math.Max(ShortestPace,(1-.05f*Slot(phase))*(rage ? .86f : 1));
        // Between the attacks of a chain, and between chains.
        public static float Gap(int phase,bool rage) => (.4f-.08f*Slot(phase))*(rage ? .5f : 1);
        public static float Rest(int phase,bool rage) => (1.6f-.28f*Slot(phase))*(rage ? .5f : 1);
        public const float RageHurt=1.2f;

        public static int Stomps(int phase,bool rage) => Math.Min(4,2+(phase>=3 ? 1 : 0)+(rage ? 1 : 0));
        public static int Rings(int phase,bool rage) => Math.Min(4,1+(phase>=2 ? 1 : 0)+(phase>=4 ? 1 : 0)+(rage ? 1 : 0));
        public static int Beats(int phase,bool rage) => Math.Min(5,(phase>=2 ? 3 : 2)+(phase>=4 ? 1 : 0)+(rage ? 1 : 0));
        public static int Swings(int phase,bool rage) => phase>=3 || rage ? 2 : 1;

        // ------------------------------------------------------------------ one hero or several
        // Heroes one attack is aimed at.
        public static int Targets(int alive) => Math.Max(1,Math.Min(4,alive));
        // Alone, the roots come as a fan; in a group every hero has a line of their own.
        public static int RootLines(int phase,bool rage,int alive) => alive>=3 ? Targets(alive) : phase>=2 || rage ? 3 : alive>=2 ? 2 : 1;
        public static int Bombs(int phase,bool rage,int alive) => Math.Min(14,alive<=1 ? 4+phase+(rage ? 2 : 0) : Targets(alive)*(phase>=3 || rage ? 4 : 3));
        // Alone, there is a choice of two mushrooms; in a group each covers one hero, and there is one for everybody.
        public static int Shelters(int alive) => alive<=1 ? 2 : Targets(alive);
        public static bool SharedShelter(int alive) => alive<=1;
        // Alone, the thread ties the hero to a knot in the floor; in a group it ties neighbours to each other.
        public static int Threads(int alive) => alive<=1 ? 1 : alive==2 ? 1 : alive==3 ? 2 : 2;
        // The heroes thread k ties (indices among those standing).
        public static (int a,int b) Ends(int alive,int k) => alive<=1 ? (0,-1) : alive==3 ? (k,k+1) : (k*2,k*2+1);
        public static int Summons(int phase,int alive) => Math.Max(2,Math.Min(6,1+phase+(alive-1)));

        // ------------------------------------------------------------------ the wave handed round the reflectors
        // A wave that comes back from the first reflector does not go home: it runs along the rim to the next one. Alone,
        // one hero outruns it. In a group it runs faster and burns whoever sent it on, so the next reflector needs
        // somebody else.
        public const float Rim=12.5f,Reach=3.4f,HeroRun=7;
        public static int Hops(int phase) => phase<=1 ? 1 : 2;
        // How far a hero runs between two reflectors, edge to edge: straight across, or round the spores of the last puzzle.
        public static float HopRun(int phase) => phase>=3 ? Rim*(float)(Math.PI*2/3)-Reach*2 : Rim*(float)Math.Sqrt(3)-Reach*2;
        public static float HopTime(int phase,int alive)
        {
            float run=HopRun(phase)/HeroRun;
            return alive<=1 ? run+.4f : alive==2 ? Math.Max(1.5f,run*.5f+.5f) : 1.25f;
        }
        // Who may send it on: the one who has just done it only when nobody else is standing.
        public static bool MaySend(ulong hero,ulong last,int alive) => alive<=1 || hero!=last;
        // Rings he stamps out while the wave is on its way; they are jumped on the run.
        public static int Decoys(int phase) => phase<=1 ? 0 : phase==2 ? 1 : 2;
        // Seconds between the rings the lowered bell hums (0: none).
        public static float Hum(int phase) => phase<=1 ? 0 : phase==2 ? 2.5f : 2;
    }
}
