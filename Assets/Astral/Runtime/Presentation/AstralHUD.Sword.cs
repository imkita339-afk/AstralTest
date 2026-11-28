using Astral.Core;
using UnityEngine;

namespace Astral
{
    public sealed partial class AstralHUD
    {
        void DrawSwordAdmin()
        {
            Text(28,131,800,42,"Выбери ступень, чтобы сразу экипировать оружие.",body);
            for(int tier=1;tier<=3;tier++)
            {
                var rect=new Rect(28+(tier-1)*272,207,260,48);
                if(Click(rect,AstralPlayer.SwordTierLabel(tier),Player.HasSword && Player.Evolution.Value==tier))
                    Player.TryAdminEquipSword(tier,out adminMessage);
            }
            Text(28,282,800,44,adminMessage,body);
        }
        void DrawSwordDevelopment(float y)
        {
            Text(0,y,242,38,AstralPlayer.SwordTierLabel(Player.Evolution.Value),body);
            string special=Player.HasShadow ? "ПКМ — телепорт сквозь врагов. Через секунду Тень повторит серию. Вся атака — "+Player.SwordCost.ToString("0.##")+" Потока." :
                Player.HasKatana ? "Удерживай ПКМ для серии до трёх рывков. Каждый стоит 40 Потока и рассекает врагов на пути." :
                "Удержи и отпусти ПКМ. При попадании герой отскочит вверх и назад.";
            Text(0,y+42,238,109,special,small);
            Text(0,y+159,238,58,"Удар "+Player.WeaponImpact(false).Evaluate(Player.Stats).ToString(CombatDamage.DisplayFormat)+" · выпад "+Player.WeaponImpact(true).Evaluate(Player.Stats).ToString(CombatDamage.DisplayFormat),small);
            if(Player.CanAdvanceSword)
            {
                if(Click(new Rect(0,y+225,242,50),AstralPlayer.SwordTierLabel(Player.Evolution.Value+1),true)) Player.AdvanceSword();
            }
            else if(!Player.HasShadow) Text(0,y+225,238,100,Player.HasKatana ? "Тень откроется в звёздной комнате или у выхода второго этажа." : "Катана откроется после зачистки первого этажа.",small);
        }
        void DrawSwordReadiness()
        {
            if(!Player.HasSword || Player.Sword.Value.Action!=SwordAction.Charge) return;
            var state=Player.Sword.Value;
            int count=Player.SwordCharges;
            float cycles=(float)(Player.CombatTime-state.Began)/state.Duration;
            bool building=Player.HasKatana && count<AstralPlayer.MaxKatanaStrokes && Player.Flow.Value>=(count+1)*40 && Player.Flow.Value>=Player.SwordCost;
            float progress=count>0 && !building ? 1 : Mathf.Clamp01(cycles-count);
            var center=new Vector2(width*.5f,height*.5f);
            var tint=count>0 ? new Color(.64f,.94f,.94f) : new Color(.79f,.74f,.94f);
            for(int i=0;i<32;i++)
            {
                float a=(-216+i*7.5f)*Mathf.Deg2Rad,b=a+7.5f*Mathf.Deg2Rad;
                Segment(center+new Vector2(Mathf.Cos(a),Mathf.Sin(a))*22,center+new Vector2(Mathf.Cos(b),Mathf.Sin(b))*22,i<progress*32 ? tint : new Color(.27f,.26f,.36f),2);
            }
            string text=Player.Flow.Value<Player.SwordCost ? "Нужно "+Player.SwordCost.ToString("0.##")+" Потока" :
                count==0 ? "Зарядка" : "Отпусти ПКМ · "+(Player.HasKatana ? "рывки "+count+"/"+AstralPlayer.MaxKatanaStrokes : "выпад");
            LabelShadow(new Rect(center.x-150,center.y+32,300,28),text,centered);
        }
    }
}
