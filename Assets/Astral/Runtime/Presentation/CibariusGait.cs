using System;
using UnityEngine;

namespace Astral
{
    // Cibarius's three feet. A planted foot never moves: the body travels over it, and one foot at a time lets go and
    // steps to where it should stand next. An attack may hold a foot; once released it steps back by itself.
    internal sealed class CibariusGait
    {
        public readonly Vector3[] Foot=new Vector3[3];
        public readonly bool[] Planted={true,true,true};
        readonly Vector3[] from=new Vector3[3],to=new Vector3[3];
        readonly float[] step={-1,-1,-1};
        readonly bool[] held=new bool[3];
        public Action<Vector3,float> Footfall;
        // How high the stepping foot is (0..1) and which one it is.
        public float Lifted { get; private set; }
        public int Leg { get; private set; }=-1;

        public void Place(Func<int,Vector3> rest) { for(int i=0;i<3;i++) { Foot[i]=CibariusArenaVisual.OnFloor(rest(i));step[i]=-1;Planted[i]=true; } }
        public void Begin() { for(int i=0;i<3;i++) held[i]=false; }
        public void Hold(int i,Vector3 at,bool planted) { held[i]=true;Foot[i]=at;Planted[i]=planted;step[i]=-1; }
        public bool Held(int i) => held[i];

        public void Tick(Func<int,Vector3> rest,Vector3 travel,float dt,bool quick)
        {
            float speed=travel.magnitude,stepTime=Mathf.Clamp(1.9f/Mathf.Max(speed,.1f),.27f,.62f)*(quick ? .9f : 1);
            int moving=0;float latest=1;Lifted=0;Leg=-1;
            for(int i=0;i<3;i++)
            {
                if(held[i]) continue;
                if(step[i]<0 && !Planted[i]) Lift(i,rest(i)+travel*stepTime*.5f);
                if(step[i]<0) continue;
                step[i]+=dt/stepTime;
                Vector3 want=CibariusArenaVisual.OnFloor(rest(i)+travel*stepTime*.75f);
                // Still high, it can change its mind about where to land.
                if(step[i]<.6f) to[i]=Vector3.Lerp(to[i],want,1-Mathf.Exp(-dt*9));
                float u=Mathf.Clamp01(step[i]),go=u*u*(3-2*u),high=Mathf.Sin(Mathf.Pow(u,.8f)*Mathf.PI);
                Foot[i]=Vector3.Lerp(from[i],to[i],go)+Vector3.up*high*(.75f+.12f*speed);
                if(u>=1) { Foot[i]=to[i];Planted[i]=true;step[i]=-1;Footfall?.Invoke(to[i],speed); }
                else { moving++;latest=Mathf.Min(latest,u);if(high>Lifted) { Lifted=high;Leg=i; } }
            }
            // The next foot: the one furthest from where it should be. Two are in the air only at a run.
            if(moving>1 || moving==1 && latest<(speed>3.5f ? .45f : 1)) return;
            float worst=speed>.4f ? .55f : .22f;int best=-1;
            for(int i=0;i<3;i++)
            {
                if(held[i] || step[i]>=0) continue;
                Vector3 d=rest(i)+travel*stepTime*.75f-Foot[i];d.y=0;
                if(d.magnitude>worst) { worst=d.magnitude;best=i; }
            }
            if(best>=0) Lift(best,rest(best)+travel*stepTime*.75f);
        }
        void Lift(int i,Vector3 goal) { from[i]=Foot[i];to[i]=CibariusArenaVisual.OnFloor(goal);step[i]=0;Planted[i]=false; }
        // Where his weight rests.
        public Vector3 Balance(Vector3 otherwise)
        {
            Vector3 sum=Vector3.zero;int n=0;
            for(int i=0;i<3;i++) if(Planted[i]) { sum+=Foot[i];n++; }
            return n>0 ? sum/n : otherwise;
        }
    }

    // A value that chases its target like a mass on a spring: below 1, `damp` overshoots and settles.
    internal struct CibariusSpring
    {
        public Vector3 X,V;
        public Vector3 To(Vector3 target,float frequency,float damp,float dt)
        {
            float w=frequency*Mathf.PI*2;int steps=Mathf.Clamp(Mathf.CeilToInt(dt/.008f),1,14);float h=Mathf.Min(dt,.1f)/steps;
            for(int i=0;i<steps;i++) { V+=((target-X)*(w*w)-V*(2*damp*w))*h;X+=V*h; }
            return X;
        }
    }
}
