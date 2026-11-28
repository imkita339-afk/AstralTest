using UnityEngine;

namespace Astral
{
    public sealed class HeroMenuPreview : MonoBehaviour
    {
        HeroPortraitRig rig;
        float previewClock;
        HeroAppearanceAsset Appearance => AstralSession.Instance.Catalog.HeroAppearance;
        public Texture Portrait => rig?.Texture;
        void LateUpdate()
        {
            var session=AstralSession.Instance;
            if(!session || !Appearance) return;
            if(session.Connected) { Dispose();return; }
            var menu=session.GetComponent<AstralMenu>();
            if(menu && (!menu.IsOpen || menu.Page!="Main")) return;
            if(rig==null) rig=new HeroPortraitRig(Appearance);
            if(!session.ReducedEffects) previewClock+=Time.unscaledDeltaTime;
            rig.Render(previewClock,yaw:Mathf.Sin(previewClock*.16f)*8);
        }
        void Dispose() { rig?.Dispose();rig=null; }
        void OnDestroy() => Dispose();
    }
}
