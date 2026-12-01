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
            // A few frames of hit-stop on the hero's weapon and on the struck body; the world keeps running.
            BeginHitStop(hammer, first, startsIn);
            if (NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(contact.Target, out var target) &&
                target.TryGetComponent(out AstralEnemy enemy))
            {
                enemy.ShowWeaponRecoil(contact.Clot, origin, direction, hammer, startsIn, HitStopHold(hammer, first));
                // The contact itself: a white-hot flash and sparks thrown along the blow.
                Vector3 center = contact.Clot >= 0 && enemy.HasDistributedBody ? enemy.DamageCenter(contact.Clot) : enemy.CombatCenter;
                Vector3 toward = center - origin;
                float reach = enemy.Spec.BodySize * (enemy.Boss.Value ? .6f : .4f) * (contact.Clot >= 0 ? .4f : 1);
                Vector3 point = toward.sqrMagnitude > .01f ? center - toward.normalized * reach : center;
                var hue = AttackImpactVfx.WeaponTint(Form.Value);
                if (!IsOwner) hue.a *= Catalog.FriendlyEffectOpacity;
                AttackImpactVfx.Hit(point, toward, hue, hammer ? (first ? 1.7f : 1.3f) : (first ? 1.1f : .85f), startsIn);
            }

            if (!first) return;
            if (!hammer && heroVisual) heroVisual.WeaponGesture(direction, -10, .14f);
            if (IsOwner && orbitCamera && orbitCamera.Target == transform)
                orbitCamera.ConfirmWeaponContact(hammer, startsIn, direction);
        }
    }

    public sealed partial class AstralEnemy
    {
        ActionPulse weaponRecoil,flinch;
        Vector3 recoilAxis,flinchAxis;
        // The hit pose is undone in the body's local space: the enemy may move or turn between
        // frames, and a world-space comparison then never matched and the offset accumulated.
        Transform flinchBody;
        Vector3 flinchRestPosition,flinchLeftPosition;
        Quaternion flinchRestRotation,flinchLeftRotation;
        int recoilClot;
        double staggerFrom,staggerUntil;
        float staggerAmplitude;

        // Held at the crest of the recoil, the struck body shivers along the blow.
        float StaggerShake()
        {
            double now = Time.timeAsDouble;
            if (now < staggerFrom || now >= staggerUntil) return 0;
            float t = (float)(now - staggerFrom);
            return Mathf.Sin(t * 115f) * staggerAmplitude * (1 - .5f * (float)(t / (staggerUntil - staggerFrom)));
        }

        // The transform that visibly takes a weapon hit.
        internal Transform ImpactModel(int clot = -1)
        {
            Transform model = bodyRenderer && bodyRenderer.enabled ? body : cemeteryVisual ? cemeteryVisual.ImpactBody(clot) : null;
            if (!model && biomeVisual) model = biomeVisual.ImpactBody;
            return model;
        }

        void RestoreFlinchPose()
        {
            if(!flinchBody) { flinchBody=null;return; }
            // A presenter that re-posed the body since last frame already removed the hit pose.
            if(flinchBody.localPosition==flinchLeftPosition) flinchBody.localPosition=flinchRestPosition;
            if(flinchBody.localRotation==flinchLeftRotation) flinchBody.localRotation=flinchRestRotation;
            flinchBody=null;
        }

        internal void ShowWeaponRecoil(int clot, Vector3 origin, Vector3 attackDirection, bool hammer, float startsIn, float hold = 0)
        {
            recoilClot = clot;
            Vector3 center = clot >= 0 && HasDistributedBody ? DamageCenter(clot) : CombatCenter;
            Vector3 away = Vector3.ProjectOnPlane(center - origin, Vector3.up);
            if (away.sqrMagnitude < .001f) away = attackDirection;
            recoilAxis = Vector3.Cross(Vector3.up, away).normalized;
            weaponRecoil.Play((hammer ? 15 : 10) * (Boss.Value ? .5f : 1), hammer ? .18f : .145f, startsIn, hold);
            // The body is also pushed back along the blow, then springs home.
            flinchAxis = away.normalized;
            flinch.Play((hammer ? .3f : .17f) * (Boss.Value ? .45f : 1), hammer ? .22f : .16f, startsIn, hold);
            if (hold > 0)
            {
                staggerFrom = Time.timeAsDouble + startsIn + .16f * (hammer ? .22f : .16f);
                staggerUntil = staggerFrom + hold;
                staggerAmplitude = (hammer ? .032f : .02f) * (Boss.Value ? .5f : 1);
            }
        }

        void LateUpdate()
        {
            // Restore first, so presenters below always start from the body's rest pose.
            RestoreFlinchPose();
            PresentBiomeEnemy();
            if (DeathPresented) return;
            if (IsSpawned && cemeteryVisual && cemeteryVisual.Slime)
                cemeteryVisual.Present(Attack.Value, Now, EffectiveWindup, Spec.TravelTime, swarm: SlimeSwarm.Value);
            float angle = weaponRecoil.Value, push = flinch.Value;
            if (!IsSpawned || angle == 0 && push == 0 || HasDistributedBody != (recoilClot >= 0)) return;
            Transform model = ImpactModel(recoilClot);
            if (!model) return;
            bool reduced = AstralSession.Instance.ReducedEffects;
            float shake = StaggerShake();
            if (reduced) { angle *= .4f; push *= .4f; shake *= .4f; }
            flinchBody = model;
            flinchRestPosition = model.localPosition; flinchRestRotation = model.localRotation;
            // Tilt about the body's visible centre, not its pivot, so the mesh stays on its hitbox.
            Vector3 pivot = recoilClot >= 0 && HasDistributedBody ? DamageCenter(recoilClot) : CombatCenter;
            if (angle != 0)
            {
                var tilt = Quaternion.AngleAxis(angle, recoilAxis);
                model.SetPositionAndRotation(pivot + tilt * (model.position - pivot), tilt * model.rotation);
            }
            if (push > 0) model.position += flinchAxis * push;
            if (shake != 0) model.position += recoilAxis * shake;
            flinchLeftPosition = model.localPosition; flinchLeftRotation = model.localRotation;
        }
    }
}
