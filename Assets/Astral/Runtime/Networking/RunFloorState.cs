using System;
using Astral.Core;
using Unity.Netcode;

namespace Astral
{
    public enum RunMode { Standard, Endless }

    public struct RunFloorState : INetworkSerializable, IEquatable<RunFloorState>
    {
        public int RunSeed, Stage, LocalFloor, Revision;
        public BiomeId Biome;
        public bool EndBoss;
        public RunMode Mode;
        // Endless floors after the first: a contiguous neighbouring-biome zone. Decided by the
        // server when the floor is published and replicated with it, so every peer agrees.
        public bool Zoned, ZoneAtExit;
        public BiomeId ZoneBiome;
        public int TopologySeed => TowerRoute.Seed(RunSeed,Stage,LocalFloor,0);
        public int DressingSeed => TowerRoute.Seed(RunSeed,Stage,LocalFloor,1);
        public int EncounterSeed => TowerRoute.Seed(RunSeed,Stage,LocalFloor,2);
        public int GlobalFloor => Stage*TowerRoute.FloorsPerStage+LocalFloor;
        public void NetworkSerialize<T>(BufferSerializer<T> s) where T:IReaderWriter
        {
            s.SerializeValue(ref RunSeed);s.SerializeValue(ref Stage);s.SerializeValue(ref LocalFloor);
            s.SerializeValue(ref Revision);s.SerializeValue(ref Biome);s.SerializeValue(ref EndBoss);
            s.SerializeValue(ref Mode);
            s.SerializeValue(ref Zoned);s.SerializeValue(ref ZoneAtExit);s.SerializeValue(ref ZoneBiome);
        }
        public bool Equals(RunFloorState other) => RunSeed==other.RunSeed && Stage==other.Stage && LocalFloor==other.LocalFloor && Revision==other.Revision && Biome==other.Biome && EndBoss==other.EndBoss && Mode==other.Mode &&
            Zoned==other.Zoned && ZoneAtExit==other.ZoneAtExit && ZoneBiome==other.ZoneBiome;
    }
}
