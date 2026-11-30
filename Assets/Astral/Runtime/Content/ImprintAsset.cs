using UnityEngine;

namespace Astral
{
    // Печатник: a hand engraver that stamps seals onto the ground. One model per stage.
    [CreateAssetMenu(menuName="Astral/Imprint")]
    public sealed class ImprintAsset : WeaponAsset
    {
        public GameObject ImprintModel, ThresholdModel, PassageModel, DecoyModel, MasqueradeModel;
        public Material Finish;
        [Header("I · Печатник")]
        [Min(.1f)] public float SealRange = 5, SealArming = .35f, SealLifetime = 4, SealRadius = 1.25f;
        [Header("II · Порог / III · Переход")]
        [Min(1)] public float LineRange = 6, LineLength = 4.5f, LineLifetime = 4, HasteBonus = .25f, HasteSeconds = 1.5f, LineCost = 18, LineCooldown = 7;
        [Min(1)] public float GateRange = 7, GateLifetime = 5, GatePairWindow = 4, GateCost = 26, GateCooldown = 10;
        [Header("II · Муляж / III · Маскарад")]
        [Min(1)] public float DecoyRange = 6, DecoyLifetime = 2, DecoyLure = 3, DecoyCost = 20, DecoyCooldown = 8;
        [Min(1)] public float BackupRange = 4, ChainLifetime = 3.5f, MasqueradeCost = 26, MasqueradeCooldown = 10;
    }
}
