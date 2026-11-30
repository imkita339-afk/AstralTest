using UnityEditor;
using UnityEngine;

namespace Astral.Editor
{
    // Project-wide performance setup, applied before every Windows build.
    public static class PerformanceSettings
    {
        [MenuItem("Astral/Performance/Apply player settings")]
        public static void Apply()
        {
            // Creatures are dense skinned meshes; CPU skinning was the default and cost several ms per frame.
            PlayerSettings.meshDeformation=MeshDeformation.GPUBatched;
            // Lets PerformanceDirector read real CPU/GPU frame cost, so it can step quality back up under vsync.
            PlayerSettings.enableFrameTimingStats=true;
            AssetDatabase.SaveAssets();
            Debug.Log("Astral: performance player settings applied (GPU skinning, frame timing stats).");
        }
    }

    // Import rules that shrink models and textures with distance:
    //  * creature models get generated Mesh LODs (picked at runtime by QualitySettings.meshLodThreshold);
    //  * 3D textures stream mipmaps, so far objects keep only the small mips in memory;
    //  * creature textures are capped at 1024 for the Windows player (they cover little of the screen).
    // Worm models are excluded from Mesh LOD: AuthoredWormRig rebuilds its own skin from the triangle list.
    sealed class PerformanceImport : AssetPostprocessor
    {
        const string Root="Assets/Astral/";
        static readonly string[] LodModels=
        {
            Root+"Resources/InfectedBeetle/InfectedBeetle.fbx",
            Root+"Resources/MushroomEye/MushroomEye.fbx",
            Root+"Resources/CoilRobot/CoilRobot.fbx",
            Root+"Art/Enemies/Cemetery/v2/",
        };
        static readonly string[] CreatureTextures=
        {
            Root+"Resources/MyceliumWyrm/",Root+"Resources/DrillWorm/",Root+"Resources/InfectedBeetle/",
            Root+"Resources/MushroomEye/",Root+"Resources/CoilRobot/",Root+"Art/Enemies/",
        };
        static readonly string[] SheetTextures={Root+"Resources/CreatureSheet/"};
        static readonly string[] WorldTextures={Root+"Art/Environment/"};

        public override uint GetVersion() => 1;
        public override int GetPostprocessOrder() => 50;

        static bool Under(string path,string[] roots)
        {
            foreach(var root in roots) if(path.StartsWith(root,System.StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        void OnPreprocessModel()
        {
            if(!Under(assetPath,LodModels) || !assetPath.EndsWith(".fbx",System.StringComparison.OrdinalIgnoreCase)) return;
            ((ModelImporter)assetImporter).generateMeshLods=true;
        }

        void OnPreprocessTexture()
        {
            bool creature=Under(assetPath,CreatureTextures),sheet=Under(assetPath,SheetTextures),world=Under(assetPath,WorldTextures);
            if(!creature && !sheet && !world) return;
            var importer=(TextureImporter)assetImporter;
            if(importer.textureType!=TextureImporterType.Default && importer.textureType!=TextureImporterType.NormalMap) return;
            importer.mipmapEnabled=true;
            importer.streamingMipmaps=true;
            if(importer.textureCompression==TextureImporterCompression.Uncompressed) importer.textureCompression=TextureImporterCompression.Compressed;
            int cap=creature ? 1024 : 2048;
            var standalone=importer.GetPlatformTextureSettings("Standalone");
            standalone.overridden=true;
            standalone.maxTextureSize=Mathf.Min(importer.maxTextureSize,cap);
            standalone.format=TextureImporterFormat.Automatic;
            standalone.textureCompression=TextureImporterCompression.Compressed;
            standalone.crunchedCompression=false;
            importer.SetPlatformTextureSettings(standalone);
        }
    }
}
