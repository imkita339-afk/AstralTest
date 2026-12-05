using UnityEngine;

namespace Astral
{
    // A load on the contact frame, a short compression, then a smooth release.
    // Sample absolute frame time so simulation substeps never consume a visual impulse.
    internal struct ActionPulse
    {
        double began;
#if UNITY_EDITOR
        internal static double? OfflineClock;
        static double Now => OfflineClock ?? Time.timeAsDouble;
#else
        static double Now => Time.timeAsDouble;
#endif
        float peak, duration, hold;

        // hold: seconds the pulse stays at its crest (a hit-stop) before the release.
        public void Play(float amplitude, float seconds, float startsIn = 0, float hold = 0)
        {
            began = Now + startsIn;
            peak = amplitude;
            duration = seconds;
            this.hold = Mathf.Max(0, hold);
        }

        public float Value
        {
            get
            {
                if (duration <= 0) return 0;
                const float crest = .16f;
                float elapsed = (float)(Now - began);
                if (elapsed > crest * duration) elapsed = Mathf.Max(crest * duration, elapsed - hold);
                float t = elapsed / duration;
                if (t < 0 || t >= 1) return 0;
                return peak * (t < crest
                    ? Mathf.SmoothStep(.65f, 1, t / crest)
                    : Mathf.SmoothStep(1, 0, (t - crest) / (1 - crest)));
            }
        }
    }
}
