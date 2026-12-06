using UnityEngine;

namespace Astral
{
    internal enum GameSound : byte
    {
        Swing, Pulse, Miss, Hit, HammerLift, HammerSwing, HammerHit, HammerGround,
        Hurt, Parry, Dash, Land, Inventory, EnemyWindup, EnemyStrike, StepStone, StepSpore, StepMetal,
        Thrust, Blink, Whip
    }

    internal sealed class GameplayAudio : MonoBehaviour
    {
        sealed class Cue
        {
            public readonly AudioClip[] Clips;
            public readonly float Gain, Range, Retrigger, PitchSpread;
            public readonly int Priority, Limit;
            public readonly bool AtPoint;
            int last = -1;

            public Cue(GameSound sound, float gain, int priority, float range, float retrigger,
                       int limit = 3, bool atPoint = false, float pitchSpread = .034f)
            {
                // Variants are optional: Swing, SwingB, SwingC... Picking never repeats the previous take.
                string path = "GameplayAudio/" + sound;
                var found = new System.Collections.Generic.List<AudioClip>();
                var first = Resources.Load<AudioClip>(path);
                if (first) found.Add(first);
                for (char suffix = 'B'; suffix <= 'F'; suffix++)
                {
                    var clip = Resources.Load<AudioClip>(path + suffix);
                    if (!clip) break;
                    found.Add(clip);
                }
                if (found.Count == 0) Debug.LogError("Missing gameplay audio: " + path);
                Clips = found.ToArray();
                Gain = gain; Priority = priority; Range = range; Retrigger = retrigger;
                Limit = limit; AtPoint = atPoint; PitchSpread = pitchSpread;
            }
            public AudioClip Clip => Clips.Length > 0 ? Clips[0] : null;
            public AudioClip Next(System.Random random)
            {
                if (Clips.Length <= 1) return Clip;
                int pick = random.Next(Clips.Length - 1);
                if (pick >= last) pick++;
                last = pick;
                return Clips[pick];
            }
        }

        struct Voice
        {
            public AudioSource Source;
            public GameSound Sound;
            public ulong Actor;
            public double Started, Ends;
            public int Priority;
            public float Gain;
        }

        static GameplayAudio instance;
        readonly Voice[] voices = new Voice[16];
        readonly System.Random variation = new System.Random();
        Cue[] cues;
        Transform listener;
        double dangerUntil;
        float backgroundGain = 1;
        const float MixGain = .78f;
        const int BackgroundPriority = 95;

        void Awake()
        {
            instance = this;
            cues = new Cue[System.Enum.GetValues(typeof(GameSound)).Length];
            void Add(GameSound sound, float gain, int priority, float range, float retrigger,
                     int limit = 3, bool atPoint = false, float pitch = .034f)
                => cues[(int)sound] = new Cue(sound, gain, priority, range, retrigger, limit, atPoint, pitch);

            // Unity's lower numeric priorities are more important. Leave headroom for
            // damage and telegraphs when several players strike the same pack.
            Add(GameSound.Swing,       .42f, 98, 20, .060f, pitch: .05f);
            Add(GameSound.Whip,        .58f, 73, 27, .075f, pitch: .04f);
            Add(GameSound.Pulse,       .42f, 90, 24, .060f);
            Add(GameSound.Miss,        .26f, 105, 16, .075f, pitch: .06f);
            Add(GameSound.Hit,         .68f, 50, 27, .075f, atPoint: true, pitch: .05f);
            Add(GameSound.HammerLift,  .32f, 98, 19, .090f);
            Add(GameSound.HammerSwing, .55f, 80, 29, .100f, pitch: .04f);
            Add(GameSound.HammerHit,   .80f, 44, 34, .085f, atPoint: true, pitch: .04f);
            Add(GameSound.HammerGround,.62f, 74, 31, .120f, atPoint: true);
            Add(GameSound.Hurt,        .76f, 12, 23, .115f);
            Add(GameSound.Parry,       .60f, 32, 24, .090f);
            Add(GameSound.Dash,        .53f, 73, 23, .110f, pitch: .045f);
            Add(GameSound.Land,        .56f, 96, 19, .150f, pitch: .05f);
            Add(GameSound.Inventory,   .47f, 40,  0, .130f, 1);
            Add(GameSound.EnemyWindup, .60f, 23, 33, .110f, atPoint: true);
            Add(GameSound.EnemyStrike, .49f, 70, 27, .090f, atPoint: true, pitch: .05f);
            // Steps rotate through several takes with a wider pitch spread, so a run never ticks.
            Add(GameSound.StepStone,   .36f, 118, 14, .055f, atPoint: true, pitch: .08f);
            Add(GameSound.StepSpore,   .34f, 118, 14, .055f, atPoint: true, pitch: .08f);
            Add(GameSound.StepMetal,   .33f, 118, 17, .055f, atPoint: true, pitch: .07f);
            Add(GameSound.Thrust,      .72f, 72, 25, .080f, pitch: .035f);
            Add(GameSound.Blink,       .62f, 70, 27, .080f, pitch: .03f);

            if (Camera.main) listener = Camera.main.transform;
            for (int i = 0; i < voices.Length; i++)
            {
                var go = new GameObject("Gameplay audio voice " + i);
                go.transform.SetParent(transform, false);
                var source = go.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.dopplerLevel = 0;
                source.rolloffMode = AudioRolloffMode.Linear;
                source.minDistance = 7; // The normal orbit camera sits six metres behind the hero.
                voices[i].Source = source;
            }
        }

        internal static void Play(GameSound sound, ulong actor, Vector3 point, bool focus, float strength = 1, float delay = 0, float rate = 1)
        {
            if (instance) instance.PlayCue(sound, actor, point, focus, strength, delay, rate);
        }

        void PlayCue(GameSound sound, ulong actor, Vector3 point, bool focus, float strength, float delay, float rate)
        {
            var cue = cues[(int)sound];
            if (!cue.Clip) return;
            bool spatial = !focus || cue.AtPoint;
            if (spatial && !listener && Camera.main) listener = Camera.main.transform;
            float distance = spatial && listener ? Vector3.Distance(listener.position, point) : 0;
            if (spatial && distance >= cue.Range) return;
            int priority = cue.Priority + (focus ? 0 : 37) + Mathf.RoundToInt(25 * distance / Mathf.Max(1, cue.Range));
            double now = AudioSettings.dspTime;
            int slot = FindVoice(sound, actor, priority, now, cue);
            if (slot < 0) return;

            ref Voice voice = ref voices[slot];
            var source = voice.Source;
            source.Stop();
            source.transform.position = point;
            source.spatialBlend = spatial ? 1 : 0;
            source.maxDistance = Mathf.Max(8, cue.Range);
            source.priority = priority;
            source.pitch = rate * (1 + ((float)variation.NextDouble() * 2 - 1) * cue.PitchSpread);
            voice.Gain = MixGain * cue.Gain * strength * (focus ? 1 : .59f);
            source.volume = voice.Gain * (priority >= BackgroundPriority ? backgroundGain : 1);
            source.clip = cue.Next(variation);
            // Hitscan decides in the swing frame. Let a whiff trail the blade so
            // its air hiss is audible as the outcome of the stroke.
            if (sound == GameSound.Miss) delay += .055f;
            if (delay > 0) source.PlayDelayed(delay); else source.Play();
            voice.Sound = sound; voice.Actor = actor; voice.Priority = priority;
            voice.Started = now; voice.Ends = now + delay + source.clip.length / source.pitch;
            if (focus && (sound == GameSound.Hurt || (sound == GameSound.EnemyWindup && distance < 22)))
                dangerUntil = System.Math.Max(dangerUntil, now + .24);
        }

        void Update()
        {
            double now = AudioSettings.dspTime;
            bool danger = now < dangerUntil;
            float target = danger ? .64f : 1;
            if (backgroundGain == target) return;
            backgroundGain = Mathf.MoveTowards(backgroundGain, target, Time.unscaledDeltaTime * (danger ? 15 : 2.4f));
            foreach (var voice in voices)
                if (voice.Ends > now && voice.Priority >= BackgroundPriority)
                    voice.Source.volume = voice.Gain * backgroundGain;
        }

        int FindVoice(GameSound sound, ulong actor, int priority, double now, Cue cue)
        {
            int free = -1, weakest = -1, weakestSame = -1, same = 0;
            for (int i = 0; i < voices.Length; i++)
            {
                ref Voice v = ref voices[i];
                if (v.Ends > 0 && v.Sound == sound && v.Actor == actor && now - v.Started < cue.Retrigger) return -1;
                if (v.Ends <= now) { if (free < 0) free = i; continue; }
                if (weakest < 0 || v.Priority > voices[weakest].Priority) weakest = i;
                if (v.Sound != sound) continue;
                same++;
                if (weakestSame < 0 || v.Priority > voices[weakestSame].Priority) weakestSame = i;
            }
            if (same >= cue.Limit) weakest = weakestSame;
            else if (free >= 0) return free;
            return weakest >= 0 && priority < voices[weakest].Priority ? weakest : -1;
        }

        void OnDestroy() { if (instance == this) instance = null; }
    }
}
