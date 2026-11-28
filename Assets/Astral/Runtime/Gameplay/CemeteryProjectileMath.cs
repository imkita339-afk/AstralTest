using UnityEngine;

namespace Astral
{
    public static class CemeteryProjectileMath
    {
        public static float VisualDistance(float authorized,float length,double sampleAt,double serverNow,float speed)
            => Mathf.Clamp(authorized+Mathf.Clamp((float)(serverNow-sampleAt),0,.05f)*speed,0,Mathf.Max(0,length));
        // Relative-motion swept sphere. Also catches an overlapping start and a high-dt crossing.
        public static bool SweepSphere(Vector3 relativeStart,Vector3 relativeEnd,float radius,out float at)
        {
            at=0;float c=Vector3.Dot(relativeStart,relativeStart)-radius*radius;
            if(c<=0) return true;
            Vector3 delta=relativeEnd-relativeStart;float a=Vector3.Dot(delta,delta);
            if(a<.0000001f) return false;
            float b=Vector3.Dot(relativeStart,delta),discriminant=b*b-a*c;
            if(discriminant<0) return false;
            at=(-b-Mathf.Sqrt(discriminant))/a;return at>=0 && at<=1;
        }
    }
}
