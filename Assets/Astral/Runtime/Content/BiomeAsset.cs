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
        [Header("Liquid")]
        [Tooltip("How far the liquid surface sits below the lowest point of its shore, metres.")]
        [Range(0,1)] public float LiquidLevel=.12f;
        [Tooltip("Depth of the liquid at the middle of a pool, metres (0 = this biome has no liquid).")]
        [Range(0,1.5f)] public float LiquidDepth=.5f;
        [Tooltip("Pools per ordinary room.")]
        [Range(0,3)] public int LiquidPools=1;
        public Color LiquidColor=new Color(.3f,.5f,.6f,.8f),LiquidGlow=new Color(.5f,.8f,1,1);
        [HideInInspector] public int ReferenceArtVersion;
        [TextArea] public string Description;
    }
}
