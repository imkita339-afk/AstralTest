using UnityEngine;

namespace Astral
{
    [CreateAssetMenu(menuName="Astral/One-handed sword")]
    public sealed class SwordAsset : WeaponAsset
    {
        public GameObject SwordModel, KatanaModel, ScabbardModel, ShadowKatanaModel;
        [Min(0)] public float ThrustBaseDamage = 32;
        [Min(.1f)] public float SwordChargeTime = .90f, KatanaChargeTime = .48f;
        [Min(.1f)] public float LungeDistance = 2.75f;
        [Min(0)] public float SwordSpecialCost = 24;
    }
}
