using UnityEngine;
using Astral.Core;

namespace Astral
{
    public enum EnemyRole { Pursuer, Artillery, Flanker, Warden }
    [CreateAssetMenu(menuName = "Astral/Enemy")]
    public sealed class EnemyAsset : ScriptableObject
    {
        public string Id;
        public EnemyArchetype Archetype;
        [Min(.5f)] public float BodySize=1.2f;
        [Min(0)] public float HoverHeight;
        [Header("Attack geometry and execution (playtest values)")]
        [Min(.1f)] public float AreaRadius=2.3f, LineWidth=.65f, AttackLength=12, TravelTime=.7f, ChargeSpeed=14, JumpHeight=3, RecoilDistance=2;
        [Range(10,180)] public float SectorAngle=90;
        [Header("Tactical behavior")]
        [Range(.2f,1.5f)] public float WindupMultiplier=.65f;
        [Range(0,1.2f)] public float AimLead=.95f;
        [Min(1)] public float PreferredRange=9,MaxLeadDistance=12,AwarenessRange=30;
        [Range(.05f,1)] public float RepositionInterval=.4f;
        public EnemyRole Role;
        [Range(1,3)] public float TacticalSpeedMultiplier=1.8f;
        [Range(.3f,1)] public float RecoveryMultiplier=.65f;
        public string DisplayName = "Страж";
        [Min(1)] public float Health = 65, Speed = 4, Reach = 3;
        [Min(1),Tooltip("Unblocked hit with all four attack attributes at 5.")] public float Damage = 15;
        public CombatStats AttackStats=new CombatStats(5,5,5,5);
        [Tooltip("Fraction of the move's base damage per stat point. 0.03 adds 3% of the base.")]
        public CombatStats DamageScaling=new CombatStats(.03f,.03f,.03f,.03f);
        [Min(.25f)] public float Windup = .85f, Recovery = 1.2f;
        public Color Tint = new Color(1,.4f,.3f);
        [TextArea] public string Description;
    }
}
