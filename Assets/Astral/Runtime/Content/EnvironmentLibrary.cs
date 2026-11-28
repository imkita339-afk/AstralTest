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
    }
    [CreateAssetMenu(menuName="Astral/Environment library")]
    public sealed class EnvironmentLibrary : ScriptableObject
    {
        public EnvironmentProp[] Props;
        public EnvironmentProp Find(string id) => Props?.FirstOrDefault(p=>p.Id==id);
    }
}
