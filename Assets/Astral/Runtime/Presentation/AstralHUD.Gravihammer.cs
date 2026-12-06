using Astral.Core;
using UnityEngine;

namespace Astral
{
    public sealed partial class AstralHUD
    {
        string VibrationDetail(HammerMastery mastery)
        {
            var spec=Player.HammerSpec;
            return mastery switch {
                HammerMastery.Irritation => "ЛКМ вызывает волну. Прямой удар добавляет цели заряд, до пяти. Попадание заряженной атакой взрывает все заряды на задетой цели.",
                HammerMastery.Carapace => $"ЛКМ вызывает волну и даёт щит на {spec.CarapaceDuration:0.#} с. Прочность — {spec.CarapaceBase:0} за первую цель и ещё {spec.CarapacePerEnemy:0} за каждую следующую. Попадание обновляет щит.",
                _ => $"При попадании ЛКМ от врага расходится волна радиусом {spec.VibrationRadius:0.#} м. Соседние враги получают {spec.VibrationDamageShare:0%} урона обычного удара."
            };
        }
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
            Text(28,126,800,26,"Гравимолот · "+Player.HammerBranchName+" · нажми на ступень, чтобы экипировать",small);
            AdminWeaponTree(WeaponForm.Heavy,new Rect(28,156,804,300),false);
            string description=Player.HammerTechnique.Value==HammerMastery.Spin ? "Продолжай удерживать ПКМ после заряда: вход 35, затем 15 маны/с. Движение −35%. Отпусти ПКМ для остановки." : Player.HammerTechnique.Value==HammerMastery.Airburst ? "Ещё ПКМ в полёте: один бесплатный взрыв за бросок и ускоренный возврат к герою." : Player.HammerTechnique.Value==HammerMastery.Ricochet ? "Первое попадание и до четырёх дополнительных уникальных целей. Возврат без повторного урона." : HammerSecondaryHint;
            Text(28,460,804,40,Player.HasVibrationHammer ? VibrationDetail(Player.HammerTechnique.Value) : description,small);
            Text(28,498,804,26,"Удар "+Player.HammerOrdinaryDamage.ToString(CombatDamage.DisplayFormat)+" · "+HammerSpecialSummary+" · мана "+Player.HammerSpecialCost+" · темп "+Player.HammerRate.ToString("0.###")+"/с",small);
            if(Click(new Rect(28,526,252,40),"Манекены ×3")) Player.TryAdminHammerTargets(false,out adminMessage);
            if(Click(new Rect(304,526,252,40),"Противники ×3")) Player.TryAdminHammerTargets(true,out adminMessage);
            if(Click(new Rect(580,526,252,40),"Закончить тест")) Player.TryAdminEndHammerTest(out adminMessage);
            bool training=RunDirector.Instance.AdminTraining.Value;
            if(Click(new Rect(28,572,252,40),"Gravis +50 · тест: +"+Player.AdminHammerGravis.Value,false,training)) Player.TryAdminHammerGravis(out adminMessage);
            if(Click(new Rect(304,572,252,40),"Восстановить ресурсы")) Player.TryAdminHammerResources(out adminMessage);
            if(Click(new Rect(580,572,252,40),"Неуязвимость: "+(Player.AdminInvulnerable.Value ? "да" : "нет"),false,training)) Player.TryAdminHammerInvulnerability(out adminMessage);
            // Targets spawn in the start zone; run progress pauses during the test (see footer).
            Text(28,618,800,44,adminMessage,body);
            Text(28,665,800,25,"Цели — в стартовой зоне, забег на паузе · бонусы снимает «Закончить тест»",small);
        }
    }
}
