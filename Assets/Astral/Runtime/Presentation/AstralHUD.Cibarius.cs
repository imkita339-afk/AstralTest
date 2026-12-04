using Astral.Core;
using UnityEngine;

namespace Astral
{
    // The line over Cibarius's health bar: where the wave is, or how to get out of what he is doing.
    public sealed partial class AstralHUD
    {
        static void CibariusCue(AstralEnemy boss,in CibariusState s,out string cue,out Color color)
        {
            cue=null;color=new Color(.85f,.95f,.7f);
            if(s.Mode==CibariusMode.Rest) { cue="Готовит волну · беги к отражателю";return; }
            if(s.Mode==CibariusMode.Ring)
            {
                if(s.Missed!=0) { cue="Волна потеряна";color=new Color(1,.5f,.4f);return; }
                if(s.Hop==CibariusState.Homeward) { cue="Волна летит в него";color=new Color(1,.85f,.45f);return; }
                if(s.Hop==0) { cue="Встань на отражатель, к которому он топает · остальные прыгайте";return; }
                color=new Color(1,.8f,.45f);
                var hero=AstralPlayer.Local;bool sentIt=hero && s.Sender==(uint)hero.NetworkObjectId && s.Team>1;
                cue=sentIt ? "Эту волну должен принять другой герой" : "Перехвати волну · отражатель "+(s.Hop+1)+"/"+(CibariusRules.Hops(s.Phase)+1);
                return;
            }
            // The latest attack still to land.
            var acts=boss.CibariusActing.Value;double now=boss.CibariusNow,first=double.MaxValue;CibariusAct act=CibariusAct.None;
            for(int i=0;i<CibariusMoves.Slots;i++)
            {
                var m=acts[i];if(!m.On || now>CibariusActs.Busy(m)) continue;
                if(m.At<first) { first=m.At;act=m.Kind; }
            }
            bool group=RunDirector.Players.Length>1;
            string say=act switch
            {
                CibariusAct.Stomp => "ТОПОТ · выйди из круга",CibariusAct.Mortar => "КАШЕЛЬ · не стой на месте",CibariusAct.Roots => "КОРНИ · шаг в сторону",
                CibariusAct.Toll => "ЗВОН · прыгай через кольцо",CibariusAct.Swing => "КОЛОКОЛ · под шляпу или подальше",CibariusAct.Gills => "ПЛАСТИНЫ · меняй сектор",
                CibariusAct.Shade => group ? "ДОЖДЬ СПОР · каждому свой гриб" : "ДОЖДЬ СПОР · встань под гриб",CibariusAct.Bond => group ? "НИТЬ · разбегитесь" : "НИТЬ · оборви, беги от узла",
                CibariusAct.Leap => "ПРЫЖОК · уйди из тени",_ => null
            };
            if(say!=null) { cue=say;color=s.Rage!=0 ? new Color(1,.5f,.4f) : new Color(.9f,.95f,.65f); }
            else if(s.Mode==CibariusMode.Gather) { cue="Возвращается в центр";color=new Color(.78f,.72f,.95f); }
            else if(s.Rage!=0) { cue="ЯРОСТЬ";color=new Color(1,.35f,.3f); }
        }
    }
}
