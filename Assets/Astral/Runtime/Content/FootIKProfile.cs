using UnityEngine;

namespace Astral
{
    [CreateAssetMenu(menuName="Astral/Foot IK profile")]
    public sealed class FootIKProfile : ScriptableObject
    {
        [Header("Опора")]
        public LayerMask GroundMask=~(1<<2);
        [Range(.03f,.3f)] public float FootClearance=.115f;
        [Range(.1f,1.5f)] public float ProbeUp=.7f,ProbeDown=.9f;
        [Range(20,70)] public float MaximumGroundAngle=55;
        [Range(0,45)] public float MaximumFootTilt=30;
        [Header("Процедурный шаг")]
        [Range(.08f,.8f)] public float StepDistance=.30f;
        [Range(.03f,.35f)] public float StepHeight=.14f;
        [Range(.07f,.4f)] public float StepDuration=.20f;
        [Range(0,.2f)] public float VelocityPrediction=.065f;
        [Range(2,30)] public float AirReturnSpeed=12,RotationSpeed=16;
        [Range(.3f,1.5f)] public float MaximumReach=.85f;
        [Header("Отладка")]
        public bool DrawGizmos;
    }
}
