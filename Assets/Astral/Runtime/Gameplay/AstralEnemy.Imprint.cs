using Astral.Core;
using UnityEngine;

namespace Astral
{
    // Печатник · Муляж: an ordinary enemy near a decoy aims its next attack at the decoy
    // instead of the hero. The enemy still selects and watches a player; only the strike's
    // point is replaced, and the attack coordinator is not involved. Bosses keep their targets.
    public sealed partial class AstralEnemy
    {
        AstralPlayer lureOwner;
        int lureDecoy;

        internal bool CanBeLured => IsSpawned && Health.Value>0 && !Boss.Value && !IsBoss && !TrainingTarget.Value && !Spawning &&
            !HasDistributedBody && !IsCemeteryStar && Spec.Archetype!=EnemyArchetype.DrillWorm && Spec.Archetype!=EnemyArchetype.InfectedWyrm;

        bool TryLuredStrike(AstralPlayer target)
        {
            if(!CanBeLured || !AstralPlayer.TryImprintLure(this,out var decoy,out var owner,out int id)) return false;
            if(!PlanStrike(target,out var plan,null,decoy)) return false;
            owner.CommitImprintLure(id,this);
            RunDirector.Instance.Attacks.Release(NetworkObjectId,Now);
            SetStrikeWarning(plan,target);
            // No live target: the strike stays on the decoy instead of following the hero.
            windupTarget=null;
            groundVelocity=Vector3.zero;recoilRemaining=0;struck.Clear();
            lureOwner=owner;lureDecoy=id;
            return true;
        }

        void ResolveLure()
        {
            if(lureOwner && lureDecoy!=0) lureOwner.StrikeImprintDecoy(lureDecoy);
            lureOwner=null;lureDecoy=0;
        }
    }
}
