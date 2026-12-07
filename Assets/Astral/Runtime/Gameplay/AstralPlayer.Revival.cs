using System;
using Unity.Netcode;
using UnityEngine;

namespace Astral
{
    internal struct RevivalChannel : INetworkSerializable, IEquatable<RevivalChannel>
    {
        public ulong TargetId;
        public double EndsAt;
        public bool Active => EndsAt > 0;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref TargetId);
            serializer.SerializeValue(ref EndsAt);
        }

        public bool Equals(RevivalChannel other) => TargetId == other.TargetId && EndsAt.Equals(other.EndsAt);
    }

    public sealed partial class AstralPlayer
    {
        internal const float ReviveDuration = 3f;
        const float ReviveReach = 3f;
        internal Vector3 RevivalAnchor => heroVisual ? heroVisual.LivingCore.position : transform.position + Vector3.up;
        internal readonly NetworkVariable<RevivalChannel> Revival = new NetworkVariable<RevivalChannel>();
        AstralPlayer reviveTarget;
        int reviveFloorRevision;
        bool holdingRevive;

        bool CanRevive(AstralPlayer ally)
        {
            var run = RunDirector.Instance;
            return IsSpawned && Health.Value > 0 && ally && ally.IsSpawned && ally != this && ally.Health.Value <= 0 &&
                run && run.IsSpawned && (run.Phase.Value == RunPhase.Sanctuary || run.Phase.Value == RunPhase.Combat) &&
                (ally.transform.position - transform.position).sqrMagnitude <= ReviveReach * ReviveReach;
        }

        internal AstralPlayer NearbyDownedAlly()
        {
            AstralPlayer nearest = null, alreadyHelped = null;
            float distance = float.PositiveInfinity;
            foreach (var ally in RunDirector.Players)
            {
                if (!CanRevive(ally)) continue;
                var rescuer = ally.Rescuer();
                if (rescuer == this) return ally;
                if (rescuer)
                {
                    alreadyHelped = ally;
                    continue;
                }
                float squared = (ally.transform.position - transform.position).sqrMagnitude;
                if (squared >= distance) continue;
                nearest = ally;
                distance = squared;
            }
            return nearest ? nearest : alreadyHelped;
        }

        internal AstralPlayer Rescuer()
        {
            foreach (var ally in RunDirector.Players)
            {
                var channel = ally.Revival.Value;
                if (channel.Active && channel.TargetId == NetworkObjectId) return ally;
            }
            return null;
        }

        bool TryStartNearbyRevival()
        {
            var ally = NearbyDownedAlly();
            if (!ally) return false;
            if (!ally.Rescuer())
            {
                holdingRevive = true;
                BeginReviveServerRpc(ally.NetworkObjectId, RunDirector.Instance.Floor.Value.Revision);
            }
            return true;
        }

        void CheckReviveInput()
        {
            if (!holdingRevive || (Application.isFocused && Input.GetKey(KeyCode.E) && !AstralHUD.CapturesInput && Health.Value > 0)) return;
            holdingRevive = false;
            CancelReviveServerRpc();
        }

        [ServerRpc]
        internal void BeginReviveServerRpc(ulong targetId, int floorRevision)
        {
            var run = RunDirector.Instance;
            if (!run || run.Floor.Value.Revision != floorRevision || Revival.Value.Active ||
                !NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(targetId, out var target) ||
                !target.TryGetComponent<AstralPlayer>(out var ally) || !CanRevive(ally) || ally.Rescuer()) return;

            reviveTarget = ally;
            reviveFloorRevision = floorRevision;
            Revival.Value = new RevivalChannel { TargetId = targetId, EndsAt = CombatTime + ReviveDuration };
        }

        [ServerRpc]
        internal void CancelReviveServerRpc() => ClearRevival();

        void ClearRevival()
        {
            reviveTarget = null;
            if (Revival.Value.Active) Revival.Value = default;
        }

        void TickRevival()
        {
            var channel = Revival.Value;
            if (!channel.Active) return;
            if (!CanRevive(reviveTarget) || RunDirector.Instance.Floor.Value.Revision != reviveFloorRevision)
            {
                ClearRevival();
                return;
            }
            if (CombatTime < channel.EndsAt) return;

            var ally = reviveTarget;
            ClearRevival();
            Health.Value *= .5f;
            ally.Recover(.5f);
        }

        internal void HealLiving(float fraction)
        {
            if (Health.Value > 0) Recover(fraction);
        }
    }
}
