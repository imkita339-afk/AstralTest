using Astral.Core;
using Unity.Netcode;
using UnityEngine;

namespace Astral
{
    // What the hero carries in Karax's fight (KaraxCarry packed: one rune's particles or its activator), and the
    // two actions on it: E in a planet's projection brings the activator in, G scatters it.
    public sealed partial class AstralPlayer
    {
        public readonly NetworkVariable<byte> KaraxLoad=new NetworkVariable<byte>();
        public KaraxCarry KaraxHeld => KaraxCarry.Unpack(KaraxLoad.Value);
        float nextKaraxAction;

        // The projection the hero stands in during Karax's gathering, or -1.
        internal int KaraxProjection(out AstralEnemy boss)
        {
            boss=AstralEnemy.KaraxBoss;
            if(!boss) return -1;
            var s=boss.Karax.Value;
            if(s.Mode!=KaraxMode.Gather || s.Phase==0) return -1;
            return KaraxArena.ProjectionAt(s,transform.position,boss.ServerNow);
        }

        bool TryKaraxDeposit()
        {
            if(!KaraxHeld.Activator) return false;
            int planet=KaraxProjection(out var boss);
            if(planet<0) return false;
            KaraxDepositServerRpc(boss.NetworkObjectId,planet);
            return true;
        }

        void ReadKaraxInput()
        {
            if(Input.GetKeyDown(KeyCode.G) && KaraxHeld.Activator && AstralEnemy.KaraxBoss) KaraxScatterServerRpc();
        }

        [ServerRpc] void KaraxDepositServerRpc(ulong boss,int planet)
        {
            if(Health.Value<=0 || Time.time<nextKaraxAction) return;
            nextKaraxAction=Time.time+.35f;
            if(NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(boss,out var obj) && obj.TryGetComponent<AstralEnemy>(out var enemy) && enemy.IsKarax)
                enemy.KaraxDeposit(this,planet);
        }

        [ServerRpc] void KaraxScatterServerRpc()
        {
            if(Time.time<nextKaraxAction) return;
            nextKaraxAction=Time.time+.35f;
            var boss=AstralEnemy.KaraxBoss;
            if(boss) boss.KaraxScatter(this);
            else KaraxLoad.Value=0;
        }
    }
}
