using System;
using System.Linq;
using UnityEngine;

namespace Astral
{
    [Serializable] public sealed class EnvironmentProp
    {
        public string Id;
        public GameObject Model;
        public Vector3 ColliderSize;
        // Extra materials that runtime-built scenery (pipes, decks) may borrow from this family.
        public Material[] Finishes;
    }
    [CreateAssetMenu(menuName="Astral/Environment library")]
    public sealed class EnvironmentLibrary : ScriptableObject
    {
        public EnvironmentProp[] Props;
        public EnvironmentProp Find(string id) => Props?.FirstOrDefault(p=>p.Id==id);
    }
}
