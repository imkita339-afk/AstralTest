using System;
using System.Threading.Tasks;
using UnityEngine;

namespace Astral
{
    // Cibarius's theme, synthesised at runtime (no audio asset): a slow, melodic and uneasy loop in D minor for the
    // blighted lower floors. A beating drone on D, a seasick pad (its pitch never quite holds still) through
    // Dm - Bb - Eb - Gm - A7(b9) - Dm, a music-box bell singing a harmonic-minor line over it, a wheezing whistle
    // that sags a semitone, and the slow breathing of spores, all in a long reverb. It is rendered once on a worker
    // thread the first time the boss appears, then fades in while he lives and the local hero is near him.
    internal sealed class CibariusMusic : MonoBehaviour
    {
        const int Rate=32000;
        const float Bpm=62,Volume=.55f;
        static CibariusMusic instance;
        static AudioClip clip;
        static Task<float[]> rendering;
        AudioSource source;
        float level;

        internal static void Ensure()
        {
            if(instance) return;
            var go=new GameObject("Cibarius music"){hideFlags=HideFlags.HideInHierarchy};
            DontDestroyOnLoad(go);
            instance=go.AddComponent<CibariusMusic>();
        }

        void Awake()
        {
            source=gameObject.AddComponent<AudioSource>();
            source.playOnAwake=false;source.loop=true;source.spatialBlend=0;source.volume=0;source.priority=0;
        }

        void Update()
        {
            AstralEnemy boss=null;
            foreach(var enemy in AstralEnemy.Live)
                if(enemy && enemy.IsSpawned && enemy.IsCibarius && !enemy.DeathPresented && enemy.Health.Value>0) { boss=enemy;break; }
            var hero=AstralPlayer.Local;
            bool wanted=boss && hero && Vector3.Distance(hero.transform.position,boss.transform.position)<55;
            if(boss && rendering==null && !clip) rendering=Task.Run(Render);
            if(!clip && rendering!=null && rendering.IsCompleted)
            {
                if(rendering.Status==TaskStatus.RanToCompletion)
                {
                    var data=rendering.Result;
                    clip=AudioClip.Create("Cibarius theme",data.Length,1,Rate,false);clip.SetData(data,0);
                }
                else Debug.LogWarning("Cibarius theme failed to render: "+rendering.Exception?.GetBaseException().Message);
                rendering=null;
            }
            level=Mathf.MoveTowards(level,wanted && clip ? 1 : 0,Time.unscaledDeltaTime*(wanted ? .35f : .22f));
            if(clip && level>0 && !source.isPlaying) { source.clip=clip;source.time=0;source.Play(); }
            if(source.isPlaying && level<=0) source.Stop();
            source.volume=Volume*level*level;
        }

        // ------------------------------------------------------------------ synthesis
        static float Midi(int note) => 440f*Mathf.Pow(2,(note-69)/12f);

        static float[] Render()
        {
            double beat=60.0/Bpm;
            int bars=12;
            double length=bars*4*beat;
            int loop=(int)(length*Rate),tail=(int)(6.0*Rate);
            var mix=new float[loop+tail];
            var rng=new System.Random(1407);

            // Seasick pitch: two slow wobbles, in cents.
            double Wobble(double t) => 9*Math.Sin(2*Math.PI*.11*t)+4*Math.Sin(2*Math.PI*.37*t+1.3);

            // Drone: D2 against a slightly sharp D2 (slow beating), a sub D1 and a faint fifth that comes and goes.
            for(int i=0;i<loop;i++)
            {
                double t=i/(double)Rate;
                double swell=.75+.25*Math.Sin(2*Math.PI*t/(8*beat));
                double v=Math.Sin(2*Math.PI*73.42*t)+.55*Math.Sin(2*Math.PI*146.83*t+.4)+.8*Math.Sin(2*Math.PI*73.86*t+1.1)
                    +.6*Math.Sin(2*Math.PI*36.71*t)+.18*Math.Sin(2*Math.PI*110.0*t)*Math.Max(0,Math.Sin(2*Math.PI*t/(12*beat)));
                mix[i]+=(float)(v*.045*swell);
            }

            // Pad: two bars per chord, slow attack and long release, three detuned voices per note.
            int[][] chords={
                new[]{50,53,57,64},   // Dm(add9)
                new[]{46,50,53,57},   // Bbmaj7
                new[]{51,55,58,62},   // Ebmaj7: the Neapolitan, the sick turn
                new[]{43,46,50,53},   // Gm7
                new[]{45,49,55,58},   // A7(b9)
                new[]{50,53,57,60}};  // Dm7
            double chordLength=8*beat;
            for(int c=0;c<chords.Length;c++)
            {
                double start=c*chordLength,end=start+chordLength;
                int from=(int)(start*Rate),to=Math.Min(mix.Length,(int)((end+2.2)*Rate));
                foreach(int note in chords[c])
                {
                    double f0=Midi(note);
                    for(int d=-1;d<=1;d++)
                    {
                        double phase=rng.NextDouble()*6.28,detune=d*6;
                        for(int i=from;i<to;i++)
                        {
                            double t=i/(double)Rate,local=t-start;
                            double f=f0*Math.Pow(2,(Wobble(t)+detune)/1200);
                            phase+=2*Math.PI*f/Rate;
                            double attack=Math.Min(1,local/1.6),release=t>end ? Math.Max(0,1-(t-end)/2.2) : 1;
                            double env=attack*attack*release;
                            double v=Math.Sin(phase)+.28*Math.Sin(2*phase)+.1*Math.Sin(3*phase+.5);
                            mix[i]+=(float)(v*env*.012*(note<48 ? 1.2 : 1));
                        }
                    }
                }
            }

            // Melody: (beat, midi note, beats) in D harmonic minor, with the phrygian Eb over the Neapolitan.
            float[,] melody={
                {0,69,1.5f},{1.5f,65,.5f},{2,64,1},{3,62,2.5f},{6,61,1},{7,62,1},
                {8,65,1},{9,69,1},{10,70,1.5f},{11.5f,69,.5f},{12,65,3},
                {16,67,1},{17,75,2},{19,74,1},{20,70,1},{21,67,2.5f},
                {24,65,1.5f},{25.5f,67,.5f},{26,70,1},{27,69,1},{28,67,2},{30,62,1.5f},
                {32,73,1.5f},{33.5f,70,.5f},{34,69,1},{35,67,1},{36,65,1},{37,64,2.5f},
                {40,62,1},{41,65,1},{42,64,1},{43,61,1},{44,62,3.5f}};
            for(int n=0;n<melody.GetLength(0);n++)
            {
                double at=melody[n,0]*beat;double f=Midi((int)melody[n,1]);double hold=melody[n,2]*beat;
                int from=(int)(at*Rate),count=(int)((hold+3.5)*Rate);
                double carrier=0,modulator=0;
                for(int k=0;k<count && from+k<mix.Length;k++)
                {
                    double t=k/(double)Rate;
                    double bend=Math.Pow(2,Wobble(at+t)*.4/1200);
                    modulator+=2*Math.PI*f*3.5*bend/Rate;
                    double index=2.4*Math.Exp(-t*2.6);
                    carrier+=2*Math.PI*f*bend/Rate;
                    double env=Math.Min(1,t/.006)*Math.Exp(-t*1.15)*(t>hold ? Math.Exp(-(t-hold)*1.6) : 1);
                    double v=Math.Sin(carrier+index*Math.Sin(modulator))+.35*Math.Sin(carrier*.5);
                    mix[from+k]+=(float)(v*env*.085);
                }
            }

            // Wheeze: every four bars a thin whistle sags from D6 to C#6.
            for(int w=0;w<bars/4;w++)
            {
                double at=(w*16+2)*beat;int from=(int)(at*Rate),count=(int)(3.2*Rate);double phase=0;
                for(int k=0;k<count && from+k<mix.Length;k++)
                {
                    double t=k/(double)Rate,u=t/3.2;
                    double f=Midi(86)*Math.Pow(2,-u*u/12);
                    phase+=2*Math.PI*f/Rate;
                    double env=Math.Sin(Math.PI*u);env*=env;
                    mix[from+k]+=(float)(Math.Sin(phase)*env*.018*(1+.35*Math.Sin(2*Math.PI*5.5*t)));
                }
            }

            // Spores breathing: low, slow swells of filtered noise.
            double low=0,lower=0;
            for(int i=0;i<loop;i++)
            {
                double t=i/(double)Rate;
                double noise=rng.NextDouble()*2-1;
                low+=(noise-low)*.02;lower+=(low-lower)*.05;
                double breath=Math.Sin(Math.PI*((t/(4*beat))%1));
                mix[i]+=(float)(lower*breath*breath*.35);
            }

            Reverb(mix);
            // Wrap the tail into the start so the loop seam carries the reverb across.
            var result=new float[loop];
            for(int i=0;i<loop;i++) result[i]=mix[i]+(i<tail ? mix[loop+i] : 0);
            float peak=0;foreach(float v in result) peak=Math.Max(peak,Math.Abs(v));
            float gain=.85f/Math.Max(.001f,peak);
            for(int i=0;i<loop;i++) result[i]*=gain;
            return result;
        }

        // A Schroeder reverb: four damped combs in parallel, then two allpasses; long and dark.
        static void Reverb(float[] signal)
        {
            int[] combs={(int)(1557*.73f),(int)(1617*.73f),(int)(1491*.73f),(int)(1422*.73f)};
            int[] passes={(int)(556*.73f),(int)(441*.73f)};
            var wet=new float[signal.Length];
            foreach(int delay in combs)
            {
                var buffer=new float[delay*3];int at=0;float store=0;
                for(int i=0;i<signal.Length;i++)
                {
                    float output=buffer[at];
                    store=output*.62f+store*.38f;
                    buffer[at]=signal[i]+store*.86f;
                    at=(at+1)%buffer.Length;
                    wet[i]+=output*.25f;
                }
            }
            foreach(int delay in passes)
            {
                var buffer=new float[delay];int at=0;
                for(int i=0;i<wet.Length;i++)
                {
                    float stored=buffer[at],input=wet[i];
                    float output=-input+stored;
                    buffer[at]=input+stored*.5f;
                    at=(at+1)%buffer.Length;
                    wet[i]=output;
                }
            }
            for(int i=0;i<signal.Length;i++) signal[i]=signal[i]*.72f+wet[i]*.5f;
        }
    }
}
