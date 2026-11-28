using Astral.Core;
using UnityEngine;

namespace Astral
{
    internal static class PlanetFlightMath
    {
        public static System.Numerics.Vector3 N(Vector3 value) => new System.Numerics.Vector3(value.x,value.y,value.z);
        public static Vector3 U(System.Numerics.Vector3 value) => new Vector3(value.X,value.Y,value.Z);
        public static EarthBallistics.State State(Vector3 position,Vector3 velocity) => new EarthBallistics.State(N(position),N(velocity));
    }
}
