using UnityEngine;

namespace Astral
{
    // A load on the contact frame, a short compression, then a smooth release.
    // Sample absolute frame time so simulation substeps never consume a visual impulse.
    internal struct ActionPulse
    {
        double began;
        float peak, duration;

        public void Play(float amplitude, float seconds, float startsIn = 0)
        {
            began = Time.timeAsDouble + startsIn;
            peak = amplitude;
            duration = seconds;
        }

        public float Value
        {
            get
            {
                if (duration <= 0) return 0;
                float t = (float)(Time.timeAsDouble - began) / duration;
                if (t < 0 || t >= 1) return 0;
                const float crest = .16f;
                return peak * (t < crest
                    ? Mathf.SmoothStep(.65f, 1, t / crest)
                    : Mathf.SmoothStep(1, 0, (t - crest) / (1 - crest)));
            }
        }
    }
}
