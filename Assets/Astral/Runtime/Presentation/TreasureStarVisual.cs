using Astral.Core;
using UnityEngine;

namespace Astral
{
    internal sealed class TreasureStarVisual : MonoBehaviour
    {
        Sprite icon;
        internal static string QualityMark(ItemSpec star) => star.Power switch { 1=>"I",2=>"II",3=>"III",_=>"" };

        internal static TreasureStarVisual Create(Transform parent,StarAsset asset)
        {
            var root=new GameObject("Treasure star / "+asset.Spec.Name);
            root.transform.SetParent(parent,false);
            var view=root.AddComponent<TreasureStarVisual>();
            var atlas=Resources.Load<Texture2D>("Progression/AttributeAtlas");
            var uv=CosmicUI.AttributeUv(asset.Spec.Attribute);
            var rect=new Rect(uv.x*atlas.width,uv.y*atlas.height,uv.width*atlas.width,uv.height*atlas.height);
            float size=1.25f+.22f*asset.Spec.Power;
            view.icon=Sprite.Create(atlas,rect,Vector2.one*.5f,rect.width/size,0,SpriteMeshType.FullRect);
            root.AddComponent<SpriteRenderer>().sprite=view.icon;

            var label=new GameObject("Quality").AddComponent<TextMesh>();
            label.transform.SetParent(root.transform,false);
            label.transform.localPosition=Vector3.up*(size*.5f+.05f);
            label.font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.GetComponent<MeshRenderer>().sharedMaterial=label.font.material;
            label.fontSize=48;label.characterSize=.08f;label.anchor=TextAnchor.LowerCenter;
            label.color=Color.Lerp(asset.Tint,Color.white,.7f);
            label.text=QualityMark(asset.Spec);
            return view;
        }

        void OnDestroy() { if(icon) Destroy(icon); }
    }
}
