using System;

namespace Astral
{
    // Mechanical closed state changes immediately; only Visibility has a lifetime.
    public sealed class SealTransitionState
    {
        public const float CloseSeconds = .36f, OpenSeconds = .50f;
        public bool Closed { get; private set; }
        public float Visibility { get; private set; }
        public bool Animating => elapsed < duration;
        float elapsed, duration, from, target;
        public bool SetClosed(bool closed, bool reduced)
        {
            bool changed = Closed != closed;
            Closed = closed;
            if (reduced) { Snap(); return changed; }
            if (!changed) return false;
            from = Visibility; target = closed ? 1 : 0; elapsed = 0;
            duration = (closed ? CloseSeconds : OpenSeconds) * Math.Abs(target - from);
            if (duration < .00001f) Snap();
            return true;
        }
        public void Step(float dt, bool reduced)
        {
            if (reduced) { Snap(); return; }
            if (!Animating) return;
            elapsed = Math.Min(duration, elapsed + Math.Max(0, dt));
            float t = duration > 0 ? elapsed / duration : 1; t = t * t * (3 - 2 * t);
            Visibility = from + (target - from) * t;
            if (elapsed == duration) Visibility = target;
        }
        void Snap() { target = Closed ? 1 : 0; Visibility = target; elapsed = duration = 0; }
    }
}
