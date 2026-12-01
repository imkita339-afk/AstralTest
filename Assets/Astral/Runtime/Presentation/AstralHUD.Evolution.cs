using System;
using System.Collections.Generic;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    // Weapon evolution as its own modal: it opens when a cleared floor offers the next stage,
    // again on approach to the sealed exit (or E there), and offers every branch as a card.
    // The exit itself is sealed by the server until the step is taken (AstralPlayer.Evolution).
    public sealed partial class AstralHUD
    {
        struct EvolutionCard
        {
            public Texture Picture;
            public string Tier,Name,Caption,Detail;
            public Color Hue;
            public Action Pick;
        }

        bool evolutionModalOpen,evolutionNearPortal;
        int evolutionAutoKey=int.MinValue,evolutionPickedTier=-1;
        float evolutionShownAt=-1,evolutionPickedAt=-10;
        GUIStyle evolutionTitle,evolutionTier,evolutionName,evolutionCaption,evolutionDetail;
        readonly List<EvolutionCard> evolutionCards=new List<EvolutionCard>();

        bool EvolutionModalVisible => evolutionModalOpen && Player && Player.EvolutionPending && Player.PendingReward.Value==0 &&
            !adminOpen && !pauseOpen && !boardOpen && InventoryDepth<=0 && !WeaponChoiceOpen && (!menu || !menu.IsOpen);

        bool NearExit(float distance) => SectorWorld.Instance && Vector3.Distance(Player.transform.position,SectorWorld.Instance.PortalPosition)<distance;

        void TickEvolutionModal()
        {
            var run=RunDirector.Instance;
            if(!Player || !run || !run.IsSpawned || !Player.EvolutionPending)
            {
                evolutionModalOpen=false;evolutionNearPortal=false;evolutionPickedTier=-1;return;
            }
            // Forget a pick once the stage changed, or after a while if the server refused it.
            if(Player.Evolution.Value!=evolutionPickedTier || Time.unscaledTime-evolutionPickedAt>2) evolutionPickedTier=-1;
            // Open once per offered stage, and again every time the player walks up to the sealed exit.
            int key=run.Floor.Value.Revision*8+Player.Evolution.Value;
            if(key!=evolutionAutoKey) { evolutionAutoKey=key;evolutionModalOpen=true; }
            bool near=NearExit(5);
            if(near && !evolutionNearPortal) evolutionModalOpen=true;
            evolutionNearPortal=near;
            if(near && Input.GetKeyDown(KeyCode.E) && !CapturesInput) evolutionModalOpen=true;
        }

        // Called from the sanctuary prompt: replaces "exit open" while any evolution is pending.
        bool DrawEvolutionGatePrompt()
        {
            var run=RunDirector.Instance;
            if(run.RewardsPending || !run.FloorCleared || !AstralPlayer.AnyEvolutionPending || !NearExit(5)) return false;
            bool mine=Player.EvolutionPending;
            Fill(new Rect(430,170,580,139),panel);
            Fill(new Rect(430,170,580,2),WithAlpha(WeaponHue(Player.Form.Value),.8f));
            Text(454,185,535,42,"Выход запечатан",heading);
            Text(454,236,535,56,mine ? "Сначала выбери эволюцию оружия. E — открыть выбор." : "Союзник выбирает эволюцию оружия. Выход откроется после выбора.",body);
            return true;
        }

        string CurrentWeaponName()
        {
            int tier=Player.Evolution.Value;
            if(Player.HasSword) return StageName(AstralPlayer.SwordTierLabel(tier));
            if(Player.HasFirearm) return tier>=3 ? Player.Gun.Name : tier==2 ? "Карабин · "+FirearmRules.TuningName(Player.GunTuning.Value) : "Карабин";
            if(Player.HasImprint) return StageName(Player.ImprintLabel);
            if(Player.Form.Value==WeaponForm.Heavy) return Player.HammerBranchName;
            var weapon=Session.Catalog.Weapon(Player.Form.Value);
            return weapon ? weapon.DisplayName : "Оружие";
        }

        void BuildEvolutionCards()
        {
            evolutionCards.Clear();
            int tier=Player.Evolution.Value;
            void Add(Texture picture,string stage,string name,string caption,string detail,Color hue,Action pick) =>
                evolutionCards.Add(new EvolutionCard{Picture=picture,Tier=stage,Name=name,Caption=caption,Detail=detail,Hue=hue,Pick=pick});
            if(Player.HasSword)
            {
                string next=AstralPlayer.SwordTierLabel(tier+1);
                Add(WeaponPortraits.Sword(Player.Blade,tier+1),Roman(tier+1)+" · следующая ступень",StageName(next),
                    tier+1>=3 ? "Телепорт, затем Тень" : "Рывки сквозь врагов",
                    tier+1>=3 ? "ПКМ — телепорт сквозь врагов. Через секунду Тень повторит твою серию ударов."
                              : "Удерживай ПКМ — серия до трёх рывков. Каждый стоит 40 Потока и рассекает врагов на пути.",
                    SwordHue,Player.AdvanceSword);
                return;
            }
            if(Player.HasFirearm)
            {
                if(tier==1)
                    foreach(var tuning in new[]{FirearmTuning.Brace,FirearmTuning.Maneuver,FirearmTuning.Close})
                    {
                        var model=FirearmRules.ModelFor(3,tuning);var family=FirearmRules.RoundFor(2,tuning);var chosen=tuning;
                        Add(WeaponPortraits.Firearm(model),"II · ведёт к «"+FirearmRules.For(model).Name+"»",FirearmRules.TuningName(tuning),
                            "Снаряд: "+FirearmRules.RoundName(family),FirearmRules.TuningHint(tuning)+"\n"+FirearmRules.RoundHint(family),
                            FirearmRules.Tint(model),()=>Player.ChooseFirearmTuning(chosen));
                    }
                else
                {
                    var model=FirearmRules.ModelFor(3,Player.GunTuning.Value);var family=FirearmRules.RoundFor(3,Player.GunTuning.Value);
                    Add(WeaponPortraits.Firearm(model),"III · пробудить",FirearmRules.For(model).Name,"Снаряд: "+FirearmRules.RoundName(family),
                        FirearmRules.RoundHint(family),FirearmRules.Tint(model),Player.MasterWeapon);
                }
                return;
            }
            if(Player.HasImprint)
            {
                if(tier==1)
                {
                    Add(WeaponPortraits.Imprint(Player.ImprintSpec,2,ImprintBranch.Threshold),"II · мобильность","Порог","Линия ускоряет союзников",
                        "ПКМ — линия: союзник при пересечении получает +25% скорости. Ведёт к «Переходу»: парные проходы до 7 м.",
                        ImprintHue,()=>Player.ChooseImprintBranch(ImprintBranch.Threshold));
                    Add(WeaponPortraits.Imprint(Player.ImprintSpec,2,ImprintBranch.Decoy),"II · обман","Муляж","Враги бьют по копии героя",
                        "ПКМ — муляж: два ближайших врага бьют по нему. Ведёт к «Маскараду»: цепочка муляжей.",
                        ImprintHue,()=>Player.ChooseImprintBranch(ImprintBranch.Decoy));
                }
                else
                {
                    var path=Player.ImprintPath.Value;
                    Add(WeaponPortraits.Imprint(Player.ImprintSpec,3,path),"III · пробудить",StageName(AstralPlayer.ImprintStageLabel(3,path)),
                        path==ImprintBranch.Threshold ? "Парный проход" : "Запасной муляж",
                        path==ImprintBranch.Threshold ? "ПКМ дважды — парный проход до 7 м. E у печати — перенос." : "ПКМ — муляж, второй ПКМ — запасной муляж в 4 м.",
                        ImprintHue,Player.MasterWeapon);
                }
                return;
            }
            if(Player.Form.Value==WeaponForm.Heavy)
            {
                var spec=Player.HammerSpec;
                if(tier==1)
                {
                    Add(WeaponPortraits.Hammer(spec,HammerBranch.ChargedThrow,HammerMastery.None),"II · бросок","Бумеранг","Заряженный бросок с возвратом",
                        "Молот летит по дуге и возвращается в руку. Ведёт к «Взрыву в полёте» или «Рикошету».",
                        HammerHue,()=>Player.ChooseHammerBranch(HammerBranch.ChargedThrow));
                    Add(WeaponPortraits.Hammer(spec,HammerBranch.Axe,HammerMastery.None),"II · сила","Топор","Больший размах и круговой удар",
                        "Широкие тяжёлые взмахи вокруг героя. Ведёт к «Вращению».",
                        HammerHue,()=>Player.ChooseHammerBranch(HammerBranch.Axe));
                }
                else if(Player.HammerIsAxe)
                    Add(WeaponPortraits.Hammer(spec,HammerBranch.Axe,HammerMastery.Spin),"III · пробудить","Вращение","Держи ПКМ — вихрь ударов",
                        "Пока ПКМ зажата, топор вращается вокруг героя и бьёт всех рядом.",HammerHue,()=>Player.ChooseHammerMastery(HammerMastery.Spin));
                else
                {
                    Add(WeaponPortraits.Hammer(spec,HammerBranch.ChargedThrow,HammerMastery.Airburst),"III · пробудить","Взрыв в полёте","ПКМ в полёте — взрыв",
                        "Повторный ПКМ, пока молот летит, взрывает его и задевает врагов вокруг.",HammerHue,()=>Player.ChooseHammerMastery(HammerMastery.Airburst));
                    Add(WeaponPortraits.Hammer(spec,HammerBranch.ChargedThrow,HammerMastery.Ricochet),"III · пробудить","Рикошет ×4","До четырёх целей за бросок",
                        "Брошенный молот отскакивает от врага к врагу — до четырёх целей.",HammerHue,()=>Player.ChooseHammerMastery(HammerMastery.Ricochet));
                }
                return;
            }
            Color hue=WeaponHue(Player.Form.Value);
            if(tier==1)
            {
                Add(null,"II · техника","Прямой удар","Опора на Gravis","Удары усиливаются от Gravis. Надёжный прямой урон.",hue,()=>Player.ChooseTechnique(WeaponTechnique.Strike));
                Add(null,"II · техника","Фокусировка","Опора на Lux","Удары усиливаются от Lux и Потока.",hue,()=>Player.ChooseTechnique(WeaponTechnique.Focus));
                Add(null,"II · техника","Распад","Lux, урон со временем","Удары оставляют на враге распад, который наносит урон со временем.",hue,()=>Player.ChooseTechnique(WeaponTechnique.Decay));
            }
            else Add(null,"III · пробудить","Пробуждённая техника","Усиленная атака","ПКМ — усиленная атака за 24 Потока.",hue,Player.MasterWeapon);
        }

        void EnsureEvolutionStyles()
        {
            if(evolutionTitle!=null) return;
            evolutionTitle=new GUIStyle(heading){fontSize=40,alignment=TextAnchor.MiddleCenter};
            evolutionTier=new GUIStyle(small){fontSize=14,fontStyle=FontStyle.Bold,alignment=TextAnchor.MiddleCenter,wordWrap=false};
            evolutionName=new GUIStyle(heading){fontSize=25,alignment=TextAnchor.UpperCenter,wordWrap=true};
            evolutionCaption=new GUIStyle(small){fontSize=15,fontStyle=FontStyle.Bold,alignment=TextAnchor.UpperCenter,wordWrap=true};
            evolutionDetail=new GUIStyle(small){fontSize=15,alignment=TextAnchor.UpperCenter,wordWrap=true};
        }

        void DrawEvolutionModal()
        {
            if(!EvolutionModalVisible) { evolutionShownAt=-1;return; }
            if(evolutionShownAt<0) evolutionShownAt=Time.unscaledTime;
            EnsureEvolutionStyles();
            BuildEvolutionCards();
            if(evolutionCards.Count==0) return;
            float age=Time.unscaledTime-evolutionShownAt,appear=Gentle ? 1 : Mathf.SmoothStep(0,1,age/.45f);
            // A short arming delay so a held attack click cannot pick a branch by accident.
            bool armed=age>.6f && evolutionPickedTier<0;
            var before=GUI.color;
            Fill(new Rect(0,0,width,height),new Color(.02f,.015f,.045f,.8f*appear));
            int count=evolutionCards.Count;
            float gap=24,cardW=Mathf.Min(300,(width-80-gap*(count-1))/count),cardH=430;
            float total=count*cardW+(count-1)*gap,x0=width*.5f-total*.5f,y0=height*.5f-cardH*.5f+30;
            GUI.color=before*new Color(1,1,1,appear);
            Text(0,y0-132,width,56,"Эволюция оружия",evolutionTitle);
            Text(0,y0-74,width,28,"Сейчас: "+CurrentWeaponName()+" · ступень "+Roman(Player.Evolution.Value)+
                (count>1 ? ". Выбери одну ветку — выбор нельзя отменить." : ". Следующая ступень готова."),centered);
            for(int i=0;i<count;i++)
            {
                var c=evolutionCards[i];
                float rise=Gentle ? 0 : (1-Mathf.SmoothStep(0,1,(age-.07f*i)/.4f))*26;
                var card=new Rect(x0+i*(cardW+gap),y0+rise,cardW,cardH);
                bool over=armed && card.Contains(Event.current.mousePosition);
                float lift=over ? 1 : 0;
                var shown=new Rect(card.x,card.y-lift*6,card.width,card.height);
                art.DrawPanel(new Rect(shown.x-6,shown.y-6,shown.width+12,shown.height+12),new Color(1,1,1,.95f*appear));
                Fill(new Rect(shown.x,shown.y,shown.width,shown.height*.45f),WithAlpha(c.Hue,(.05f+.07f*lift)*appear));
                Vector2 emblem=new Vector2(shown.center.x,shown.y+104);
                float pulse=Gentle ? 1 : 1+.06f*Mathf.Sin(Time.unscaledTime*2.2f+i);
                HaloAt(emblem,170*pulse*(1+.15f*lift),WithAlpha(c.Hue,(.5f+.35f*lift)*appear));
                SoftRingAt(emblem,52+5*lift,WithAlpha(c.Hue,.6f*appear));
                if(!Gentle) SpikesAt(emblem,130,Time.unscaledTime*12+i*30,new Color(1,1,1,(.25f+.3f*lift)*appear));
                if(c.Picture)
                {
                    float w=shown.width-12;
                    GUI.DrawTexture(new Rect(shown.center.x-w*.5f,emblem.y-w/3.2f,w,w/1.6f),c.Picture,ScaleMode.ScaleToFit,true);
                }
                else GUI.Label(new Rect(emblem.x-50,emblem.y-28,100,56),c.Tier.Substring(0,c.Tier.IndexOf(' ')>0 ? c.Tier.IndexOf(' ') : c.Tier.Length),evolutionTitle);
                var tierColor=GUI.color;GUI.color=tierColor*WithAlpha(Color.Lerp(c.Hue,Color.white,.3f),1);
                GUI.Label(new Rect(shown.x+10,shown.y+196,shown.width-20,22),c.Tier,evolutionTier);
                GUI.color=tierColor;
                GUI.Label(new Rect(shown.x+14,shown.y+220,shown.width-28,36),c.Name,evolutionName);
                GUI.color=tierColor*WithAlpha(Color.Lerp(c.Hue,Color.white,.45f),1);
                GUI.Label(new Rect(shown.x+16,shown.y+258,shown.width-32,40),c.Caption,evolutionCaption);
                GUI.color=tierColor;
                GUI.Label(new Rect(shown.x+18,shown.y+300,shown.width-36,82),c.Detail,evolutionDetail);
                Fill(new Rect(shown.x+18,shown.yMax-50,shown.width-36,1),WithAlpha(c.Hue,(.35f+.5f*lift)*appear));
                string footer=!armed ? "…" : over ? "Нажми, чтобы выбрать" : "Выбрать";
                GUI.Label(new Rect(shown.x+10,shown.yMax-44,shown.width-20,32),footer,centered);
                Outline(shown,WithAlpha(c.Hue,(.3f+.55f*lift)*appear),over ? 1.5f : 1);
                if(armed && appear>.6f && GUI.Button(card,GUIContent.none,GUIStyle.none))
                {
                    evolutionPickedTier=Player.Evolution.Value;evolutionPickedAt=Time.unscaledTime;evolutionModalOpen=false;
                    c.Pick();
                    GameplayAudio.Play(GameSound.Inventory,Player.NetworkObjectId,Player.transform.position,true);
                }
            }
            float footY=y0+cardH+22;
            Text(0,footY,width,26,"Выход с этажа откроется после выбора.",centered);
            if(Click(new Rect(width*.5f-110,footY+34,220,42),"Позже · Esc")) evolutionModalOpen=false;
            GUI.color=before;
        }

        // Esc closes the modal first; the exit stays sealed, so "later" never means "skipped".
        bool CloseEvolutionModal()
        {
            if(!EvolutionModalVisible) return false;
            evolutionModalOpen=false;return true;
        }
    }
}
