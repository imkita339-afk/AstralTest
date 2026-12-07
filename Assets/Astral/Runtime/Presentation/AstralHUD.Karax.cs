using Astral.Core;
using UnityEngine;

namespace Astral
{
    // Karax on screen (with the shared boss bar): what the hero carries (particles of one rune or an activator),
    // the hint inside a planet's projection ("Нужен активатор Кольца · частицы 3/5"), and the last line of the fight.
    public sealed partial class AstralHUD
    {
        static readonly GUIContent KaraxShieldLabel=new GUIContent("Неуязвим");
        GUIStyle karaxShieldStyle;
        float karaxShieldWidth;

        static void KaraxCue(AstralEnemy boss,in KaraxState k,out string cue,out Color color)
        {
            cue=null;color=Color.white;
            switch(k.Mode)
            {
                case KaraxMode.Gather:
                    if(k.Revealed==0) { cue="Убей миньона · планеты споют мелодию";color=new Color(.8f,.85f,1f); }
                    else if(k.Song.Half!=0) { cue="ВТОРОЙ ГОЛОС · "+KaraxArena.PlanetNames[Mathf.Max(0,k.Song.Next())]+" · "+Mathf.CeilToInt(Mathf.Max(0,(float)(k.Song.HalfUntil-boss.ServerNow)))+" с";color=new Color(1f,.85f,.5f); }
                    else { cue="Мелодия · зажжено "+k.Song.Lit+"/"+k.Song.Count+(k.Song.Voices>1 ? " · зажигайте парами" : "");color=new Color(.78f,.72f,1f); }
                    break;
                case KaraxMode.Rally: cue="Все планеты горят";color=new Color(1,.9f,.6f);break;
                case KaraxMode.Exposed when boss.KaraxDamageOpen: cue="Ядро открыто";color=new Color(1,.88f,.55f);break;
                case KaraxMode.Exposed:
                case KaraxMode.Recover: cue="Панцирь смыкается";color=new Color(.85f,.75f,1f);break;
                case KaraxMode.Closing: cue="Панцирь закрыт";color=new Color(.7f,.62f,.9f);break;
            }
        }

        void DrawKaraxShieldLabel(AstralEnemy boss)
        {
            var cam=Camera.main;
            var visual=boss.GetComponent<KaraxVisual>();
            var shell=visual ? visual.ShellRenderer : null;
            if(!cam || !shell || !shell.enabled || shell.forceRenderingOff) return;

            var bounds=shell.bounds;
            Vector3 up=cam.transform.up,extent=bounds.extents;
            float top=Mathf.Abs(up.x)*extent.x+Mathf.Abs(up.y)*extent.y+Mathf.Abs(up.z)*extent.z;
            Vector3 screen=cam.WorldToScreenPoint(bounds.center+up*top);
            if(screen.z<=cam.nearClipPlane || screen.x<0 || screen.x>Screen.width || screen.y<0) return;
            if(screen.y>Screen.height && cam.WorldToScreenPoint(bounds.center).y>Screen.height) return;
            if(Physics.Linecast(cam.transform.position,bounds.center,OverlayWorldMask,QueryTriggerInteraction.Ignore)) return;

            if(karaxShieldStyle==null)
            {
                karaxShieldStyle=new GUIStyle(heading){fontSize=22,alignment=TextAnchor.MiddleCenter,wordWrap=false};
                karaxShieldStyle.normal.textColor=new Color(.96f,.97f,1);
                karaxShieldWidth=Mathf.Ceil(karaxShieldStyle.CalcSize(KaraxShieldLabel).x)+6;
            }
            var label=new Rect(Mathf.Round(Mathf.Clamp(screen.x/scale-karaxShieldWidth*.5f,6,width-karaxShieldWidth-6)),
                Mathf.Round(Mathf.Max(6,(Screen.height-screen.y)/scale-41)),karaxShieldWidth,34);
            var ink=GUI.color;
            GUI.color=ink*new Color(.025f,.03f,.055f,.86f);
            GUI.Label(new Rect(label.x-1,label.y,label.width,label.height),KaraxShieldLabel,karaxShieldStyle);
            GUI.Label(new Rect(label.x+1,label.y-1,label.width,label.height),KaraxShieldLabel,karaxShieldStyle);
            GUI.color=ink;
            LabelShadow(label,KaraxShieldLabel.text,karaxShieldStyle);
            Fill(new Rect(Mathf.Round(label.center.x)-10,label.yMax-1,20,1),new Color(.76f,.8f,.86f,.85f));
        }

        void DrawKaraxHud(AstralEnemy boss)
        {
            if(boardOpen || InventoryDepth>0 || !Player || Vector3.Distance(Player.transform.position,boss.transform.position)>60) return;
            if(boss.KaraxFightActive && !boss.KaraxDamageOpen) DrawKaraxShieldLabel(boss);
            var old=GUI.color;
            var s=boss.Karax.Value;
            var carry=Player.KaraxHeld;
            // What the hero carries.
            if(!carry.Empty)
            {
                var c=KaraxArena.RuneColors[(int)carry.Rune];
                string line=carry.Activator ? "Активатор "+KaraxArena.RuneNames[(int)carry.Rune]+"  ·  E в проекции  ·  G рассеять"
                    : KaraxArena.RuneTitles[(int)carry.Rune]+"  "+carry.Count+"/"+KaraxRules.PerActivator;
                float w=carry.Activator ? 560 : 230;
                var box=new Rect(Mathf.Round(width*.5f-w*.5f),Mathf.Round(height-176),w,36);
                Rounded(box,Texture2D.whiteTexture,new Color(.02f,.015f,.05f,.86f),12);
                Rounded(box,Texture2D.whiteTexture,new Color(c.r,c.g,c.b,.8f),12,1.5f);
                Glow(new Vector2(box.x+22,box.y+18),carry.Activator ? 26 : 18,new Color(c.r,c.g,c.b,.95f));
                if(!carry.Activator)
                    for(int i=0;i<KaraxRules.PerActivator;i++)
                    {
                        var dot=new Rect(box.xMax-18-(KaraxRules.PerActivator-1-i)*14,box.y+13,9,9);
                        Rounded(dot,Texture2D.whiteTexture,i<carry.Count ? c : new Color(c.r,c.g,c.b,.2f),4.5f);
                    }
                GUI.color=Color.Lerp(c,Color.white,.55f);
                LabelShadow(new Rect(box.x+40,box.y+2,w-50,32),line,inlineBody);
                GUI.color=old;
            }
            // Inside a planet's projection: which activator it wants.
            if(s.Mode==KaraxMode.Gather && !CapturesInput)
            {
                int planet=KaraxArena.ProjectionAt(s,Player.transform.position,boss.ServerNow);
                if(planet>=0)
                {
                    var need=s.Song.Rune(planet);
                    int have=carry.Rune==need ? (carry.Activator ? KaraxRules.PerActivator : carry.Count) : 0;
                    string hint;
                    if(carry.Activator && carry.Rune==need) hint="E · внести активатор "+KaraxArena.RuneNames[(int)need];
                    else if(carry.Activator) hint="Нужен активатор "+KaraxArena.RuneNames[(int)need]+" · у тебя "+KaraxArena.RuneNames[(int)carry.Rune]+" (G — рассеять)";
                    else hint="Нужен активатор "+KaraxArena.RuneNames[(int)need]+" · частицы "+have+"/"+KaraxRules.PerActivator;
                    string planetName=KaraxArena.PlanetNames[planet]+(s.IsLit(planet) ? " · горит" : "");
                    var c=KaraxArena.RuneColors[(int)need];
                    Fill(new Rect(width*.5f-280,height*.6f-4,560,62),new Color(.018f,.013f,.045f,.72f));
                    GUI.color=Color.Lerp(KaraxArena.PlanetColors[planet],Color.white,.4f);
                    LabelShadow(new Rect(width*.5f-280,height*.6f-2,560,26),planetName,centered);
                    GUI.color=Color.Lerp(c,Color.white,.35f);
                    LabelShadow(new Rect(width*.5f-280,height*.6f+24,560,30),hint,centered);
                    GUI.color=old;
                }
            }
            // The last thing that happened.
            float age=Time.unscaledTime-KaraxFeed.At;
            if(KaraxFeed.Line!=null && age<4)
            {
                float a=Mathf.Clamp01(age/.2f)*Mathf.Clamp01((4-age)/.6f);
                var c=KaraxFeed.Color;
                Fill(new Rect(width*.5f-330,206,660,34),new Color(.018f,.013f,.045f,.7f*a));
                GUI.color=new Color(Mathf.Lerp(c.r,1,.3f),Mathf.Lerp(c.g,1,.3f),Mathf.Lerp(c.b,1,.3f),a);
                LabelShadow(new Rect(width*.5f-330,207,660,32),KaraxFeed.Line,centered);
                GUI.color=old;
            }
        }
    }
}
