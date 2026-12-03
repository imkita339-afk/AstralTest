using System.Linq;
using Astral.Core;
using UnityEditor;

namespace Astral.Editor
{
    // Bows: catalog entry and the two materials of the packaged models
    // (Tools/Blender/package_bows.py -> Assets/Astral/Resources/Bows).
    public static partial class PrototypeSetup
    {
        const string BowArt="Assets/Astral/Resources/Bows/";

        static void EnsureBowContent(GameCatalog catalog)
        {
            PackagedWeaponMaterial(BowArt,"Bows","BowsA");
            PackagedWeaponMaterial(BowArt,"Bows","BowsB");
            const string path=Root+"/Weapons/bow.asset";
            var bow=AssetDatabase.LoadAssetAtPath<WeaponAsset>(path);
            if(!bow)
            {
                bow=Asset<WeaponAsset>(path);
                bow.Form=WeaponForm.Bow;bow.DisplayName="Звёздный лук";
                bow.Description="Удерживай ЛКМ, чтобы натянуть тетиву, и отпусти. Дальше: Тройной залп, Созвездный град или Карабин.";
                var spec=BowRules.For(BowStage.Star);
                bow.Damage=spec.Shot.Base;bow.Interval=spec.Interval;bow.Range=spec.MaxRange;
                bow.Arc=10;bow.FlowCost=0;bow.BlockReduction=.3f;bow.ParryWindow=.12f;bow.UnlockVictories=0;
                EditorUtility.SetDirty(bow);
            }
            if(catalog.Weapons.Any(w=>w && w.Form==WeaponForm.Bow)) return;
            catalog.Weapons=catalog.Weapons.Append(bow).ToArray();
            EditorUtility.SetDirty(catalog);
        }
    }
}
