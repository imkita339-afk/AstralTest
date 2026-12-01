using UnityEngine;

namespace Astral
{
    internal sealed class PlanetOwnerMatter
    {
        readonly VfxMatter.VfxStrip venusEdge,venusShade;
        readonly VfxMatter.VfxStrip[] gravity,wings;
        readonly VfxMatter.VfxPart[][] dust;
        readonly VfxPath path=new VfxPath(25);
        public PlanetOwnerMatter(Transform root)
        {
            venusEdge=VfxMatter.Strip(root,"Venus / pressure rim",65,2);venusShade=VfxMatter.Strip(root,"Venus / pressure recess",65,0);
            gravity=new VfxMatter.VfxStrip[6];dust=new VfxMatter.VfxPart[6][];
            for(int i=0;i<gravity.Length;i++) { gravity[i]=VfxMatter.Strip(root,"Venus / accretion fold "+i,25,0);dust[i]=VfxMatter.ShapeParts("mineral-chip",root,"Venus / inward dust "+i); }
            wings=new VfxMatter.VfxStrip[2];for(int i=0;i<2;i++) wings[i]=VfxMatter.Strip(root,"Mercury / silver slipstream "+i,25,1);
        }
        public void Reset(Vector3 point) { path.Reset(point+Vector3.up*.35f); }
        public void Draw(Vector3 center,Vector3 forward,Vector3 travel,bool venus,bool mercury,float age,float opacity)
        {
            bool reduced=PlanetVfxStyle.Reduced;
            Color gold=PlanetVfxStyle.Color(PlanetVfxIdentity.Venus);gold.a=opacity;
            Color silver=PlanetVfxStyle.Color(PlanetVfxIdentity.Mercury);silver.a=opacity;
            if(venus)
            {
                VfxMotion.Area(venusShade,center,AstralPlayer.VenusRadius,.24f,new Color(.13f,.075f,.055f,opacity),.7f);
                VfxMotion.Area(venusEdge,center,AstralPlayer.VenusRadius,.07f,gold,.6f,.09f);
            }
            else { venusShade.Visible(false);venusEdge.Visible(false); }
            for(int i=0;i<gravity.Length;i++)
            {
                if(!venus || (reduced && i%2!=0)) { gravity[i].Visible(false);foreach(var p in dust[i]) p.Visible(false);continue; }
                float phase=reduced ? .35f : Mathf.Repeat(age*.48f+i/6f,1),a=i*2.399963f;
                for(int j=0;j<gravity[i].Count;j++)
                {
                    float s=j/(float)(gravity[i].Count-1),r=Mathf.Lerp(AstralPlayer.VenusRadius-.15f,.45f,s);
                    Vector3 radial=VfxMotion.Radial(a+s*.85f+(reduced ? 0 : age*.10f));
                    Vector3 p=PlanetVfxStyle.Surface(center+radial*r,.12f+Mathf.Sin(s*Mathf.PI)*.32f);
                    float taper=Mathf.Sin(s*Mathf.PI);
                    gravity[i].Point(j,p,Vector3.up*(.15f*taper)+radial*.05f,taper);
                }
                gravity[i].Upload(gold,.7f,i*2.7f);
                Vector3 dustPoint=PlanetVfxStyle.Surface(center+VfxMotion.Radial(a+phase*.85f)*Mathf.Lerp(AstralPlayer.VenusRadius-.2f,.45f,phase),.1f+Mathf.Sin(phase*Mathf.PI)*.35f);
                foreach(var p in dust[i])
                {
                    p.Pose(dustPoint,Quaternion.Euler(i*39,age*(reduced ? 0 : 30)+i*70,i*13),Vector3.one*.24f);
                    p.Set(new Color(.34f,.23f,.15f,opacity),.8f,.10f);
                }
            }
            Vector3 head=center+Vector3.up*.35f;path.Tick(head,.065f);
            Vector3 backward=travel.sqrMagnitude>.10f ? -travel.normalized : -forward;
            backward.y=0;if(backward.sqrMagnitude<.01f) backward=Vector3.back;backward.Normalize();
            Vector3 side=Vector3.Cross(Vector3.up,backward);
            for(int i=0;i<wings.Length;i++)
            {
                if(!mercury) { wings[i].Visible(false);continue; }
                float sign=i==0 ? 1 : -1;
                if(travel.sqrMagnitude>.10f && !reduced) path.Draw(wings[i],side,silver,.13f,.85f,sign*.46f);
                else
                {
                    for(int j=0;j<wings[i].Count;j++)
                    {
                        float t=j/(float)(wings[i].Count-1),shape=Mathf.Sin(t*Mathf.PI);
                        Vector3 p=head+side*sign*(.35f+.14f*shape)+backward*t*.55f;
                        wings[i].Point(j,p,side*.07f*shape,shape);
                    }
                    wings[i].Upload(silver,.9f,i);
                }
            }
        }
    }
}
