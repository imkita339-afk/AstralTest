using System;
using UnityEngine;

namespace Astral
{
    // Planted feet for a many-legged walker (Karax and his minions): each foot stays where it landed until its
    // rest spot under the moving body has drifted too far, then it steps there in an arc, never at the same time
    // as the legs on either side of it (legs are numbered around the body), so the body always stands on a wave
    // of feet. Presentation only.
    public sealed class CrabGait
    {
        readonly Vector3[] planted,from,to;
        readonly float[] t;
        bool ready;
        public readonly Vector3[] Feet;
        public readonly int Count;
        public float Lift=.7f,Duration=.28f,Threshold=1f,Lead=.22f;
        public int MaxStepping=4;
        // A foot came down this frame (index, where).
        public Action<int,Vector3> Landed;

        public CrabGait(int count)
        {
            Count=count;planted=new Vector3[count];from=new Vector3[count];to=new Vector3[count];Feet=new Vector3[count];
            t=new float[count];for(int i=0;i<count;i++) t[i]=-1;
        }

        public bool Stepping(int i) => t[i]>=0;
        public float StepPhase(int i) => t[i]<0 ? 0 : Mathf.Clamp01(t[i]);

        static Vector3 Ground(Vector3 p) => SectorWorld.Instance ? SectorWorld.Instance.SurfacePoint(p) : new Vector3(p.x,0,p.z);
        static float Ease(float x) => x*x*(3-2*x);

        // rest(i): the world point under the body where foot i belongs right now.
        public void Tick(Func<int,Vector3> rest,Vector3 velocity,float dt,float teleport=6)
        {
            velocity.y=0;
            int stepping=0;
            for(int i=0;i<Count;i++) if(t[i]>=0) stepping++;
            for(int i=0;i<Count;i++)
            {
                Vector3 desired=Ground(rest(i)+velocity*Lead);
                if(!ready || (planted[i]-desired).sqrMagnitude>teleport*teleport) { planted[i]=desired;t[i]=-1; }
                if(t[i]>=0)
                {
                    t[i]+=dt/Mathf.Max(.02f,Duration);
                    float k=Mathf.Clamp01(t[i]);
                    // Keep aiming the landing at where the spot is going.
                    to[i]=Vector3.Lerp(to[i],Ground(desired+velocity*Duration*(1-k)*.5f),Mathf.Clamp01(dt*6));
                    Feet[i]=Vector3.Lerp(from[i],to[i],Ease(k))+Vector3.up*Mathf.Sin(k*Mathf.PI)*Lift;
                    if(t[i]>=1) { planted[i]=to[i];t[i]=-1;stepping--;Landed?.Invoke(i,planted[i]); }
                    continue;
                }
                int prev=(i+Count-1)%Count,next=(i+1)%Count;
                bool free=t[prev]<0 && t[next]<0 && stepping<MaxStepping;
                float drift=(planted[i]-desired).magnitude;
                if(free && drift>Threshold)
                {
                    from[i]=planted[i];to[i]=Ground(desired+velocity*Duration*.5f);
                    t[i]=0;stepping++;
                }
                Feet[i]=planted[i];
            }
            ready=true;
        }

        public void Reset() { ready=false; }
    }
}
