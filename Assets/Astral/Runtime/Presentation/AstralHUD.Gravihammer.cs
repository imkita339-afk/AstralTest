using Astral.Core;
using UnityEngine;

namespace Astral
{
    public sealed partial class AstralHUD
    {
        string HammerSecondaryHint => Player.HammerSpin ? "Отпусти ПКМ — закончить вращение." : Player.HammerIsAxe ? "Заряди ПКМ — круговой удар; F — парирование." : Player.HammerSpecialization.Value==HammerBranch.ChargedThrow ? "Заряди ПКМ — бросок; F — парирование." : "Заряди ПКМ — удар по земле; в воздухе — падение.";
        string HammerSpecialSummary
        {
            get
            {
                if(Player.HammerSpecialization.Value==HammerBranch.ChargedThrow)
                    return "Бросок "+Player.HammerPassFormula.Evaluate(Player.HammerStats).ToString(CombatDamage.DisplayFormat)+
                        (Player.HammerTechnique.Value==HammerMastery.Ricochet ? " за цель" : " за проход");
                string hit=(Player.HammerIsAxe ? "Круговой " : "Особая ")+Player.HammerSpecialDamage.ToString(CombatDamage.DisplayFormat);
                if(Player.HammerTechnique.Value==HammerMastery.Spin)
                    hit+=" · вращение "+CombatDamage.SpinTick.Evaluate(Player.HammerStats).ToString(CombatDamage.DisplayFormat)+" за 0,5 с";
                return hit;
            }
        }
        void DrawHammerReadiness()
        {
            if(Player.Form.Value!=WeaponForm.Heavy || Player.Health.Value<=0) return;
            var state=Player.Hammer.Value;
            if(state.Action!=HammerAction.Charge && !Player.HammerSpin) return;
            Vector2 center=new Vector2(width*.5f,height*.5f);
            bool ready=Player.HammerReady,afford=Player.Flow.Value>=Player.HammerSpecialCost;
            Color tint=ready ? afford ? new Color(1,.82f,.48f) : new Color(1,.50f,.40f) : new Color(.77f,.67f,.9f);
            float progress=Player.HammerSpin ? 1 : Player.HammerCharge;
            for(int i=0;i<40;i++)
            {
                float a=(-210+i*6)*Mathf.Deg2Rad,b=(-210+(i+1)*6)*Mathf.Deg2Rad;
                Color color=i/40f<progress ? tint : new Color(.24f,.2f,.31f,.7f);
                Segment(center+new Vector2(Mathf.Cos(a),Mathf.Sin(a))*23,center+new Vector2(Mathf.Cos(b),Mathf.Sin(b))*23,color,ready ? 2.5f : 1.5f);
            }
            string text=Player.HammerSpin ? "Вращение · 15/с" : ready ? afford ? "Готово · отпусти ПКМ" : "Нужно "+Player.HammerSpecialCost+" маны" : "Заряд "+Mathf.FloorToInt(progress*100)+"%";
            LabelShadow(new Rect(center.x-155,center.y+33,310,28),text,centered);
        }
        void DrawHammerAdmin()
        {
            Text(28,131,800,30,"Гравимолот · "+Player.HammerBranchName,body);
            Text(28,166,800,28,"ЛКМ — два чередующихся удара. Особая — только после полного заряда ПКМ.",small);
            var branches=new[]{HammerBranch.Universal,HammerBranch.ChargedThrow,HammerBranch.Axe};
            string[] labels={"I · Гравимолот","II · Бумеранг","II · Топор"};
            for(int i=0;i<3;i++)
                if(Click(new Rect(28+i*272,207,260,48),labels[i],Player.Form.Value==WeaponForm.Heavy && Player.HammerTechnique.Value==HammerMastery.None && Player.HammerSpecialization.Value==branches[i])) Player.TryAdminEquipHammer(branches[i],out adminMessage);
            var techniques=new[]{HammerMastery.Airburst,HammerMastery.Ricochet,HammerMastery.Spin};
            string[] third={"III · Взрыв","III · Рикошет ×4","III · Вращение"};
            for(int i=0;i<3;i++) if(Click(new Rect(28+i*272,267,260,48),third[i],Player.HammerTechnique.Value==techniques[i])) Player.TryAdminEquipHammerMastery(techniques[i],out adminMessage);
            string description=Player.HammerTechnique.Value==HammerMastery.Spin ? "Продолжай удерживать ПКМ после заряда: вход 35, затем 15 маны/с. Движение −35%. Отпусти ПКМ для остановки." : Player.HammerTechnique.Value==HammerMastery.Airburst ? "Ещё ПКМ в полёте: один бесплатный взрыв за бросок и ускоренный возврат к герою." : Player.HammerTechnique.Value==HammerMastery.Ricochet ? "Первое попадание и до четырёх дополнительных уникальных целей. Возврат без повторного урона." : HammerSecondaryHint;
            Text(28,334,804,62,description,body);
            Text(28,402,804,30,"Удар "+Player.HammerOrdinaryDamage.ToString(CombatDamage.DisplayFormat)+" · "+HammerSpecialSummary+" · мана "+Player.HammerSpecialCost+" · темп "+Player.HammerRate.ToString("0.###")+"/с",small);
            if(Click(new Rect(28,444,252,44),"Манекены ×3")) Player.TryAdminHammerTargets(false,out adminMessage);
            if(Click(new Rect(304,444,252,44),"Противники ×3")) Player.TryAdminHammerTargets(true,out adminMessage);
            if(Click(new Rect(580,444,252,44),"Закончить тест")) Player.TryAdminEndHammerTest(out adminMessage);
            bool training=RunDirector.Instance.AdminTraining.Value;
            if(Click(new Rect(28,502,252,48),"Gravis +50 · тест: +"+Player.AdminHammerGravis.Value,false,training)) Player.TryAdminHammerGravis(out adminMessage);
            if(Click(new Rect(304,502,252,48),"Восстановить ресурсы")) Player.TryAdminHammerResources(out adminMessage);
            if(Click(new Rect(580,502,252,48),"Неуязвимость: "+(Player.AdminInvulnerable.Value ? "да" : "нет"),false,training)) Player.TryAdminHammerInvulnerability(out adminMessage);
            Text(28,564,800,40,"Цели — в стартовой зоне. На время теста продвижение по этажу приостановлено. F1 — вернуться к бою.",small);
            Text(28,613,800,44,adminMessage,body);
            Text(28,665,800,25,"Только соло / хост · тестовые бонусы снимаются кнопкой «Закончить тест»",small);
        }
    }
}
