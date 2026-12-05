using UnityEditor;

namespace Astral.Editor
{
    // The hero's robe, gloves and boots (Tools/Blender/package_hero_outfit.py -> Assets/Astral/Resources/HeroOutfit).
    public static partial class PrototypeSetup
    {
        const string HeroOutfitArt="Assets/Astral/Resources/HeroOutfit/";

        static void EnsureHeroOutfit()
        {
            // No materials inside the FBX: an embedded "HeroOutfit" would shadow HeroOutfit.mat in Resources.Load.
            if(AssetImporter.GetAtPath(HeroOutfitArt+"HeroOutfit.fbx") is ModelImporter model && model.materialImportMode!=ModelImporterMaterialImportMode.None)
            { model.materialImportMode=ModelImporterMaterialImportMode.None;model.SaveAndReimport(); }
            PackagedWeaponMaterial(HeroOutfitArt,"HeroOutfit","HeroOutfit");
        }
    }
}
