using Unity.Netcode;
using UnityEngine;

namespace Astral
{
    // The struck part is captured before damage can split a slime or despawn it.
    internal struct WeaponContact : INetworkSerializable
    {
        public ulong Target;
        public sbyte Clot;

        public WeaponContact(AstralEnemy enemy, Vector3 point)
        {
            Target = enemy.NetworkObjectId;
            Clot = -1;
            if (!enemy.HasDistributedBody) return;
            float nearest = float.PositiveInfinity;
            for (sbyte i = 0; i < AstralEnemy.SlimeClotCount; i++)
            {
                float distance = (enemy.DamageCenter(i) - point).sqrMagnitude;
                if (distance >= nearest) continue;
                nearest = distance;
                Clot = i;
            }
        }

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref Target);
            serializer.SerializeValue(ref Clot);
        }
    }

    public sealed partial class AstralPlayer
    {
        void ShowWeaponContact(WeaponContact contact, Vector3 origin, Vector3 direction, bool first, bool hammer, float startsIn = 0)
        {
            if (NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(contact.Target, out var target) &&
                target.TryGetComponent(out AstralEnemy enemy))
                enemy.ShowWeaponRecoil(contact.Clot, origin, direction, hammer, startsIn);

            if (!first) return;
            if (!hammer && heroVisual) heroVisual.WeaponGesture(direction, -10, .14f);
            if (IsOwner && orbitCamera && orbitCamera.Target == transform)
                orbitCamera.ConfirmWeaponContact(hammer, startsIn);
        }
    }

    public sealed partial class AstralEnemy
    {
        ActionPulse weaponRecoil;
        Vector3 recoilAxis;
        int recoilClot;

        internal void ShowWeaponRecoil(int clot, Vector3 origin, Vector3 attackDirection, bool hammer, float startsIn)
        {
            recoilClot = clot;
            Vector3 center = clot >= 0 && HasDistributedBody ? DamageCenter(clot) : CombatCenter;
            Vector3 away = Vector3.ProjectOnPlane(center - origin, Vector3.up);
            if (away.sqrMagnitude < .001f) away = attackDirection;
            recoilAxis = Vector3.Cross(Vector3.up, away).normalized;
            weaponRecoil.Play((hammer ? 15 : 10) * (Boss.Value ? .5f : 1), hammer ? .18f : .145f, startsIn);
        }

        void LateUpdate()
        {
            PresentBiomeEnemy();
            if (IsSpawned && cemeteryVisual && cemeteryVisual.Slime)
                cemeteryVisual.Present(Attack.Value, Now, EffectiveWindup, Spec.TravelTime, swarm: SlimeSwarm.Value);
            float angle = weaponRecoil.Value;
            if (!IsSpawned || angle == 0 || HasDistributedBody != (recoilClot >= 0)) return;
            Transform model = bodyRenderer && bodyRenderer.enabled ? body : cemeteryVisual ? cemeteryVisual.ImpactBody(recoilClot) : null;
            if (!model && biomeVisual) model = biomeVisual.ImpactBody;
            if (!model) return;
            if (AstralSession.Instance.ReducedEffects) angle *= .4f;
            model.rotation = Quaternion.AngleAxis(angle, recoilAxis) * model.rotation;
        }
    }
}
