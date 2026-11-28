using UnityEngine;

namespace Astral
{
    public sealed partial class NebulaHeroVisual
    {
        GravihammerVisual hammerVisual;
        void TickHammerPresentation(float time)
        {
            if(!Owner || Preview) return;
            if(!hammerVisual)
            {
                var go=new GameObject("Equipped Gravihammer"){layer=2};go.transform.SetParent(bodyRoot,false);
                hammerVisual=go.AddComponent<GravihammerVisual>();hammerVisual.Initialize(Owner);
            }
            hammerVisual.Animate(time,measuredVelocity,hands[1],hands[0]);
        }
    }
}
