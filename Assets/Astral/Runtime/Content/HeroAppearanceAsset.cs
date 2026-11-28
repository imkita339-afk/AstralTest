using UnityEngine;

namespace Astral
{
    [CreateAssetMenu(menuName="Astral/Hero appearance")]
    public sealed class HeroAppearanceAsset : ScriptableObject
    {
        [Header("Идентичность героя")]
        public Color CoreColor=new Color(.013f,.007f,.038f);
        public Color NebulaColor=new Color(.35f,.10f,.8f);
        public Color RimColor=new Color(.55f,.3f,1);
        public Color EyeColor=new Color(1,.91f,1);
        [Range(0,.5f)] public float BuildTintInfluence=.18f;
        public Color GravisTint=new Color(1,.6f,.22f),LuxTint=new Color(.64f,.4f,1),ResonTint=new Color(.23f,.85f,1),TotumTint=new Color(1,.4f,.65f);
        [Header("Размер и движение — только визуальные")]
        [Range(.8f,1.5f)] public float Scale=1;
        [Range(0,.15f)] public float BobHeight=.035f;
        [Range(.1f,2)] public float CloudSpeed=.6f;
        [Range(0,320)] public int DustBudget=190;
        [Range(.5f,2)] public float OrbitSize=1;
        [Header("Инерция шлейфа")]
        [Range(.04f,.35f)] public float TrailSoftness=.14f;
        [Range(.05f,.25f)] public float TrailSpacing=.105f;
        [Range(0,1)] public float TrailStretch=.45f;
        [Header("Материалы — сохраняют шейдеры в сборке")]
        public Material BodyMaterial,CloudMaterial,OrbitMaterial,EyeMaterial;
        public Color TintFor(Astral.Core.AttributeKind attribute)
        {
            switch(attribute) { case Astral.Core.AttributeKind.Gravis:return GravisTint;case Astral.Core.AttributeKind.Reson:return ResonTint;case Astral.Core.AttributeKind.Totum:return TotumTint;default:return LuxTint; }
        }
    }
}
