using Astral.Core;
using UnityEngine;

namespace Astral
{
    // Печатник in the HUD: stage choice in the development panel, admin stage buttons and the
    // ПКМ readiness line under the reticle.
    public sealed partial class AstralHUD
    {
        void DrawImprintDevelopment(float y,bool canEvolve)
        {
            int tier=Player.Evolution.Value;var path=Player.ImprintPath.Value;
            y=WeaponShowcase(y,WeaponPortraits.Imprint(Player.ImprintSpec,tier,path),Roman(tier),StageName(Player.ImprintLabel),"Печать до 5 м",ImprintHue);
            string copy="ЛКМ — печать до 5 м, срабатывает под врагом. "+Player.ImprintSecondaryHint;
            float h=InlineHeight(copy,238,small);
            InlineText(new Rect(0,y,238,h),copy,small);y+=h+8;
            Text(0,y,238,30,"Печать "+Player.WeaponImpact(false).Evaluate(Player.Stats).ToString(CombatDamage.DisplayFormat)+" урона",small);
            y+=40;
            int sector=RunDirector.Instance.Sector.Value;
            if(!canEvolve) { Text(0,y,231,90,"Развитие откроется после зачистки этажа.",small);return; }
            if(tier==1 && sector>=2)
            {
                if(WeaponOption(new Rect(0,y,WeaponArtWidth,96),WeaponPortraits.Imprint(Player.ImprintSpec,2,ImprintBranch.Threshold),"II · мобильность","Порог",
                    "Линия ускоряет союзников",ImprintHue,"imprint-threshold","Ведёт к «Переходу»: парные проходы до 7 м."))
                    Player.ChooseImprintBranch(ImprintBranch.Threshold);
                if(WeaponOption(new Rect(0,y+104,WeaponArtWidth,96),WeaponPortraits.Imprint(Player.ImprintSpec,2,ImprintBranch.Decoy),"II · обман","Муляж",
                    "Враги бьют по копии героя",ImprintHue,"imprint-decoy","Ведёт к «Маскараду»: цепочка муляжей."))
                    Player.ChooseImprintBranch(ImprintBranch.Decoy);
            }
            else if(tier==2 && sector>=3)
            {
                string next=AstralPlayer.ImprintStageLabel(3,path);
                if(WeaponOption(new Rect(0,y,WeaponArtWidth,96),WeaponPortraits.Imprint(Player.ImprintSpec,3,path),"III · пробудить",StageName(next),
                    path==ImprintBranch.Threshold ? "Парный проход" : "Запасной муляж",ImprintHue,"imprint-next",null,true))
                    Player.MasterWeapon();
            }
            else if(tier<3) Text(0,y,238,90,"Следующая ступень откроется на следующем этаже.",small);
        }

        void DrawImprintAdmin()
        {
            Text(28,131,800,42,"Выбери ступень Печатника, чтобы сразу экипировать его.",body);
            void Stage(int column,int row,int tier,ImprintBranch branch)
            {
                var rect=new Rect(28+column*272,207+row*60,260,48);
                bool current=Player.Form.Value==WeaponForm.Imprint && Player.Evolution.Value==tier && (tier==1 || Player.ImprintPath.Value==branch);
                if(Click(rect,AstralPlayer.ImprintStageLabel(tier,branch),current)) Player.TryAdminEquipImprint(tier,branch,out adminMessage);
            }
            Stage(0,0,1,ImprintBranch.None);
            Stage(1,0,2,ImprintBranch.Threshold);Stage(2,0,3,ImprintBranch.Threshold);
            Stage(1,1,2,ImprintBranch.Decoy);Stage(2,1,3,ImprintBranch.Decoy);
            Text(28,350,800,44,adminMessage,body);
        }

        void DrawImprintReadiness()
        {
            if(!Player || !Player.HasImprint || Player.Health.Value<=0) return;
            double now=Player.CombatTime;
            string line=null;
            if(Player.NearImprintGate(out _,out _)) line="E · пройти через печать";
            else if(Player.Evolution.Value>=2 && Player.ImprintPath.Value!=ImprintBranch.None)
            {
                if(Player.ImprintOpenUntil.Value>now)
                    line=Player.ImprintPassage ? "ПКМ · второй вход ("+(Player.ImprintOpenUntil.Value-now).ToString("0.0")+" с)" : "ПКМ · отметить запасной муляж";
                else if(Player.ImprintReadyAt.Value>now) line="ПКМ · "+(Player.ImprintReadyAt.Value-now).ToString("0.0")+" с";
            }
            if(Player.HasteUntil.Value>now) line=(line==null ? "" : line+"   ")+"Порог · +25% скорости";
            if(line==null) return;
            LabelShadow(new Rect(width*.5f-200,height*.5f+26,400,26),line,centered);
        }
    }
}
