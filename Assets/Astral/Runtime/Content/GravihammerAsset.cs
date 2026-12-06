using UnityEngine;

namespace Astral
{
    [CreateAssetMenu(menuName="Astral/Gravihammer combat")]
    public sealed class GravihammerAsset : ScriptableObject
    {
        public GameObject Model,AxeModel;
        public GameObject BoomerangModel,AirburstModel,RicochetModel,SpinModel;
        public GameObject VibrationModel,IrritationModel,CarapaceModel;

        public GameObject ModelFor(HammerBranch branch,HammerMastery mastery)
        {
            if(branch==HammerBranch.Axe) return mastery==HammerMastery.Spin ? SpinModel : AxeModel;
            if(branch==HammerBranch.Vibration) return mastery switch {
                HammerMastery.Irritation => IrritationModel, HammerMastery.Carapace => CarapaceModel, _ => VibrationModel
            };
            if(branch!=HammerBranch.ChargedThrow) return Model;
            return mastery switch {
                HammerMastery.Airburst => AirburstModel,
                HammerMastery.Ricochet => RicochetModel,
                _ => BoomerangModel
            };
        }
        [Header("Ordinary attacks; timing is normalized to the Reson attack rate")]
        public float Reach=5.6f,Arc=132,Windup=.42f,Recovery=.63f,ComboWindow=1.7f;
        [Header("Full charge is required; mana is charged only on execution")]
        public float FullCharge=1.15f,ChargeLimit=8,ChargeWindup=.32f,ChargeRecovery=.65f;
        public float FallRadius=4.8f,FallSpeed=30;
        [Header("Boomerang: half the formula per pass; once per target per pass")]
        public float ThrowRange=14,ThrowFlight=.50f,ThrowReturn=.50f;
        public float ThrowCurve=.8f,ThrowHitRadius=1.35f,ThrowReturnGrace=1.5f;
        public float ThrowBlastRadius=4.8f,BlastReturnMultiplier=2.4f;
        [Header("Axe: separate larger model and reach")]
        public float AxeReach=6.9f,AxeRadius=7.5f;
        [Header("Ricochet: four additional unique targets")]
        public float RicochetRadius=10,RicochetSpeed=27;
        public int RicochetCount=4;
        [Header("Vibration and its masteries")]
        public float VibrationRadius=3.5f,VibrationDamageShare=.35f,IrritationDamagePerStack=.5f;
        public float CarapaceDuration=2.5f,CarapaceBase=12,CarapacePerEnemy=4;
    }
}
