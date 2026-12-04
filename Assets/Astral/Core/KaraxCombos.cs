using System;

namespace Astral.Core
{
    // Karax's attacks, and how each is answered:
    //   Wave     a wall of gravity crosses the floor          go around it, or dash through
    //   Snap     a claw closes at his feet                    step out
    //   Ring     a ring of Saturn runs out from him           jump
    //   Comet    comets fall where each hero stands           keep moving
    //   Well     a black hole pulls everyone in and closes    run out of it
    //   Eclipse  his core flares over the whole floor         stand in a planet's shadow (in a group everyone has their own)
    //   Planet   he tears a planet down                       run out; in a group the golden one is caught together
    //   Hand     a line of stars turns around the floor       go round with it, or jump it
    //   Devour   he drinks the light of a lit planet          stand in its projection
    //   Beam     beams between projections (last phase)       do not cross, or jump
    public enum KaraxAct : byte { None, Wave, Snap, Ring, Comet, Well, Eclipse, Planet, Hand, Devour, Beam }

    // One attack of a combination: when its warning starts, counted from the combination's start.
    public struct KaraxBeat
    {
        public KaraxAct Act;public float At;
        public KaraxBeat(KaraxAct act,float at) { Act=act;At=at; }
    }

    public static class KaraxCombos
    {
        public const float RingGap=1.05f;   // a jump lasts .75 s: every ring is jumped on its own
        static KaraxBeat B(KaraxAct act,float at=0) => new KaraxBeat(act,at);

        // The first combination of a phase shows its new attack alone.
        static readonly KaraxBeat[][][] Sets={
            new[]{
                new[]{B(KaraxAct.Ring)},
                new[]{B(KaraxAct.Wave)},
                new[]{B(KaraxAct.Comet)},
                new[]{B(KaraxAct.Ring),B(KaraxAct.Ring,1.2f)}},
            new[]{
                new[]{B(KaraxAct.Planet)},
                new[]{B(KaraxAct.Well)},
                new[]{B(KaraxAct.Wave),B(KaraxAct.Wave,1.7f)},
                new[]{B(KaraxAct.Comet),B(KaraxAct.Ring,1.4f)},
                new[]{B(KaraxAct.Ring),B(KaraxAct.Ring,1.15f),B(KaraxAct.Ring,2.3f)}},
            new[]{
                new[]{B(KaraxAct.Eclipse)},
                new[]{B(KaraxAct.Hand)},
                new[]{B(KaraxAct.Well),B(KaraxAct.Ring,1.9f)},
                new[]{B(KaraxAct.Comet),B(KaraxAct.Wave,.9f)},
                new[]{B(KaraxAct.Planet),B(KaraxAct.Ring,1.3f),B(KaraxAct.Ring,2.4f)},
                new[]{B(KaraxAct.Wave),B(KaraxAct.Ring,.9f),B(KaraxAct.Ring,2)}},
            new[]{
                new[]{B(KaraxAct.Hand),B(KaraxAct.Comet,2.2f)},
                new[]{B(KaraxAct.Eclipse),B(KaraxAct.Ring,2.5f),B(KaraxAct.Ring,3.6f)},
                new[]{B(KaraxAct.Planet),B(KaraxAct.Planet,1.2f),B(KaraxAct.Planet,2.4f)},
                new[]{B(KaraxAct.Well),B(KaraxAct.Ring,1.8f),B(KaraxAct.Wave,2.7f)},
                new[]{B(KaraxAct.Wave),B(KaraxAct.Comet,.8f),B(KaraxAct.Wave,1.6f)},
                new[]{B(KaraxAct.Ring),B(KaraxAct.Ring,1.05f),B(KaraxAct.Ring,2.1f),B(KaraxAct.Ring,3.15f)}}};
        public static KaraxBeat[][] Of(int phase) => Sets[Clamp(phase)-1];
        static int Clamp(int phase) => Math.Max(1,Math.Min(KaraxRules.Phases,phase));

        // ------------------------------------------------------------------ tempo
        static readonly float[] Tempo={1,.94f,.88f,.82f},Rests={4.4f,3.5f,2.7f,2};
        // Seconds between the warning and the strike.
        public static float Warn(KaraxAct act,int phase)
        {
            float t=act switch
            {
                KaraxAct.Wave => 1.45f,KaraxAct.Snap => .85f,KaraxAct.Ring => 1.15f,KaraxAct.Comet => .95f,KaraxAct.Well => 2.8f,
                KaraxAct.Eclipse => 3.7f,KaraxAct.Planet => 2.1f,KaraxAct.Hand => 1.7f,KaraxAct.Devour => 8f,_ => .9f
            };
            return t*Tempo[Clamp(phase)-1];
        }
        // The pause after a combination; it shrinks with every phase and with every planet lit.
        public static float Rest(int phase,int lit,int count) => Rests[Clamp(phase)-1]*(1-.25f*(count>0 ? Math.Min(1,lit/(float)count) : 0));
        public static int Comets(int phase) => 3+Clamp(phase);
        public static float CometGap(int phase) => .56f-.035f*Clamp(phase);

        // Two attacks that may not be live together: the answer to one would walk into the other.
        public static bool Clash(KaraxAct a,KaraxAct b)
        {
            if(a>b) { var t=a;a=b;b=t; }
            switch(b)
            {
                case KaraxAct.Eclipse: return a==KaraxAct.Wave || a==KaraxAct.Comet || a==KaraxAct.Well || a==KaraxAct.Eclipse;
                case KaraxAct.Planet: return a==KaraxAct.Eclipse;
                case KaraxAct.Hand: return a==KaraxAct.Wave || a==KaraxAct.Ring || a==KaraxAct.Well || a==KaraxAct.Eclipse || a==KaraxAct.Planet || a==KaraxAct.Hand;
                case KaraxAct.Devour: return a==KaraxAct.Eclipse || a==KaraxAct.Well || a==KaraxAct.Hand || a==KaraxAct.Devour;
                default: return false;
            }
        }
        // The same for a planet the whole group has to catch: nothing else may send them apart.
        public static bool ClashShared(KaraxAct other) => other!=KaraxAct.None && other!=KaraxAct.Ring && other!=KaraxAct.Snap && other!=KaraxAct.Devour;

        // ------------------------------------------------------------------ the window
        // Dashes in a row before he sinks open, and how long each is shown.
        public static int Dashes(int phase,int series) => Clamp(phase) switch { 1 => 1,2 => series<2 ? 1 : 2,3 => 2,_ => series<2 ? 2 : 3 };
        static readonly float[] Swings={1.5f,1.4f,1.3f,1.2f},Chains={1,.95f,.9f,.85f},Opens={4.6f,4.4f,4.3f,4.2f};
        public static float Swing(int phase,bool chained) => (chained ? Chains : Swings)[Clamp(phase)-1];
        public static float Open(int phase) => Opens[Clamp(phase)-1];

        // ------------------------------------------------------------------ one hero or a group
        // standing: heroes alive in the arena now.
        public static int Voices(int standing) => standing>1 ? 2 : 1;
        // Seconds to answer the first planet of a chord.
        public static float ChordTime(int phase) => 11-Clamp(phase);
        // Lit planets that stay when the window ends without the quarter.
        public static int Kept(int count,int voices) { int kept=count/2;return voices>1 ? kept&~1 : kept; }
        // Planets he drinks from at once, how long a projection must be held and the pause between.
        public static int Devoured(int standing,int lit) => standing>1 && lit>1 ? 2 : lit>0 ? 1 : 0;
        public const float DevourHold=1.5f;
        public static float DevourRest(int phase) => 46-6*Clamp(phase);
        // Shadows in an eclipse, and the share of its light a hero takes in one shared with others.
        public static int Shades(int standing) => standing>1 ? Math.Min(6,standing+1) : 3;
        public static float ShadeShare(int inside) => inside>1 ? .45f : 0;
        // The golden planet: its weight is split between those under it; nobody under it, and everybody feels it.
        public const float SharedWeight=66,SharedMissed=30;
        public static bool Shared(int standing) => standing>1;
        public static float SharedHit(int under) => SharedWeight/Math.Max(1,under);
        // A group tears the shell open from both sides: a side alone takes less, both within a moment take more.
        public static float Flank(int standing,double sinceOther) => standing<2 ? 1.25f : sinceOther<2.5 ? 1.45f : .95f;
    }
}
