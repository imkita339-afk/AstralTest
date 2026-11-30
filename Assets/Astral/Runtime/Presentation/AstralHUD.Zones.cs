using Astral.Core;
using UnityEngine;

namespace Astral
{
    // Mixed endless floors: a quiet title when the local hero crosses into another biome zone.
    public sealed partial class AstralHUD
    {
        BiomeId shownZone;
        int zoneFloorRevision=-1;
        float zoneBannerAt=-10;
        GUIStyle zoneTitle,zoneCaption;
        void DrawZoneBanner()
        {
            var world=SectorWorld.Instance;var run=RunDirector.Instance;
            if(!world || !run || !Player || !world.MixedBiomes) return;
            var here=world.BiomeAt(Player.transform.position);
            if(zoneFloorRevision!=run.Floor.Value.Revision) { zoneFloorRevision=run.Floor.Value.Revision;shownZone=here;zoneBannerAt=-10;return; }
            if(here!=shownZone)
            {
                // Hysteresis: announce only once the hero is clearly inside the new zone.
                int zone=0;int index=0;
                foreach(var id in world.FloorBiomes) { if(id==here) zone=index;index++; }
                if(world.ZoneShare(Player.transform.position,zone)>.8f) { shownZone=here;zoneBannerAt=Time.unscaledTime; }
            }
            float age=Time.unscaledTime-zoneBannerAt;
            if(age<0 || age>3.2f || boardOpen || InventoryDepth>0) return;
            float alpha=Mathf.Clamp01(age/.45f)*Mathf.Clamp01((3.2f-age)/.9f);
            if(zoneTitle==null)
            {
                zoneTitle=new GUIStyle(heading){alignment=TextAnchor.MiddleCenter,fontSize=34};
                zoneCaption=new GUIStyle(small){alignment=TextAnchor.MiddleCenter};
            }
            var biome=Session.Catalog.Biome(shownZone);
            var old=GUI.color;
            float rise=(1-Mathf.Clamp01(age/.45f))*10;
            GUI.color=new Color(0,0,0,.45f*alpha);
            GUI.Label(new Rect(width*.5f-300+2,118+rise+2,600,48),biome.DisplayName,zoneTitle);
            Color accent=Color.Lerp(biome.Accent,Color.white,.55f);accent.a=alpha;
            GUI.color=accent;
            GUI.Label(new Rect(width*.5f-300,118+rise,600,48),biome.DisplayName,zoneTitle);
            GUI.color=new Color(1,1,1,alpha*.85f);
            GUI.Label(new Rect(width*.5f-300,162+rise,600,26),"другая зона этажа",zoneCaption);
            Color line=biome.Accent;line.a=.55f*alpha;
            float half=Mathf.Lerp(40,150,Mathf.Clamp01(age/.8f));
            GUI.color=old;Fill(new Rect(width*.5f-half,194+rise,half*2,2),line);
            GUI.color=old;
        }
    }
}
