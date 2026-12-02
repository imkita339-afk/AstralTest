using Astral.Core;

namespace Astral
{
    // Pure policy: no mutable variant cache and no consumption of layout/combat RNG.
    public static class WorldDecorationPolicy
    {
        public static bool IsShared(string id) => id == "Beacon" || id == "TowerPillar" || id == "TowerArcade" || id == "RuinColumn";
        public static bool IsAllowed(BiomeId biome, string id)
        {
            if (IsShared(id)) return true;
            if (biome == BiomeId.StarCemetery) return id == "RockCluster" || id == "Sarcophagus" || id == "CrystalCluster" || id == "StellarRemnant" || id == "FoldedStone";
            if (biome == BiomeId.Mycelium) return id == "MyceliumRock" || id == "MushroomCluster" || id == "GiantMushroom";
            return biome == BiomeId.WasteChute && (id == "ScrapHeap" || id == "WasteTank" || id == "BrokenDuct" || id == "SalvageCrate");
        }
        public static string StartLandmark(BiomeId biome) => biome == BiomeId.StarCemetery ? "CrystalCluster" : biome == BiomeId.Mycelium ? "MushroomCluster" : "WasteTank";
        public static string TreasureLandmark(BiomeId biome) => biome == BiomeId.StarCemetery ? "Sarcophagus" : biome == BiomeId.Mycelium ? "MyceliumRock" : "ScrapHeap";
        public static string Resolve(BiomeId biome, string requested)
        {
            if (IsAllowed(biome, requested)) return requested;
            // The old common BuildLandmark asks for these cemetery IDs in every biome.
            if (requested == "CrystalCluster") return StartLandmark(biome);
            if (requested == "Sarcophagus") return TreasureLandmark(biome);
            return null;
        }
        public static string Decoration(BiomeId biome, int index)
        {
            int n = ((index % 4) + 4) % 4;
            int five = ((index % 5) + 5) % 5;
            if (biome == BiomeId.StarCemetery) return five == 0 ? "RockCluster" : five == 1 ? "Sarcophagus" : five == 2 ? "CrystalCluster" : five == 3 ? "StellarRemnant" : "FoldedStone";
            if (biome == BiomeId.Mycelium) return n == 0 ? "MyceliumRock" : n == 2 ? "GiantMushroom" : "MushroomCluster";
            return n == 1 ? "WasteTank" : n == 2 ? "BrokenDuct" : n == 3 ? "SalvageCrate" : "ScrapHeap";
        }
        public static int TuftBudget(BiomeId biome) => biome == BiomeId.StarCemetery ? 84 : biome == BiomeId.Mycelium ? 112 : 24;
    }
}
