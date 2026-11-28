using Astral.Core;
using UnityEngine;

namespace Astral
{
    [CreateAssetMenu(menuName = "Astral/Weapon evolution")]
    public class WeaponAsset : ScriptableObject
    {
        public WeaponForm Form;
        public string DisplayName = "Осколок ядра";
        [Min(1)] public float Damage = 18;
        [Min(.1f)] public float Interval = .55f;
        [Min(1)] public float Range = 4.5f;
        [Range(10,180)] public float Arc = 100;
        [Min(0)] public float FlowCost;
        [Min(0)] public float BlockReduction = .35f;
        [Min(.05f)] public float ParryWindow = .16f;
        public int UnlockVictories;
        [TextArea] public string Description;
    }
}
