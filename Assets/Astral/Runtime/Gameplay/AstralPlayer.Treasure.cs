using System;
using System.Linq;
using Astral.Core;
using Unity.Netcode;
using UnityEngine;

namespace Astral
{
    public struct TreasureStarState : INetworkSerializable,IEquatable<TreasureStarState>
    {
        public int FloorRevision,Definition;
        public Vector3 Position;
        public bool Collected;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T:IReaderWriter
        {
            serializer.SerializeValue(ref FloorRevision);
            serializer.SerializeValue(ref Definition);
            serializer.SerializeValue(ref Position);
            serializer.SerializeValue(ref Collected);
        }

        public bool Equals(TreasureStarState other) => FloorRevision==other.FloorRevision &&
            Definition==other.Definition && Position.Equals(other.Position) && Collected==other.Collected;
    }

    public sealed partial class AstralPlayer
    {
        public NetworkList<TreasureStarState> TreasureStars;
        const float TreasureReach=2.4f;
        int treasureRollRevision=-1;
        readonly TreasureStarVisual[] treasureVisuals=new TreasureStarVisual[StarProgression.MaxTreasureStars];

        internal void RevealTreasureStars(RunFloorState floor,int room)
        {
            if(!IsServer || treasureRollRevision==floor.Revision) return;
            treasureRollRevision=floor.Revision;
            var world=SectorWorld.Instance;
            int ownerSeed=unchecked((int)(OwnerClientId^(OwnerClientId>>32)));
            var rng=new System.Random(TowerRoute.Seed(floor.TopologySeed,room,ownerSeed,8));
            var definitions=StarProgression.RollTreasureStars(Catalog.Stars.Select(s=>s ? s.Spec : null).ToArray(),rng);
            Vector3 center=world.Position(room);
            Vector3 entrance=world.Position(world.Layout.Rooms[room].Neighbors[0])-center;
            entrance.y=0;
            for(int slot=0;slot<definitions.Length;slot++)
            {
                float angle=(slot-(definitions.Length-1)*.5f)*65;
                Vector3 desired=center+Quaternion.AngleAxis(angle,Vector3.up)*entrance.normalized*6;
                TreasureStars.Add(new TreasureStarState{
                    FloorRevision=floor.Revision,Definition=definitions[slot],
                    Position=world.FindOpenPoint(room,desired,.6f)+Vector3.up*1.1f
                });
            }
        }

        public int NearbyTreasureSlot()
        {
            var run=RunDirector.Instance;
            if(!IsSpawned || TreasureStars.Count==0 || !run || run.Phase.Value!=RunPhase.Sanctuary || Health.Value<=0) return -1;
            int nearest=-1;
            float distance=TreasureReach*TreasureReach;
            for(int slot=0;slot<TreasureStars.Count;slot++)
            {
                var star=TreasureStars[slot];
                if(star.Collected || star.FloorRevision!=run.Floor.Value.Revision) continue;
                float squared=TreasureDistanceSquared(star);
                if(squared<=distance) { nearest=slot;distance=squared; }
            }
            return nearest;
        }

        float TreasureDistanceSquared(TreasureStarState star) =>
            (transform.position+Vector3.up*.9f-star.Position).sqrMagnitude;

        public void Interact()
        {
            if(!IsSpawned || !IsOwner) return;
            if(TryKaraxDeposit()) return;
            if(NearImprintGate(out var gateOwner,out int gate)) { UseImprintGateServerRpc(gateOwner.NetworkObjectId,gate);return; }
            if(TryStationInteract()) return;
            int slot=NearbyTreasureSlot();
            if(slot>=0) CollectTreasureStarServerRpc(TreasureStars[slot].FloorRevision,slot);
            else InteractServerRpc();
        }

        [ServerRpc]
        public void CollectTreasureStarServerRpc(int floorRevision,int slot)
        {
            var run=RunDirector.Instance;
            if(!run || run.Floor.Value.Revision!=floorRevision || run.Phase.Value!=RunPhase.Sanctuary ||
                Health.Value<=0 || slot<0 || slot>=TreasureStars.Count) return;
            var star=TreasureStars[slot];
            var world=SectorWorld.Instance;
            if(star.FloorRevision!=floorRevision || star.Collected || TreasureDistanceSquared(star)>TreasureReach*TreasureReach ||
                world.RoomAt(transform.position)!=world.Layout.Treasure) return;
            star.Collected=true;
            TreasureStars[slot]=star;
            StoreReward(star.Definition);
        }

        void LateUpdate()
        {
            if(!IsSpawned || !IsOwner) return;
            var run=RunDirector.Instance;
            var world=SectorWorld.Instance;
            bool inRoom=TreasureStars.Count>0 && run && !RunDirector.Ended(run.Phase.Value) && world && world.Layout!=null &&
                world.RoomAt(transform.position)==world.Layout.Treasure;
            var camera=inRoom ? Camera.main : null;
            for(int slot=0;slot<treasureVisuals.Length;slot++)
            {
                var view=treasureVisuals[slot];
                if(slot>=TreasureStars.Count || TreasureStars[slot].Collected || !run || TreasureStars[slot].FloorRevision!=run.Floor.Value.Revision)
                {
                    if(view) { Destroy(view.gameObject);treasureVisuals[slot]=null; }
                    continue;
                }
                if(!camera)
                {
                    if(view && view.gameObject.activeSelf) view.gameObject.SetActive(false);
                    continue;
                }
                var star=TreasureStars[slot];
                if(!view || view.transform.parent!=world.EffectsRoot)
                    treasureVisuals[slot]=view=TreasureStarVisual.Create(world.EffectsRoot,Catalog.Stars[star.Definition]);
                if(!view.gameObject.activeSelf) view.gameObject.SetActive(true);
                float bob=AstralSession.Instance.ReducedEffects ? 0 : Mathf.Sin(Time.time*2+slot)*.1f;
                view.transform.SetPositionAndRotation(star.Position+Vector3.up*bob,camera.transform.rotation);
            }
        }

        void ClearTreasureVisuals()
        {
            for(int i=0;i<treasureVisuals.Length;i++)
            {
                if(treasureVisuals[i]) Destroy(treasureVisuals[i].gameObject);
                treasureVisuals[i]=null;
            }
        }
    }
}
