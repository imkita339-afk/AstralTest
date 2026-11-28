using System.Collections.Generic;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    internal sealed class FootstepSurface : MonoBehaviour
    {
        internal GameSound Finish = GameSound.StepStone;
        GameSound pathFinish;
        List<int> triangles;
        List<Color> terrainColors;

        internal void SetTerrain(BiomeId biome, List<int> indices, List<Color> colors)
        {
            if (biome == BiomeId.StarCemetery) return;
            Finish = biome == BiomeId.Mycelium ? GameSound.StepSpore : GameSound.StepStone;
            pathFinish = biome == BiomeId.Mycelium ? GameSound.StepStone : GameSound.StepMetal;
            triangles = indices;
            terrainColors = colors;
        }

        internal GameSound SoundAt(RaycastHit hit)
        {
            int first = hit.triangleIndex * 3;
            if (triangles == null || first < 0 || first + 2 >= triangles.Count) return Finish;
            // The terrain shader blends its path finish using the same vertex colour.
            Vector3 weights = hit.barycentricCoordinate;
            float path = terrainColors[triangles[first]].g * weights.x
                       + terrainColors[triangles[first + 1]].g * weights.y
                       + terrainColors[triangles[first + 2]].g * weights.z;
            return path >= .5f ? pathFinish : Finish;
        }
    }
}
