using System;
using System.Collections.Generic;

namespace Astral.Core
{
    [Serializable]
    public struct Island
    {
        public float X, Y, Z, Radius;
        public Island(float x, float y, float z, float radius) { X=x; Y=y; Z=z; Radius=radius; }
    }
    public static class SectorLayout
    {
        // Private PRNG avoids Unity/global RNG changes altering terrain across peers.
        public static List<Island> Generate(int seed, int count, float spacing = 23)
        {
            var rng = new Random(seed);
            var result = new List<Island> { new Island(0,0,0,15) };
            count = Math.Max(3, Math.Min(12, count));
            for (int i=1; i<count; i++)
            {
                float angle = i * 2.39996323f + (float)rng.NextDouble() * .22f;
                float radius = spacing * (1 + (i-1) / 5f);
                result.Add(new Island((float)Math.Cos(angle)*radius, rng.Next(-1,3), (float)Math.Sin(angle)*radius, 10 + rng.Next(0,4)));
            }
            return result;
        }
    }
}
