using System;

namespace Astral.Core
{
    public enum BiomeId { StarCemetery, Mycelium, WasteChute }
    public enum EnemyArchetype { Legacy, FlyingStar, EnergyCube, StarSlime, InfectedWyrm, InfectedBeetle, DrillWorm, CleanerCrab, MushroomEye, CoilRobot, Cibarius, Karax, KaraxHound, KaraxShield, KaraxCrystalbearer, KaraxCrystal, AnomalyBent, AnomalyWatcher, AnomalyMaw }
    public enum FloorTransition { Lift, Portal }

    // Explicit integer mixing: topology, dressing and encounters never consume each other's RNG.
    public static class TowerRoute
    {
        public const int FloorsPerStage=2;
        public static int Seed(int runSeed,int stage,int floor,int stream)
        {
            unchecked
            {
                uint x=(uint)runSeed ^ ((uint)stage+1)*0x9e3779b9u ^ ((uint)floor+1)*0x85ebca6bu ^ ((uint)stream+1)*0xc2b2ae35u;
                x^=x>>16; x*=0x7feb352du; x^=x>>15; x*=0x846ca68bu; x^=x>>16;
                return x==0 ? 1 : (int)x;
            }
        }
        public static BiomeId StartBiome(int seed,int forced=-1) => forced>=0 && forced<3 ? (BiomeId)forced : (BiomeId)((uint)Seed(seed,0,0,3)%3);
        public static FloorTransition Transition(int localFloor) => localFloor==1 ? FloorTransition.Lift : FloorTransition.Portal;
        public static EnemyArchetype[] Enemies(BiomeId biome) => biome==BiomeId.StarCemetery
            ? new[]{EnemyArchetype.FlyingStar,EnemyArchetype.EnergyCube,EnemyArchetype.StarSlime}
            : biome==BiomeId.Mycelium ? new[]{EnemyArchetype.InfectedWyrm,EnemyArchetype.InfectedBeetle,EnemyArchetype.MushroomEye}
            : new[]{EnemyArchetype.DrillWorm,EnemyArchetype.CleanerCrab,EnemyArchetype.CoilRobot};
        public static int EncounterChoice(int encounterSeed,int room,int slot,int choices) => (int)((uint)Seed(encounterSeed,room,slot,4)%(uint)Math.Max(1,choices));
    }
}
