using Unity.Netcode;
using UnityEngine;

namespace Astral
{
    public sealed partial class AstralEnemy
    {
        public readonly NetworkVariable<bool> TrainingTarget=new NetworkVariable<bool>();
        float hammerStunUntil;
        public void HammerReaction(float duration)
        {
            if(!IsServer || !IsSpawned || Boss.Value || InDrillCombo) return;
            CancelAttack();hammerStunUntil=Mathf.Max(hammerStunUntil,Time.time+duration);
        }
        public void HammerPull(Vector3 travel)
        {
            if(!IsServer || !IsSpawned || !controller || InDrillCombo || travel.sqrMagnitude<.000001f) return;
            if(HasDistributedBody) { MoveDistributedBody(travel);return; }
            if(!controller.enabled) return;
            Vector3 next=transform.position+travel;
            if(Physics.Raycast(next+Vector3.up*.5f,Vector3.down,out var ground,1.2f,WorldMask,QueryTriggerInteraction.Ignore) && ground.normal.y>.5f)
                controller.Move(travel);
        }
    }
}
