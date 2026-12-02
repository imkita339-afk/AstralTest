using System;

namespace Astral.Core
{
    // The coefficients are HP per attribute point. A move can use any subset of the four.
    public readonly struct DamageFormula
    {
        public readonly float Base;
        readonly float gravis, reson, totum, lux;

        public DamageFormula(float baseDamage, float gravis=0, float reson=0, float totum=0, float lux=0)
        {
            Base=baseDamage;
            this.gravis=gravis;
            this.reson=reson;
            this.totum=totum;
            this.lux=lux;
        }

        public float Evaluate(CombatStats stats) =>
            Base + gravis*stats.Gravis + reson*stats.Reson + totum*stats.Totum + lux*stats.Lux;

        public float Contribution(AttributeKind attribute, float points)
        {
            switch(attribute)
            {
                case AttributeKind.Gravis: return gravis*points;
                case AttributeKind.Reson: return reson*points;
                case AttributeKind.Totum: return totum*points;
                case AttributeKind.Lux: return lux*points;
                default: throw new ArgumentOutOfRangeException(nameof(attribute));
            }
        }

        public DamageFormula Scaled(float factor) =>
            new DamageFormula(Base*factor, gravis*factor, reson*factor, totum*factor, lux*factor);
    }

    public static class CombatDamage
    {
        public const string DisplayFormat="0.###";

        public static DamageFormula Weapon(float baseDamage, WeaponTechnique technique, bool alternate=false)
        {
            float perPoint=baseDamage*StarProgression.DamagePerPoint;
            var formula=technique==WeaponTechnique.Strike
                ? new DamageFormula(baseDamage, gravis:perPoint)
                : new DamageFormula(baseDamage, lux:perPoint);
            float impact=technique==WeaponTechnique.Decay ? .65f : 1;
            return formula.Scaled(impact*(alternate ? 2.2f : 1));
        }

        public const int DecayMaxStacks=3;
        public const float DecayInterval=.5f, DecayDuration=4;
        // Preserve the original 3 HP per stack at starting Lux, using the weapon's Lux curve.
        public static readonly DamageFormula DecayTick=Weapon(3/(1+CombatStats.StartingPoints*StarProgression.DamagePerPoint), WeaponTechnique.Focus);

        public static DamageFormula HammerOrdinary(bool axe) =>
            new DamageFormula(axe ? 25 : 20, gravis:.5f, reson:.5f);
        public static DamageFormula HammerSpecial(bool axe) =>
            new DamageFormula(axe ? 40 : 30, gravis:1/1.5f, reson:1/1.5f);
        public static readonly DamageFormula FallingHammer=new DamageFormula(30, gravis:1, reson:1);
        public static readonly DamageFormula Boomerang=new DamageFormula(30, gravis:1/1.5f, lux:1/1.5f, reson:1);
        public static readonly DamageFormula Airburst=new DamageFormula(0, gravis:2, lux:2);
        public static readonly DamageFormula SpinTick=HammerSpecial(true).Scaled(GravihammerRules.SpinHitInterval);

        public static DamageFormula Mars(float spearBase) =>
            new DamageFormula(spearBase, gravis:spearBase*StarProgression.DamagePerPoint);
        public static readonly DamageFormula VenusAndNeptune=new DamageFormula(0, lux:1.5f);
        public static readonly DamageFormula Earth=new DamageFormula(0, gravis:1/2.3f, reson:1/2.3f, totum:1/2.3f, lux:1/2.3f);
        public static readonly DamageFormula Pluto=new DamageFormula(0, gravis:.5f, lux:.5f);

        // The card's existing hit is the reference at 5/5/5/5. Each coefficient is the
        // fraction of the move's fixed base added per point of the corresponding stat.
        public static DamageFormula Enemy(float startingHit,CombatStats scaling)
        {
            float total=scaling.Gravis+scaling.Reson+scaling.Totum+scaling.Lux;
            float baseDamage=startingHit/(1+CombatStats.StartingPoints*total);
            return new DamageFormula(baseDamage, gravis:baseDamage*scaling.Gravis, reson:baseDamage*scaling.Reson,
                totum:baseDamage*scaling.Totum, lux:baseDamage*scaling.Lux);
        }

        public static bool TryPlanet(ItemSpec item,out DamageFormula formula)
        {
            if(item.Planet!=null && (item.Planet.GravisDamage>0 || item.Planet.LuxDamage>0))
            {
                formula=new DamageFormula(0,gravis:item.Planet.GravisDamage,lux:item.Planet.LuxDamage);
                return true;
            }
            switch(item.Id)
            {
                case "mars": formula=Mars(item.Planet.Damage); return true;
                case "venus":
                case "neptune": formula=VenusAndNeptune; return true;
                case "earth": formula=Earth; return true;
                case "pluto": formula=Pluto; return true;
                default: formula=default; return false;
            }
        }

        // Use the falling hero's Totum-scaled maximum health. The starting 120 HP costs 25.
        public static float VoidFall(float maximumHealth) => maximumHealth * (25f / 120f);

        public static float HealthAfterHit(float health, float amount, float reduction=0)
        {
            if(!float.IsFinite(amount) || amount<=0 || !float.IsFinite(reduction)) return health;
            return Math.Max(0, health-amount*(1-Math.Clamp(reduction,0,1)));
        }
    }
}
