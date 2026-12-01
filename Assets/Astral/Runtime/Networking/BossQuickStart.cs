using System.Collections;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    // -astralBoss: starts a solo run and moves it to Cibarius's floor, the hero at the door of his arena.
    internal sealed class BossQuickStart : MonoBehaviour
    {
        IEnumerator Start()
        {
            var session=GetComponent<AstralSession>();
            yield return new WaitForSeconds(1);
            session.ForcedBiome=(int)BiomeId.Mycelium;
            session.StartSolo();
            float deadline=Time.realtimeSinceStartup+40;
            while(!(AstralPlayer.Local && RunDirector.Instance && RunDirector.Instance.IsSpawned && SectorWorld.Instance && SectorWorld.Instance.Layout!=null))
            {
                if(Time.realtimeSinceStartup>deadline) { Destroy(this);yield break; }
                yield return null;
            }
            yield return new WaitForSeconds(1.5f);
            RunDirector.Instance.JumpToBossFloor();
            Destroy(this);
        }
    }
}
