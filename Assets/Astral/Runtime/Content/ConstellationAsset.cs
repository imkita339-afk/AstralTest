using Astral.Core;
using UnityEngine;

namespace Astral
{
    [CreateAssetMenu(menuName = "Astral/Constellation")]
    public sealed class ConstellationAsset : ScriptableObject
    {
        public ConstellationSpec Spec = new ConstellationSpec();
        [TextArea] public string Description;
    }
}
