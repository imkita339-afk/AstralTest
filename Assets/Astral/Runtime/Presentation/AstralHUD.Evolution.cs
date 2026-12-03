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

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        bool evolutionReview;
        internal void DrawEvolutionForReview()
        {
            float scale=Mathf.Min(Screen.width/1440f,Screen.height/900f);
            var matrix=GUI.matrix;GUI.matrix=Matrix4x4.Scale(new Vector3(scale,scale,1));
            width=Screen.width/scale;height=Screen.height/scale;evolutionReview=true;
            DrawEvolutionModal();
            evolutionReview=false;GUI.matrix=matrix;
        }
#else
        const bool evolutionReview=false;
#endif
        void DrawEvolutionModal()
        {
            if(!EvolutionModalVisible && !evolutionReview) { evolutionShownAt=-1;return; }
            if(evolutionShownAt<0) evolutionShownAt=Time.unscaledTime;
            EnsureEvolutionStyles();
            float age=Time.unscaledTime-evolutionShownAt,appear=Gentle ? 1 : Mathf.SmoothStep(0,1,age/.45f);
            // A short arming delay so a held attack click cannot pick a branch by accident.
            bool armed=age>.6f && evolutionPickedTier<0;
            var before=GUI.color;
            Fill(new Rect(0,0,width,height),new Color(.02f,.015f,.045f,.8f*appear));
            int current=BuildWeaponTree(Player.Form.Value);
            int choices=0;foreach(var n in weaponTree) if(n.Available) choices++;
            GUI.color=before*new Color(1,1,1,appear);
            Text(0,30,width,56,"Эволюция оружия",evolutionTitle);
            Text(0,88,width,28,"Сейчас: "+CurrentWeaponName()+" · ступень "+Roman(Player.Evolution.Value)+
                (choices>1 ? ". Выбери ветку — выбор нельзя отменить, остальные закроются." : ". Следующая ступень готова."),centered);
            GUI.color=before;
            float treeW=Mathf.Min(1180,width-80);
            var area=new Rect(width*.5f-treeW*.5f,134,treeW,Mathf.Max(360,height-134-214));
            int picked=current>=0 ? DrawWeaponTree(area,TreeMode.Evolution,appear,armed) : -1;
            DrawWeaponTreeDetail(new Rect(area.x,area.yMax+8,area.width,96),appear);
            if(picked>=0 && weaponTree[picked].Pick!=null)
            {
                evolutionPickedTier=Player.Evolution.Value;evolutionPickedAt=Time.unscaledTime;evolutionModalOpen=false;
                weaponTree[picked].Pick();
                GameplayAudio.Play(GameSound.Inventory,Player.NetworkObjectId,Player.transform.position,true);
            }
            float footY=area.yMax+112;
            GUI.color=before*new Color(1,1,1,appear);
            Text(0,footY,width,26,"Подсвеченные ветки доступны сейчас. Выход с этажа откроется после выбора.",centered);
            if(Click(new Rect(width*.5f-110,footY+32,220,42),"Позже · Esc")) evolutionModalOpen=false;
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
