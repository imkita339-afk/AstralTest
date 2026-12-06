using System.IO;
using Astral.Core;
using UnityEditor;
using UnityEngine;

namespace Astral.Editor
{
    public static partial class PrototypeSetup
    {
        const string ProgressionSurfaces="Assets/Astral/Art/Environment/Textures/v2";

        // Called by Setup after EnsureTowerContent / EnsureTerrainContent and reference model setup.
        // New materials keep the original terrain assets intact; repeated Setup preserves v2 material tuning.
        public static void EnsureProgressionEnvironment(GameCatalog catalog)
        {
            if(!catalog || catalog.Biomes==null) return;
            EnsureFolder(Root+"/Materials");
            ExtractProgressionAtlas();
            var sand=ProgressionSurface("StarSand-v2",.8f);
            var rock=ProgressionSurface("AncientBasalt-v2",1.25f);
            var moss=ProgressionSurface("MyceliumMoss-v2",.85f);
            var grit=ProgressionSurface("IndustrialGrit-v2",1.1f);
            foreach(var biome in catalog.Biomes)
            {
                if(!biome || !biome.TerrainMaterial) continue;
                string path=Root+"/Materials/"+biome.Id+" Terrain v2.mat";
                var material=AssetDatabase.LoadAssetAtPath<Material>(path);
                if(!material)
                {
                    material=new Material(biome.TerrainMaterial){name=biome.Id+" Terrain v2"};
                    material.shader=Shader.Find("Astral/Layered Biome Terrain");
                    var primary=biome.Id==BiomeId.StarCemetery ? sand : biome.Id==BiomeId.Mycelium ? moss : grit;
                    BindProgressionSurface(material,"Base",primary);
                    if(biome.Id!=BiomeId.WasteChute) BindProgressionSurface(material,"Rock",rock);
                    material.SetFloat("_Scale",biome.Id==BiomeId.WasteChute ? .22f : .25f);
                    material.SetFloat("_BumpStrength",biome.Id==BiomeId.StarCemetery ? .24f : .3f);
                    material.SetFloat("_Metallic",biome.Id==BiomeId.WasteChute ? .2f : 0);
                    material.SetFloat("_GlintStrength",biome.Id==BiomeId.StarCemetery ? .28f : 0);
                    material.SetFloat("_GlintDensity",.025f);
                    material.SetColor("_GlintColor",new Color(.95f,.85f,.72f));
                    material.SetFloat("_ReducedEffects",0);
                    AssetDatabase.CreateAsset(material,path);
                }
                // If Setup ran before the generated files arrived, fill only legacy/missing layer bindings.
                var baseSurface=biome.Id==BiomeId.StarCemetery ? sand : biome.Id==BiomeId.Mycelium ? moss : grit;
                RefreshProgressionSurface(material,"Base",baseSurface);
                if(biome.Id!=BiomeId.WasteChute) RefreshProgressionSurface(material,"Rock",rock);
                EnsureGroundCover(material,biome.Id);
                if(material.HasProperty("_SurfaceTint") && material.GetColor("_SurfaceTint")==Color.white)
                {
                    material.SetColor("_SurfaceTint",biome.Id==BiomeId.StarCemetery ? new Color(.68f,.62f,.8f) : Color.white);EditorUtility.SetDirty(material);
                }
                if(biome.TerrainMaterial!=material) { biome.TerrainMaterial=material;EditorUtility.SetDirty(biome); }
            }
            // Models still use their stable FBX material remaps. Upgrade only original surface bindings.
            UpgradeEnvironmentSurface("Stone",rock,new Color(.82f,.8f,.84f));
            UpgradeEnvironmentSurface("DarkStone",rock,new Color(.46f,.45f,.52f));
            UpgradeEnvironmentSurface("Moss",moss,new Color(.87f,.92f,.79f));
            UpgradeEnvironmentSurface("Rust",grit,new Color(.8f,.66f,.5f));
            ConfigureSpatiumImport();
        }

        static void ExtractProgressionAtlas()
        {
            string path=ProgressionSurfaces+"/BiomeSurfaces-v2.png";
            if(!File.Exists(path)) return;
            string[] names={"MyceliumMoss-v2","IndustrialGrit-v2"};
            if(File.Exists(ProgressionSurfaces+"/"+names[0]+".png") && File.Exists(ProgressionSurfaces+"/"+names[1]+".png")) return;
            var atlas=new Texture2D(2,2,TextureFormat.RGBA32,false);
            try
            {
                if(!atlas.LoadImage(File.ReadAllBytes(path))) throw new System.InvalidOperationException("Cannot decode generated biome atlas: "+path);
                if(atlas.width%2!=0) throw new System.InvalidOperationException("Biome atlas must contain two equal panels: "+path);
                int panelWidth=atlas.width/2;
                // Extract exact generated panels; do not resize, retouch or replace the source artwork.
                for(int panel=0;panel<2;panel++)
                {
                    string output=ProgressionSurfaces+"/"+names[panel]+".png";
                    if(File.Exists(output)) continue;
                    var texture=new Texture2D(panelWidth,atlas.height,TextureFormat.RGBA32,false);
                    texture.SetPixels(atlas.GetPixels(panel*panelWidth,0,panelWidth,atlas.height));texture.Apply();
                    File.WriteAllBytes(output,texture.EncodeToPNG());Object.DestroyImmediate(texture);
                    AssetDatabase.ImportAsset(output);
                }
            }
            finally { Object.DestroyImmediate(atlas); }
        }

        static void BindProgressionSurface(Material material,string layer,(Texture2D albedo,Texture2D normal) surface)
        {
            if(!surface.albedo) return;
            material.SetTexture("_"+layer+"Tex",surface.albedo);
            if(surface.normal) material.SetTexture("_"+layer+"Normal",surface.normal);
        }

        static void EnsureGroundCover(Material material, BiomeId biome)
        {
            var oldGrass = material.GetTexture("_GrassTex");
            var oldShrub = material.GetTexture("_ShrubTex");
            if (oldGrass && oldShrub && material.GetTexture("_GrassNormal") && material.GetTexture("_ShrubNormal")) return;

            (string grass, string shrub) names = biome switch
            {
                BiomeId.StarCemetery => ("AshSedge", "SilverthornLitter"),
                BiomeId.Mycelium => ("Sporegrass", "RosetteMat"),
                BiomeId.WasteChute => ("OxideRush", "CinderbrushLitter"),
                _ => default
            };
            if (names.grass == null) return;
            var grass = ProgressionSurface("GroundCover/" + names.grass, 1f);
            var shrub = ProgressionSurface("GroundCover/" + names.shrub, 1f);
            if (!grass.albedo || !grass.normal || !shrub.albedo || !shrub.normal) return;

            FillLayer("Grass", oldGrass, grass);
            FillLayer("Shrub", oldShrub, shrub);
            if (!oldGrass && !oldShrub) material.SetFloat("_GroundCover", 1f);
            EditorUtility.SetDirty(material);

            void FillLayer(string slot, Texture current, (Texture2D albedo, Texture2D normal) surface)
            {
                if (current && current != surface.albedo) return;
                if (!current) material.SetTexture("_" + slot + "Tex", surface.albedo);
                if (!material.GetTexture("_" + slot + "Normal")) material.SetTexture("_" + slot + "Normal", surface.normal);
            }
        }

        static void RefreshProgressionSurface(Material material,string layer,(Texture2D albedo,Texture2D normal) surface)
        {
            if(!surface.albedo) return;
            var current=material.GetTexture("_"+layer+"Tex");
            string path=AssetDatabase.GetAssetPath(current);
            if(current && !path.StartsWith(Root+"/Textures/Terrain/")) return;
            BindProgressionSurface(material,layer,surface);EditorUtility.SetDirty(material);
        }

        static void UpgradeEnvironmentSurface(string name,(Texture2D albedo,Texture2D normal) surface,Color tint)
        {
            var material=AssetDatabase.LoadAssetAtPath<Material>(Root+"/Materials/Environment/env_"+name+".mat");
            if(!material || !surface.albedo || material.mainTexture==surface.albedo) return;
            // A user-authored custom surface is not a legacy generated material.
            string previous=AssetDatabase.GetAssetPath(material.mainTexture);
            if(!string.IsNullOrEmpty(previous) && !previous.StartsWith(Root+"/Textures/Terrain/")) return;
            material.mainTexture=surface.albedo;material.color=tint;
            material.SetTexture("_BumpMap",surface.normal);material.SetFloat("_BumpScale",.24f);
            material.EnableKeyword("_NORMALMAP");EditorUtility.SetDirty(material);
        }

        static (Texture2D albedo,Texture2D normal) ProgressionSurface(string name,float relief)
        {
            string albedoPath=ProgressionSurfaces+"/"+name+".png";
            string normalPath=ProgressionSurfaces+"/"+name+"-normal.png";
            if(!File.Exists(albedoPath))
            {
                Debug.LogWarning("Astral: generated surface missing: "+albedoPath+". Original terrain layer retained.");
                return (null,null);
            }
            AssetDatabase.ImportAsset(albedoPath);
            var importer=(TextureImporter)AssetImporter.GetAtPath(albedoPath);
            bool createNormal=!File.Exists(normalPath);
            if(importer.textureType!=TextureImporterType.Default || importer.wrapMode!=TextureWrapMode.Repeat ||
                importer.anisoLevel!=8 || !importer.mipmapEnabled || !importer.streamingMipmaps || importer.isReadable!=createNormal || importer.maxTextureSize!=2048 || !importer.sRGBTexture)
            {
                importer.textureType=TextureImporterType.Default;importer.wrapMode=TextureWrapMode.Repeat;
                importer.anisoLevel=8;importer.mipmapEnabled=true;importer.streamingMipmaps=true;importer.sRGBTexture=true;
                importer.alphaSource=TextureImporterAlphaSource.None;importer.isReadable=createNormal;
                importer.maxTextureSize=2048;importer.textureCompression=TextureImporterCompression.CompressedHQ;
                importer.SaveAndReimport();
            }
            var source=AssetDatabase.LoadAssetAtPath<Texture2D>(albedoPath);
            if(createNormal)
            {
                // Technical relief data derived from the generated colour surface, periodic at tile boundaries.
                var pixels=source.GetPixels();int width=source.width,height=source.height;
                var normalPixels=new Color[pixels.Length];
                float Height(int x,int y) => pixels[((y+height)%height)*width+(x+width)%width].grayscale;
                for(int y=0;y<height;y++) for(int x=0;x<width;x++)
                {
                    float dx=(Height(x+1,y)-Height(x-1,y))*relief;
                    float dy=(Height(x,y+1)-Height(x,y-1))*relief;
                    var normal=new Vector3(-dx,-dy,1).normalized;
                    normalPixels[y*width+x]=new Color(normal.x*.5f+.5f,normal.y*.5f+.5f,normal.z*.5f+.5f,1);
                }
                var texture=new Texture2D(width,height,TextureFormat.RGBA32,false,true);
                texture.SetPixels(normalPixels);texture.Apply();File.WriteAllBytes(normalPath,texture.EncodeToPNG());Object.DestroyImmediate(texture);
                importer.isReadable=false;importer.SaveAndReimport();AssetDatabase.ImportAsset(normalPath);
            }
            var normalImporter=(TextureImporter)AssetImporter.GetAtPath(normalPath);
            if(normalImporter.textureType!=TextureImporterType.NormalMap || normalImporter.wrapMode!=TextureWrapMode.Repeat || normalImporter.anisoLevel!=8 || !normalImporter.mipmapEnabled || !normalImporter.streamingMipmaps)
            {
                normalImporter.textureType=TextureImporterType.NormalMap;normalImporter.wrapMode=TextureWrapMode.Repeat;
                normalImporter.anisoLevel=8;normalImporter.mipmapEnabled=true;normalImporter.streamingMipmaps=true;normalImporter.sRGBTexture=false;
                normalImporter.maxTextureSize=2048;normalImporter.textureCompression=TextureImporterCompression.CompressedHQ;
                normalImporter.SaveAndReimport();
            }
            return (AssetDatabase.LoadAssetAtPath<Texture2D>(albedoPath),AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath));
        }

        static void ConfigureSpatiumImport()
        {
            const string path="Assets/Astral/Resources/Progression/Spatium.png";
            if(!File.Exists(path)) return;
            AssetDatabase.ImportAsset(path);var importer=(TextureImporter)AssetImporter.GetAtPath(path);
            if(importer.textureType!=TextureImporterType.Default || importer.wrapMode!=TextureWrapMode.Clamp || !importer.alphaIsTransparency || importer.mipmapEnabled)
            {
                importer.textureType=TextureImporterType.Default;importer.wrapMode=TextureWrapMode.Clamp;
                importer.alphaIsTransparency=true;importer.alphaSource=TextureImporterAlphaSource.FromInput;
                importer.mipmapEnabled=false;importer.maxTextureSize=2048;importer.sRGBTexture=true;
                importer.textureCompression=TextureImporterCompression.Uncompressed;importer.SaveAndReimport();
            }
        }
    }
}
