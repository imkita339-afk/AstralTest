using UnityEngine;

namespace Astral
{
    // A damped world-space chain. Parent rotation never rotates the existing trail into a rigid attachment.
    public sealed class WorldSpaceMotionTrail
    {
        readonly Vector3[] points,velocities;
        Vector3 axis,lastHead;
        bool initialized;
        public int Count => points.Length;
        public Vector3 this[int index] => points[Mathf.Clamp(index,0,points.Length-1)];
        public WorldSpaceMotionTrail(int count=13) { points=new Vector3[Mathf.Max(3,count)];velocities=new Vector3[points.Length]; }
        public void Reset(Vector3 head,Vector3 backward,float spacing)
        {
            axis=backward.sqrMagnitude>.01f ? backward.normalized : Vector3.back;
            for(int i=0;i<points.Length;i++) { points[i]=head+axis*spacing*i;velocities[i]=Vector3.zero; }
            lastHead=head;initialized=true;
        }
        public void Tick(Vector3 head,Vector3 forward,Vector3 movement,float spacing,float softness,float dt)
        {
            if(!initialized || Vector3.Distance(head,lastHead)>6) Reset(head,-forward,spacing);
            if(dt<=0) { Reset(head,-forward,spacing);return; }
            dt=Mathf.Min(.05f,dt);
            Vector3 backward=movement.sqrMagnitude>.3f ? -movement.normalized : -forward.normalized;
            axis=Vector3.Slerp(axis,backward,1-Mathf.Exp(-4*dt));
            points[0]=head;
            for(int i=1;i<points.Length;i++)
            {
                Vector3 target=points[i-1]+axis*spacing;
                points[i]=Vector3.SmoothDamp(points[i],target,ref velocities[i],softness+i*.012f,40,dt);
                Vector3 offset=points[i]-points[i-1];float distance=offset.magnitude;
                if(distance>spacing*1.65f) points[i]=points[i-1]+offset/distance*spacing*1.65f;
            }
            lastHead=head;
        }
    }
}
