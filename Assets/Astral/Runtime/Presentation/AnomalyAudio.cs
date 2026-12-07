using System;
using UnityEngine;

namespace Astral
{
    // The anomalies' sounds, synthesised once (no audio assets): a seam torn in metal, the eyes going out, the Maw's
    // howl, the Watcher's stroke, the guard breaking, the thread between them, a heavy step.
    internal static class AnomalyAudio
    {
        const int Rate=44100;
        static AudioClip slam,rip,eyes,howl,stroke,crack,thread,step,cut,toll,star,bond,sweep;

        public static AudioClip Slam => slam ? slam : slam=Make("Anomaly slam",1.3f,(t,i)=>
            (Mathf.Sin(2*Mathf.PI*(62*Mathf.Exp(-t*2.5f)+26)*t)*.9f+Noise(i)*.4f*Mathf.Exp(-t*18)+Clang(t,143)*.35f)*Mathf.Exp(-t*3.4f));
        public static AudioClip Rip => rip ? rip : rip=Make("Anomaly rip",.95f,(t,i)=>
        {
            float grain=Mathf.Abs(Mathf.Sin(t*(190-90*t)*3.1f));
            return (Noise(i)*grain*.55f+Clang(t,311)*.3f+Mathf.Sin(2*Mathf.PI*(1900-1300*t)*t)*.08f)*Mathf.Min(1,t*60)*Mathf.Exp(-t*4);
        });
        // A rising breath that stops dead, and a low note under the silence.
        public static AudioClip Eyes => eyes ? eyes : eyes=Make("Anomaly eyes",1.5f,(t,i)=>
        {
            float breath=t<.42f ? t/.42f : 0;
            return Noise(i)*.3f*breath*breath*(.6f+.4f*Mathf.Sin(t*70))+(t>=.42f ? Mathf.Sin(2*Mathf.PI*41*(t-.42f))*.85f*Mathf.Exp(-(t-.42f)*3)+Mathf.Sin(2*Mathf.PI*87.3f*(t-.42f))*.25f*Mathf.Exp(-(t-.42f)*2) : 0);
        });
        public static AudioClip Howl => howl ? howl : howl=Make("Anomaly howl",1.7f,(t,i)=>
        {
            float f=88+46*Mathf.Sin(Mathf.Min(1,t*1.3f)*Mathf.PI)+7*Mathf.Sin(t*33);
            return (Saw(f*t)*.35f+Saw(f*1.503f*t)*.2f+Noise(i)*.28f*(.5f+.5f*Mathf.Sin(t*61)))*Mathf.Min(1,t*9)*Mathf.Exp(-t*1.9f);
        });
        public static AudioClip Stroke => stroke ? stroke : stroke=Make("Anomaly stroke",.8f,(t,i)=>
            (Mathf.Sin(2*Mathf.PI*(720*Mathf.Exp(-t*7)+50)*t)*.6f+Noise(i)*.3f*Mathf.Exp(-t*25))*Mathf.Exp(-t*5));
        public static AudioClip Break => crack ? crack : crack=Make("Anomaly break",2.6f,(t,i)=>
        {
            float v=0;float[] f={110,164.81f,220,329.63f,440};
            for(int k=0;k<5;k++) { float s=t-k*.05f;if(s>0) v+=Mathf.Sin(2*Mathf.PI*f[k]*s)*Mathf.Exp(-s*1.6f)*.2f; }
            return v+Noise(i)*.35f*Mathf.Exp(-t*9)+Clang(t,523)*.18f*Mathf.Exp(-t*2);
        });
        public static AudioClip Thread => thread ? thread : thread=Make("Anomaly thread",1.4f,(t,i)=>
            (Mathf.Sin(2*Mathf.PI*(196+30*t)*t+3*Mathf.Sin(2*Mathf.PI*6.5f*t))*.45f+Mathf.Sin(2*Mathf.PI*588*t)*.12f)*Mathf.Min(1,t*30)*Mathf.Exp(-t*2.4f));
        public static AudioClip Step => step ? step : step=Make("Anomaly step",.6f,(t,i)=>
            (Mathf.Sin(2*Mathf.PI*(54*Mathf.Exp(-t*4)+22)*t)*.9f+Noise(i)*.2f*Mathf.Exp(-t*40)+Clang(t,212)*.12f)*Mathf.Exp(-t*7));

        // A blade through the air: a short bright sweep and the ring after it.
        public static AudioClip Cut => cut ? cut : cut=Make("Anomaly cut",.55f,(t,i)=>
            Noise(i)*.75f*Mathf.Exp(-Mathf.Pow((t-.05f)*26,2))+Mathf.Sin(2*Mathf.PI*(2600-2300*Mathf.Min(1,t*5))*t)*.2f*Mathf.Exp(-t*16)+Clang(t,880)*.28f*Mathf.Exp(-t*5));

        // A great dark bell that swells before it sounds: the light is about to come.
        public static AudioClip Toll => toll ? toll : toll=Make("Anomaly toll",2.8f,(t,i)=>
        {
            float v=0;float[] f={73.4f,110,146.8f,174.6f,233.1f};
            for(int k=0;k<5;k++) v+=Mathf.Sin(2*Mathf.PI*f[k]*(1+.002f*Mathf.Sin(t*5+k))*t)*Mathf.Exp(-t*(.9f+k*.35f))*.24f;
            return v*(1+.5f*Mathf.Sin(t*31)*Mathf.Exp(-t*2))*Mathf.Min(1,t*14)+Noise(i)*.12f*Mathf.Exp(-t*12);
        });
        // A star coming down: a thin falling whistle and a sparkle.
        public static AudioClip Star => star ? star : star=Make("Anomaly star",1f,(t,i)=>
            t<.82f ? Mathf.Sin(2*Mathf.PI*(1750-780*t)*t)*.16f*Mathf.Min(1,t*6)*(.7f+.3f*Mathf.Sin(t*90)) : Noise(i)*.3f*Mathf.Exp(-(t-.82f)*30));
        // Two strings pulled against each other.
        public static AudioClip Bond => bond ? bond : bond=Make("Anomaly bond",1.8f,(t,i)=>
            (Saw((147+26*t*t)*t)*.16f+Saw((220.5f+14*t*t)*t)*.13f+Mathf.Sin(2*Mathf.PI*440*t)*.14f*Mathf.Exp(-t*5))*Mathf.Min(1,t*25)*Mathf.Exp(-t*1.1f)*(.75f+.25f*Mathf.Sin(t*44)));
        // The long hand dragged over the floor.
        public static AudioClip Sweep => sweep ? sweep : sweep=Make("Anomaly sweep",1.1f,(t,i)=>
            Noise(i)*.4f*Mathf.Abs(Mathf.Sin(t*(260-60*t)))*Mathf.Sin(Mathf.PI*Mathf.Min(1,t/1.05f))+Clang(t,196)*.2f);

        // Struck sheet metal.
        static float Clang(float t,float f) => (Mathf.Sin(2*Mathf.PI*f*t)+.7f*Mathf.Sin(2*Mathf.PI*f*1.47f*t)+.5f*Mathf.Sin(2*Mathf.PI*f*2.09f*t)+.4f*Mathf.Sin(2*Mathf.PI*f*2.56f*t))*.4f*Mathf.Exp(-t*5);
        static float Saw(float x) => 2*(x-Mathf.Floor(x+.5f));
        static float Noise(int i) { uint x=(uint)i*2654435761u;x^=x>>13;x*=1274126177u;x^=x>>16;return (x&0xffff)/32768f-1; }
        static AudioClip Make(string name,float seconds,Func<float,int,float> f)
        {
            var data=new float[(int)(seconds*Rate)];
            for(int i=0;i<data.Length;i++) data[i]=f(i/(float)Rate,i)*Mathf.Min(1,(data.Length-i)/900f);
            var clip=AudioClip.Create(name,data.Length,1,Rate,false);clip.SetData(data,0);return clip;
        }
    }
}
