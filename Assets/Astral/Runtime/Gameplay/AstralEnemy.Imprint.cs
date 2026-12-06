using UnityEngine;

namespace Astral
{
    public sealed partial class AstralEnemy
    {
        internal bool SummonContact(Vector3 eye,float range,out Vector3 contact)
        {
            contact=default;
            return IsSpawned && Health.Value>0 && TryBodyArea(eye,eye,range,2.4f,out contact,out _);
        }
    }
}
