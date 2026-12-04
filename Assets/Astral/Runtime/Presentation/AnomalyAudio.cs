using System;
using System.Threading.Tasks;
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

    // The anomalies' theme, synthesised on a worker thread: the hum of the chute's pipes turned into a pulse. Twelve bars
    // of D minor at 84 beats: a detuned pipe drone, a heart of two low strokes, metal struck off the beat, a thin
    // three-note figure (one for each of them) that keeps falling out of step. It fades in near them, leans back when
    // the Watcher's eyes go out, and ends with them.
    internal sealed class AnomalyMusic : MonoBehaviour
    {
        const int Rate=32000;
        const float Bpm=84,Volume=.46f;
        static AnomalyMusic instance;
        static AudioClip clip;
        static Task<float[]> rendering;
        AudioSource source;
        float level,hush;

        internal static void Ensure()
        {
            if(instance) return;
            var go=new GameObject("Anomaly music"){hideFlags=HideFlags.HideInHierarchy};
            DontDestroyOnLoad(go);instance=go.AddComponent<AnomalyMusic>();
        }
        void Awake()
        {
            source=gameObject.AddComponent<AudioSource>();
            source.playOnAwake=false;source.loop=true;source.spatialBlend=0;source.volume=0;source.priority=0;
        }
        void Update()
        {
            var boss=AstralEnemy.AnomalyLead;var hero=AstralPlayer.Local;
            bool wanted=boss && hero && Vector3.Distance(hero.transform.position,boss.transform.position)<60;
            if(boss && rendering==null && !clip) rendering=Task.Run(Render);
            if(!clip && rendering!=null && rendering.IsCompleted)
            {
                if(rendering.Status==TaskStatus.RanToCompletion)
                { var data=rendering.Result;clip=AudioClip.Create("Anomaly theme",data.Length,1,Rate,false);clip.SetData(data,0); }
                else Debug.LogWarning("Anomaly theme failed to render: "+rendering.Exception?.GetBaseException().Message);
                rendering=null;
            }
            var mode=boss ? boss.Anomaly.Value.Mode : AnomalyMode.Skirmish;
            level=Mathf.MoveTowards(level,wanted && clip && mode!=AnomalyMode.Finale ? 1 : 0,Time.unscaledDeltaTime*(wanted ? .35f : .4f));
            hush=Mathf.MoveTowards(hush,mode==AnomalyMode.Charge ? 1 : mode==AnomalyMode.Intro ? .5f : 0,Time.unscaledDeltaTime*3);
            if(clip && level>0 && !source.isPlaying) { source.clip=clip;source.time=0;source.Play(); }
            if(source.isPlaying && level<=0) source.Stop();
            source.volume=Volume*level*level*(1-.55f*hush);
        }

        static double Midi(double note) => 440*Math.Pow(2,(note-69)/12);
        static void Add(float[] mix,double at,double seconds,Func<double,double> f)
        {
            int from=(int)(at*Rate),to=Math.Min(mix.Length,from+(int)(seconds*Rate));
            for(int i=Math.Max(0,from);i<to;i++) mix[i]+=(float)f((i-from)/(double)Rate);
        }

        static float[] Render()
        {
            double beat=60.0/Bpm;const int bars=12;double length=bars*4*beat;
            int loop=(int)(length*Rate),tail=(int)(4*Rate);
            var mix=new float[loop+tail];var rng=new System.Random(7151);

            // The pipes: D1 with beating twins, wind through them, the fifth leaning in every third bar.
            double lp=0,lp2=0;
            for(int i=0;i<loop;i++)
            {
                double t=i/(double)Rate,bar=t/(4*beat);
                double breathe=.65+.35*Math.Sin(2*Math.PI*bar/4);
                // Whole cycles over the loop keep the drone seamless.
                double f=Math.Round(36.71*length)/length,g=Math.Round(37.0*length)/length;
                double v=Math.Sin(2*Math.PI*f*t)+.8*Math.Sin(2*Math.PI*g*t+.5)+.45*Math.Sin(4*Math.PI*f*t)+.2*Math.Sin(6*Math.PI*g*t)+.28*Math.Sin(2*Math.PI*Math.Round(55.0*length)/length*t)*Math.Max(0,Math.Sin(2*Math.PI*bar/3));
                double n=rng.NextDouble()*2-1;lp+=(n-lp)*.06;lp2+=(lp-lp2)*.012;
                mix[i]+=(float)(v*.055*breathe+lp2*1.1*Math.Max(0,Math.Sin(2*Math.PI*bar/6)));
            }
            // The heart: two strokes a bar, the second one late.
            for(int b=0;b<bars;b++)
                foreach(double at in new[]{0,.72,2.5})
                {
                    double gain=at==0 ? .34 : at<1 ? .2 : .26;
                    Add(mix,(b*4+at)*beat,.7,t=>Math.Sin(2*Math.PI*(58*Math.Exp(-t*9)+33)*t)*Math.Exp(-t*6.5)*gain);
                }
            // Struck metal off the beat.
            double[] plates={1.5,3.25,3.5};
            for(int b=0;b<bars;b++)
                foreach(double p in plates)
                {
                    if(rng.NextDouble()<.3) continue;
                    double f=p<2 ? 196 : 261.6*(rng.NextDouble()<.5 ? 1 : .94),gain=.045+.03*rng.NextDouble();
                    Add(mix,(b*4+p)*beat,1.3,t=>(Math.Sin(2*Math.PI*f*t)+.7*Math.Sin(2*Math.PI*f*1.47*t)+.5*Math.Sin(2*Math.PI*f*2.09*t)+.3*Math.Sin(2*Math.PI*f*3.31*t))*Math.Exp(-t*5.5)*gain*(1-Math.Exp(-t*900)));
                }
            // Low strings: two bars a chord, Dm - Bb - Gm - A, slow bows.
            int[][] chords={new[]{38,50,53,57},new[]{34,50,53,58},new[]{31,50,55,58},new[]{33,49,52,57},new[]{38,50,53,57},new[]{33,49,52,55}};
            for(int c=0;c<chords.Length;c++)
            {
                double span=8*beat;
                foreach(int note in chords[c])
                    for(int d=-1;d<=1;d+=2)
                    {
                        double f=Midi(note+d*.06),o=rng.NextDouble()*6;
                        Add(mix,c*span,span+1.6,t=>
                        {
                            double env=Math.Min(1,t/1.5)*(t>span ? Math.Max(0,1-(t-span)/1.6) : 1);
                            double x=2*Math.PI*f*t+o+.15*Math.Sin(t*5.2);
                            return (Math.Sin(x)+.4*Math.Sin(2*x)+.22*Math.Sin(3*x)+.1*Math.Sin(4*x))*env*.0135;
                        });
                    }
            }
            // Three thin notes, one for each of them: a group of three over a bar of four never lands the same way.
            int[] figure={74,77,73};
            for(int k=0;k*1.5<bars*4;k++)
            {
                int note=figure[k%3]+(k%12>8 ? 12 : 0);double f=Midi(note);
                for(int echo=0;echo<3;echo++)
                {
                    double gain=.04*Math.Pow(.5,echo);
                    Add(mix,(k*1.5+echo*.75)*beat,1.5,t=>(Math.Sin(2*Math.PI*f*t+.6*Math.Sin(2*Math.PI*f*2.01*t)*Math.Exp(-t*6))*Math.Exp(-t*3))*gain*(1-Math.Exp(-t*250)));
                }
            }
            // A long room, folded back into the start so the loop has no seam.
            var wet=new float[mix.Length];
            foreach(int delay in new[]{1693,1523,1327,1867,1109})
            {
                var buffer=new float[delay*2];int at=0;
                for(int i=0;i<mix.Length;i++) { float y=buffer[at];buffer[at]=mix[i]+y*.79f;at=(at+1)%buffer.Length;wet[i]+=y*.15f; }
            }
            var result=new float[loop];float peak=0;
            for(int i=0;i<loop;i++) { result[i]=mix[i]+wet[i]+(i<tail ? mix[loop+i]+wet[loop+i] : 0);peak=Math.Max(peak,Math.Abs(result[i])); }
            for(int i=0;i<loop;i++) result[i]=(float)Math.Tanh(result[i]/Math.Max(1e-3f,peak)*.95f);
            return result;
        }
    }
}
