using System.Collections;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    // -astralBoss: starts a solo run and moves it to Cibarius's floor, the hero at the door of his arena.
    // -astralBoss karax: the same at the door of Karax's arena (the last floor of a star cemetery stage).
    // -astralBoss anomalies: the same at the door of the three anomalies (the last floor of a waste chute stage).
    internal sealed class BossQuickStart : MonoBehaviour
    {
        internal string Boss="";
        BiomeId Biome => Boss=="karax" ? BiomeId.StarCemetery : Boss=="anomalies" ? BiomeId.WasteChute : BiomeId.Mycelium;
        IEnumerator Start()
        {
            var session=GetComponent<AstralSession>();
            yield return new WaitForSeconds(1);
            session.ForcedBiome=(int)Biome;
            session.StartSolo();
            float deadline=Time.realtimeSinceStartup+40;
            while(!(AstralPlayer.Local && RunDirector.Instance && RunDirector.Instance.IsSpawned && SectorWorld.Instance && SectorWorld.Instance.Layout!=null))
            {
                if(Time.realtimeSinceStartup>deadline) { Destroy(this);yield break; }
                yield return null;
            }
            yield return new WaitForSeconds(1.5f);
            RunDirector.Instance.JumpToBossFloor(Biome);
            Destroy(this);
        }
    }
}
