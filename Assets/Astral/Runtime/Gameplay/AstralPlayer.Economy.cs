using System.Linq;
using Astral.Core;
using Unity.Netcode;
using UnityEngine;

namespace Astral
{
    // Star dust wallet, the star merchant, the exchanger and the altar. Server authoritative.
    public sealed partial class AstralPlayer
    {
        public const float StationReach=4.6f;
        public enum AltarOffer { Blood=0, DustStar=1, Blessing=2 }
        public readonly NetworkVariable<int> Dust=new NetworkVariable<int>();
        // Per floor: stock slots bought from the merchant and altar offers used (bit masks).
        public readonly NetworkVariable<int> MerchantBought=new NetworkVariable<int>();
        public readonly NetworkVariable<int> AltarUsed=new NetworkVariable<int>();
        public readonly NetworkVariable<bool> Blessed=new NetworkVariable<bool>();
        int rewardSerial;
        float blessingBank;

        ItemSpec[] StarSpecs => Catalog.Stars.Select(s=>s ? s.Spec : null).ToArray();
        public int[] MerchantStock => RunDirector.Instance ? DustEconomy.MerchantStock(StarSpecs,RunDirector.Instance.Floor.Value.TopologySeed) : new int[0];
        public bool AltarOfferUsed(AltarOffer offer) => (AltarUsed.Value&(1<<(int)offer))!=0;
        public bool CanAffordBlood => Health.Value>MaxHealth*DustEconomy.AltarBloodShare+1;

        internal void ResetRunEconomy()
        {
            if(!IsServer) return;
            Dust.Value=0;rewardSerial=0;
            acquiredPlanets.Clear();
            foreach(var item in Inventory) if(item.IsPlanet) acquiredPlanets.Add(item.Spec.Id);
        }
        internal void ResetFloorEconomy()
        {
            if(!IsServer) return;
            MerchantBought.Value=0;AltarUsed.Value=0;Blessed.Value=false;blessingBank=0;
            PlanetariumClaimed.Value=false;PendingReward.Value=0;Offers.Value=default;
            RefreshPlanetRewardAvailability();
        }
        internal void AddDust(int amount) { if(IsServer && amount>0) Dust.Value+=amount; }

        // A guaranteed reward star, seeded per player so co-op partners roll separately.
        internal void GrantRewardStar(int maxRank,int salt)
        {
            if(!IsServer || !RunDirector.Instance) return;
            var rng=new System.Random(TowerRoute.Seed(RunDirector.Instance.Floor.Value.TopologySeed,salt,(int)OwnerClientId,22+rewardSerial++));
            int index=DustEconomy.RollRewardStar(StarSpecs,rng,maxRank);
            if(index>=0) StoreReward(index);
        }

        internal void GrantActivityStars(int room,int maxRank,int salt)
        {
            int count=StarProgression.ActivityStarCount(RunDirector.Instance.Floor.Value.TopologySeed,room);
            for(int i=0;i<count;i++) GrantRewardStar(maxRank,salt);
        }

        internal void TickBlessing(float dt)
        {
            if(!IsServer || !Blessed.Value || Health.Value<=0 || Health.Value>=MaxHealth) return;
            // Bank the regeneration and replicate it twice a second, not every frame.
            blessingBank+=MaxHealth*DustEconomy.BlessingRegenPerSecond*dt;
            if(blessingBank<MaxHealth*.006f) return;
            Health.Value=Mathf.Min(MaxHealth,Health.Value+blessingBank);blessingBank=0;
        }

        bool AtStation(ActivityStation station) => IsSpawned && Health.Value>0 && SectorWorld.Instance && SectorWorld.Instance.NearStation(station,transform.position,StationReach+1);

        // Client: E near a station opens its window, or opens the trap chest.
        bool TryStationInteract()
        {
            var world=SectorWorld.Instance;var run=RunDirector.Instance;
            if(!world || !run || Health.Value<=0) return false;
            if(!PlanetariumClaimed.Value && world.NearStation(ActivityStation.Planetarium,transform.position,StationReach))
            {
                if(PendingReward.Value>0) AstralSession.Instance.GetComponent<AstralHUD>().SetBoardOpen(true);
                else OpenPlanetariumServerRpc(run.Floor.Value.Revision);
                return true;
            }
            if(world.NearStation(ActivityStation.Merchant,transform.position,StationReach)) { AstralHUD.RequestStation(ActivityStation.Merchant);return true; }
            if(world.NearStation(ActivityStation.Altar,transform.position,StationReach)) { AstralHUD.RequestStation(ActivityStation.Altar);return true; }
            if(!run.TrapChestOpened.Value && world.NearStation(ActivityStation.TrapChest,transform.position,2.8f)) { OpenTrapChestServerRpc();return true; }
            if(!run.TrialStarted(world.RoomOfKind(RoomKind.Trial)) && world.NearStation(ActivityStation.Trial,transform.position,StationReach)) { StartTrialServerRpc();return true; }
            return false;
        }

        bool TakeRankedStar(int id,out InventoryItem item)
        {
            item=Inventory.FirstOrDefault(i=>i.InstanceId==id);
            if(item==null || item.IsPlanet || !DustEconomy.IsRankedStar(item.Spec)) return false;
            CancelInventoryDragForFloor();
            Inventory.Remove(item);
            foreach(var other in Inventory) other.BoundPlanets.Remove(id);
            return true;
        }

        public void BuyStar(int slot) => BuyStarServerRpc(slot);
        [ServerRpc] void BuyStarServerRpc(int slot)
        {
            if(!AtStation(ActivityStation.Merchant) || !CanEditField) return;
            var stock=MerchantStock;
            if(slot<0 || slot>=stock.Length || stock[slot]<0 || (MerchantBought.Value&(1<<slot))!=0) return;
            int price=DustEconomy.BuyPrice(DustEconomy.Rank(Catalog.Stars[stock[slot]].Spec));
            if(Dust.Value<price) return;
            Dust.Value-=price;MerchantBought.Value|=1<<slot;
            StoreReward(stock[slot]);
        }

        public void SellStar(int id) => SellStarServerRpc(id);
        [ServerRpc] void SellStarServerRpc(int id)
        {
            if(!AtStation(ActivityStation.Merchant) || !CanEditField || !TakeRankedStar(id,out var item)) return;
            Dust.Value+=DustEconomy.SellPrice(DustEconomy.Rank(item.Spec));
            PublishBoard();
        }

        // The exchanger: a rank II star for the rank I star of the player's choice.
        public void ExchangeStar(int id,int definition) => ExchangeStarServerRpc(id,definition);
        [ServerRpc] void ExchangeStarServerRpc(int id,int definition)
        {
            if(!AtStation(ActivityStation.Merchant) || !CanEditField || definition<0 || definition>=Catalog.Stars.Length || !Catalog.Stars[definition]) return;
            if(DustEconomy.Rank(Catalog.Stars[definition].Spec)!=1) return;
            var held=Inventory.FirstOrDefault(i=>i.InstanceId==id);
            if(held==null || DustEconomy.Rank(held.Spec)!=2 || !TakeRankedStar(id,out _)) return;
            StoreReward(definition);
        }

        public void UseAltar(AltarOffer offer) => AltarServerRpc((int)offer);
        [ServerRpc] void AltarServerRpc(int code)
        {
            var offer=(AltarOffer)code;
            if(!AtStation(ActivityStation.Altar) || !CanEditField || code<0 || code>2 || AltarOfferUsed(offer)) return;
            int room=SectorWorld.Instance.RoomOfKind(RoomKind.Altar);
            if(offer==AltarOffer.Blood)
            {
                if(!CanAffordBlood) return;
                Health.Value-=MaxHealth*DustEconomy.AltarBloodShare;
                GrantRewardStar(2,room*31+5);
            }
            else if(offer==AltarOffer.DustStar)
            {
                if(Dust.Value<DustEconomy.AltarStarCost) return;
                Dust.Value-=DustEconomy.AltarStarCost;GrantRewardStar(2,room*31+6);
            }
            else
            {
                if(Dust.Value<DustEconomy.AltarBlessingCost) return;
                Dust.Value-=DustEconomy.AltarBlessingCost;Blessed.Value=true;Recover(1);
            }
            AltarUsed.Value|=1<<code;
            EffectClientRpc(SectorWorld.Instance.AltarPosition+Vector3.up*2.2f,offer==AltarOffer.Blood ? new Color(1,.3f,.32f) : new Color(.72f,.9f,1),2);
        }

        [ServerRpc] void StartTrialServerRpc()
        {
            if(RunDirector.Instance && RunDirector.Instance.BeginTrial(this))
                EffectClientRpc(SectorWorld.Instance.TrialPosition+Vector3.up*1.5f,new Color(.62f,.45f,1),2.4f);
        }

        [ServerRpc] void OpenTrapChestServerRpc()
        {
            if(RunDirector.Instance && RunDirector.Instance.OpenTrapChest(this))
                EffectClientRpc(SectorWorld.Instance.Traps.Chest+Vector3.up*1.2f,new Color(1,.85f,.45f),2.2f);
        }
    }
}
