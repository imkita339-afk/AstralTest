using UnityEngine;

namespace Astral
{
    // Each replica of a player owns its own transient visual state. The server sends
    // individual resolved hits because several can share one replicated Health update.
    internal struct IncomingDamageFeedback
    {
        float receivedAt, strength, beforeHealth, afterHealth;
        internal Vector3 TowardSource { get; private set; }

        internal void Record(float before, float after, float maximum, Vector3 towardSource, float now)
        {
            // Keep the still-visible part of the last loss across a burst. A heal or
            // a change to the health cap breaks continuity between the two hits.
            beforeHealth = Mathf.Approximately(before, afterHealth) ? TrailHealth(before, now) : before;
            afterHealth = after;
            float fractionLost = (beforeHealth - after) / Mathf.Max(1, maximum);
            strength = Mathf.Clamp01(.26f + 1.65f * fractionLost);
            receivedAt = now;
            TowardSource = towardSource;
        }

        internal float Impact(float now)
        {
            float release = Mathf.InverseLerp(.055f, .23f + .19f * strength, now - receivedAt);
            return strength * (1 - Mathf.SmoothStep(0, 1, release));
        }

        internal float TrailHealth(float current, float now)
        {
            if (strength == 0 || current < afterHealth) return current;
            float release = Mathf.InverseLerp(.20f, .60f + .30f * strength, now - receivedAt);
            return Mathf.Max(current, Mathf.SmoothStep(beforeHealth, afterHealth, release));
        }
    }
}
