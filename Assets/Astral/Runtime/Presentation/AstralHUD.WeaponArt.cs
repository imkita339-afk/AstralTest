using UnityEngine;

namespace Astral
{
    // Weapon pictures in the development panel: a showcase of the weapon in hand and picture cards
    // for every branch choice. The pictures are live renders of the real models (WeaponPortraits).
    public sealed partial class AstralHUD
    {
        GUIStyle showcaseTitle,showcaseCaption,showcaseTier,optionTitle,optionCaption,optionTier;
        const float WeaponArtWidth=240;

        void EnsureWeaponArtStyles()
        {
            if(showcaseTitle!=null) return;
            showcaseTitle=new GUIStyle(body){fontSize=19,fontStyle=FontStyle.Bold,alignment=TextAnchor.MiddleLeft,wordWrap=false,clipping=TextClipping.Clip};
            showcaseCaption=new GUIStyle(small){fontSize=13,alignment=TextAnchor.MiddleLeft,wordWrap=false,clipping=TextClipping.Clip};
            showcaseTier=new GUIStyle(heading){fontSize=17,alignment=TextAnchor.MiddleCenter,wordWrap=false};
            optionTitle=new GUIStyle(body){fontSize=16,fontStyle=FontStyle.Bold,alignment=TextAnchor.UpperLeft,wordWrap=true};
            optionCaption=new GUIStyle(small){fontSize=12,alignment=TextAnchor.UpperLeft,wordWrap=true};
            optionTier=new GUIStyle(small){fontSize=12,fontStyle=FontStyle.Bold,alignment=TextAnchor.UpperLeft,wordWrap=false};
        }

        static Color WithAlpha(Color c,float a) { c.a=a;return c; }

        // Large picture of the weapon the hero holds: a lit plate, the model, its stage and name.
        float WeaponShowcase(float y,Texture picture,string tier,string name,string caption,Color hue)
        {
            EnsureWeaponArtStyles();
            var r=new Rect(0,y,WeaponArtWidth,156);
            float time=Gentle ? 0 : Time.unscaledTime;
            Fill(r,new Color(.025f,.016f,.05f,.94f));
            Fill(new Rect(r.x,r.y,r.width,r.height*.5f),WithAlpha(hue,.05f));
            Vector2 center=new Vector2(r.center.x,r.y+66);
            GUI.BeginGroup(r);
            Vector2 local=center-r.position;
            HaloAt(local,250+(Gentle ? 0 : Mathf.Sin(time*1.3f)*10),WithAlpha(hue,.42f));
            SoftRingAt(local,64,WithAlpha(hue,.28f));
            if(!Gentle)
            {
                SpikesAt(local,170,time*6,WithAlpha(Color.white,.12f));
                // Dust caught in the weapon's light.
                for(int i=0;i<9;i++)
                {
                    float a=time*(.25f+i*.03f)+i*2.1f,radius=48+(i%3)*22;
                    var p=local+new Vector2(Mathf.Cos(a)*radius*1.5f,Mathf.Sin(a)*radius*.55f);
                    Glow(p,6+(i%2)*4,WithAlpha(Color.Lerp(hue,Color.white,.5f),.35f+.25f*Mathf.Sin(time*2+i)));
                }
            }
            if(picture) GUI.DrawTexture(new Rect(0,-2,r.width,r.width/1.6f),picture,ScaleMode.ScaleToFit,true);
            GUI.EndGroup();
            // Name plate.
            var plate=new Rect(r.x,r.yMax-40,r.width,40);
            Fill(plate,new Color(0,0,0,.5f));
            Fill(new Rect(plate.x,plate.y,plate.width,1),WithAlpha(hue,.55f));
            LabelShadow(new Rect(plate.x+48,plate.y+1,plate.width-54,22),name,showcaseTitle);
            var before=GUI.color;GUI.color=before*WithAlpha(Color.Lerp(hue,Color.white,.35f),1);
            GUI.Label(new Rect(plate.x+48,plate.y+20,plate.width-54,18),caption,showcaseCaption);
            GUI.color=before;
            // Stage badge.
            Vector2 badge=new Vector2(r.x+24,plate.y+20);
            HaloAt(badge,58,WithAlpha(hue,.5f));
            CircleLine(badge,15,WithAlpha(Color.Lerp(hue,Color.white,.4f),.95f),1.5f);
            LabelShadow(new Rect(badge.x-20,badge.y-13,40,26),tier,showcaseTier);
            Outline(r,WithAlpha(hue,.35f),1);
            return y+r.height+12;
        }

        // A branch choice with its picture. Returns true when chosen.
        bool WeaponOption(Rect r,Texture picture,string tier,string name,string caption,Color hue,string tooltipKey,string tooltip,bool primary=false,bool enabled=true)
        {
            EnsureWeaponArtStyles();
            bool over=enabled && r.Contains(Event.current.mousePosition);
            float time=Gentle ? 0 : Time.unscaledTime;
            float lift=over ? 1 : 0,pulse=primary && !Gentle ? .5f+.5f*Mathf.Sin(time*3) : 0;
            Fill(r,new Color(.03f,.02f,.055f,enabled ? .92f : .6f));
            Fill(new Rect(r.x,r.y,r.width,r.height),WithAlpha(hue,.04f+.08f*lift+.05f*pulse));
            var art=new Rect(r.x+4,r.y+4,118,r.height-8);
            Vector2 c=art.center;
            HaloAt(c,150*(1+.12f*lift),WithAlpha(hue,(enabled ? .38f : .15f)+.2f*lift));
            if(!Gentle && over) SpikesAt(c,110,time*20,WithAlpha(Color.white,.18f));
            if(picture)
            {
                var before=GUI.color;if(!enabled) GUI.color=before*new Color(.6f,.6f,.7f,.6f);
                GUI.DrawTexture(art,picture,ScaleMode.ScaleToFit,true);
                GUI.color=before;
            }
            float tx=art.xMax+6,tw=r.xMax-tx-6;
            var tierColor=GUI.color;GUI.color=tierColor*WithAlpha(Color.Lerp(hue,Color.white,.25f),1);
            GUI.Label(new Rect(tx,r.y+6,tw,16),tier,optionTier);
            GUI.color=tierColor;
            GUI.Label(new Rect(tx,r.y+21,tw,40),name,optionTitle);
            GUI.Label(new Rect(tx,r.y+r.height-42,tw,40),caption,optionCaption);
            Outline(r,WithAlpha(hue,.3f+.55f*lift+.3f*pulse),over || primary ? 1.5f : 1);
            if(over) Fill(new Rect(r.x,r.yMax-2,r.width,2),WithAlpha(hue,.9f));
            if(!string.IsNullOrEmpty(tooltip)) OfferTooltip(r,tooltipKey,name,tooltip);
            bool old=GUI.enabled;GUI.enabled=old && enabled;
            bool clicked=GUI.Button(r,GUIContent.none,GUIStyle.none);
            GUI.enabled=old;
            if(clicked) GameplayAudio.Play(GameSound.Inventory,Player.NetworkObjectId,Player.transform.position,true);
            return clicked;
        }

        static string Roman(int tier) => tier>=3 ? "III" : tier==2 ? "II" : "I";
        static readonly Color HammerHue=new Color(.62f,.48f,1),SwordHue=new Color(.55f,.9f,1),ImprintHue=new Color(.74f,.5f,1);
    }
}
