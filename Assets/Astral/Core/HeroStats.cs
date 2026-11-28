using System;

namespace Astral.Core
{
    // Personal attributes never enter the field graph, ports or planet requirements.
    [Serializable]
    public struct CombatStats
    {
        public const float StartingPoints=5;
        public float Gravis, Reson, Totum, Lux;

        public CombatStats(float gravis,float reson,float totum,float lux)
        {
            Gravis=gravis; Reson=reson; Totum=totum; Lux=lux;
        }

        public CombatStats(GraphResult field,float own=StartingPoints) : this(
            own+(field?[AttributeKind.Gravis]??0), own+(field?[AttributeKind.Reson]??0),
            own+(field?[AttributeKind.Totum]??0), own+(field?[AttributeKind.Lux]??0)) { }

        public float this[AttributeKind kind]
        {
            get
            {
                switch(kind)
                {
                    case AttributeKind.Gravis: return Gravis;
                    case AttributeKind.Reson: return Reson;
                    case AttributeKind.Totum: return Totum;
                    case AttributeKind.Lux: return Lux;
                    default: throw new ArgumentOutOfRangeException(nameof(kind));
                }
            }
        }
    }

    public static class GravihammerRules
    {
        public static float AttacksPerSecond(float reson) => .5f*(1+Math.Max(0,reson)/100);
        public static float Cost(bool upgraded) => upgraded ? 35 : 30;
        public const float SpinCostPerSecond=15,SpinMoveFactor=.65f,SpinHitInterval=.5f;
    }
}
