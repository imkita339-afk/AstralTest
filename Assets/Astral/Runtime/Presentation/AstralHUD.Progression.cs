using System.Collections.Generic;
using System.Linq;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    public sealed partial class AstralHUD
    {
        Texture2D attributeAtlas,spatiumTexture,planetAtlas;
        readonly string[] planetImageOrder={"mercury","venus","earth","moon","mars","phobos","neptune","pluto"};
        bool DrawPlanetImage(Rect rect,string id)
        {
            if(!planetAtlas) planetAtlas=Resources.Load<Texture2D>("Progression/PlanetAtlas");
            int index=System.Array.IndexOf(planetImageOrder,id);if(!planetAtlas || index<0) return false;
            GUI.DrawTextureWithTexCoords(rect,planetAtlas,new Rect(index%4*.25f,index<4 ? .5f : 0,.25f,.5f),true);return true;
        }
        GUIStyle attributeNumber,rewardTitle,rewardCopy;
        Vector2[] rewardScroll;
        int shownDraft=-1;
        readonly AttributeKind[] overviewOrder={AttributeKind.Gravis,AttributeKind.Reson,AttributeKind.Totum,AttributeKind.Lux};
        void AttributeIcon(Rect rect,AttributeKind kind)
        {
            if(!attributeAtlas) attributeAtlas=Resources.Load<Texture2D>("Progression/AttributeAtlas");
            if(!attributeAtlas) return;
            GUI.DrawTextureWithTexCoords(rect,attributeAtlas,CosmicUI.AttributeUv(kind),true);
        }
        string AttributeBonus(AttributeKind kind,float points,bool actual=false)
            => DescribeAttribute(kind,points,actual,null,out _);

        string DescribeAttribute(AttributeKind kind,float points,bool actual,List<(string Label,string Value)> metrics,out string note)
        {
            note=null;
            if(!Player) return kind+" +"+points.ToString("0.##");
            bool hammer=Player.Form.Value==WeaponForm.Heavy;
            var stats=new CombatStats(VisualBuild);
            if(hammer) stats=Player.HammerStatsFor(stats);
            var lines=new List<string>();
            void Effect(string label,string value)
            {
                lines.Add(label+" "+value);
                metrics?.Add((label,value));
            }
            void Move(string label,DamageFormula formula)
            {
                if(formula.Contribution(kind,1)==0) return;
                float value=actual ? formula.Evaluate(stats) : formula.Contribution(kind,points);
                Effect(label,(actual ? "" : "+")+value.ToString(CombatDamage.DisplayFormat)+" HP");
            }

            if(hammer)
            {
                Move("Удар",CombatDamage.HammerOrdinary(Player.HammerIsAxe));
                if(Player.HammerSpecialization.Value==HammerBranch.ChargedThrow)
                {
                    Move(Player.HammerTechnique.Value==HammerMastery.Ricochet ? "За цель" : "За проход",Player.HammerPassFormula);
                    if(Player.HammerTechnique.Value==HammerMastery.Airburst) Move("Взрыв",CombatDamage.Airburst);
                }
                else
                {
                    Move(Player.HammerIsAxe ? "Круговой удар" : "Удар о землю",Player.HammerSpecialFormula);
                    if(!Player.HammerIsAxe) Move("В падении",CombatDamage.FallingHammer);
                    if(Player.HammerTechnique.Value==HammerMastery.Spin) Move("За 0,5 с вращения",CombatDamage.SpinTick);
                }
            }
            else
            {
                Move(Player.HasImprint ? "Удар призыва" : Player.UsesMagazine ? (Player.HasBow ? "Стрела" : Player.Gun.Pellets>1 ? "Дробина" : "Выстрел") : "Удар",Player.WeaponImpact(false));
                if(Player.HasImprint && Player.ImprintNode.Value==ImprintKind.Packleader) Move("Укус малой гончей",AstralPlayer.SummonFormula(ImprintKind.PackHound));
                else if(Player.HasSword) Move("Выпад",Player.WeaponImpact(true));
                else if(Player.Evolution.Value>=3 && !Player.HasImprint && !Player.UsesMagazine) Move("Усиленный удар",Player.WeaponImpact(true));
                if(!Player.HasSword && Player.ActiveTechnique==WeaponTechnique.Decay) Move("За 0,5 с распада · 1 слой",CombatDamage.DecayTick);
            }

            if(actual && lines.Count>0)
            {
                note="Прямое попадание указано до защиты.";
                lines.Add(note);
            }
            if(kind==AttributeKind.Reson)
            {
                if(hammer)
                {
                    float rate=Player.HammerRateAt(stats.Reson);
                    if(!actual) rate=Player.HammerRateAt(stats.Reson+points)-rate;
                    Effect("Темп",(actual ? "" : "+")+rate.ToString("0.###")+" уд/с");
                }
                else Effect("Темп","+"+(points*(Player.UsesMagazine ? FirearmRules.RatePerReson : StarProgression.AttackPerPoint)*100).ToString("0.#")+"%");
                Effect("Движение","+"+(points*StarProgression.MovePerPoint*100).ToString("0.#")+"%");
            }
            if(kind==AttributeKind.Totum) Effect("Здоровье",actual ? Player.MaxHealthAt(stats.Totum).ToString("0.#") : "+"+(points*StarProgression.HealthPerPoint).ToString("0.#"));
            if(kind==AttributeKind.Lux) Effect("Поток",actual ? Player.MaxFlowAt(stats.Lux).ToString("0.#") : "+"+(points*StarProgression.FlowPerPoint).ToString("0.#"));
            if(lines.Count==0) Effect("Вклад "+kind+" в текущий удар","0 HP");
            return string.Join("\n",lines);
        }
        void DrawAttributeOverview(GraphResult build)
        {
            if(attributeNumber==null) attributeNumber=new GUIStyle(body){fontSize=28,fontStyle=FontStyle.Bold,wordWrap=false};
            const float cellWidth=162;
            var band=new Rect(MotionFieldCenter.x-cellWidth*2-17,27,cellWidth*4+34,84);
            var before=GUI.color;
            GUI.color*=new Color(.64f,.60f,.76f,.75f);
            DrawOrganicSurface(band);
            GUI.color=before;
            var stats=new CombatStats(build);
            for(int c=0;c<4;c++)
            {
                var kind=overviewOrder[c];float x=band.x+17+c*cellWidth,points=stats[kind];
                var cell=new Rect(x,32,cellWidth,74);
                if(c>0) Fill(new Rect(x,52,1,34),new Color(.58f,.48f,.74f,.24f));
                var icon=new Rect(x+12,44,46,46);
                DrawAttributeAura(icon,kind,points);AttributeIcon(icon,kind);
                LabelShadow(new Rect(x+65,38,cellWidth-68,25),kind.ToString(),small);
                string total=points.ToString("0.####");
                attributeNumber.fontSize=28;
                float natural=attributeNumber.CalcSize(new GUIContent(total)).x;
                if(natural>cellWidth-72) attributeNumber.fontSize=Mathf.Max(13,Mathf.FloorToInt(28*(cellWidth-72)/natural));
                LabelShadow(new Rect(x+65,59,cellWidth-68,37),total,attributeNumber);
                if(cell.Contains(PointerInGuiScope))
                {
                    Fill(new Rect(x+18,98,cellWidth-36,1),new Color(.78f,.70f,.96f,.65f));
                    OfferAttributeTooltip(cell,"attribute-"+kind,kind,points,total);
                }
            }
        }
        void DrawAttributeAura(Rect icon,AttributeKind kind,float points)
        {
            float time=Time.unscaledTime;
            if(Event.current.type!=EventType.Repaint) return;
            if(attributeValue.TryGetValue(kind,out float previous) && !Mathf.Approximately(previous,points)) attributeChangedAt[kind]=time;
            attributeValue[kind]=points;
            var tint=kind==AttributeKind.Gravis ? new Color(1,.68f,.3f) : kind==AttributeKind.Reson ? new Color(.42f,.95f,.84f) : kind==AttributeKind.Totum ? new Color(1,.45f,.58f) : new Color(.8f,.64f,1);
            float flash=!Gentle && attributeChangedAt.TryGetValue(kind,out float at) ? Mathf.Clamp01(1-(time-at)/.4f) : 0;
            Glow(icon.center,60+flash*12,new Color(tint.r,tint.g,tint.b,.18f+flash*.25f));
            if(Gentle) return;
            float phase=time*(kind==AttributeKind.Reson ? 1.05f : .55f)+(int)kind*1.7f;
            Vector2 orbit=kind==AttributeKind.Gravis ? new Vector2(Mathf.Cos(phase)*23,Mathf.Sin(phase)*8) :
                kind==AttributeKind.Totum ? new Vector2(Mathf.Sin(phase)*11,Mathf.Cos(phase)*22) : new Vector2(Mathf.Cos(phase)*21,Mathf.Sin(phase)*18);
            Glow(icon.center+orbit,7,new Color(tint.r,tint.g,tint.b,.6f));
        }
        void DrawFusionParticles(IReadOnlyList<InventoryItem> items,Vector2 offset)
        {
            foreach(var pair in drawnFusionPairs)
            {
                if(!drawnById.TryGetValue(pair.A,out var a) || !drawnById.TryGetValue(pair.B,out var b)) continue;
                Vector2 u=ItemPoint(a)-offset,v=ItemPoint(b)-offset,middle=(u+v)*.5f;
                Color tint=Color.Lerp(StarColor(a),Color.white,.42f);
                float pulse=Gentle ? 1 : .8f+.2f*Mathf.Sin(Time.unscaledTime*3.1f+pair.A);
                CircleLine(u,NodeRadius(a)+4,new Color(tint.r,tint.g,tint.b,.65f*pulse),1.5f);
                CircleLine(v,NodeRadius(b)+4,new Color(tint.r,tint.g,tint.b,.65f*pulse),1.5f);
                Glow(middle,24,new Color(tint.r,tint.g,tint.b,.65f*pulse));
                if(!Gentle) for(int i=0;i<4;i++)
                {
                    float t=Mathf.Repeat(Time.unscaledTime*.42f+i/4f,1);float angle=t*Mathf.PI*2+i*2.4f;
                    Vector2 p=Vector2.Lerp(i%2==0 ? u : v,middle,t)+new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*Mathf.Sin(t*Mathf.PI)*6;
                    Glow(p,5*(1-t)+3,new Color(tint.r,tint.g,tint.b,.8f));
                }
                var pairHit = new Rect(middle.x+offset.x-14,middle.y+offset.y-14,28,28);
                if(BoardRect.Contains(inventoryPointer) && pairHit.Contains(inventoryPointer))
                    SetHudTooltip(new Rect(middle.x-14,middle.y-14,28,28),"fusion-"+pair.A,"Готово к слиянию",a.Spec.Attribute+" +"+a.Spec.Power+" на следующем этаже.\nПара должна остаться на поле до перехода.");
            }
        }
        string PlanetRequirements(ItemSpec spec,InventoryItem[] linked)
        {
            var p=spec.Planet;int[] required={p.GravisRequired,p.LuxRequired,p.ResonRequired,p.TotumRequired};
            var labels=new List<string>();
            for(int i=0;i<4;i++) if(required[i]>0)
            {
                var kind=(AttributeKind)i;
                labels.Add("{"+kind+"} "+Mathf.Min(required[i],linked.Count(s=>s.Spec.Attribute==kind))+"/"+required[i]);
            }
            labels.Add("Всего звёзд "+linked.Length+"/"+p.TotalRequired);
            if(p.DistinctAttributes) labels.Add("Разных атрибутов "+linked.Select(star=>star.Spec.Attribute).Distinct().Count()+"/"+p.TotalRequired);
            return string.Join(" · ",labels);
        }
        void DrawRewardDraft()
        {
            var indices=Player.RewardIndices;
            if(indices.Length==0) return;
            if(rewardTitle==null)
            {
                rewardTitle=new GUIStyle(heading){fontSize=25,alignment=TextAnchor.MiddleCenter,wordWrap=true};
                rewardCopy=new GUIStyle(body){fontSize=18,alignment=TextAnchor.UpperLeft,wordWrap=true,richText=false,
                    clipping=TextClipping.Clip,padding=new RectOffset()};rewardCopy.normal.textColor=ink;
                if(centeredHeading==null) centeredHeading=new GUIStyle(heading){alignment=TextAnchor.MiddleCenter};
            }
            Fill(new Rect(0,0,width,height),new Color(.008f,.005f,.022f,.96f));
            if(shownDraft!=Player.RewardDraft.Value || rewardScroll==null || rewardScroll.Length!=indices.Length)
            { shownDraft=Player.RewardDraft.Value;rewardScroll=new Vector2[indices.Length]; }
            const float gap=14,inset=18;
            float cardWidth=(Mathf.Min(width-64,1480)-gap*4)/5;
            float fullWidth=cardWidth*indices.Length+gap*(indices.Length-1);
            float cardHeight=Mathf.Min(596,height-154),left=(width-fullWidth)*.5f,top=(height-cardHeight+68)*.5f;
            string source=Player.RewardSource.Value==RoomKind.Planetarium ? "Планетарий" : "Награда босса";
            Text(0,top-84,width,48,source+" · выбери одну планету",centeredHeading ?? heading);
            Text(0,top-37,width,28,"Выбранная планета отправится в Хранилище.",centered);
            bool chosen=false;
            for(int i=0;i<indices.Length;i++)
            {
                int index=indices[i];if(index<0 || index>=Session.Catalog.Stars.Length) continue;
                var asset=Session.Catalog.Stars[index];var spec=asset.Spec;float x=left+i*(cardWidth+gap);
                var card=new Rect(x,top,cardWidth,cardHeight);
                var shade=new Rect(card.x+5,card.y+9,card.width,card.height);Fill(shade,new Color(0,0,0,.35f));
                Fill(card,new Color(.035f,.026f,.068f,.98f));
                DrawNode(new Vector2(card.center.x,top+74),new InventoryItem(-100-i,spec,new Cell(-1,-1)),spec.Kind==ItemKind.Planet ? 40 : 25+spec.Power*7);
                float column=card.width-2*inset;
                Text(x+inset,top+128,column,62,spec.Name,rewardTitle);
                Text(x+inset,top+186,column,26,"Редкость "+spec.Rarity+" / 5",centered);
                string copy=spec.Kind==ItemKind.Planet ? PlanetNeeds(spec)+"\n\n"+asset.Description : "Даёт "+spec.Attribute+" +"+spec.Power+".\n\n"+AttributeBonus(spec.Attribute,spec.Power);
                foreach(var attribute in overviewOrder) copy=copy.Replace("{"+attribute+"}",attribute.ToString());
                var content=new GUIContent(copy);
                var area=new Rect(x+inset,top+230,column,cardHeight-302);
                if(rewardCopy.CalcHeight(content,column)<=area.height) GUI.Label(area,content,rewardCopy);
                else
                {
                    float textWidth=column-22;
                    var page=new Rect(0,0,textWidth,Mathf.Ceil(rewardCopy.CalcHeight(content,textWidth))+2);
                    rewardScroll[i]=BeginOrganicScrollView(area,rewardScroll[i],page);
                    GUI.Label(page,content,rewardCopy);
                    GUI.EndScrollView();
                }
                if(Click(new Rect(x+inset,card.yMax-54,column,38),"Забрать",false,!chosen && RunDirector.Instance.Phase.Value==RunPhase.Sanctuary))
                { chosen=true;Player.TakeReward(index);developmentOpen=false;selected=-1; }
            }
        }
    }
}
