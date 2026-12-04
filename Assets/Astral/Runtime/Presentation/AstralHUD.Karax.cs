using Astral.Core;
using UnityEngine;

namespace Astral
{
    // Karax on screen (with the shared boss bar): what the hero carries (particles of one rune or an activator),
    // the hint inside a planet's projection ("Нужен активатор Кольца · частицы 3/5"), and the last line of the fight.
    public sealed partial class AstralHUD
    {
        // Attacks with an answer that is not simply "step out" are named while they are shown.
        static bool KaraxStrikeCue(AstralEnemy boss,out string cue,out Color color,out float ready)
        {
            cue=null;ready=0;color=new Color(1f,.82f,.45f);double now=boss.ServerNow,soon=double.MaxValue;
            if(boss.KaraxStrikeList==null) return false;
            foreach(var k in boss.KaraxStrikeList)
            {
                if(now<k.Born || now>(k.Kind==KaraxAct.Hand ? k.Until : k.At) || k.At>soon) continue;
                string line=k.Kind switch
                {
                    KaraxAct.Eclipse => RunDirector.Players.Length>1 ? "ЗАТМЕНИЕ · у каждого своя тень планеты" : "ЗАТМЕНИЕ · спрячься в тени планеты",
                    KaraxAct.Well => "ЧЁРНАЯ ДЫРА · беги от неё",
                    KaraxAct.Planet when k.B==1 => "ЗОЛОТАЯ ПЛАНЕТА · поймайте её вместе",
                    KaraxAct.Devour => "КАРАКС ПЬЁТ СВЕТ · встань в проекцию: "+KaraxArena.PlanetNames[k.A],
                    KaraxAct.Hand => "СТРЕЛКА ЗВЁЗД · иди вместе с ней или прыгай",
                    KaraxAct.Ring => "КОЛЬЦО САТУРНА · прыгай",
                    KaraxAct.Wave => "ВОЛНА · обойди её сбоку",
                    KaraxAct.Comet => "КОМЕТЫ · не стой на месте",
                    _ => null
                };
                if(line==null) continue;
                // Two planets drunk at once: both are named.
                cue=k.Kind==KaraxAct.Devour && cue!=null && soon==k.At ? cue+" и "+KaraxArena.PlanetNames[k.A] : line;soon=k.At;ready=k.Warned(now);if(k.Kind==KaraxAct.Devour) color=new Color(.55f,.88f,1f);
            }
            return cue!=null;
        }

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
                case KaraxMode.Swing: cue="ЗАМАХ · уйди с полосы"+(k.Dashes>1 ? " · рывок "+(k.Chain+1)+"/"+k.Dashes : "")+" · атака "+(k.Series+1)+"/3";color=new Color(1,.55f,.45f);break;
                case KaraxMode.Dash: cue="РЫВОК";color=new Color(1,.5f,.4f);break;
                case KaraxMode.Exposed: cue=(RunDirector.Players.Length>1 ? "ЯДРО ОТКРЫТО · бейте с двух сторон" : "ЯДРО ОТКРЫТО · бей по бокам")+(k.Pulse==2 ? " · импульс" : "");color=new Color(1,.88f,.55f);break;
                case KaraxMode.Recover: cue="Панцирь смыкается · атака "+Mathf.Min(3,k.Series+1)+"/3";color=new Color(.85f,.75f,1f);break;
                case KaraxMode.Closing: cue="Панцирь закрыт";color=new Color(.7f,.62f,.9f);break;
            }
        }

        GUIStyle strikeStyle;
        void DrawKaraxHud(AstralEnemy boss)
        {
            if(boardOpen || InventoryDepth>0 || !Player || Vector3.Distance(Player.transform.position,boss.transform.position)>60) return;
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
            // The attack on its way, what answers it and how soon it strikes.
            if(KaraxStrikeCue(boss,out string strike,out var warn,out float ready))
            {
                strikeStyle??=new GUIStyle(centered){fontSize=21,fontStyle=FontStyle.Bold,wordWrap=false};
                float w=strikeStyle.CalcSize(new GUIContent(strike)).x+56;
                var box=new Rect(Mathf.Round(width*.5f-w*.5f),150,w,42);
                Rounded(box,Texture2D.whiteTexture,new Color(.02f,.013f,.05f,.88f),12);
                Rounded(box,Texture2D.whiteTexture,new Color(warn.r,warn.g,warn.b,.55f+.4f*ready),12,1.5f);
                Fill(new Rect(box.x+14,box.yMax-6,(box.width-28)*(1-ready),2.5f),warn);
                GUI.color=Color.Lerp(warn,Color.white,.4f);
                LabelShadow(new Rect(box.x,box.y,box.width,38),strike,strikeStyle);
                GUI.color=old;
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
