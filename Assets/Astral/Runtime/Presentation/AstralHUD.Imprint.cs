using Astral.Core;
using UnityEngine;

namespace Astral
{
    public sealed partial class AstralHUD
    {
        static readonly ImprintKind[] ImprintBranches={ImprintKind.Guardian,ImprintKind.Hunter};
        static readonly ImprintKind[] GuardianForms={ImprintKind.ViseWarden,ImprintKind.Bastion}, HunterForms={ImprintKind.Packleader};
        static ImprintKind[] ImprintChoices(ImprintKind kind) => kind==ImprintKind.Familiar ? ImprintBranches : kind==ImprintKind.Guardian ? GuardianForms : HunterForms;

        void DrawImprintDevelopment(float y,bool canEvolve)
        {
            int tier=Player.Evolution.Value;var node=Player.ImprintNode.Value;
            y=WeaponShowcase(y,WeaponPortraits.Imprint(Player.ImprintSpec,node),Roman(tier),ImprintForms.Name(node),ImprintForms.Caption(node),ImprintHue);
            string controls=ImprintForms.Controls(node);
            float h=InlineHeight(controls,238,small);InlineText(new Rect(0,y,238,h),controls,small);y+=h+10;
            if(tier>=3) return;
            if(!canEvolve)
            { Text(0,y,238,70,tier==1 ? "Ступень II откроется после победы над боссом первого этажа." : "Ступень III откроется после зачистки третьего этажа.",small);return; }
            foreach(var child in ImprintChoices(node))
            {
                if(WeaponOption(new Rect(0,y,WeaponArtWidth,92),WeaponPortraits.Imprint(Player.ImprintSpec,child),Roman(tier+1),
                    ImprintForms.Name(child),ImprintForms.Caption(child),ImprintHue,"summon-"+child,ImprintForms.Controls(child))) Player.ChooseImprint(child);
                y+=100;
            }
        }

        void DrawImprintAdmin()
        {
            Text(28,126,800,26,"Печатник · выбери форму призыва.",small);
            AdminWeaponTree(WeaponForm.Imprint,new Rect(28,156,804,436));
            Text(28,604,800,44,adminMessage,body);
        }

        void DrawImprintReadiness()
        {
            if(!Player || !Player.HasImprint || Player.Health.Value<=0) return;
            var kind=Player.ImprintNode.Value;
            string line=Player.ImprintSummons.Count==0 ? "ПКМ · призвать" : "ПКМ · перепризвать";
            if(Player.ImprintReadyAt.Value>Player.CombatTime)
                line="Призыв через "+(Player.ImprintReadyAt.Value-Player.CombatTime).ToString("0.0")+" с";
            if(kind==ImprintKind.Bastion && Player.ImprintSummons.Count>0) line+="     Панцирь "+Player.ImprintShell.Value+"/3";
            LabelShadow(new Rect(width*.5f-210,height*.5f+26,420,26),line,centered);
        }
    }
}
