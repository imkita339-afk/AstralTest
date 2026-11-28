using Astral.Core;

namespace Astral
{
    // Pure policy: no mutable variant cache and no consumption of layout/combat RNG.
    public static class WorldDecorationPolicy
    {
        public static bool IsShared(string id) => id == "Beacon" || id == "TowerPillar" || id == "TowerArcade";
        public static bool IsAllowed(BiomeId biome, string id)
        {
            if (IsShared(id)) return true;
            if (biome == BiomeId.StarCemetery) return id == "RockCluster" || id == "Sarcophagus" || id == "CrystalCluster" || id == "StellarRemnant";
            if (biome == BiomeId.Mycelium) return id == "MyceliumRock" || id == "MushroomCluster" || id == "GiantMushroom";
            return biome == BiomeId.WasteChute && (id == "ScrapHeap" || id == "WasteTank" || id == "BrokenDuct");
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
            if (biome == BiomeId.StarCemetery) return n == 0 ? "RockCluster" : n == 1 ? "Sarcophagus" : n == 2 ? "CrystalCluster" : "StellarRemnant";
            if (biome == BiomeId.Mycelium) return n == 0 ? "MyceliumRock" : n == 2 ? "GiantMushroom" : "MushroomCluster";
            return n == 1 ? "WasteTank" : n == 2 ? "BrokenDuct" : "ScrapHeap";
        }
        public static int TuftBudget(BiomeId biome) => biome == BiomeId.StarCemetery ? 84 : biome == BiomeId.Mycelium ? 112 : 24;
    }
}
