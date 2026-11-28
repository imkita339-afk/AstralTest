using UnityEditor;

namespace Astral.Editor
{
    public sealed class UIArtImporter : AssetPostprocessor
    {
        void OnPreprocessTexture()
        {
            if(!assetPath.StartsWith("Assets/Astral/Resources/UI/nebula-")) return;
            var texture=(TextureImporter)assetImporter;
            texture.textureType=TextureImporterType.Default;
            texture.alphaSource=TextureImporterAlphaSource.FromInput;
            texture.alphaIsTransparency=true;texture.isReadable=true;texture.mipmapEnabled=false;
            texture.sRGBTexture=true;texture.maxTextureSize=2048;texture.npotScale=TextureImporterNPOTScale.None;
            texture.textureCompression=TextureImporterCompression.Uncompressed;
        }
    }
}
