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
        public int TopologySeed => TowerRoute.Seed(RunSeed,Stage,LocalFloor,0);
        public int DressingSeed => TowerRoute.Seed(RunSeed,Stage,LocalFloor,1);
        public int EncounterSeed => TowerRoute.Seed(RunSeed,Stage,LocalFloor,2);
        public int GlobalFloor => Stage*TowerRoute.FloorsPerStage+LocalFloor;
        public void NetworkSerialize<T>(BufferSerializer<T> s) where T:IReaderWriter
        {
            s.SerializeValue(ref RunSeed);s.SerializeValue(ref Stage);s.SerializeValue(ref LocalFloor);
            s.SerializeValue(ref Revision);s.SerializeValue(ref Biome);s.SerializeValue(ref EndBoss);
            s.SerializeValue(ref Mode);
        }
        public bool Equals(RunFloorState other) => RunSeed==other.RunSeed && Stage==other.Stage && LocalFloor==other.LocalFloor && Revision==other.Revision && Biome==other.Biome && EndBoss==other.EndBoss && Mode==other.Mode;
    }
}
