using UnityEditor;
using UnityEngine;

namespace Astral.Editor
{
    // Import rules for the three anomalies (Tools/Blender/rig_anomalies.py): the game poses the bones itself
    // (AnomalyRig) and builds their materials from the textures beside the models.
    sealed class AnomalyModelImport : AssetPostprocessor
    {
        const string Root="Assets/Astral/Resources/Anomalies/";
        void OnPreprocessModel()
        {
            if(!assetPath.StartsWith(Root) || !assetPath.EndsWith(".fbx")) return;
            var importer=(ModelImporter)assetImporter;
            importer.isReadable=true;    // measured once when the rig is built
            importer.materialImportMode=ModelImporterMaterialImportMode.None;
            importer.animationType=ModelImporterAnimationType.Generic;
            importer.importAnimation=false;
            importer.importCameras=false;
            importer.importLights=false;
            importer.importBlendShapes=false;
            importer.optimizeBones=false;   // keep the weightless markers
            importer.skinWeights=ModelImporterSkinWeights.Standard;
        }
        void OnPreprocessTexture()
        {
            if(!assetPath.StartsWith(Root)) return;
            var importer=(TextureImporter)assetImporter;
            if(assetPath.Contains("_Normal")) importer.textureType=TextureImporterType.NormalMap;
            if(assetPath.Contains("_MetalGloss")) importer.sRGBTexture=false;
            importer.maxTextureSize=2048;importer.anisoLevel=4;
        }
    }
}
