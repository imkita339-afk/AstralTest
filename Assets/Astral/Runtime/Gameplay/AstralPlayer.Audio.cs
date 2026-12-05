using Unity.Netcode;
using UnityEngine;

namespace Astral
{
    public sealed partial class AstralPlayer
    {
        double nextLandingReport, nextLandingRelay;
        int audibleHammerSequence;

        [ClientRpc]
        void PlayerSoundClientRpc(GameSound sound, Vector3 point)
            => GameplayAudio.Play(sound, NetworkObjectId, point, IsOwner);

        void PlayOwnMovement(GameSound sound, float strength = 1)
            => GameplayAudio.Play(sound, NetworkObjectId, transform.position, true, strength);

        // The owner already presented the move. Observers use the same cue for its pose and sound.
        [ClientRpc]
        void RemoteMovementSoundClientRpc(GameSound sound, byte strength)
        {
            if (IsOwner) return;
            if (sound == GameSound.Dash) heroVisual.ObserveDash(Catalog.Movement.DashDuration);
            GameplayAudio.Play(sound, NetworkObjectId, transform.position, false, strength / 255f);
        }

        void OnLocalLanding(float speed)
        {
            OnPlanetLanding();
            if (!IsSpawned || !IsOwner || Health.Value <= 0 || speed < 4 || Time.unscaledTimeAsDouble < nextLandingReport) return;
            nextLandingReport = Time.unscaledTimeAsDouble + .15;
            float strength = Mathf.Lerp(.44f, 1, Mathf.InverseLerp(4, 20, speed));
            PlayOwnMovement(GameSound.Land, strength);
            ReportLandingServerRpc((byte)Mathf.RoundToInt(strength * 255));
        }

        [ServerRpc(Delivery = RpcDelivery.Unreliable)]
        void ReportLandingServerRpc(byte strength)
        {
            if (Health.Value <= 0 || Time.unscaledTimeAsDouble < nextLandingRelay) return;
            nextLandingRelay = Time.unscaledTimeAsDouble + .15;
            RemoteMovementSoundClientRpc(GameSound.Land, strength);
        }

        void TickHammerSwingSound(HammerState state)
        {
            if (state.Sequence == audibleHammerSequence || state.Resolved) return;
            if (state.Action == HammerAction.Idle || state.Action == HammerAction.Charge) return;
            double contact = state.Action == HammerAction.Throw ? state.Launched : state.HitAt;
            bool immediate = state.Action == HammerAction.Falling || state.Action == HammerAction.Spin;
            if (!immediate && CombatTime < contact - System.Math.Min(.25, (contact - state.Began) * .45)) return;
            audibleHammerSequence = state.Sequence;
            PlayerSoundClientRpc(GameSound.HammerSwing, transform.position + Vector3.up);
        }

        void PlayHammerContact(GameSound sound,Vector3 point,double at)
            => GameplayAudio.Play(sound,NetworkObjectId,point,IsOwner,delay:Mathf.Max(0,(float)(at-CombatTime)));
    }
}
