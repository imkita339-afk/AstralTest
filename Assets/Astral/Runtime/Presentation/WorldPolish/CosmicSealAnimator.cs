using UnityEngine;

namespace Astral
{
    [DisallowMultipleComponent]
    public sealed class CosmicSealAnimator : MonoBehaviour
    {
        readonly SealTransitionState state = new SealTransitionState();
        Collider barrier;
        Renderer opaque, transition;
        GameObject mistRoot;
        BiomeAtmosphere mist;
        MaterialPropertyBlock properties;
        public bool LogicallyClosed => state.Closed;
        public float Visibility => state.Visibility;
        public bool IsAnimating => state.Animating;
        public bool CollisionEnabled => barrier && barrier.enabled;
        public void Initialize(Collider collision, Renderer backing, Renderer moving, GameObject mist)
        {
            barrier = collision; opaque = backing; transition = moving; mistRoot = mist;
            this.mist=mistRoot ? mistRoot.GetComponent<BiomeAtmosphere>() : null;
            properties = new MaterialPropertyBlock();
            barrier.enabled = false; Apply();
        }
        public bool SetClosed(bool closed)
        {
            bool reduced = AstralSession.Instance && AstralSession.Instance.ReducedEffects;
            return SetClosed(closed,reduced);
        }
        public bool SetClosed(bool closed,bool reduced)
        {
            bool changed = state.SetClosed(closed, reduced);
            // Neither animation progress nor activeSelf controls physics/nav truth.
            if (barrier) barrier.enabled = closed;
            Apply(); return changed;
        }
        void LateUpdate() => StepForReview(Time.deltaTime, AstralSession.Instance && AstralSession.Instance.ReducedEffects);
        public void StepForReview(float dt, bool reduced) { state.Step(dt, reduced); Apply(); }
        void Apply()
        {
            float v = state.Visibility;
            if (opaque) opaque.enabled = v >= .99999f;
            if (transition)
            {
                transition.enabled = v > .00001f && v < .99999f;
                if (properties != null)
                {
                    properties.SetFloat("_Reveal", v);
                    properties.SetFloat("_Motion", AstralSession.Instance && AstralSession.Instance.ReducedEffects ? 0 : 1);
                    transition.SetPropertyBlock(properties);
                }
            }
            if(mist)mist.SetVisualOpacity(v);
            if (mistRoot && mistRoot.activeSelf != (v > .00001f)) mistRoot.SetActive(v > .00001f);
        }
    }
}
