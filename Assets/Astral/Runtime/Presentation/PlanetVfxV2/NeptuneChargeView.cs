using UnityEngine;

namespace Astral
{
    internal sealed class NeptuneChargeView
    {
        readonly Transform owner;
        readonly VfxMatter.VfxStrip[] crests;
        byte previous;
        float changed;

        public NeptuneChargeView(Transform owner)
        {
            this.owner=owner;
            crests=new[] { VfxMatter.Water(owner,"Neptune / first tide",21), VfxMatter.Water(owner,"Neptune / second tide",21) };
        }
        public void Draw(byte stage,float opacity)
        {
            if(stage==0 && previous==0) return;
            if(previous!=stage) changed=Time.time;
            previous=stage;
            bool reduced=PlanetVfxStyle.Reduced;
            float rise=reduced ? 1 : VfxMotion.EaseOut((Time.time-changed)/.15f);
            Color tint=PlanetVfxStyle.Color(PlanetVfxIdentity.Neptune);tint.a=opacity;
            // Read both flanks even when the caster turns end-on to this observer.
            var camera=Camera.main;
            Vector3 side=camera ? camera.transform.right : owner.right;side.y=0;side.Normalize();
            Vector3 forward=Vector3.Cross(side,Vector3.up);
            for(int i=0;i<crests.Length;i++)
            {
                var crest=crests[i];
                if(i>=stage) { crest.Visible(false);continue; }
                float sign=i==0 ? -1 : 1;
                float opened=i==stage-1 ? Mathf.Lerp(.55f,1,rise) : 1;
                for(int j=0;j<crest.Count;j++)
                {
                    float s=j/(float)(crest.Count-1),belly=Mathf.Sin(Mathf.PI*s);
                    float ripple=reduced ? 0 : .035f*Mathf.Sin(Time.time*2.6f+i+s*5);
                    Vector3 foot=owner.position+side*(sign*(.70f+.65f*s))
                        +forward*(-.32f+.25f*s)+Vector3.up*(.27f+.44f*s*s);
                    Vector3 lip=foot+side*(sign*.17f*belly)+forward*(.15f*belly)
                        +Vector3.up*((.74f+ripple)*opened*belly+.05f*s);
                    crest.Point(j,(foot+lip)*.5f,(lip-foot)*.5f);
                }
                crest.Upload(tint,.96f,i*2.3f);
            }
        }
    }
}
