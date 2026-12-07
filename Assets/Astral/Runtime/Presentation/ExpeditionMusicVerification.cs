#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Linq;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    // Exercises the imported streams and the mixer through actual room entry, clearance and boss spawns.
    internal sealed class ExpeditionMusicVerification : MonoBehaviour
    {
        readonly float[] samples = new float[1024];
        ExpeditionMusic music;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void StartReview()
        {
            if (!Environment.GetCommandLineArgs().Contains("-astral-music-review") ||
                FindAnyObjectByType<ExpeditionMusicVerification>()) return;
            var root = new GameObject("Expedition music review");
            DontDestroyOnLoad(root);
            root.AddComponent<ExpeditionMusicVerification>();
        }

        IEnumerator Until(Func<bool> ready, string condition)
        {
            float deadline = Time.realtimeSinceStartup + 65;
            float reportAt = Time.realtimeSinceStartup + 8;
            while (!ready())
            {
                if (Time.realtimeSinceStartup > reportAt)
                {
                    var run = RunDirector.Instance;
                    string state = run && run.IsSpawned ? run.Floor.Value.Biome + "/" + run.Phase.Value + " room " + run.ActiveRoom.Value : "no run";
                    string voices = string.Join(", ", music.GetComponentsInChildren<AudioSource>().Select(s =>
                        s.name + " " + s.isPlaying + " vol " + s.volume + " sample " + s.timeSamples + " " +
                        (s.clip ? s.clip.channels + "ch " + s.clip.loadType + " " + s.clip.loadState : "missing clip")));
                    Debug.Log("MUSIC WAIT " + condition + " | " + state + " pending=" + RunDirector.WaitingForFloor +
                        " soloPause=" + AstralSession.SimulationPaused + " audioPause=" + AudioListener.pause +
                        " peak=" + samples.Max(s => Mathf.Abs(s)) + " | " + voices);
                    reportAt = Time.realtimeSinceStartup + 15;
                }
                if (Time.realtimeSinceStartup > deadline)
                {
                    Debug.LogError("MUSIC FAIL " + condition);
                    Application.Quit(1);
                    throw new TimeoutException(condition);
                }
                yield return null;
            }
            Debug.Log("MUSIC PASS " + condition);
        }

        AudioSource Source(string name)
        {
            var child = music.transform.Find(name);
            return child ? child.GetComponent<AudioSource>() : null;
        }

        bool Audible(string name)
        {
            var source = Source(name);
            return source && source.isPlaying && source.volume > .01f;
        }

        bool Solo(string name)
        {
            if (!Audible(name) || music.GetComponentsInChildren<AudioSource>().Count(s => s.isPlaying) != 1) return false;
            var source = Source(name);
            if (!source.loop || source.clip.channels != 2 || source.clip.loadType != AudioClipLoadType.Streaming) return false;
            source.GetOutputData(samples, 0);
            return samples.Any(s => Mathf.Abs(s) > .00002f);
        }

        static void Enter(SectorWorld world, int room)
        {
            var point = world.InnerPoint(room, world.ApproachPoint(room));
            AstralPlayer.Local.TeleportOwnerClientRpc(world.SurfacePoint(point, .2f));
        }

        static void ClearFixture()
        {
            foreach (var enemy in AstralEnemy.Snapshot)
                if (enemy && enemy.IsSpawned) enemy.NetworkObject.Despawn();
        }

        IEnumerator Start()
        {
            yield return null;
            music = FindAnyObjectByType<ExpeditionMusic>();
            var session = AstralSession.Instance;
            int attempts = session.Attempts;
            session.Port = 7926;
            session.RequestedSeed = 71334;
            session.ForcedBiome = (int)BiomeId.StarCemetery;
            // Endless opens with a single-biome floor, so exercise each complete pair in isolation.
            session.StartSolo(RunMode.Endless);
            PlayerPrefs.SetInt("Astral.Attempts", attempts);
            yield return Until(() => AstralPlayer.Local && RunDirector.Instance && RunDirector.Instance.IsSpawned, "local expedition started");
            var run = RunDirector.Instance;
            var world = SectorWorld.Instance;
            string[] bosses = { "Karax", "Cibarius", "Creators" };
            foreach (BiomeId biome in Enum.GetValues(typeof(BiomeId)))
            {
                string explore = biome + "Explore", combat = biome + "Combat", boss = bosses[(int)biome];
                if (biome != BiomeId.StarCemetery) run.BeginRun(71334, (int)biome, RunMode.Endless);
                yield return Until(() => !RunDirector.WaitingForFloor && run.Phase.Value == RunPhase.Sanctuary && Solo(explore), explore + " decodes in the start room");
                int calmPosition = Source(explore).timeSamples;
                int room = world.RoomOfKind(RoomKind.Combat);
                Enter(world, room);
                yield return Until(() => Audible(explore) && Audible(combat), explore + " overlaps " + combat);
                yield return Until(() => Solo(combat), combat + " streams alone");
                ClearFixture();
                yield return Until(() => Audible(combat) && Audible(explore) && Source(explore).timeSamples >= calmPosition,
                    combat + " fades back to the continuing exploration phrase");
                yield return Until(() => Solo(explore), explore + " after the room clears");

                if (biome == BiomeId.StarCemetery)
                {
                    // Re-enter combat and end it before the incoming voice has reached full volume.
                    int next = Enumerable.Range(1, world.Layout.Rooms.Count - 1).First(i =>
                        !run.IsCleared(i) && (world.Layout.Rooms[i].Kind == RoomKind.Combat || world.Layout.Rooms[i].Kind == RoomKind.Elite));
                    Enter(world, next);
                    yield return Until(() => Audible(explore) && Audible(combat), "short encounter begins during the same music session");
                    int before = Source(explore).timeSamples;
                    ClearFixture();
                    yield return Until(() => Solo(explore) && Source(explore).timeSamples > before, "interrupted fade reverses without restarting");
                }

                run.JumpToBossFloor(biome);
                yield return Until(() => !RunDirector.WaitingForFloor && run.Phase.Value == RunPhase.Sanctuary, boss + " arena ready");
                string approach = world.BiomeAt(AstralPlayer.Local.transform.position) + "Explore";
                yield return Until(() => Solo(approach), "local biome on approach to " + boss);
                Enter(world, world.Layout.End);
                yield return Until(() => Audible(approach) && Audible(boss), "entry into " + boss + " crossfades");
                yield return Until(() => Solo(boss), boss + " streams alone");
                ClearFixture();
                yield return Until(() => Audible(explore) && Audible(boss), boss + " overlaps the returning biome theme");
                yield return Until(() => Solo(explore), explore + " after the boss encounter");
            }
            run.BeginRun(71334, (int)BiomeId.StarCemetery, RunMode.Standard);
            yield return Until(() => !RunDirector.WaitingForFloor && world.MixedBiomes &&
                run.Phase.Value == RunPhase.Sanctuary && world.RoomBiome(0) != run.Floor.Value.Biome &&
                Solo(world.RoomBiome(0) + "Explore"), "mixed floor follows the local arrival biome");
            session.Leave();
            yield return Until(() => !music.GetComponentsInChildren<AudioSource>().Any(s => s.isPlaying) &&
                AstralSession.Instance && !AstralSession.Instance.Connected, "leaving the expedition releases the music voices");
            Debug.Log("MUSIC REVIEW PASSED");
            Application.Quit(0);
        }
    }
}
#endif
