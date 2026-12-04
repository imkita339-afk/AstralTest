using System;
using System.Threading.Tasks;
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

    // Karax's theme, synthesised on a worker thread: A minor (the relative of the planets' C major, so the melody
    // always fits), slow and vast. A deep drone and a sub pulse, a pad through Am9 - Fmaj7 - Cadd9 - G6sus,
    // a crystalline arpeggio that drifts across the stereo field of a mono mix, distant "orbital" swells, all in a
    // long reverb. It fades in near the boss, ducks while the planets sing, and fades out when he falls.
    internal sealed class KaraxMusic : MonoBehaviour
    {
        const int Rate=32000;
        const float Bpm=70,Volume=.5f;
        static KaraxMusic instance;
        static AudioClip clip;
        static Task<float[]> rendering;
        AudioSource source;
        float level;
        internal static float Duck;

        internal static void Ensure()
        {
            if(instance) return;
            var go=new GameObject("Karax music"){hideFlags=HideFlags.HideInHierarchy};
            DontDestroyOnLoad(go);
            instance=go.AddComponent<KaraxMusic>();
        }

        void Awake()
        {
            source=gameObject.AddComponent<AudioSource>();
            source.playOnAwake=false;source.loop=true;source.spatialBlend=0;source.volume=0;source.priority=0;
        }

        void Update()
        {
            var boss=AstralEnemy.KaraxBoss;
            var hero=AstralPlayer.Local;
            bool wanted=boss && hero && Vector3.Distance(hero.transform.position,boss.transform.position)<60;
            if(boss && rendering==null && !clip) rendering=Task.Run(Render);
            if(!clip && rendering!=null && rendering.IsCompleted)
            {
                if(rendering.Status==TaskStatus.RanToCompletion)
                {
                    var data=rendering.Result;
                    clip=AudioClip.Create("Karax theme",data.Length,1,Rate,false);clip.SetData(data,0);
                }
                else Debug.LogWarning("Karax theme failed to render: "+rendering.Exception?.GetBaseException().Message);
                rendering=null;
            }
            level=Mathf.MoveTowards(level,wanted && clip ? 1 : 0,Time.unscaledDeltaTime*(wanted ? .3f : .25f));
            Duck=Mathf.MoveTowards(Duck,0,Time.unscaledDeltaTime*.8f);
            if(clip && level>0 && !source.isPlaying) { source.clip=clip;source.time=0;source.Play(); }
            if(source.isPlaying && level<=0) source.Stop();
            source.volume=Volume*level*level*(1-.45f*Mathf.Clamp01(Duck));
        }

        static float Midi(int note) => 440f*Mathf.Pow(2,(note-69)/12f);

        static float[] Render()
        {
            double beat=60.0/Bpm;
            int bars=16;
            double length=bars*4*beat;
            int loop=(int)(length*Rate),tail=(int)(5.0*Rate);
            var mix=new float[loop+tail];
            var rng=new System.Random(2718);

            // Drone: A1 with a slowly beating twin, the fifth swelling in and out, and a sub that breathes.
            for(int i=0;i<loop;i++)
            {
                double t=i/(double)Rate;
                double swell=.7+.3*Math.Sin(2*Math.PI*t/(16*beat));
                double fifth=Math.Max(0,Math.Sin(2*Math.PI*t/(8*beat)));
                double v=Math.Sin(2*Math.PI*55.0*t)+.7*Math.Sin(2*Math.PI*55.25*t+.7)+.35*Math.Sin(2*Math.PI*110*t+.2)
                    +.25*Math.Sin(2*Math.PI*82.41*t)*fifth+.5*Math.Sin(2*Math.PI*27.5*t)*(.6+.4*Math.Sin(2*Math.PI*t/(2*beat)));
                mix[i]+=(float)(v*.05*swell);
            }

            // Pad: four bars per chord, slow attack, long release, three detuned saw-ish voices per note.
            int[][] chords={
                new[]{45,52,59,60,64},   // Am9
                new[]{41,48,52,57,64},   // Fmaj7
                new[]{48,55,62,64,67},   // Cadd9
                new[]{43,50,52,57,62}};  // G6sus
            double chordLength=length/chords.Length;
            for(int c=0;c<chords.Length;c++)
            {
                double start=c*chordLength,end=start+chordLength;
                int from=(int)(start*Rate),to=Math.Min(mix.Length,(int)((end+3)*Rate));
                foreach(int note in chords[c])
                {
                    double f0=Midi(note);
                    for(int d=-1;d<=1;d++)
                    {
                        double phase=rng.NextDouble()*6.28,detune=d*7;
                        for(int i=from;i<to;i++)
                        {
                            double t=i/(double)Rate,local=t-start;
                            double f=f0*Math.Pow(2,(detune+3*Math.Sin(t*.3+d))/1200);
                            phase+=2*Math.PI*f/Rate;
                            double attack=Math.Min(1,local/2.6),release=t>end ? Math.Max(0,1-(t-end)/3) : 1;
                            double env=attack*attack*release;
                            double v=Math.Sin(phase)+.22*Math.Sin(2*phase+.3)+.09*Math.Sin(3*phase+.8)+.04*Math.Sin(5*phase);
                            mix[i]+=(float)(v*env*.0095*(note<48 ? 1.3 : 1));
                        }
                    }
                }
            }

            // Arpeggio: glassy pings over the chord tones, eighth notes, rising and falling, with echoes.
            int[][] arps={new[]{69,72,76,79,81,79,76,72},new[]{65,69,72,76,77,76,72,69},new[]{67,72,74,76,79,76,74,72},new[]{67,71,74,76,79,76,74,71}};
            double eighth=beat/2;
            int steps=(int)(length/eighth);
            for(int k=0;k<steps;k++)
            {
                int chord=Math.Min(3,(int)(k*eighth/(length/4)));
                if(rng.NextDouble()<.18) continue;
                int note=arps[chord][k%8]+(k%32>=24 ? 12 : 0);
                double f=Midi(note),t0=k*eighth;
                for(int echo=0;echo<3;echo++)
                {
                    double at=t0+echo*beat*.75,gain=.05*Math.Pow(.45,echo);
                    int from=(int)(at*Rate),to=Math.Min(mix.Length,from+(int)(1.6*Rate));
                    for(int i=from;i<to;i++)
                    {
                        double t=(i-from)/(double)Rate;
                        double v=Math.Sin(2*Math.PI*f*t)*Math.Exp(-t*3.2)+.3*Math.Sin(2*Math.PI*f*2.76*t)*Math.Exp(-t*8);
                        mix[i]+=(float)(v*gain*(1-Math.Exp(-t*300)));
                    }
                }
            }

            // Orbital swells: a filtered noise wind that rises and falls every eight bars.
            double lp=0;
            for(int i=0;i<loop;i++)
            {
                double t=i/(double)Rate;
                double n=rng.NextDouble()*2-1;
                double cutoff=.004+.02*Math.Pow(Math.Max(0,Math.Sin(Math.PI*((t/(8*4*beat))%1))),2);
                lp+=(n-lp)*cutoff;
                mix[i]+=(float)(lp*.9*Math.Pow(Math.Max(0,Math.Sin(Math.PI*((t/(8*4*beat))%1))),3));
            }

            // Reverb: a few feedback combs, then fold the tail into the loop's start so it loops seamlessly.
            var wet=new float[mix.Length];
            int[] delays={1557,1617,1491,1422,1277,1356};
            foreach(int delay in delays)
            {
                var buffer=new float[delay*3];int idx=0;float feedback=.82f;
                for(int i=0;i<mix.Length;i++)
                {
                    float y=buffer[idx];
                    buffer[idx]=mix[i]+y*feedback;
                    idx=(idx+1)%buffer.Length;
                    wet[i]+=y*.16f;
                }
            }
            for(int i=0;i<mix.Length;i++) mix[i]+=wet[i];
            var result=new float[loop];
            for(int i=0;i<loop;i++) result[i]=mix[i]+(i<tail ? mix[loop+i] : 0);
            float peak=0;foreach(float v in result) peak=Math.Max(peak,Math.Abs(v));
            float scale=peak>0 ? .85f/peak : 1;
            for(int i=0;i<loop;i++) result[i]=(float)Math.Tanh(result[i]*scale*1.1);
            return result;
        }
    }
}
