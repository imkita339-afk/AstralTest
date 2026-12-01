using UnityEditor;

namespace Astral.Editor
{
    // Import rules for the Cibarius boss rig (Tools/Blender/rig_cibarius.py): the game poses the bones itself
    // (CibariusRig), shares one hand-made material across the five slots and plays no imported clips.
    sealed class CibariusModelImport : AssetPostprocessor
    {
        const string Model="Assets/Astral/Resources/Cibarius/Cibarius.fbx";

        void OnPreprocessModel()
        {
            if(assetPath!=Model) return;
            var importer=(ModelImporter)assetImporter;
            importer.isReadable=false;
            importer.materialImportMode=ModelImporterMaterialImportMode.None;
            importer.animationType=ModelImporterAnimationType.Generic;
            importer.importAnimation=false;
            importer.importCameras=false;
            importer.importLights=false;
            importer.importBlendShapes=false;
            // Keep every bone, including the weightless markers, so names match the rig description.
            importer.optimizeBones=false;
            importer.skinWeights=ModelImporterSkinWeights.Standard;
        }
    }
}
