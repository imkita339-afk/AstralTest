using UnityEditor;

namespace Astral.Editor
{
    // Import rules for Karax and his minions (Tools/Blender/rig_karax.py): the game poses the bones itself
    // (KaraxRig, KaraxMinionRig), shares one hand-made material per package and plays no imported clips.
    sealed class KaraxModelImport : AssetPostprocessor
    {
        void OnPreprocessModel()
        {
            if(!assetPath.StartsWith("Assets/Astral/Resources/Karax/") && !assetPath.StartsWith("Assets/Astral/Resources/KaraxMinions/")) return;
            if(!assetPath.EndsWith(".fbx")) return;
            var importer=(ModelImporter)assetImporter;
            importer.isReadable=false;
            importer.materialImportMode=ModelImporterMaterialImportMode.None;
            importer.animationType=ModelImporterAnimationType.Generic;
            importer.importAnimation=false;
            importer.importCameras=false;
            importer.importLights=false;
            importer.importBlendShapes=false;
            // Keep every bone, the weightless markers too, so names match the rig description.
            importer.optimizeBones=false;
            importer.skinWeights=ModelImporterSkinWeights.Standard;
        }
    }
}
