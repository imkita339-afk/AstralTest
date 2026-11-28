using UnityEngine;

namespace Astral
{
    [CreateAssetMenu(menuName="Astral/Gravihammer combat")]
    public sealed class GravihammerAsset : ScriptableObject
    {
        public GameObject Model,AxeModel;
        public GameObject BoomerangModel,AirburstModel,RicochetModel,SpinModel;

        public GameObject ModelFor(HammerBranch branch,HammerMastery mastery)
        {
            if(branch==HammerBranch.Axe) return mastery==HammerMastery.Spin ? SpinModel : AxeModel;
            if(branch!=HammerBranch.ChargedThrow) return Model;
            return mastery switch {
                HammerMastery.Airburst => AirburstModel,
                HammerMastery.Ricochet => RicochetModel,
                _ => BoomerangModel
            };
        }
        [Header("Ordinary attacks; timing is normalized to the Reson attack rate")]
        public float Reach=4.15f,Arc=115,Windup=.42f,Recovery=.63f,ComboWindow=1.7f;
        [Header("Full charge is required; mana is charged only on execution")]
        public float FullCharge=1.15f,ChargeLimit=8,ChargeWindup=.32f,ChargeRecovery=.65f;
        public float FallRadius=3.5f,FallSpeed=22;
        [Header("Boomerang: half the formula per pass; once per target per pass")]
        public float ThrowRange=11,ThrowFlight=.65f,ThrowReturn=.65f;
        public float ThrowCurve=.8f,ThrowHitRadius=1,ThrowReturnGrace=1.5f;
        public float ThrowBlastRadius=3.6f,BlastReturnMultiplier=2.4f;
        [Header("Axe: separate larger model and reach")]
        public float AxeReach=5.2f,AxeRadius=5.2f;
        [Header("Ricochet: four additional unique targets")]
        public float RicochetRadius=8,RicochetSpeed=19;
        public int RicochetCount=4;
    }
}
