using UnityEngine;

namespace Astral
{
    [CreateAssetMenu(menuName="Astral/Movement profile")]
    public sealed class MovementProfile : ScriptableObject
    {
        [Header("Разгон и торможение (м/с²)")]
        [Min(1)] public float GroundAcceleration=65,Braking=85,TurnAcceleration=100,AirAcceleration=24,AirBraking=5;
        [Header("Прыжок")]
        [Min(1)] public float Gravity=30,FallMultiplier=1.65f,LowJumpMultiplier=1.7f,TerminalSpeed=34;
        [Range(.05f,.3f)] public float CoyoteTime=.12f,JumpBuffer=.15f;
        [Range(.2f,1)] public float JumpReleaseVelocity=.5f;
        [Header("Поверхность")]
        [Range(20,65)] public float SlopeLimit=52;
        [Range(.05f,.5f)] public float StepHeight=.35f,GroundSnapDistance=.22f;
        [Min(1)] public float GroundSnapSpeed=5;
        [Header("Рывок")]
        [Range(.08f,.35f)] public float DashDuration=.18f;
        [Range(0,1)] public float DashGravity=.22f;
        [Range(1,1.5f)] public float DashExitSpeed=1.15f;
        [Header("Камера и отдача")]
        [Range(0,10)] public float SprintFov=4,DashFov=6;
        [Range(0,.5f)] public float CameraLookAhead=.18f;
        [Range(0,4)] public float LandingCameraImpulse=1.2f;
    }
}
