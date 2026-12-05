using System.Collections.Generic;
using UnityEngine;

namespace Astral
{
    // The old generated root is disabled before deferred destruction. Its lease
    // therefore releases cloned materials even when renderer enumeration skips
    // inactive children. Never register shared project assets here.
    public sealed class WorldPolishResourceOwner : MonoBehaviour
    {
        readonly HashSet<Material> materials=new HashSet<Material>();
        readonly HashSet<Texture> textures=new HashSet<Texture>();
        public int MaterialCount=>materials.Count;
        public void Own(Material clone) { if(clone)materials.Add(clone); }
        public void Own(Texture generated) { if(generated)textures.Add(generated); }
        void OnDestroy()
        {
            foreach(var material in materials)WorldPolishLifetime.Release(material);
            foreach(var texture in textures)WorldPolishLifetime.Release(texture);
            materials.Clear();
            textures.Clear();
        }
    }
}
