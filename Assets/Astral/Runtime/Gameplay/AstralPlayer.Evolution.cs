using System.Linq;

namespace Astral
{
    // A weapon evolution is mandatory once it opens: the floor exit stays sealed until every
    // living player has taken the step the cleared floor offers. The same rule is used by the
    // server (RunDirector.NextSector), the HUD modal and the portal light, so they cannot disagree.
    public sealed partial class AstralPlayer
    {
        static bool FirstWeaponUpgradeReady(RunDirector run) =>
            run.Sector.Value>1 || run.FloorCleared && run.BossDropReady.Value;

        public bool EvolutionPending
        {
            get
            {
                var run=RunDirector.Instance;
                if(!IsSpawned || Health.Value<=0 || !run || !run.IsSpawned || run.Phase.Value!=RunPhase.Sanctuary) return false;
                int tier=Evolution.Value;
                // A downed player can take their first evolution on revival even if the group has moved on.
                if(tier==1) return FirstWeaponUpgradeReady(run);
                return tier==2 && run.FloorCleared && (HasSword ? CanAdvanceSword : run.Sector.Value>=3);
            }
        }
        public static bool AnyEvolutionPending => RunDirector.Players.Any(p=>p && (p.EvolutionPending ||
            p.CanChooseWeaponAtStart && FirstWeaponUpgradeReady(RunDirector.Instance)));
    }
}
