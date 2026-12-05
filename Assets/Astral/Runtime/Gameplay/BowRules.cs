using Astral.Core;
using UnityEngine;

namespace Astral
{
    // Every node of the bow line. The carbine (WeaponForm.Firearm) is the third stage II choice of the bow.
    //   I Star -> II Volley  -> III Well · Chase
    //          -> II Hail    -> III Barrier · Glade
    //          -> II Карабин -> III Сингулярность · Шквал · Картечь (FirearmRules)
    public enum BowStage : byte { Star, Volley, Hail, Barrier, Well, Chase, Glade }
    // What a mark on an enemy means for the owner's next shots.
    public enum WeaponMarkKind : byte { None, Beacon, Chase, Comet }
    public enum BowZoneKind : byte { Hail, Barrier, Glade }

    // Numbers: Docs/Concepts/Weapons/Shield-Twin-Bow-v1/BALANCE.md and Weapon-Variants-v2/BALANCE.md.
    public static class BowRules
    {
        static FirearmSpec Spec(string name,DamageFormula shot,float interval) => new FirearmSpec(name,7,shot,interval,1.35f,22,32,.6f);
        static readonly FirearmSpec Star=Spec("Звёздный лук",new DamageFormula(13,gravis:.6f,reson:.4f),.52f);
        static readonly FirearmSpec Volley=Spec("Тройной залп",new DamageFormula(13,gravis:.6f,reson:.4f),.72f);
        static readonly FirearmSpec Hail=Spec("Созвездный град",new DamageFormula(15,gravis:.6f,reson:.4f),.52f);
        static readonly FirearmSpec Barrier=Spec("Заграждение",new DamageFormula(19,gravis:.7f,reson:.5f),.52f);
        static readonly FirearmSpec Well=Spec("Колодец",new DamageFormula(19,gravis:.7f,reson:.5f),.52f);
        static readonly FirearmSpec Chase=Spec("Погоня",new DamageFormula(19,gravis:.7f,reson:.5f),.52f);
        static readonly FirearmSpec Glade=Spec("Просвет",new DamageFormula(19,gravis:.7f,reson:.5f),.52f);

        // A half-drawn string: the arrow keeps this share of its damage, speed and reach.
        public const float WeakDamage=.35f,WeakSpeed=.5f,FullDraw=.97f,DrawMove=.82f;
        // Volley: the side arrows leave at ±7°. A new target takes 75%, one already hit by this volley 45%.
        public const float VolleyAngle=7,VolleySide=.75f,VolleyRepeat=.45f/VolleySide;
        public const float BeaconCost=18,BeaconCooldown=6,BeaconTime=6,BeaconTurn=300,BeaconCone=75,BeaconRange=26;
        public const float ZoneReach=18,ZoneDelay=.45f,WaveStep=.2f;
        public const int ZoneWaves=3,HailArrows=3;
        public const float HailRadius=2.5f,HailCost=28,HailCooldown=7.5f;
        public const float BarrierLength=8,BarrierWidth=1.6f,BarrierCost=28,BarrierCooldown=8,BarrierLinger=1.4f,BarrierSlow=.3f,BarrierSlowTime=.8f;
        public const float GladeRadius=2.2f,GladeTime=5,GladeStep=.5f,GladeSpeed=3.4f,GladeSeek=16,GladeCost=30,GladeCooldown=11;
        public const float WellCost=28,WellCooldown=9,WellTime=2.6f,WellLift=15f,WellInterval=.24f,WellSpread=2.2f;
        public const int WellShots=3,WellRays=3;
        public const float ChaseCost=16,ChaseCooldown=7,ChaseTime=4,ChaseRange=30;
        public const int ChaseArrows=6;
        public static readonly DamageFormula HailWave=new DamageFormula(9,gravis:.4f,lux:.4f);
        public static readonly DamageFormula GladeWave=new DamageFormula(5,gravis:.25f,lux:.25f);
        public static readonly DamageFormula WellRay=new DamageFormula(8,gravis:.35f,reson:.25f);

        public static FirearmSpec For(BowStage stage) => stage switch
        {
            BowStage.Volley => Volley, BowStage.Hail => Hail, BowStage.Barrier => Barrier, BowStage.Well => Well,
            BowStage.Chase => Chase, BowStage.Glade => Glade, _ => Star
        };
        public static string Name(BowStage stage) => For(stage).Name;
        public static int Tier(BowStage stage) => stage==BowStage.Star ? 1 : stage==BowStage.Volley || stage==BowStage.Hail ? 2 : 3;
        public static BowStage Parent(BowStage stage) => stage switch
        {
            BowStage.Well or BowStage.Chase => BowStage.Volley,
            BowStage.Barrier or BowStage.Glade => BowStage.Hail,
            _ => BowStage.Star
        };
        public static bool ShootsVolley(BowStage stage) => stage==BowStage.Volley || Parent(stage)==BowStage.Volley;
        public static string Label(BowStage stage) => (Tier(stage)==3 ? "III · " : Tier(stage)==2 ? "II · " : "I · ")+Name(stage);
        public static float SpecialCost(BowStage stage) => stage switch
        {
            BowStage.Volley => BeaconCost, BowStage.Hail => HailCost, BowStage.Barrier => BarrierCost, BowStage.Well => WellCost,
            BowStage.Chase => ChaseCost, BowStage.Glade => GladeCost, _ => 0
        };
        public static float SpecialCooldown(BowStage stage) => stage switch
        {
            BowStage.Volley => BeaconCooldown, BowStage.Hail => HailCooldown, BowStage.Barrier => BarrierCooldown, BowStage.Well => WellCooldown,
            BowStage.Chase => ChaseCooldown, BowStage.Glade => GladeCooldown, _ => 0
        };
        // Aimed at the ground: hold the right button to place, release to cast.
        public static bool Zoned(BowStage stage) => stage==BowStage.Hail || stage==BowStage.Barrier || stage==BowStage.Glade;
        public static BowZoneKind Zone(BowStage stage) => stage==BowStage.Barrier ? BowZoneKind.Barrier : stage==BowStage.Glade ? BowZoneKind.Glade : BowZoneKind.Hail;
        public static string SpecialName(BowStage stage) => stage switch
        {
            BowStage.Volley => "Маячок", BowStage.Hail => "Град стрел", BowStage.Barrier => "Полоса града", BowStage.Well => "Взлёт",
            BowStage.Chase => "Наперерез", BowStage.Glade => "Преследующий град", _ => ""
        };
        public static string Caption(BowStage stage) => stage switch
        {
            BowStage.Volley => "Три стрелы и маячок",
            BowStage.Hail => "Град стрел в круге 5 м",
            BowStage.Barrier => "Полоса града замедляет",
            BowStage.Well => "Взлёт и три залпа лучей",
            BowStage.Chase => "Шесть стрел при рывке",
            BowStage.Glade => "Град преследует врагов",
            _ => "Натяни и отпусти тетиву"
        };
        public static string Detail(BowStage stage) => stage switch
        {
            BowStage.Volley => "ЛКМ — три стрелы веером. ПКМ — маячок: если он прикрепился к врагу, стрелы летят к нему.",
            BowStage.Hail => "ЛКМ — выстрел с натяжением. ПКМ — выбери круг 5 м, отпусти: на него упадут три волны стрел.",
            BowStage.Barrier => "ПКМ — град длинной полосой поперёк прицела. Полоса остаётся на земле и замедляет врагов на 30%.",
            BowStage.Well => "ЛКМ — три стрелы веером. ПКМ поднимает тебя в воздух и даёт три выстрела тройным лучом.",
            BowStage.Chase => "ЛКМ — три стрелы веером. Стрела на ПКМ отмечает до шести врагов на 4 с. Рывок делит шесть стрел между отмеченными целями. Попадание по своей цели возвращает рывок.",
            BowStage.Glade => "ПКМ — град стрел 5 секунд медленно преследует ближайших врагов.",
            _ => "Удерживай ЛКМ, чтобы натянуть тетиву, и отпусти для выстрела. Полное натяжение — полный урон и дальность."
        };
        public static Color Tint(BowStage stage) => stage switch
        {
            BowStage.Volley => new Color(.82f,.68f,1),
            BowStage.Hail => new Color(.36f,.78f,1),
            BowStage.Barrier => new Color(1,.68f,.26f),
            BowStage.Well => new Color(.8f,.42f,1),
            BowStage.Chase => new Color(.3f,.95f,.78f),
            BowStage.Glade => new Color(.5f,.72f,1),
            _ => new Color(.62f,.52f,1)
        };
    }
}
