using System;
using System.Linq;
using Astral.Core;

static class KaraxCases
{
    public static void Run(Action<bool,string> check)
    {
        // Particles: one rune at a time, five make the activator, which blocks further pickups.
        var carry=default(KaraxCarry);
        for(int i=0;i<3;i++) KaraxRules.Pickup(ref carry,KaraxRune.Ring);
        check(carry.Rune==KaraxRune.Ring && carry.Count==3 && !carry.Activator,"Three ring particles count 3/5");
        KaraxRules.Pickup(ref carry,KaraxRune.Comet);
        check(carry.Rune==KaraxRune.Comet && carry.Count==1,"Another rune replaces what was carried (Ring 3/5 + Comet = Comet 1/5)");
        for(int i=0;i<4;i++) KaraxRules.Pickup(ref carry,KaraxRune.Comet);
        check(carry.Activator && carry.Count==5,"Five particles of one rune form an activator");
        check(!KaraxRules.Pickup(ref carry,KaraxRune.Comet) && !KaraxRules.Pickup(ref carry,KaraxRune.Abyss) && carry.Rune==KaraxRune.Comet,"An activator blocks every pickup");
        check(KaraxCarry.Unpack(carry.Pack()).Equals(carry) && KaraxCarry.Unpack(default(KaraxCarry).Pack()).Empty,"The carry survives packing into one byte");
        var held=carry;
        check(KaraxRules.Deposit(ref held,3,2,KaraxRune.Comet,false)==KaraxDeposit.WrongPlanet && held.Activator,"A planet out of order rejects the activator and the hero keeps it");
        check(KaraxRules.Deposit(ref held,2,2,KaraxRune.Ring,false)==KaraxDeposit.WrongRune && held.Activator,"A wrong rune is rejected and the activator stays");
        check(KaraxRules.Deposit(ref held,2,2,KaraxRune.Comet,false)==KaraxDeposit.Lit && held.Empty,"The right planet and rune light it and use the activator up");
        var last=carry;
        check(KaraxRules.Deposit(ref last,5,5,KaraxRune.Comet,true)==KaraxDeposit.Completed,"The last planet completes the melody");
        int lost=KaraxRules.Scatter(ref carry);
        check(lost==5 && carry.Empty && KaraxRules.Pickup(ref carry,KaraxRune.Abyss),"Scattering an activator loses five particles and frees pickups");

        // Phases: 2/4/6/8 planets, 10/20/30/40 particles, quarters of health.
        check(Enumerable.Range(1,4).Select(KaraxRules.PlanetsIn).SequenceEqual(new[]{2,4,6,8}),"Phases need 2, 4, 6 and 8 planets");
        check(Enumerable.Range(1,4).Select(KaraxRules.ParticlesIn).SequenceEqual(new[]{10,20,30,40}),"Phases need 10, 20, 30 and 40 particles");
        check(Math.Abs(KaraxRules.Floor(1)-.75f)<1e-5 && Math.Abs(KaraxRules.Floor(4))<1e-5,"Each phase ends a quarter of his health lower");

        // Melodies: distinct planets, deterministic, phase 1 comet+ring, all three runes from phase 2.
        bool distinct=true,deterministic=true,introRunes=true,allRunes=true,noTriples=true,packs=true;
        for(int seed=1;seed<400;seed++)
        for(int phase=1;phase<=4;phase++)
        {
            var order=new int[8];var runes=new KaraxRune[8];
            KaraxRules.Melody(seed,phase,order,runes);
            int n=KaraxRules.PlanetsIn(phase);
            var used=order.Take(n).ToArray();
            if(used.Distinct().Count()!=n || used.Any(p=>p<0 || p>7)) distinct=false;
            var order2=new int[8];var runes2=new KaraxRune[8];
            KaraxRules.Melody(seed,phase,order2,runes2);
            if(!order.Take(n).SequenceEqual(order2.Take(n)) || !runes.SequenceEqual(runes2)) deterministic=false;
            var sequence=used.Select(p=>runes[p]).ToArray();
            if(phase==1 && !(sequence.Contains(KaraxRune.Comet) && sequence.Contains(KaraxRune.Ring))) introRunes=false;
            if(phase>1 && sequence.Distinct().Count()!=3) allRunes=false;
            for(int i=2;i<n;i++) if(sequence[i]==sequence[i-1] && sequence[i]==sequence[i-2]) noTriples=false;
            if(runes.Any(r=>r==KaraxRune.None)) allRunes=false;
            uint packed=KaraxRules.PackOrder(order,n);ushort rp=KaraxRules.PackRunes(runes);
            for(int i=0;i<n;i++) if(KaraxRules.OrderAt(packed,i)!=order[i] || KaraxRules.StepOf(packed,n,order[i])!=i) packs=false;
            for(int p=0;p<8;p++) if(KaraxRules.RuneAt(rp,p)!=runes[p]) packs=false;
        }
        check(distinct && deterministic,"A melody uses distinct planets and is the same for the same seed");
        check(introRunes,"The first melody introduces the comet and the ring");
        check(allRunes && noTriples,"From the second phase every rune appears, never three alike in a row");
        check(packs,"The melody survives packing for the network");

        // Waves always bring the rune the next planet needs and grow with the party.
        bool needed=true,sized=true;
        for(int serial=0;serial<200;serial++)
        for(int phase=1;phase<=4;phase++)
        for(int players=1;players<=4;players++)
        {
            var need=(KaraxRune)(1+serial%3);
            var wave=KaraxRules.Wave(phase,players,need,KaraxRune.None,serial);
            if(wave[0]!=need || wave.Any(r=>r==KaraxRune.None)) needed=false;
            int expected=Math.Min(6,(phase==1 ? 2 : phase==4 ? 4 : 3)+players-1);
            if(wave.Length!=expected) sized=false;
        }
        check(needed,"Every wave brings the minion whose particles the next planet needs");
        check(sized,"Waves grow with the phase and with every extra hero");
    }
}
