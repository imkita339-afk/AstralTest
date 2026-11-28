using Astral.Core;
using UnityEngine;

namespace Astral
{
    [CreateAssetMenu(menuName = "Astral/Inventory item")]
    public sealed class StarAsset : ScriptableObject
    {
        public ItemSpec Spec = new ItemSpec();
        public Color Tint = new Color(.45f,.85f,1);
        [TextArea] public string Description;
        void OnValidate()
        {
            Spec.Ports = Mathf.Clamp(Spec.Ports,0,6);
            Spec.Radius=Mathf.Clamp(Spec.Radius,.06f,.6f);Spec.Rarity=Mathf.Clamp(Spec.Rarity,1,5);
            Spec.FieldExpansion=float.IsFinite(Spec.FieldExpansion) ? Mathf.Max(0,Spec.FieldExpansion) : 0;
            Spec.Reach = Mathf.Clamp(Spec.Reach,1,6);
            Spec.Power = Mathf.Max(0,Spec.Power);
            Spec.SupportPower = Mathf.Clamp(Spec.SupportPower,0,.6f);
        }
    }
}
