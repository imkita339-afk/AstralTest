using System;
using UnityEngine;

namespace Astral
{
    [Serializable] public sealed class RunStage
    {
        public BiomeAsset Biome;
        public bool EndBoss;
    }
    [CreateAssetMenu(menuName="Astral/Run definition")]
    public sealed class RunDefinition : ScriptableObject
    {
        public BiomeAsset[] StartingBiomes;
        // Each entry is another two-floor stage before the standard route ends.
        public RunStage[] FollowingStages=Array.Empty<RunStage>();
    }
}
