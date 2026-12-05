using System.Linq;
using Astral.Core;
using Unity.Netcode;
using UnityEngine;

namespace Astral
{
    public sealed partial class AstralPlayer
    {
        public void DetachItem(int id) => DetachItemServerRpc(id);
        [ServerRpc] void DetachItemServerRpc(int id)
        { if(CanEditField && FreeField.Detach(Inventory,id)) PublishBoard(); }
        public void ReleaseItem(int id) => ReleaseItemServerRpc(id);
        [ServerRpc] void ReleaseItemServerRpc(int id)
        {
            if(!IsServer) return;var item=Inventory.FirstOrDefault(i=>i.InstanceId==id);if(item==null) return;
            item.Detached=false;PublishBoard();
        }
        public int MergeStarsForFloor()
        {
            if(!IsServer) return 0;
            CancelInventoryDragForFloor();
            int count=UpgradeMethuselahStar() ? 1 : 0;
            count+=StarProgression.MergeForNextFloor(Inventory,Catalog.Stars.Select(s=>s.Spec));PublishBoard();return count;
        }
        void TryClaimBossReward()
        {
            var run=RunDirector.Instance;
            if(!run || !run.BossDropReady.Value || BossRewardClaimed.Value || Health.Value<=0 || PendingReward.Value>0 || run.Phase.Value!=RunPhase.Sanctuary) return;
            if(Vector3.Distance(transform.position,run.BossDropPosition.Value)>2.8f) return;
            BossRewardClaimed.Value=true;OfferPlanets(RoomKind.Boss);
        }

        [ServerRpc] void OpenPlanetariumServerRpc(int revision)
        {
            var run=RunDirector.Instance;
            if(!run || run.Floor.Value.Revision!=revision || run.Phase.Value!=RunPhase.Sanctuary || PlanetariumClaimed.Value ||
                PendingReward.Value!=0 || !AtStation(ActivityStation.Planetarium)) return;
            OfferPlanets(RoomKind.Planetarium);
        }
    }
}
