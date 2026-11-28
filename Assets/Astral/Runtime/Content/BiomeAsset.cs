using Astral.Core;
using UnityEngine;

namespace Astral
{
    [CreateAssetMenu(menuName="Astral/Biome")]
    public sealed class BiomeAsset : ScriptableObject
    {
        public BiomeId Id;
        public string DisplayName;
        public Color Ground, Structure, Accent, Fog;
        public EnemyAsset[] Enemies;
        [Header("Landscape")]
        [Range(.2f,1.5f)] public float ReliefScale=1;
        [Range(6,20)] public float BoundaryHeight=14;
        public Material TerrainMaterial,BoundaryMaterial;
        [HideInInspector] public int ReferenceArtVersion;
        [TextArea] public string Description;
    }
}
