using Astral.Core;
using UnityEngine;

namespace Astral
{
    // Survives CombineDecoration, which destroys the render-part GameObjects.
    public sealed class WorldBiomePropStamp : MonoBehaviour
    {
        public BiomeId Biome;
        public string RequestedFamily, Family;
        public int GenerationToken;
        public Vector3 ObstacleHalfSize;
    }
}
