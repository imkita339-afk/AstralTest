using Astral.Core;
using UnityEngine;

namespace Astral
{
    // Bows: draw ring, quiver and special attack around the reticle; next stages in the development panel.
    public sealed partial class AstralHUD
    {
        void DrawBowReadiness()
        {
            if(!Player.HasBow || Player.Health.Value<=0) return;
            var stage=Player.BowNode.Value;
            Vector2 center=new Vector2(width*.5f,height*.5f);
            Color tint=BowRules.Tint(stage);
            float y=DrawMagazine(center,tint,"Колчан пуст · R");
            if(Player.WellActive)
            {
                ReticleArc(center,26,(float)(Player.WellEnds.Value-Player.CombatTime)/BowRules.WellTime,Color.Lerp(tint,Color.white,.4f),2.6f);
                LabelShadow(new Rect(center.x-220,y,440,26),"ЛКМ · залпов лучей: "+Player.WellShots.Value,centered);
                return;
            }
            float draw=Player.BowDraw;
            if(draw>0)
            {
                bool full=draw>=BowRules.FullDraw;
                ReticleArc(center,26,draw,full ? Color.Lerp(tint,Color.white,.5f) : tint,full ? 2.8f : 1.7f);
            }
            if(Player.BowPlacing) { LabelShadow(new Rect(center.x-260,y,520,26),"Отпусти ПКМ · "+BowRules.SpecialName(stage)+"     ЛКМ · отмена",centered);return; }
            if(stage==BowStage.Star) return;
            if(Player.ChaseLoaded.Value) { LabelShadow(new Rect(center.x-220,y,440,26),"Тетива натянута · попади в цель",centered);return; }
            if(stage==BowStage.Chase && Player.TryMarkedEnemy(WeaponMarkKind.Chase,out _)) { LabelShadow(new Rect(center.x-220,y,440,26),"Рывок к цели натянет тетиву",centered);return; }
            string ready=(BowRules.Zoned(stage) ? "Удержи ПКМ · " : "ПКМ · ")+BowRules.SpecialName(stage);
            if(stage==BowStage.Hail && Player.GunAmmo.Value<BowRules.HailArrows) ready="Град стрел · нужно "+BowRules.HailArrows+" стрелы";
            DrawSpecialStatus(center,y,BowRules.SpecialName(stage),BowRules.SpecialCost(stage),BowRules.SpecialCooldown(stage),ready,tint);
        }

        void DrawBowDevelopment(float y)
        {
            var stage=Player.BowNode.Value;var spec=Player.Gun;int tier=BowRules.Tier(stage);
            y=WeaponShowcase(y,WeaponPortraits.Bow(stage),Roman(tier),spec.Name,BowRules.Caption(stage),BowRules.Tint(stage));
            Text(0,y,238,26,"Стрела "+spec.Shot.Evaluate(Player.Stats).ToString(CombatDamage.DisplayFormat)+" · "+spec.Magazine+" стрел · "+Player.GunInterval.ToString("0.00")+" с",small);
            string detail=BowRules.Detail(stage)+(stage==BowStage.Star ? "" : " Стоит "+BowRules.SpecialCost(stage)+" Потока.");
            float textHeight=InlineHeight(detail,238,small);
            InlineText(new Rect(0,y+26,238,textHeight),detail,small);
            y+=textHeight+36;
            if(tier>=3) return;
            var run=RunDirector.Instance;
            if(run.Phase.Value!=RunPhase.Sanctuary || !run.FloorCleared || run.Sector.Value<tier+1)
            { Text(0,y,238,60,"Ступень "+Roman(tier+1)+" откроется после зачистки следующего этажа.",small);return; }
            foreach(BowStage next in System.Enum.GetValues(typeof(BowStage)))
            {
                if(BowRules.Tier(next)!=tier+1 || BowRules.Parent(next)!=stage) continue;
                if(WeaponOption(new Rect(0,y,WeaponArtWidth,96),WeaponPortraits.Bow(next),Roman(tier+1)+" · лук",BowRules.Name(next),
                    BowRules.Caption(next),BowRules.Tint(next),"bow-"+next,BowRules.Detail(next))) Player.ChooseBowStage(next);
                y+=104;
            }
            if(tier==1 && WeaponOption(new Rect(0,y,WeaponArtWidth,96),WeaponPortraits.Firearm(FirearmModel.Carbine),"II · огнестрел","Карабин",
                "Кометная метка",FirearmRules.Tint(FirearmModel.Carbine),"bow-carbine",FirearmDetail(2,FirearmTuning.None))) Player.ChooseCarbine();
        }
    }
}
