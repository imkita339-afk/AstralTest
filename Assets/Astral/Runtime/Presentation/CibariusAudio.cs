using System;
using UnityEngine;

namespace Astral
{
    // Synthesised sounds of Cibarius's fight (no audio assets): his bell, footfalls, wood and spores.
    internal static class CibariusAudio
    {
        const int Rate=44100;
        static AudioClip bell,thud,roots,burst,swing,snap,breath,rain,crash;

        // Inharmonic bell partials: ratio, gain, decay per second.
        static readonly float[,] partials={{.5f,.55f,.7f},{1,1,1.1f},{1.19f,.55f,1.6f},{1.5f,.42f,2.1f},{2,.5f,1.8f},{2.52f,.3f,2.9f},{2.66f,.26f,3.3f},{3.01f,.22f,4.2f},{4.1f,.13f,5.6f},{5.43f,.08f,7}};
        static float Toll(float t,float f0,float damp)
        {
            float v=0;
            for(int p=0;p<partials.GetLength(0);p++) v+=partials[p,1]*Mathf.Exp(-partials[p,2]*damp*t)*Mathf.Sin(2*Mathf.PI*f0*partials[p,0]*t+p*.7f)*(1+.04f*Mathf.Sin(2*Mathf.PI*(1.3f+p*.4f)*t));
            return v;
        }
        public static AudioClip Bell => bell ? bell : bell=Make("Cibarius bell",3.4f,(t,n)=>Toll(t,174,1)+n*.9f*Mathf.Exp(-t*90));
        public static AudioClip Thud => thud ? thud : thud=Make("Cibarius thud",1.3f,(t,n)=>Mathf.Sin(2*Mathf.PI*(38*t+60/9f*(1-Mathf.Exp(-t*9))))*Mathf.Exp(-t*3.2f)+Low(n,.04f)*2.2f*Mathf.Exp(-t*7));
        // Wood tearing: dry cracks over a groan.
        public static AudioClip Roots => roots ? roots : roots=Make("Cibarius roots",1.2f,(t,n)=>
        {
            float crack=Mathf.Pow(Mathf.Abs(Mathf.Sin(t*41+3*Mathf.Sin(t*17))),30);
            return n*crack*1.1f*Mathf.Exp(-t*2.6f)+Mathf.Sin(2*Mathf.PI*(58*t+4*Mathf.Sin(t*23)))*.55f*Mathf.Exp(-t*3)+Low(n,.1f)*Mathf.Exp(-t*5);
        });
        // A puffball bursting.
        public static AudioClip Burst => burst ? burst : burst=Make("Cibarius burst",.9f,(t,n)=>
            Mathf.Sin(2*Mathf.PI*(95*t+18*(1-Mathf.Exp(-t*22))))*.9f*Mathf.Exp(-t*13)+Low(n,.22f)*1.5f*Mathf.Exp(-t*5.5f)*Mathf.Min(1,t*90));
        // The bell going round on its cord.
        public static AudioClip Swing => swing ? swing : swing=Make("Cibarius swing",1.5f,(t,n)=>
        {
            float near=Mathf.Exp(-Mathf.Pow((t-.62f)*2.7f,2));
            return Low(n,.06f+.2f*near)*2.3f*near+Toll(t,131,2)*.12f*near+Mathf.Sin(2*Mathf.PI*(70+25*near)*t)*.25f*near;
        });
        public static AudioClip Snap => snap ? snap : snap=Make("Cibarius snap",.8f,(t,n)=>
            n*.9f*Mathf.Exp(-t*55)+Mathf.Sin(2*Mathf.PI*(330*t+60*(1-Mathf.Exp(-t*16))))*.5f*Mathf.Exp(-t*9)+Mathf.Sin(2*Mathf.PI*147*t)*.3f*Mathf.Exp(-t*6));
        // He draws breath through the gills.
        public static AudioClip Breath => breath ? breath : breath=Make("Cibarius breath",1.3f,(t,n)=>
        {
            float up=Mathf.Clamp01(t/.95f);
            return Low(n,.03f+.16f*up)*1.8f*up*up*Mathf.Clamp01((1.15f-t)*6)*(.75f+.25f*Mathf.Sin(t*47))+Mathf.Sin(2*Mathf.PI*(44+26*up)*t)*.35f*up*Mathf.Clamp01((1.2f-t)*5);
        });
        public static AudioClip Rain => rain ? rain : rain=Make("Cibarius rain",1.9f,(t,n)=>
            n*Mathf.Pow(Mathf.Abs(Mathf.Sin(t*311+9*Mathf.Sin(t*57))),9)*.8f*Mathf.Sin(Mathf.PI*Mathf.Clamp01(t/1.7f))+Low(n,.35f)*.5f*Mathf.Sin(Mathf.PI*Mathf.Clamp01(t/1.7f)));
        // The bell breaking.
        public static AudioClip Crash => crash ? crash : crash=Make("Cibarius crash",3,(t,n)=>
            Toll(t,97,1.2f)*.8f+Toll(t,139,2.4f)*.5f+n*.8f*Mathf.Exp(-t*12)+n*Mathf.Pow(Mathf.Abs(Mathf.Sin(t*63+4*Mathf.Sin(t*29))),18)*.5f*Mathf.Exp(-t*2));

        static float low;
        static float Low(float noise,float open) => low=Mathf.Lerp(low,noise,open);
        static AudioClip Make(string name,float length,Func<float,float,float> wave)
        {
            int n=(int)(Rate*length);var data=new float[n];var random=new System.Random(17);float peak=.001f;low=0;
            for(int i=0;i<n;i++)
            {
                float t=i/(float)Rate,v=wave(t,(float)(random.NextDouble()*2-1))*Mathf.Clamp01(t*400)*Mathf.Clamp01((length-t)*12);
                data[i]=v;peak=Mathf.Max(peak,Mathf.Abs(v));
            }
            for(int i=0;i<n;i++) data[i]*=.82f/peak;
            var clip=AudioClip.Create(name,n,1,Rate,false);clip.SetData(data,0);return clip;
        }
        // Built before the fight, so the first strike does not stall the frame.
        public static void Warm() { foreach(var c in new[]{Bell,Thud,Roots,Burst,Swing,Snap,Breath,Rain,Crash}) if(!c) return; }

        public static void At(AudioClip clip,Vector3 at,float gain,float pitch=1)
        {
            if(!clip) return;
            var go=new GameObject("Cibarius sound");go.transform.position=at;
            var a=go.AddComponent<AudioSource>();a.spatialBlend=.68f;a.minDistance=10;a.maxDistance=72;a.rolloffMode=AudioRolloffMode.Linear;a.dopplerLevel=0;
            a.pitch=pitch;a.PlayOneShot(clip,gain*.85f);UnityEngine.Object.Destroy(go,clip.length/Mathf.Max(.2f,pitch)+.2f);
        }
        public static void Shake(float strength,float time,Vector3 from,float range)
        {
            var local=AstralPlayer.Local;var view=Camera.main ? Camera.main.GetComponent<OrbitCamera>() : null;
            if(!local || !view || view.Target!=local.transform) return;
            float far=Vector3.Distance(local.transform.position,from);
            if(far<range) view.Shake(strength*(1-.6f*far/range),time,local.transform.position-from);
        }
    }
}
