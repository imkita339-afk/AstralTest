using Unity.Netcode;
using UnityEngine;

namespace Astral
{
    public sealed partial class AstralPlayer
    {
        // The floor outline is shared by the party; destinations are earned by each explorer.
        internal readonly NetworkVariable<int> PersonalRoomVisits = new NetworkVariable<int>(0, NetworkVariableReadPermission.Owner);

        internal bool HasTravelDestination(RunDirector run, int room)
        {
            var layout = SectorWorld.Instance ? SectorWorld.Instance.Layout : null;
            return layout != null && (uint)room < (uint)layout.Rooms.Count &&
                (PersonalRoomVisits.Value & (1 << room)) != 0 && run.IsVisited(room) && run.IsCleared(room);
        }

        internal bool CanLeaveForMapTravel(RunDirector run, int sourceRoom)
        {
            return IsSpawned && Health.Value > 0 && run && run.IsSpawned &&
                run.Phase.Value == RunPhase.Sanctuary && run.ActiveEncounters.Value == 0 &&
                !run.AdminTraining.Value && (sourceRoom < 0 || run.IsCleared(sourceRoom));
        }

        [ServerRpc]
        internal void FastTravelServerRpc(int room, int floorRevision)
        {
            var run = RunDirector.Instance;
            var world = SectorWorld.Instance;
            bool accepted = false;
            Vector3 destination = default;
            if (run && world && run.Floor.Value.Revision == floorRevision && HasTravelDestination(run, room))
            {
                int source = world.EncounterRoomAt(transform.position);
                if (room != source && CanLeaveForMapTravel(run, source))
                {
                    var center = world.Position(room);
                    Vector3 entry = world.Traps.Room == room ? center - world.Traps.Center : world.ApproachPoint(room) - center;
                    entry.y = 0;
                    entry.Normalize();
                    var side = Vector3.Cross(Vector3.up, entry) * (((int)(OwnerClientId % 4) - 1.5f) * 1.25f);
                    destination = world.InnerPoint(room, center + entry * 10 + side);
                    accepted = world.EncounterRoomAt(destination) == room;
                    if (accepted)
                    {
                        if (!IsOwner) TeleportBody(destination);
                        GatherImprintInRoom(room, destination);
                    }
                }
            }
            var owner = new ClientRpcParams { Send = new ClientRpcSendParams { TargetClientIds = new[] { OwnerClientId } } };
            FinishMapTravelClientRpc(room, floorRevision, accepted, destination, owner);
        }

        [ClientRpc]
        void FinishMapTravelClientRpc(int room, int floorRevision, bool accepted, Vector3 destination, ClientRpcParams owner = default)
        {
            var run = RunDirector.Instance;
            if (!IsOwner || !run || run.Floor.Value.Revision != floorRevision) return;
            if (accepted) TeleportBody(destination);
            AstralSession.Instance.GetComponent<AstralHUD>()?.FinishMapTravel(room, floorRevision, accepted);
        }
    }
}
