using UnityEngine;
namespace Astral
{
    internal static class WorldPolishLifetime
    {
        internal static void Release(Object value)
        { if(!value)return;if(Application.isPlaying)Object.Destroy(value);else Object.DestroyImmediate(value); }
    }
}
