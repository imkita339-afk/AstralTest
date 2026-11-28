using System;
using UnityEngine;

namespace Astral.MenuKit
{
    // Opacity belongs to the surface; only the painted layers move. Text and hit
    // regions retain their layout throughout a transition. No coroutine can outlive
    // a retarget, and callbacks never gate the availability of the next screen.
    [RequireComponent(typeof(CanvasGroup))]
    public sealed class MenuKitTransition : MonoBehaviour
    {
        CanvasGroup group;
        RectTransform[] artwork = Array.Empty<RectTransform>();
        Vector2[] rest = Array.Empty<Vector2>();
        Func<bool> reducedEffects;
        Action completion;
        float elapsed, duration, fromAlpha, toAlpha;
        Vector2 fromOffset, toOffset, currentOffset;
        bool running, wasReduced;

        public CanvasGroup Group => group ? group : group = GetComponent<CanvasGroup>();
        public bool IsRunning => running;

        public void Configure(Func<bool> reduced, params RectTransform[] layers)
        {
            reducedEffects = reduced;
            artwork = layers;
            rest = new Vector2[layers.Length];
            for (int i = 0; i < layers.Length; i++) rest[i] = layers[i].anchoredPosition;
        }

        public void Reveal(Vector2 offset, float seconds, float initialAlpha = .82f)
        {
            Group.alpha = initialAlpha;
            SetOffset(IsReduced ? Vector2.zero : offset);
            FadeTo(1, seconds, Vector2.zero);
        }

        public void FadeTo(float alpha, float seconds, Vector2 offset, Action finished = null)
        {
            // Reopening/closing uses the current visual state, with no jump or
            // queued completion from an obsolete transition.
            wasReduced = IsReduced;
            fromAlpha = Group.alpha; toAlpha = alpha;
            fromOffset = wasReduced ? Vector2.zero : currentOffset;
            toOffset = wasReduced ? Vector2.zero : offset;
            duration = wasReduced ? Mathf.Min(seconds, .08f) : seconds;
            elapsed = 0; completion = finished; running = true;
            SetOffset(fromOffset);
        }

        bool IsReduced => reducedEffects != null && reducedEffects();

        void LateUpdate()
        {
            if (!running) return;
            if (IsReduced && !wasReduced)
            {
                // A preference change during an entrance also removes travel.
                fromAlpha = Group.alpha; fromOffset = toOffset = Vector2.zero;
                duration = Mathf.Min(.08f, Mathf.Max(0, duration - elapsed));
                elapsed = 0; wasReduced = true;
            }
            elapsed += Time.unscaledDeltaTime;
            float t = duration > 0 ? Mathf.Clamp01(elapsed / duration) : 1;
            float eased = EaseOut(t);
            Group.alpha = Mathf.LerpUnclamped(fromAlpha, toAlpha, eased);
            SetOffset(Vector2.LerpUnclamped(fromOffset, toOffset, eased));
            if (t < 1) return;
            running = false;
            var finished = completion; completion = null;
            finished?.Invoke();
        }

        // Normalized exponential: exact endpoints, quick arrival, quiet settling.
        public static float EaseOut(float t)
        {
            t = Mathf.Clamp01(t);
            return (1 - Mathf.Pow(2, -8 * t)) / (1 - 1f / 256);
        }

        void SetOffset(Vector2 value)
        {
            currentOffset = value;
            for (int i = 0; i < artwork.Length; i++)
                if (artwork[i]) artwork[i].anchoredPosition = rest[i] + value;
        }

        void OnDisable()
        {
            running = false; completion = null;
            Group.alpha = 1;
            SetOffset(Vector2.zero);
        }
    }
}
