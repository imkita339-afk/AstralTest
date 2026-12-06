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
        // One hero lights planet after planet.
        KaraxCarry Full(KaraxRune rune) => new KaraxCarry{Rune=rune,Count=5,Activator=true};
        KaraxSong Song(int voices,params (int Planet,KaraxRune Rune)[] steps)
        {
            var order=new int[8];var runes=new KaraxRune[8];
            for(int i=0;i<8;i++) runes[i]=KaraxRune.Comet;
            for(int i=0;i<steps.Length;i++) { order[i]=steps[i].Planet;runes[steps[i].Planet]=steps[i].Rune; }
            return new KaraxSong{Order=KaraxRules.PackOrder(order,steps.Length),Runes=KaraxRules.PackRunes(runes),Count=(byte)steps.Length,Voices=(byte)voices};
        }
        var held=carry;
        var song=Song(1,(2,KaraxRune.Comet),(5,KaraxRune.Ring),(3,KaraxRune.Abyss));
        check(song.Deposit(ref held,5,0,9)==KaraxDeposit.WrongPlanet && held.Activator,"A planet out of order rejects the activator and the hero keeps it");
        var ring=Full(KaraxRune.Ring);
        check(song.Deposit(ref ring,2,0,9)==KaraxDeposit.WrongRune && ring.Activator,"A wrong rune is rejected and the activator stays");
        check(song.Deposit(ref held,2,0,9)==KaraxDeposit.Lit && held.Empty && song.IsLit(2) && song.Next()==5,"The right planet and rune light it and use the activator up");
        song.Deposit(ref ring,5,0,9);var abyss=Full(KaraxRune.Abyss);
        check(song.Deposit(ref abyss,3,0,9)==KaraxDeposit.Completed,"The last planet completes the melody");
        // Drunk by Karax, a lit planet comes next again.
        song=Song(1,(2,KaraxRune.Comet),(5,KaraxRune.Ring),(3,KaraxRune.Abyss));song.Lit=2;
        check(song.Lose(2) && song.Lit==1 && song.Next()==2 && song.IsLit(5) && !song.Lose(3),"A devoured planet goes out and comes next; the others keep their light");

        // A group lights chords of two.
        var chord=Song(2,(2,KaraxRune.Comet),(5,KaraxRune.Ring),(3,KaraxRune.Abyss),(1,KaraxRune.Comet));
        check(chord.Awaits(2) && chord.Awaits(5) && !chord.Awaits(3) && chord.Beat(0)==chord.Beat(1) && chord.Beats==2,"The two planets of a chord are open together and sound together");
        var a1=Full(KaraxRune.Ring);
        check(chord.Deposit(ref a1,5,10,8)==KaraxDeposit.Half && chord.IsLit(5) && chord.Lit==0 && chord.Next()==2 && chord.Next(1)<0,"The first voice of a chord waits for the second");
        check(chord.Expire(17.9)<0 && chord.Expire(18.1)==5 && !chord.IsLit(5) && chord.Awaits(5),"Unanswered in time, it goes out and can be lit again");
        a1=Full(KaraxRune.Ring);var a2=Full(KaraxRune.Comet);chord.Deposit(ref a1,5,20,8);
        check(chord.Deposit(ref a2,2,21,8)==KaraxDeposit.Lit && chord.Lit==2 && chord.Next()==3,"Answered in time, both planets stay lit");
        a1=Full(KaraxRune.Comet);chord.Deposit(ref a1,1,30,8);chord.SetVoices(1);
        check(chord.Lit==3 && chord.IsLit(1) && chord.Next()==3 && chord.Span==1,"When one hero is left the half chord stays lit and the rest are single planets");
        a1=Full(KaraxRune.Abyss);
        check(chord.Deposit(ref a1,3,60,8)==KaraxDeposit.Completed,"A hero left alone can finish the group's melody");
        var odd=Song(2,(2,KaraxRune.Comet),(5,KaraxRune.Ring),(3,KaraxRune.Abyss));odd.Lit=2;a1=Full(KaraxRune.Abyss);
        check(odd.Span==1 && odd.Deposit(ref a1,3,0,8)==KaraxDeposit.Completed,"An odd last planet needs no second voice");
        int lost=KaraxRules.Scatter(ref carry);
        check(lost==5 && carry.Empty && KaraxRules.Pickup(ref carry,KaraxRune.Abyss),"Scattering an activator loses five particles and frees pickups");

        // Phases: quarters of health; alone 2/2/4/4 planets, in a group 2/4/6/8.
        check(Enumerable.Range(1,4).Select(p=>KaraxRules.PlanetsIn(p)).SequenceEqual(new[]{2,2,4,4}),"Alone the phases need 2, 2, 4 and 4 planets");
        check(Enumerable.Range(1,4).Select(p=>KaraxRules.PlanetsIn(p,3)).SequenceEqual(new[]{2,4,6,8}),"In a group the phases need 2, 4, 6 and 8 planets, always whole chords");
        check(KaraxRules.ParticlesIn(4)==20 && KaraxRules.ParticlesIn(4,2)==40,"Every planet takes five particles");
        check(Math.Abs(KaraxRules.Floor(1)-.75f)<1e-5 && Math.Abs(KaraxRules.Floor(4))<1e-5,"Each phase ends a quarter of his health lower");

        // Melodies introduce the comet and ring first, then the abyss.
        bool distinct=true,voices=true,deterministic=true,introRunes=true,allRunes=true,noTriples=true,packs=true;
        for(int seed=1;seed<400;seed++)
        for(int phase=1;phase<=4;phase++)
        for(int group=1;group<=2;group++)
        {
            var order=new int[8];var runes=new KaraxRune[8];
            KaraxRules.Melody(seed,phase,order,runes,group);
            int n=KaraxRules.PlanetsIn(phase,group);
            if(group>1) for(int i=1;i<n;i+=2) if(runes[order[i]]==runes[order[i-1]]) voices=false;
            var used=order.Take(n).ToArray();
            if(used.Distinct().Count()!=n || used.Any(p=>p<0 || p>7)) distinct=false;
            var order2=new int[8];var runes2=new KaraxRune[8];
            KaraxRules.Melody(seed,phase,order2,runes2,group);
            if(!order.Take(n).SequenceEqual(order2.Take(n)) || !runes.SequenceEqual(runes2)) deterministic=false;
            var sequence=used.Select(p=>runes[p]).ToArray();
            if(phase==1 && !(sequence.Contains(KaraxRune.Comet) && sequence.Contains(KaraxRune.Ring))) introRunes=false;
            if(phase>1 && (!sequence.Contains(KaraxRune.Abyss) || sequence.Distinct().Count()!=Math.Min(n,3))) allRunes=false;
            for(int i=2;i<n;i++) if(sequence[i]==sequence[i-1] && sequence[i]==sequence[i-2]) noTriples=false;
            if(runes.Any(r=>r==KaraxRune.None)) allRunes=false;
            uint packed=KaraxRules.PackOrder(order,n);ushort rp=KaraxRules.PackRunes(runes);
            for(int i=0;i<n;i++) if(KaraxRules.OrderAt(packed,i)!=order[i] || KaraxRules.StepOf(packed,n,order[i])!=i) packs=false;
            for(int p=0;p<8;p++) if(KaraxRules.RuneAt(rp,p)!=runes[p]) packs=false;
        }
        check(distinct && deterministic,"A melody uses distinct planets and is the same for the same seed");
        check(introRunes,"The first melody introduces the comet and the ring");
        check(allRunes && noTriples,"The second melody introduces the abyss; longer melodies use all three runes with no triples");
        check(voices,"The two planets of a group's chord always ask for different runes");
        check(packs,"The melody survives packing for the network");

        // Waves always bring the rune the next planet needs and grow with the party.
        bool needed=true,sized=true;
        for(int serial=0;serial<200;serial++)
        for(int phase=1;phase<=4;phase++)
        for(int players=1;players<=4;players++)
        {
            var need=(KaraxRune)(1+serial%3);
            var later=(KaraxRune)(1+(serial/3)%3);
            var wave=KaraxRules.Wave(phase,players,need,later,serial);
            int currentDrops=wave.Count(r=>r==need)*KaraxRules.PerMinion;
            int laterDrops=wave.Count(r=>r==later)*KaraxRules.PerMinion;
            if(wave[0]!=need || wave[1]!=later || wave.Any(r=>r==KaraxRune.None) ||
                currentDrops<KaraxRules.PerActivator || laterDrops<(need==later ? 2 : 1)*KaraxRules.PerActivator) needed=false;
            int expected=Math.Min(8,(phase==1 ? 4 : phase==4 ? 6 : 5)+players-1);
            if(wave.Length!=expected) sized=false;
        }
        check(needed,"A full wave carries enough particles for both upcoming planets, including repeated runes");
        check(sized,"Waves grow with the phase and with every extra hero");

        // Attacks: combinations never hold two attacks whose answers fight each other, rings come a jump apart.
        bool clear=true,rings=true,fresh=true;
        for(int phase=1;phase<=4;phase++)
            foreach(var combo in KaraxCombos.Of(phase))
            {
                for(int i=0;i<combo.Length;i++)
                for(int k=i+1;k<combo.Length;k++)
                {
                    if(combo[i].Act!=combo[k].Act && KaraxCombos.Clash(combo[i].Act,combo[k].Act) && !(combo[i].Act==KaraxAct.Eclipse || combo[k].Act==KaraxAct.Eclipse)) clear=false;
                    if(combo[i].Act==KaraxAct.Ring && combo[k].Act==KaraxAct.Ring && combo[k].At-combo[i].At<KaraxCombos.RingGap-1e-4) rings=false;
                }
                // The eclipse strikes before anything that chases a hero out of the shadow.
                int eclipse=Array.FindIndex(combo,b=>b.Act==KaraxAct.Eclipse);
                if(eclipse>=0) foreach(var b in combo) if(b.Act!=KaraxAct.Eclipse && b.At+KaraxCombos.Warn(b.Act,phase)<combo[eclipse].At+KaraxCombos.Warn(KaraxAct.Eclipse,phase)+.3) clear=false;
            }
        check(clear,"No combination asks for two answers that exclude each other");
        check(rings,"Rings of a series leave a whole jump between them");
        for(int phase=1;phase<=4;phase++) fresh&=KaraxCombos.Of(phase).Length>=4;
        var acts=Enumerable.Range(1,4).SelectMany(p=>KaraxCombos.Of(p)).SelectMany(c=>c).Select(b=>b.Act).Distinct().ToArray();
        check(fresh && acts.Length==7,"Four phases use seven kinds of attack, at least four combinations each");
        check(Enumerable.Range(1,3).All(p=>KaraxCombos.Rest(p+1,0,4)<KaraxCombos.Rest(p,0,4) && KaraxCombos.Warn(KaraxAct.Ring,p+1)<KaraxCombos.Warn(KaraxAct.Ring,p)) &&
            KaraxCombos.Rest(2,4,4)<KaraxCombos.Rest(2,0,4),"Pauses and warnings shrink with every phase, pauses with every lit planet");
        check(Enumerable.Range(1,4).All(p=>KaraxCombos.Warn(KaraxAct.Ring,p)>=.9f && KaraxCombos.Warn(KaraxAct.Comet,p)>=.75f && KaraxCombos.Swing(p,true)>=.8f),"Even the last phase shows every attack in time");
        // One hero or a group.
        check(KaraxCombos.Voices(1)==1 && KaraxCombos.Voices(2)==2 && KaraxCombos.Voices(4)==2 && !KaraxCombos.Shared(1) && KaraxCombos.Shared(2),"Chords and the golden planet are for two and more standing heroes");
        check(KaraxCombos.SharedHit(1)>KaraxCombos.SharedHit(2) && KaraxCombos.SharedHit(1)<90 && KaraxCombos.SharedHit(4)<20,"The golden planet's weight is split between those under it");
        check(KaraxCombos.ShadeShare(1)==0 && KaraxCombos.ShadeShare(2)>0 && Enumerable.Range(1,4).All(n=>KaraxCombos.Shades(n)>n),"There is always a shadow more than heroes");
        check(KaraxCombos.Flank(2,1)>KaraxCombos.Flank(1,99) && KaraxCombos.Flank(2,99)<1 && KaraxCombos.Devoured(1,5)==1 && KaraxCombos.Devoured(3,5)==2 && KaraxCombos.Devoured(3,1)==1,
            "A group tears both sides open together and guards two planets");
        check(KaraxCombos.Kept(5,1)==2 && KaraxCombos.Kept(6,2)==2 && KaraxCombos.Kept(8,2)==4,"Half of the melody stays lit after a window, whole chords in a group");
    }
}
