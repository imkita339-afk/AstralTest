using System.Linq;

namespace Astral
{
    // A weapon evolution is mandatory once it opens: the floor exit stays sealed until every
    // living player has taken the step the cleared floor offers. The same rule is used by the
    // server (RunDirector.NextSector), the HUD modal and the portal light, so they cannot disagree.
    public sealed partial class AstralPlayer
    {
        public bool EvolutionPending
        {
            get
            {
                var run=RunDirector.Instance;
                if(!IsSpawned || Health.Value<=0 || !run || !run.IsSpawned || run.Phase.Value!=RunPhase.Sanctuary || !run.FloorCleared) return false;
                int tier=Evolution.Value;
                if(tier<=0 || tier>=3) return false;
                if(HasSword) return CanAdvanceSword;
                return tier==1 ? run.Sector.Value>=2 : run.Sector.Value>=3;
            }
        }
        public static bool AnyEvolutionPending => RunDirector.Players.Any(p=>p && p.EvolutionPending);
    }
}
