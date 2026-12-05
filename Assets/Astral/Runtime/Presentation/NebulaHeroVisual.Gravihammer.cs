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
            var held=hammerVisual.HeldModel;
            if(!held) return;
            if(hammerVisual.Holding)
            {
                GripHand(1,hammerVisual.MainHand,held.up,held.right,Grip.Handle);
                if(hammerVisual.HasSupportGrip) GripHand(0,hammerVisual.OtherHand,held.up,-held.right,Grip.Handle);
            }
            else
            {
                handGrip[0]=handGrip[1]=Grip.Open;
                gripWeight[0]=gripWeight[1]=1;
            }
        }
    }
}
