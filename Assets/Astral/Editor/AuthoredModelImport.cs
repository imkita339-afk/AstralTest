using UnityEditor;

namespace Astral.Editor
{
    // Import rules for the rigged creature models built in Blender (Tools/Blender/rig_*.py).
    // The game skins or poses them itself: it reads vertices, weights and bones at runtime,
    // uses the hand-made <id>.mat next to the model and never plays imported animation clips.
    sealed class AuthoredModelImport : AssetPostprocessor
    {
        static readonly string[] Models=
        {
            "Assets/Astral/Resources/MyceliumWyrm/MyceliumWyrm.fbx",
            "Assets/Astral/Resources/DrillWorm/DrillWorm.fbx",
            "Assets/Astral/Resources/InfectedBeetle/InfectedBeetle.fbx",
            "Assets/Astral/Resources/MushroomEye/MushroomEye.fbx",
            "Assets/Astral/Resources/CoilRobot/CoilRobot.fbx",
        };

        void OnPreprocessModel()
        {
            if(System.Array.IndexOf(Models,assetPath)<0) return;
            var importer=(ModelImporter)assetImporter;
            importer.isReadable=true;
            importer.materialImportMode=ModelImporterMaterialImportMode.None;
            importer.animationType=ModelImporterAnimationType.Generic;
            importer.importAnimation=false;
            importer.importCameras=false;
            importer.importLights=false;
            importer.importBlendShapes=false;
            // Keep every bone, including the weightless Root, so names match the rig description.
            importer.optimizeBones=false;
            importer.skinWeights=ModelImporterSkinWeights.Standard;
        }
    }
}
