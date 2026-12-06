using UnityEngine;

namespace Astral
{
    // One world-space chain per equipped whip. The seal pins the first node, the tip is free.
    internal sealed class ImprintCord
    {
        const int Count=18, Last=Count-1;
        const float RestLength=1.38f, Skin=.023f;
        readonly Vector3[] points=new Vector3[Count], speeds=new Vector3[Count], before=new Vector3[Count];
        readonly Vector3[] previousGuide=new Vector3[Count], guide=new Vector3[Count], probes=new Vector3[Count];
        readonly float[] floor=new float[Count];
        Vector3 lastAnchor;
        float length;
        bool initialized;

        internal void Reset() => initialized=false;

        static float Ground(Vector3 p)
        {
            if(Physics.Raycast(p+Vector3.up*.45f,Vector3.down,out var hit,4,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                return hit.point.y+Skin;
            var world=SectorWorld.Instance;
            return world && world.Layout!=null ? world.HeightAt(p)+Skin : float.NegativeInfinity;
        }

        void Place(Vector3 anchor,Vector3 outward)
        {
            float hanging=Mathf.Clamp(anchor.y-Ground(anchor),0,RestLength);
            for(int i=0;i<Count;i++)
            {
                float s=RestLength*i/Last;
                points[i]=anchor+Vector3.down*Mathf.Min(s,hanging)+outward*(Mathf.Max(0,s-hanging)+.08f*s);
                speeds[i]=Vector3.zero;
                probes[i]=points[i]; floor[i]=Ground(points[i]);
                points[i].y=Mathf.Max(points[i].y,floor[i]);
                previousGuide[i]=points[i];
            }
            length=RestLength; lastAnchor=anchor; initialized=true;
        }

        internal void Tick(Vector3 anchor,Vector3 outward,float frameTime,Vector3[] sweep,float drive)
        {
            if(!initialized || (lastAnchor-anchor).sqrMagnitude>6.25f) Place(anchor,outward);
            float duration=Mathf.Min(frameTime,.10f);
            if(duration<=0) return;
            int steps=Mathf.CeilToInt(duration*90);
            float dt=duration/steps;
            float drivenLength=0;
            for(int i=0;i<Count;i++)
            {
                if(drive>0)
                {
                    float sample=i*(sweep.Length-1f)/Last;
                    int j=Mathf.Min((int)sample,sweep.Length-2);
                    guide[i]=Vector3.Lerp(sweep[j],sweep[j+1],sample-j);
                    if(i>0) drivenLength+=Vector3.Distance(guide[i-1],guide[i]);
                }
                // Cache short downward probes, including ledges above the biome height field.
                if((points[i]-probes[i]).sqrMagnitude>.0144f)
                { probes[i]=points[i]; floor[i]=Ground(points[i]); }
            }
            bool locked=drive>=.9999f;
            float retention=Mathf.Exp(-2.2f*dt), floorRetention=Mathf.Exp(-13*dt);
            float follow=locked ? 1 : 1-Mathf.Pow(1-drive,dt*55);
            for(int step=1;step<=steps;step++)
            {
                float blend=step/(float)steps;
                Vector3 pin=Vector3.Lerp(lastAnchor,anchor,blend);
                points[0]=pin;
                length=locked ? drivenLength : Mathf.MoveTowards(length,Mathf.Lerp(RestLength,drivenLength,drive),9f*dt);
                for(int i=1;i<Count;i++)
                {
                    before[i]=points[i];
                    if(!locked) points[i]+=speeds[i]*dt*retention+Vector3.down*(19f*dt*dt);
                }
                if(!locked)
                {
                    float segment=length/Last;
                    for(int iteration=0;iteration<10;iteration++)
                    {
                        bool forward=(iteration&1)==0;
                        // A soft minimum bend radius prevents a pile of pinched zigzags on landing.
                        for(int i=1;i<Last;i++)
                        {
                            Vector3 chord=points[i+1]-points[i-1];
                            float d=chord.magnitude;
                            if(d>=segment*1.84f || d<.00001f) continue;
                            var spread=chord*((segment*1.84f-d)*.38f/d);
                            if(i>1) points[i-1]-=spread;
                            points[i+1]+=i==1 ? spread*2 : spread;
                        }
                        for(int k=1;k<Count;k++)
                        {
                            int i=forward ? k : Count-k;
                            var delta=points[i]-points[i-1];
                            float d=delta.magnitude;
                            if(d<.00001f) continue;
                            var shift=delta*((d-segment)/d);
                            if(i==1) points[i]-=shift;
                            else { points[i-1]+=.5f*shift; points[i]-=.5f*shift; }
                        }
                        for(int i=1;i<Count;i++) points[i].y=Mathf.Max(points[i].y,floor[i]);
                    }
                }
                for(int i=1;i<Count;i++)
                {
                    if(drive>0) points[i]=Vector3.Lerp(points[i],Vector3.Lerp(previousGuide[i],guide[i],blend),follow);
                    speeds[i]=Vector3.ClampMagnitude((points[i]-before[i])/dt,locked ? 11 : 14);
                    if(!locked && points[i].y<=floor[i]+.003f) speeds[i]*=floorRetention;
                }
            }
            lastAnchor=anchor;
            System.Array.Copy(drive>0 ? guide : points,previousGuide,Count);
        }

        internal Vector3 Sample(float u)
        {
            float index=Mathf.Clamp01(u)*Last;
            int i=Mathf.Min((int)index,Last-1);
            float t=index-i;
            Vector3 a=points[Mathf.Max(0,i-1)], b=points[i], c=points[i+1], d=points[Mathf.Min(Last,i+2)];
            Vector3 p=.5f*(2*b+(-a+c)*t+(2*a-5*b+4*c-d)*t*t+(-a+3*b-3*c+d)*t*t*t);
            p.y=Mathf.Max(p.y,Mathf.Min(b.y,c.y));
            return p;
        }
    }
}
