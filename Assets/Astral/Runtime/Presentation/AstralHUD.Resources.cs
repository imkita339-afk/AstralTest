using Astral.Core;
using UnityEngine;

namespace Astral
{
    public sealed partial class AstralHUD
    {
        GUIStyle resourceTitle,resourceValue;
        void DrawResourceFragments()
        {
            if(resourceTitle==null)
            {
                resourceTitle=new GUIStyle(body){fontSize=25,fontStyle=FontStyle.Bold,alignment=TextAnchor.MiddleCenter,wordWrap=false};
                resourceValue=new GUIStyle(body){fontSize=18,fontStyle=FontStyle.Bold,alignment=TextAnchor.MiddleCenter,wordWrap=false};
            }
            DrawResourceCloud(new Rect(12,height-226,232,190),art.HealthCloud,"HP",Player.Health.Value,Player.MaxHealth);
            if(Player.CarapaceActive)
                LabelShadow(new Rect(22,height-73,210,25),"Панцирь · "+Mathf.CeilToInt(Player.Carapace.Value.Health),centered);
            DrawResourceCloud(new Rect(176,height-139,170,130),art.FlowCloud,"Поток",Player.Flow.Value,Player.MaxFlow);
            GUI.DrawTexture(new Rect(238,height-211,82,78),art.DashCloud);
            GUI.Label(new Rect(40,height-34,136,24),Player.DashRemaining<=0 ? "Ctrl · рывок готов" : "Рывок · "+Player.DashRemaining.ToString("0.0")+" с",centered);
        }
        static string HealthText(float current,float maximum) =>
            current.ToString(CombatDamage.DisplayFormat)+" / "+maximum.ToString(CombatDamage.DisplayFormat);
        void DrawResourceCloud(Rect rect,Texture texture,string label,float value,float max)
        {
            GUI.DrawTexture(rect,texture,ScaleMode.ScaleToFit);
            float h=label=="HP" ? 62 : 55,w=label=="HP" ? 114 : 102;
            var center=new Rect(rect.center.x-w*.5f,rect.center.y-h*.5f,w,h);
            bool lowHealth=label=="HP" && value>0 && value<=max*.25f;
            LabelShadow(new Rect(center.x,center.y+1,w,32),lowHealth ? "Мало HP" : label,resourceTitle);
            string amount=label=="HP" ? HealthText(value,max) : Mathf.CeilToInt(value)+" / "+Mathf.CeilToInt(max);
            float numberWidth=label=="HP" ? rect.width : w;
            LabelShadow(new Rect(rect.center.x-numberWidth*.5f,center.y+32,numberWidth,25),amount,resourceValue);
        }
        void LabelShadow(Rect rect,string value,GUIStyle style)
        {
            var color=GUI.color;GUI.color*=new Color(.01f,.01f,.02f,.8f);
            GUI.Label(new Rect(rect.x+1,rect.y+2,rect.width,rect.height),value,style);GUI.color=color;
            GUI.Label(rect,value,style);
        }
        void DrawConnection(Vector2 a,Vector2 b,Color source,Color destination,bool focused)
        {
            if(Event.current.type!=EventType.Repaint) return;
            art.DrawConnection(a,b,BoardClip.size,source,destination,focused ? 14 : 10,GUI.color);
        }
    }
}
