using System;

namespace Astral.Core
{
    // The three anomalies of the Waste Chute: the rules of their fight that need no engine (AstralEnemy.Anomalies
    // runs them). Each has its own health bar; the three bars are kept close together, quarter by quarter.
    public enum AnomalyKind : byte { Bent, Watcher, Maw }
    // Their own attacks (AnomalyActs says what each does).
    public enum AnomalyAct : byte { None, Wave, Cage, Storm, Still, Run, Copies, Pull, Dive, Breath, Halves, Dial, Away, Eclipse, Shower, Bond }

    // Who carries whose guard: one bit per anomaly (1 << kind).
    public struct AnomalyBalance
    {
        public bool Linked;      // the spread is wide: the healthiest lend their guard to the most wounded
        public byte Open;        // the healthiest: their weak spots are bare
        public byte Guarded;     // the most wounded: they take GuardShare of the damage
    }

    public static class AnomalyRules
    {
        public const int Phases=4,Count=3;
        public const float GuardShare=.2f,Last=.05f;
        const float Tie=.05f;

        // The health share a phase holds every bar at: 75%, 50%, 25%, 5%.
        public static float Floor(int phase) => phase>=Phases ? Last : 1-.25f*Math.Max(1,phase);

        static float By(int phase,float one,float two,float three,float four) => phase<=1 ? one : phase==2 ? two : phase==3 ? three : four;

        // How far the bars may drift apart, and how close they have to come again: less with every phase.
        public static float LinkAt(int phase) => By(phase,15,13,11,10);
        public static float ReleaseAt(int phase) => By(phase,10,8,7,6);
        // From the third phase whoever is guarded closes its wounds meanwhile (percent of the bar a second).
        public static float Mend(int phase) => By(phase,0,0,.5f,.8f);

        // Health in percent. Linked past a spread of 15 (later less), released at 10 or less; everyone tied for the top
        // is open and everyone tied for the bottom is guarded.
        public static AnomalyBalance Balance(bool linked,float a,float b,float c,int phase=1)
        {
            float high=Math.Max(a,Math.Max(b,c)),low=Math.Min(a,Math.Min(b,c)),spread=high-low;
            var result=new AnomalyBalance{Linked=linked ? spread>ReleaseAt(phase)+1e-3f : spread>LinkAt(phase)+1e-3f};
            if(!result.Linked) return result;
            for(int i=0;i<Count;i++)
            {
                float v=i==0 ? a : i==1 ? b : c;
                if(v>=high-Tie) result.Open|=(byte)(1<<i);
                if(v<=low+Tie) result.Guarded|=(byte)(1<<i);
            }
            return result;
        }

        // How much of a hit reaches the bar: never past the phase's floor.
        public static float Clamp(float health,float cap,int phase,float amount) =>
            Math.Max(0,Math.Min(amount,health-cap*Floor(phase)));
        public static bool AtFloor(float health,float cap,int phase) => health<=cap*Floor(phase)+Math.Max(.01f,cap*1e-4f);

        public static int SeamsIn(int phase) => phase>=3 ? 2 : 1;
        // Charges a cycle gives: the third phase tears its two seams one by one.
        public static int ChargesIn(int phase) => phase==3 ? 2 : 1;

        // Times the Watcher strokes at the dark seams before the Maw runs anyway.
        public static int Volleys(int phase,bool pair) => pair ? phase==3 ? 4 : 3 : phase==1 || phase==4 ? 5 : phase==3 ? 6 : 4;

        // ------------------------------------------------------------------ alone and together
        // Two heroes able to fight share the work from the second phase on: the Watcher aims at both at once, the ring is
        // held by both, the looks ask different things of them, the star thread ties them to each other. With one hero
        // left standing (or one playing alone) every one of these asks for a single hero again.
        public static bool Pairs(int phase,int able) => phase>=2 && able>=2;
        // Lines that have to run through a dark seam in one volley: a lone seam wants both of a double volley.
        public static int LinesToLight(int lines,int seams) => lines>=2 && seams==1 ? 2 : 1;
        // Seconds a burning seam waits for the other one before it goes dark again (0: for ever).
        public static float Cool(int phase,bool pair) => phase<3 ? 0 : pair ? By(phase,0,0,9,8) : By(phase,0,0,16,14);

        // ------------------------------------------------------------------ tempo and weight
        public static float Might(int phase) => By(phase,1.1f,1.2f,1.3f,1.4f);
        // Blows that land together do not add up: within Mercy seconds a hero takes only the heaviest of them.
        public const float Mercy=.5f;
        public static float Blow(float taken,float damage) => Math.Max(0,damage-taken);
        public static float Pause(int phase) => By(phase,.5f,.4f,.3f,.22f);
        // The wait between the Watcher's strokes while the Bent draws (0: none), and between the Maw's hunts for a hero
        // while the seams are lit.
        public static float Harass(int phase) => By(phase,0,3,2.4f,1.9f);
        public static float Hunt(int phase) => By(phase,4.6f,3.3f,2.6f,2.2f);
        // The Maw's charge shows itself for so long; from the third phase it turns round and runs once more.
        public static float ChargeWarn(int phase) => By(phase,1.1f,1.05f,1,.95f);
        public static bool Returns(int phase) => phase>=3;
        public static float OpenTime(int phase) => By(phase,8,7.5f,7.5f,9);

        // ------------------------------------------------------------------ chains of their own attacks
        // How many of them run into one another, and the least time between their first strikes.
        public static int Chain(int phase,bool open) => open ? phase>=3 ? 2 : 1 : phase==1 ? 1 : phase==4 ? 3 : 2;
        public static float Gap(int phase) => By(phase,1.4f,1.3f,1.1f,.95f);
        public const int Acts=15;
        public static int Owner(AnomalyAct act) => act<=AnomalyAct.Breath ? ((int)act-1)/3 : ((int)act-(int)AnomalyAct.Halves)/2;
        public static int Unlock(AnomalyAct act) => act==AnomalyAct.Dial || act==AnomalyAct.Eclipse || act==AnomalyAct.Bond ? 2 : 1;
        // The common window is for hitting them: nothing that hides one of them or the heroes.
        public static bool Fits(AnomalyAct act,int phase,bool open) => phase>=Unlock(act) && !(open && (act==AnomalyAct.Dive || act==AnomalyAct.Eclipse));

        // Two attacks may overlap only when one way of moving answers both (a bit per attack it goes with).
        static readonly int[] goes=Pairings();
        static int[] Pairings()
        {
            var t=new int[Acts+1];
            void Both(AnomalyAct a,params AnomalyAct[] with) { foreach(var b in with) { t[(int)a]|=1<<(int)b;t[(int)b]|=1<<(int)a; } }
            // Whoever has to keep moving can dodge, leave a circle or jump on the way.
            Both(AnomalyAct.Run,AnomalyAct.Wave,AnomalyAct.Cage,AnomalyAct.Storm,AnomalyAct.Halves,AnomalyAct.Dial,AnomalyAct.Pull,AnomalyAct.Dive,AnomalyAct.Shower,AnomalyAct.Bond);
            // Narrow lines are sidestepped anywhere there is room.
            Both(AnomalyAct.Wave,AnomalyAct.Copies,AnomalyAct.Pull,AnomalyAct.Dive,AnomalyAct.Shower,AnomalyAct.Bond);
            Both(AnomalyAct.Copies,AnomalyAct.Storm,AnomalyAct.Dial,AnomalyAct.Dive,AnomalyAct.Shower,AnomalyAct.Bond);
            // A circle or a half of the floor to keep out of.
            Both(AnomalyAct.Storm,AnomalyAct.Dive,AnomalyAct.Shower,AnomalyAct.Away);
            Both(AnomalyAct.Halves,AnomalyAct.Shower);
            // The turning hand is jumped over on the spot.
            Both(AnomalyAct.Dial,AnomalyAct.Eclipse,AnomalyAct.Pull,AnomalyAct.Breath,AnomalyAct.Shower,AnomalyAct.Bond);
            Both(AnomalyAct.Away,AnomalyAct.Dive,AnomalyAct.Shower);
            return t;
        }
        public static bool Together(AnomalyAct a,AnomalyAct b) => (goes[(int)a]&(1<<(int)b))!=0;

        // Does the charge (a band around from..to) cross the seam a..b? Flat coordinates.
        public static bool Crosses(float fx,float fz,float tx,float tz,float ax,float az,float bx,float bz,float half)
        {
            float dx=tx-fx,dz=tz-fz,length=(float)Math.Sqrt(dx*dx+dz*dz);
            if(length<1e-3f) return false;
            dx/=length;dz/=length;
            // The seam's ends in the charge's frame: along it and across it.
            float au=(ax-fx)*dx+(az-fz)*dz,av=(ax-fx)*-dz+(az-fz)*dx;
            float bu=(bx-fx)*dx+(bz-fz)*dz,bv=(bx-fx)*-dz+(bz-fz)*dx;
            // The part of the seam inside the band.
            float t0=0,t1=1;
            float dv=bv-av;
            if(Math.Abs(dv)<1e-4f) { if(Math.Abs(av)>half) return false; }
            else
            {
                float p=(-half-av)/dv,q=(half-av)/dv;
                t0=Math.Max(t0,Math.Min(p,q));t1=Math.Min(t1,Math.Max(p,q));
                if(t0>t1) return false;
            }
            float u0=au+(bu-au)*t0,u1=au+(bu-au)*t1;
            return Math.Max(u0,u1)>=0 && Math.Min(u0,u1)<=length;
        }
    }
}
