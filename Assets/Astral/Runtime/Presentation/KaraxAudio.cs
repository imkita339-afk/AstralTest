using System;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    // Karax's sounds, synthesised once (no audio assets): the planets' bell notes (C major, do to the high do),
    // the chord a lit planet answers with, the error of a wrong activator, particle pickups, the activator forming,
    // the claw's slam and the planet's pulse.
    internal static class KaraxAudio
    {
        const int Rate=44100;
        static AudioClip[] notes,chords;
        static AudioClip error,slam,pulse,activator,scatter,roar,comet,whoosh,hum,rise;
        static readonly AudioClip[] pickups=new AudioClip[6];

        public static AudioClip Note(int planet) { notes??=new AudioClip[8];return notes[planet]??=Bell("Karax note "+planet,KaraxRules.NoteHz[planet],2.6f,1); }
        public static AudioClip Chord(int planet)
        {
            chords??=new AudioClip[8];
            if(chords[planet]) return chords[planet];
            float f=KaraxRules.NoteHz[planet];
            var a=BellData(f,3.2f,1);var b=BellData(f*1.5f,3.2f,.55f);var c=BellData(f*2,3.2f,.4f);
            for(int i=0;i<a.Length;i++) a[i]=(a[i]+b[i]+c[i])*.55f;
            return chords[planet]=Make("Karax chord "+planet,a);
        }
        public static AudioClip Error => error ? error : error=Make("Karax error",Synth(.7f,(t,i)=>
        {
            float env=Mathf.Exp(-t*5)*(1-Mathf.Exp(-t*60));
            float v=Mathf.Sin(2*Mathf.PI*92.5f*t)*.6f+Mathf.Sin(2*Mathf.PI*98f*t)*.6f+Saw(185*t)*.25f;
            return v*env*.6f;
        }));
        public static AudioClip Slam => slam ? slam : slam=Make("Karax slam",Synth(1.4f,(t,i)=>
        {
            float env=Mathf.Exp(-t*3.2f);
            float f=70*Mathf.Exp(-t*2)+28;
            return (Mathf.Sin(2*Mathf.PI*f*t)*.9f+Noise(i)*.35f*Mathf.Exp(-t*14))*env;
        }));
        public static AudioClip Pulse => pulse ? pulse : pulse=Make("Karax pulse",Synth(1.8f,(t,i)=>
        {
            float env=Mathf.Exp(-t*2.2f)*(1-Mathf.Exp(-t*30));
            float sweep=Mathf.Sin(2*Mathf.PI*(220*t+180*t*t));
            return (sweep*.5f+Mathf.Sin(2*Mathf.PI*523.25f*t)*.35f+Mathf.Sin(2*Mathf.PI*784*t)*.2f)*env*.7f;
        }));
        public static AudioClip Activator => activator ? activator : activator=Make("Karax activator",Synth(1.6f,(t,i)=>
        {
            float v=0;float[] arp={523.25f,659.25f,783.99f,1046.5f};
            for(int k=0;k<4;k++)
            {
                float s=t-k*.07f;if(s<0) continue;
                v+=Mathf.Sin(2*Mathf.PI*arp[k]*s)*Mathf.Exp(-s*3.5f)*.3f+Mathf.Sin(2*Mathf.PI*arp[k]*2.76f*s)*Mathf.Exp(-s*9)*.08f;
            }
            return v;
        }));
        public static AudioClip Scatter => scatter ? scatter : scatter=Make("Karax scatter",Synth(.9f,(t,i)=>
        {
            float env=Mathf.Exp(-t*4.5f);
            return (Noise(i)*.35f+Mathf.Sin(2*Mathf.PI*(900-700*t)*t)*.25f)*env;
        }));
        public static AudioClip Roar => roar ? roar : roar=Make("Karax roar",Synth(2.4f,(t,i)=>
        {
            float env=Mathf.Min(1,t*3)*Mathf.Exp(-t*1.1f);
            float f=48+6*Mathf.Sin(t*7);
            return (Saw(f*t)*.4f+Mathf.Sin(2*Mathf.PI*f*.5f*t)*.6f+Noise(i)*.18f)*env*.8f;
        }));
        // A comet's whistle down, a rush of air, the pull of a black hole, the light of an eclipse gathering.
        public static AudioClip Comet => comet ? comet : comet=Make("Karax comet",Synth(1.1f,(t,i)=>
        {
            float env=Mathf.Min(1,t*2)*Mathf.Clamp01((1.1f-t)*8);float f=1500*Mathf.Exp(-t*1.25f);
            return (Mathf.Sin(2*Mathf.PI*f*t)*.22f+Noise(i)*.1f*t)*env;
        }));
        public static AudioClip Whoosh => whoosh ? whoosh : whoosh=Make("Karax whoosh",Smooth(Synth(1.2f,(t,i)=>Noise(i)*Mathf.Sin(Mathf.Clamp01(t/1.2f)*Mathf.PI)*Mathf.Exp(-t*1.5f)*2.2f),.12f));
        public static AudioClip Hum => hum ? hum : hum=Make("Karax hum",Synth(2.9f,(t,i)=>
        {
            float k=t/2.9f,env=Mathf.Min(1,t*2)*Mathf.Clamp01((2.9f-t)*10);float f=44+26*k*k;
            return (Mathf.Sin(2*Mathf.PI*f*t)*.6f+Mathf.Sin(2*Mathf.PI*f*1.5f*t+Mathf.Sin(t*11)*1.5f)*.3f+Noise(i)*.05f*k)*env*(.35f+.5f*k);
        }));
        public static AudioClip Rise => rise ? rise : rise=Make("Karax rise",Synth(3.6f,(t,i)=>
        {
            float k=t/3.6f,env=k*k*Mathf.Clamp01((3.6f-t)*12),v=0;
            for(int n=0;n<4;n++) v+=Mathf.Sin(2*Mathf.PI*(261.63f*(1+n*.5f))*t*(1+.06f*k)+n)*(.3f-.05f*n)*(.7f+.3f*Mathf.Sin(t*(6+n*2)*(1+k)));
            return v*env*.75f;
        }));
        static float[] Smooth(float[] data,float k) { float v=0;for(int i=0;i<data.Length;i++) { v+=(data[i]-v)*k;data[i]=v; } return data; }
        public static AudioClip Pickup(int count)
        {
            count=Mathf.Clamp(count,1,5);
            if(pickups[count]) return pickups[count];
            float f=KaraxRules.NoteHz[Mathf.Min(7,count+2)]*2;
            return pickups[count]=Make("Karax pickup "+count,Synth(.5f,(t,i)=>Mathf.Sin(2*Mathf.PI*f*t)*Mathf.Exp(-t*9)*.35f+Mathf.Sin(2*Mathf.PI*f*3*t)*Mathf.Exp(-t*20)*.1f));
        }

        static float Saw(float x) => 2*(x-Mathf.Floor(x+.5f));
        static float Noise(int i) { uint x=(uint)i*2654435761u;x^=x>>13;x*=1274126177u;x^=x>>16;return (x&0xffff)/32768f-1; }
        static float[] Synth(float seconds,Func<float,int,float> f)
        {
            var data=new float[(int)(seconds*Rate)];
            for(int i=0;i<data.Length;i++) data[i]=f(i/(float)Rate,i);
            return data;
        }
        static AudioClip Make(string name,float[] data) { var clip=AudioClip.Create(name,data.Length,1,Rate,false);clip.SetData(data,0);return clip; }
        static AudioClip Bell(string name,float f,float seconds,float gain) => Make(name,BellData(f,seconds,gain));
        // A struck glass bell: the fundamental, its inharmonic partials and a shimmer.
        static float[] BellData(float f,float seconds,float gain)
        {
            float[] ratio={1,2.01f,2.76f,4.07f,5.4f},amp={1,.42f,.32f,.15f,.08f},decay={1.1f,1.8f,3.2f,4.6f,6.5f};
            return Synth(seconds,(t,i)=>
            {
                float v=0;
                for(int k=0;k<5;k++) v+=Mathf.Sin(2*Mathf.PI*f*ratio[k]*t+k)*amp[k]*Mathf.Exp(-t*decay[k]);
                v+=Mathf.Sin(2*Mathf.PI*f*1.003f*t)*.25f*Mathf.Exp(-t*.9f);
                return v*.32f*gain*(1-Mathf.Exp(-t*400));
            });
        }
    }
}
