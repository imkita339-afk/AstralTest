namespace Astral.Core
{
    public readonly struct HeroBuildAccent
    {
        public readonly AttributeKind Dominant;
        public readonly bool PlanetActive;

        public HeroBuildAccent(AttributeKind dominant, bool planetActive)
        {
            Dominant = dominant;
            PlanetActive = planetActive;
        }

        public static HeroBuildAccent From(GraphResult build)
        {
            var dominant = AttributeKind.Lux;
            float best = 0;
            for (int i = 0; i < build.Attributes.Length; i++)
            {
                if (build.Attributes[i] <= best) continue;
                best = build.Attributes[i];
                dominant = (AttributeKind)i;
            }
            return new HeroBuildAccent(dominant, build.ActivePlanets.Count > 0);
        }
    }
}
