using UnityEngine;

namespace Astral
{
    // Samples the rendered missile at fixed distances. History stays in world space
    // through the turn at the apex, including when the owner or camera moves.
    internal sealed class EarthFlightWake
    {
        const float Spacing=.105f;
        readonly Vector3[] history=new Vector3[33];
        int newest,count;
        Vector3 previous;
        float remainder;

        public void Sample(Vector3 head)
        {
            Vector3 delta=head-previous;
            float distance=delta.magnitude;
            if(count==0 || distance>5)
            {
                history[0]=previous=head;newest=0;count=1;remainder=0;return;
            }
            if(distance<.0001f) return;
            Vector3 direction=delta/distance;
            for(float next=Spacing-remainder;next<=distance;next+=Spacing)
            {
                newest=(newest+1)%history.Length;history[newest]=previous+direction*next;
                count=Mathf.Min(count+1,history.Length);
            }
            remainder=Mathf.Repeat(remainder+distance,Spacing);
            previous=head;
        }
        Vector3 At(int index)
        {
            if(index<=0) return previous;
            return history[(newest-Mathf.Min(index-1,count-1)+history.Length)%history.Length];
        }
        public void Draw(VfxMatter.VfxStrip strip,Camera camera,Color color,float width,float offset,bool reduced)
        {
            int length=Mathf.Min(reduced ? 9 : strip.Count,count+1);
            Vector3 side=camera ? camera.transform.right : Vector3.right;
            for(int i=0;i<strip.Count;i++)
            {
                int sample=Mathf.Min(i,length-1);
                Vector3 p=At(sample),tangent=At(sample-1)-At(Mathf.Min(sample+1,length-1));
                Vector3 perpendicular=Vector3.Cross(tangent,camera ? camera.transform.position-p : Vector3.up);
                if(perpendicular.sqrMagnitude>.00001f)
                {
                    perpendicular.Normalize();
                    side=Vector3.Dot(side,perpendicular)<0 ? -perpendicular : perpendicular;
                }
                float taper=1-sample/(float)Mathf.Max(1,length-1);
                strip.Point(i,p+side*(offset*taper),side*(width*taper),taper);
            }
            strip.Upload(color,1);
        }
    }
}
