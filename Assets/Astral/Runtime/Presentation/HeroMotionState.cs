using UnityEngine;

namespace Astral
{
    public sealed class HeroMotionState
    {
        readonly System.Random random;
        float nextBlink,blinkAt=-100,idleTime,idleAt=-100,nextIdle=3,previousSpeed,stopAt=-100;
        int idleKind;
        bool doubleBlink;
        public float Blink { get; private set; }=1;
        public float Balance { get; private set; }
        public float Hands { get; private set; }
        public float Gaze { get; private set; }
        public int IdleKind => idleKind;
        public HeroMotionState(int seed) { random=new System.Random(seed);nextBlink=2+(float)random.NextDouble()*3; }
        float Range(float a,float b) => Mathf.Lerp(a,b,(float)random.NextDouble());
        public void Tick(float time,float dt,float speed,bool busy)
        {
            if(time>=nextBlink) { blinkAt=time;doubleBlink=random.NextDouble()<.18;nextBlink=time+Range(3,7); }
            float bt=time-blinkAt;
            float Close(float t) => t>=0 && t<.18f ? Mathf.Sin(t/.18f*Mathf.PI) : 0;
            Blink=1-Mathf.Clamp01(Mathf.Max(Close(bt),doubleBlink ? Close(bt-.25f) : 0));
            if(previousSpeed>.3f && speed<=.3f) stopAt=time;
            previousSpeed=speed;
            bool moving=busy || speed>.3f;
            if(moving) { if(idleTime>0) nextIdle=Range(2.5f,5);idleTime=0;idleAt=-100; }
            else idleTime+=dt;
            if(!moving && idleTime>=nextIdle && time-idleAt>3)
            { idleKind=random.Next(3);idleAt=time;nextIdle=idleTime+Range(5,9); }
            float t=time-idleAt;
            float envelope=t>=0 && t<2.8f ? Mathf.Sin(t/2.8f*Mathf.PI) : 0;
            Hands=idleKind==0 ? envelope : 0;
            Gaze=idleKind==1 ? Mathf.Sin(t*2)*envelope : 0;
            Balance=idleKind==2 ? Mathf.Sin(t*3)*envelope : 0;
            float stop=time-stopAt;
            if(stop>=0 && stop<.8f && !moving) Balance+=Mathf.Sin(stop/.8f*Mathf.PI*2)*(1-stop/.8f);
            if(moving) { Hands=0;Gaze=0;Balance=0; }
        }
    }
}
