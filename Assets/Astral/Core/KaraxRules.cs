using System;

namespace Astral.Core
{
    // Karax, the Orbit Devourer: the rules of his planet melody that need no engine (AstralEnemy.Karax runs them).
    // Minions drop particles of one rune; five of one rune make an activator; the activator of the right rune,
    // carried into the right planet's floor projection in the melody's order, lights that planet.
    public enum KaraxRune : byte { None, Comet, Ring, Abyss }

    // What one hero carries, packed into a byte for the network: rune (2 bits), particles (3 bits), activator (1 bit).
    public struct KaraxCarry : IEquatable<KaraxCarry>
    {
        public KaraxRune Rune;
        public int Count;
        public bool Activator;

        public byte Pack() => (byte)(((int)Rune&3)|((Math.Min(7,Math.Max(0,Count))&7)<<2)|(Activator ? 32 : 0));
        public static KaraxCarry Unpack(byte b) => new KaraxCarry{Rune=(KaraxRune)(b&3),Count=(b>>2)&7,Activator=(b&32)!=0};
        public bool Empty => Rune==KaraxRune.None;
        public bool Equals(KaraxCarry o) => Rune==o.Rune && Count==o.Count && Activator==o.Activator;
        public override bool Equals(object o) => o is KaraxCarry c && Equals(c);
        public override int GetHashCode() => Pack();
    }

    public enum KaraxDeposit : byte { Lit, Completed, NoActivator, WrongRune, WrongPlanet, Closed, Half }

    public static class KaraxRules
    {
        public const int Phases=4,Planets=8,PerActivator=5,PerMinion=3;
        // C major from middle C to the C above it: one note per planet, nearest to the Sun first.
        public static readonly float[] NoteHz={261.63f,293.66f,329.63f,349.23f,392.00f,440.00f,493.88f,523.25f};
        public static readonly string[] NoteNames={"до","ре","ми","фа","соль","ля","си","до"};

        // How many planets a melody asks for. Two voices of a group light them in pairs; one hero sings a shorter one.
        static readonly int[] Alone={2,2,4,4};
        public static int PlanetsIn(int phase,int group=1) => group>1 ? 2*Clamp(phase) : Alone[Clamp(phase)-1];
        public static int ParticlesIn(int phase,int group=1) => PlanetsIn(phase,group)*PerActivator;
        static int Clamp(int phase) => Math.Max(1,Math.Min(Phases,phase));
        // The health share left when a phase ends: 75%, 50%, 25%, 0%.
        public static float Floor(int phase) => 1-.25f*Math.Max(1,Math.Min(Phases,phase));

        // One particle touched. Another rune replaces what was carried; five make the activator, which blocks pickups.
        public static bool Pickup(ref KaraxCarry carry,KaraxRune rune)
        {
            if(rune==KaraxRune.None || carry.Activator) return false;
            if(carry.Rune!=rune) { carry.Rune=rune;carry.Count=0; }
            carry.Count++;
            if(carry.Count>=PerActivator) { carry.Count=PerActivator;carry.Activator=true; }
            return true;
        }

        // Scattering a carried activator loses its five particles; there is nothing else to scatter.
        public static int Scatter(ref KaraxCarry carry)
        {
            if(!carry.Activator) return 0;
            carry=default;
            return PerActivator;
        }

        // ------------------------------------------------------------------ the melody
        // Order of planets for a phase and a rune for each of the eight planets (the others are decoys).
        // Phase 1 uses the comet and the ring. Phase 2 introduces the abyss, even in a two-note solo melody.
        // In a group the two planets of a chord ask for different runes, so two heroes hunt different minions.
        public static void Melody(int seed,int phase,int[] order,KaraxRune[] runes,int group=1)
        {
            phase=Clamp(phase);
            var rng=new Random(unchecked(seed*7919+phase*104729+17));
            int n=PlanetsIn(phase,group);
            var all=new int[Planets];
            for(int i=0;i<Planets;i++) all[i]=i;
            for(int i=Planets-1;i>0;i--) { int j=rng.Next(i+1);int t=all[i];all[i]=all[j];all[j]=t; }
            for(int i=0;i<n;i++) order[i]=all[i];
            for(int i=0;i<Planets;i++) runes[i]=(KaraxRune)(1+rng.Next(3));
            var sequence=new KaraxRune[n];
            if(phase==1)
            {
                bool cometFirst=rng.Next(2)==0;
                sequence[0]=cometFirst ? KaraxRune.Comet : KaraxRune.Ring;
                sequence[1]=cometFirst ? KaraxRune.Ring : KaraxRune.Comet;
            }
            else
            {
                // In longer melodies every rune appears at least once, never three of one rune in a row.
                for(int attempt=0;attempt<400;attempt++)
                {
                    for(int i=0;i<n;i++) sequence[i]=i<3 ? (KaraxRune)(1+i) : (KaraxRune)(1+rng.Next(3));
                    if(n==2) sequence[rng.Next(2)]=KaraxRune.Abyss;
                    for(int i=n-1;i>0;i--) { int j=rng.Next(i+1);var t=sequence[i];sequence[i]=sequence[j];sequence[j]=t; }
                    bool triple=false;
                    for(int i=2;i<n;i++) if(sequence[i]==sequence[i-1] && sequence[i]==sequence[i-2]) triple=true;
                    if(group>1) for(int i=1;i<n;i+=2) if(sequence[i]==sequence[i-1]) triple=true;
                    if(!triple) break;
                }
            }
            for(int i=0;i<n;i++) runes[order[i]]=sequence[i];
        }

        public static uint PackOrder(int[] order,int count)
        {
            uint packed=0;
            for(int i=0;i<count && i<Planets;i++) packed|=(uint)(order[i]&7)<<(i*3);
            return packed;
        }
        public static int OrderAt(uint packed,int step) => (int)((packed>>(step*3))&7);
        public static ushort PackRunes(KaraxRune[] runes)
        {
            int packed=0;
            for(int i=0;i<Planets;i++) packed|=((int)runes[i]&3)<<(i*2);
            return (ushort)packed;
        }
        public static KaraxRune RuneAt(ushort packed,int planet) => (KaraxRune)((packed>>(planet*2))&3);
        // Step of the melody a planet holds, or -1.
        public static int StepOf(uint order,int count,int planet)
        {
            for(int i=0;i<count;i++) if(OrderAt(order,i)==planet) return i;
            return -1;
        }

        // ------------------------------------------------------------------ minion waves
        // The kinds of the next wave, as the rune each drops. It always brings the rune the next unlit planet
        // needs; phase 2 leans on shield bearers, phase 3 on hounds and crystal bearers, phase 4 mixes all.
        public static KaraxRune[] Wave(int phase,int players,KaraxRune needed,KaraxRune later,int serial)
        {
            phase=Clamp(phase);
            var rng=new Random(unchecked(serial*48271+phase*16807+players));
            int size=Math.Min(8,(phase==1 ? 4 : phase==4 ? 6 : 5)+Math.Max(0,players-1));
            var wave=new KaraxRune[size];
            KaraxRune Random3() => (KaraxRune)(1+rng.Next(3));
            wave[0]=needed!=KaraxRune.None ? needed : phase==1 ? KaraxRune.Comet : Random3();
            for(int i=1;i<size-2;i++)
            {
                if(i==1 && later!=KaraxRune.None) { wave[i]=later;continue; }
                switch(phase)
                {
                    case 1: wave[i]=rng.Next(2)==0 ? KaraxRune.Comet : KaraxRune.Ring;break;
                    case 2: wave[i]=i==2 ? KaraxRune.Ring : Random3();break;
                    case 3: wave[i]=i==2 ? KaraxRune.Comet : i==3 ? KaraxRune.Abyss : Random3();break;
                    default: wave[i]=Random3();break;
                }
            }
            // Two carriers drop six particles: enough for each of the next two activators.
            wave[size-2]=wave[0];
            wave[size-1]=wave[1];
            return wave;
        }
    }
}
