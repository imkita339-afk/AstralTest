using Astral.Core;
using UnityEngine;

namespace Astral
{
    internal sealed class ExpeditionMusic : MonoBehaviour
    {
        enum Intensity { Explore, Combat, Boss }

        sealed class Track
        {
            public readonly string Name;
            public readonly float Gain, EntrySeconds;
            public AudioSource Source;
            public float Power, StartPower;
            public int Bookmark;

            public Track(string name, float gain, float entrySeconds = 0)
            {
                Name = name;
                Gain = gain;
                EntrySeconds = entrySeconds;
            }
        }

        // Rows follow BiomeId. Gains match the measured loudness of these stereo masters.
        // The combat entry points land on drum hits past the quieter opening bars.
        readonly Track[,] tracks =
        {
            { new Track("StarCemeteryExplore", .36f, 1.4f), new Track("StarCemeteryCombat", .31f, 13.52f), new Track("Karax", .35f) },
            { new Track("MyceliumExplore", .34f, 1.5f), new Track("MyceliumCombat", .36f, 4.29f), new Track("Cibarius", .39f) },
            { new Track("WasteChuteExplore", .32f, 1.9f), new Track("WasteChuteCombat", .30f, 9.31f), new Track("Creators", .34f) }
        };
        static ExpeditionMusic instance;
        Track target;
        float progress = 1, duration = 1, nextCheck;
        float karaxDuck, creatorsHush, wantedHush;

        internal static void Ensure()
        {
            if (instance) return;
            var root = new GameObject("Expedition music");
            DontDestroyOnLoad(root);
            instance = root.AddComponent<ExpeditionMusic>();
        }

        internal static void DuckKarax(float amount = 1)
        {
            if (instance) instance.karaxDuck = Mathf.Max(instance.karaxDuck, amount);
        }

        Track SelectTrack(out Intensity intensity)
        {
            intensity = Intensity.Explore;
            wantedHush = 0;
            var run = RunDirector.Instance;
            var hero = AstralPlayer.Local;
            var world = SectorWorld.Instance;
            if (!run || !run.IsSpawned || !hero || !hero.IsSpawned || !world || world.Layout == null ||
                RunDirector.WaitingForFloor || RunDirector.Ended(run.Phase.Value)) return null;

            bool encounter = run.ActiveEncounters.Value != 0;
            int room = run.ActiveRoom.Value;
            var biome = encounter ? world.RoomBiome(room) : world.BiomeAt(hero.transform.position);
            if (encounter || run.Phase.Value == RunPhase.Combat && run.Remaining.Value > 0)
            {
                intensity = Intensity.Combat;
                // Ordinary end rooms can also contain an elite. Only the named bosses get a boss score.
                foreach (var enemy in AstralEnemy.Live)
                {
                    if (!enemy || !enemy.IsSpawned || enemy.Health.Value <= 0 || enemy.DeathPresented ||
                        (encounter && enemy.HomeZone.Value != room)) continue;
                    if (enemy.IsKarax) biome = BiomeId.StarCemetery;
                    else if (enemy.IsCibarius) biome = BiomeId.Mycelium;
                    else if (enemy.LeadsAnomalies)
                    {
                        biome = BiomeId.WasteChute;
                        var mode = enemy.Anomaly.Value.Mode;
                        if (mode == AnomalyMode.Finale)
                        {
                            intensity = Intensity.Explore;
                            break;
                        }
                        wantedHush = mode == AnomalyMode.Charge ? 1 : mode == AnomalyMode.Intro ? .5f : 0;
                    }
                    else continue;
                    intensity = Intensity.Boss;
                    break;
                }
            }
            return tracks[(int)biome, (int)intensity];
        }

        void ChangeTo(Track next, Intensity intensity)
        {
            if (next == target) return;
            if (next != null)
            {
                if (!next.Source)
                {
                    var voice = new GameObject(next.Name);
                    voice.transform.SetParent(transform, false);
                    next.Source = voice.AddComponent<AudioSource>();
                    next.Source.playOnAwake = false;
                    next.Source.loop = true;
                    next.Source.spatialBlend = 0;
                    next.Source.priority = 32;
                    next.Source.volume = 0;
                    next.Source.clip = Resources.Load<AudioClip>("ExpeditionMusic/" + next.Name);
                    if (!next.Source.clip) Debug.LogError("Missing expedition music: " + next.Name);
                }
                if (!next.Source.clip) return;
                if (!next.Source.isPlaying)
                {
                    int entry = Mathf.RoundToInt(next.EntrySeconds * next.Source.clip.frequency);
                    next.Source.timeSamples = intensity == Intensity.Boss || next.Bookmark == 0 ? entry : next.Bookmark;
                    next.Source.Play();
                }
            }

            // Snapshot every audible voice. A reversal halfway through a fade starts from the actual mix.
            foreach (var track in tracks) track.StartPower = track.Power;
            duration = next == null ? .85f : intensity == Intensity.Explore ? 3.2f :
                       intensity == Intensity.Boss ? 2f : 1.5f;
            target = next;
            progress = 0;
        }

        void LateUpdate()
        {
            if (AudioListener.pause) return;
            if (Time.unscaledTime >= nextCheck)
            {
                var next = SelectTrack(out var intensity);
                ChangeTo(next, intensity);
                nextCheck = Time.unscaledTime + .10f;
            }
            if (progress >= 1 && target == null) return;
            float delta = Mathf.Min(Time.unscaledDeltaTime, .1f);
            progress = Mathf.MoveTowards(progress, 1, delta / duration);
            float blend = Mathf.SmoothStep(0, 1, progress);
            karaxDuck = Mathf.MoveTowards(karaxDuck, 0, delta * .8f);
            creatorsHush = Mathf.MoveTowards(creatorsHush, wantedHush, delta * 3);
            foreach (var track in tracks)
            {
                if (!track.Source) continue;
                track.Power = Mathf.Lerp(track.StartPower, track == target ? 1 : 0, blend);
                float gain = track.Gain;
                if (track == tracks[(int)BiomeId.StarCemetery, (int)Intensity.Boss]) gain *= 1 - .5f * karaxDuck;
                if (track == tracks[(int)BiomeId.WasteChute, (int)Intensity.Boss]) gain *= 1 - .55f * creatorsHush;
                track.Source.volume = Mathf.Sqrt(track.Power) * gain;
                if (progress < 1 || track == target) continue;
                if (track.Source.isPlaying)
                {
                    track.Bookmark = track.Source.timeSamples;
                    track.Source.Stop();
                }
                if (target == null) track.Bookmark = 0;
            }
        }
    }
}
