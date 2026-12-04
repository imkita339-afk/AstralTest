using System;

namespace Astral.Core
{
    // The planet melody as it stands: which planet comes when, which rune it wants and how many are lit.
    // One hero lights planet after planet. With two or more heroes standing the planets come in chords of two
    // different runes: whoever lights the first has a few seconds in which somebody must light the second, or it goes
    // out again. When only one hero is left standing the chords fall apart into single planets, so a melody can
    // always be finished.
    public struct KaraxSong
    {
        public uint Order;              // planet per step, 3 bits each
        public ushort Runes;            // rune per planet, 2 bits each
        public byte Count,Lit;          // planets in the melody; how many steps are lit
        public byte Voices;             // planets lit together (1 or 2)
        public byte Half;               // the planet of the open chord that already sounds, plus one
        public double HalfUntil;        // when it goes out

        public int Planet(int step) => KaraxRules.OrderAt(Order,step);
        public KaraxRune Rune(int planet) => KaraxRules.RuneAt(Runes,planet);
        public int Step(int planet) => KaraxRules.StepOf(Order,Count,planet);
        public int Span => Math.Min(Math.Max(1,(int)Voices),Count-Lit);
        public bool IsLit(int planet) { int step=Step(planet);return step>=0 && (step<Lit || Half==planet+1); }
        public bool Awaits(int planet) { int step=Step(planet);return step>=Lit && step<Lit+Span && Half!=planet+1; }
        // The planets to light now: voice 0, and in a chord voice 1; -1 when it sounds already or there is none.
        public int Next(int voice=0)
        {
            for(int step=Lit;step<Lit+Span;step++)
            {
                int planet=Planet(step);
                if(Half!=planet+1 && voice--==0) return planet;
            }
            return -1;
        }
        // When a step sounds in the playback: the planets of a chord sound together.
        public int Beat(int step) => Voices>1 ? (step+(Lit&1))/2 : step;
        public int Beats => Count==0 ? 0 : Beat(Count-1)+1;

        // An activator brought into a planet's projection.
        public KaraxDeposit Deposit(ref KaraxCarry carry,int planet,double now,float hold)
        {
            if(!carry.Activator) return KaraxDeposit.NoActivator;
            if(!Awaits(planet)) return KaraxDeposit.WrongPlanet;
            if(carry.Rune!=Rune(planet)) return KaraxDeposit.WrongRune;
            carry=default;
            if(Half!=0) { Lit+=2;Half=0; }
            else if(Span>1) { Half=(byte)(planet+1);HalfUntil=now+hold;return KaraxDeposit.Half; }
            else Lit++;
            return Lit>=Count ? KaraxDeposit.Completed : KaraxDeposit.Lit;
        }

        // The half of a chord nobody answered: that planet goes out. Returns it, or -1.
        public int Expire(double now)
        {
            if(Half==0 || now<HalfUntil) return -1;
            int planet=Half-1;Half=0;return planet;
        }

        // Heroes fell, stood up or left: how many can light planets now. One alone needs no answer to its half chord.
        public void SetVoices(int voices)
        {
            voices=Math.Max(1,Math.Min(2,voices));
            if(voices==1 && Half!=0) { Bring(Half-1,Lit);Lit++;Half=0; }
            Voices=(byte)voices;
        }

        // A lit planet is devoured: it goes out and comes next in the melody again.
        public bool Lose(int planet)
        {
            int step=Step(planet);
            if(step<0 || step>=Lit) return false;
            if(Half!=0) Bring(Half-1,Lit);
            Bring(planet,Lit-1);Lit--;
            return true;
        }

        // Moves a planet to a step; those between shift by one.
        void Bring(int planet,int to)
        {
            int at=Step(planet);
            if(at<0 || at==to) return;
            int d=at<to ? 1 : -1;
            for(int i=at;i!=to;i+=d) Set(i,Planet(i+d));
            Set(to,planet);
        }
        void Set(int step,int planet) { Order=(Order&~(7u<<(step*3)))|((uint)planet<<(step*3)); }
    }
}
