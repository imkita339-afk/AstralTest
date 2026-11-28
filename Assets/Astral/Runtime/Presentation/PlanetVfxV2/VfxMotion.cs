using UnityEngine;

namespace Astral
{
    internal static class VfxMotion
    {
        public static Vector3 Radial(float radians) => new Vector3(Mathf.Cos(radians),0,Mathf.Sin(radians));
        public static float EaseOut(float t) { t=Mathf.Clamp01(t);return 1-(1-t)*(1-t)*(1-t); }
        public static Quaternion FaceCamera(Vector3 center)
            => Camera.main ? Quaternion.LookRotation(Camera.main.transform.position-center,Vector3.up) : Quaternion.identity;
        public static void Area(VfxMatter.VfxStrip strip,Vector3 center,float radius,float width,Color tint,float alpha,float lift=.06f)
        {
            float mid=Mathf.Max(0,radius-width*.5f);
            for(int i=0;i<strip.Count;i++)
            {
                Vector3 radial=Radial(i/(float)(strip.Count-1)*Mathf.PI*2);
                strip.Point(i,PlanetVfxStyle.Surface(center+radial*mid,lift),radial*(width*.5f));
            }
            strip.Upload(tint,alpha);
        }
        public static void Arc(VfxMatter.VfxStrip strip,Vector3 center,float radius,float angle,float sweep,float width,float lift,Color tint,float alpha,float seed=0)
        {
            for(int j=0;j<strip.Count;j++)
            {
                float s=j/(float)(strip.Count-1),a=angle+s*sweep;
                Vector3 radial=Radial(a);float envelope=Mathf.Pow(Mathf.Max(0,Mathf.Sin(s*Mathf.PI)),.7f);
                Vector3 p=PlanetVfxStyle.Surface(center+radial*radius,lift);
                strip.Point(j,p,radial*(width*.5f*envelope),envelope);
            }
            strip.Upload(tint,alpha,seed);
        }
    }
    // A spatial chain follows the actual path; turning the owner never rotates old samples.
    internal sealed class VfxPath
    {
        readonly Vector3[] points;
        bool initialized;
        public int Count => points.Length;
        public Vector3 this[int index] => points[index];
        public VfxPath(int count=25) { points=new Vector3[count]; }
        public void Reset(Vector3 head) { for(int i=0;i<points.Length;i++) points[i]=head;initialized=true; }
        public void Tick(Vector3 head,float spacing)
        {
            if(!initialized || (head-points[0]).sqrMagnitude>25) Reset(head);
            points[0]=head;
            for(int i=1;i<points.Length;i++)
            {
                Vector3 delta=points[i]-points[i-1];
                if(delta.sqrMagnitude>spacing*spacing) points[i]=points[i-1]+delta.normalized*spacing;
            }
        }
        public void Draw(VfxMatter.VfxStrip strip,Vector3 side,Color tint,float width,float alpha,float offset=0)
        {
            for(int i=0;i<points.Length;i++)
            {
                float t=i/(float)(points.Length-1),envelope=Mathf.Pow(1-t,.85f);
                strip.Point(i,points[i]+side*offset*envelope,side*width*envelope,envelope);
            }
            strip.Upload(tint,alpha);
        }
    }
}
