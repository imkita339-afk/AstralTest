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
        static string StageName(string label) { int i=label.IndexOf('·');return i>=0 ? label.Substring(i+1).Trim() : label; }
        void DrawSwordDevelopment(float y)
        {
            int tier=Player.Evolution.Value;
            y=WeaponShowcase(y,WeaponPortraits.Sword(Player.Blade,tier),Roman(tier),StageName(AstralPlayer.SwordTierLabel(tier)),
                Player.HasShadow ? "Телепорт и Тень" : Player.HasKatana ? "Серия рывков" : "Серия и выпад",SwordHue);
            string special=Player.HasShadow ? "ПКМ — телепорт сквозь врагов. Через секунду Тень повторит серию. Вся атака — "+Player.SwordCost.ToString("0.##")+" Потока." :
                Player.HasKatana ? "Удерживай ПКМ для серии до трёх рывков. Каждый стоит 40 Потока и рассекает врагов на пути." :
                "Удержи и отпусти ПКМ. При попадании герой отскочит вверх и назад.";
            float h=InlineHeight(special,238,small);
            InlineText(new Rect(0,y,238,h),special,small);y+=h+8;
            Text(0,y,238,30,"Удар "+Player.WeaponImpact(false).Evaluate(Player.Stats).ToString(CombatDamage.DisplayFormat)+" · выпад "+Player.WeaponImpact(true).Evaluate(Player.Stats).ToString(CombatDamage.DisplayFormat),small);
            y+=40;
            if(Player.CanAdvanceSword)
            {
                string next=AstralPlayer.SwordTierLabel(tier+1);
                if(WeaponOption(new Rect(0,y,WeaponArtWidth,96),WeaponPortraits.Sword(Player.Blade,tier+1),Roman(tier+1)+" · следующая ступень",StageName(next),
                    tier+1>=3 ? "Телепорт, затем Тень" : "Рывки сквозь врагов",SwordHue,"sword-next",null,true))
                    Player.AdvanceSword();
            }
            else if(!Player.HasShadow) Text(0,y,238,100,Player.HasKatana ? "Тень откроется в звёздной комнате или у выхода второго этажа." : "Катана откроется после зачистки первого этажа.",small);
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
