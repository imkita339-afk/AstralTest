using System;
using System.Linq;
using Astral.Core;
using UnityEditor;
using UnityEngine;

namespace Astral.Editor
{
    // Печатник: the five stage models come from Tools/Blender/split_imprint.py and share one atlas.
    public static partial class PrototypeSetup
    {
        const string ImprintArt="Assets/Astral/Art/Weapons/Imprint/";

        static void EnsureImprint(GameCatalog catalog)
        {
            const string path=Root+"/Weapons/imprint.asset";
            var imprint=AssetDatabase.LoadAssetAtPath<ImprintAsset>(path);
            if(!imprint)
            {
                imprint=Asset<ImprintAsset>(path);
                imprint.Form=WeaponForm.Imprint;imprint.DisplayName="Печатник";
                imprint.Description="ЛКМ ставит печать до 5 м: она взводится за 0,35 с и бьёт первого врага. На II–III ПКМ — Порог или Муляж.";
                imprint.Damage=12;imprint.Interval=.9f;imprint.Range=5;imprint.Arc=60;imprint.BlockReduction=.35f;imprint.ParryWindow=.15f;
                EditorUtility.SetDirty(imprint);
            }
            if(!imprint.Finish) { imprint.Finish=ImprintFinish();EditorUtility.SetDirty(imprint); }
            GameObject Model(string name) => AssetDatabase.LoadAssetAtPath<GameObject>(ImprintArt+name+".fbx");
            if(!imprint.ImprintModel || !imprint.ThresholdModel || !imprint.PassageModel || !imprint.DecoyModel || !imprint.MasqueradeModel)
            {
                imprint.ImprintModel=Model("Imprint");imprint.ThresholdModel=Model("Threshold");imprint.PassageModel=Model("Passage");
                imprint.DecoyModel=Model("Decoy");imprint.MasqueradeModel=Model("Masquerade");
                if(!imprint.ImprintModel || !imprint.ThresholdModel || !imprint.PassageModel || !imprint.DecoyModel || !imprint.MasqueradeModel)
                    throw new InvalidOperationException("Missing Imprint model. Run Tools/Blender/split_imprint.py.");
                EditorUtility.SetDirty(imprint);
            }
            if(catalog.Weapons.Any(w=>w && w.Form==WeaponForm.Imprint)) return;
            catalog.Weapons=catalog.Weapons.Append(imprint).ToArray();
            EditorUtility.SetDirty(catalog);
        }

        static Material ImprintFinish()
        {
            string path=ImprintArt+"ImprintFinish.mat";
            var material=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(material) return material;
            var normalImporter=AssetImporter.GetAtPath(ImprintArt+"Imprint_Normal.jpg") as TextureImporter;
            if(normalImporter && normalImporter.textureType!=TextureImporterType.NormalMap)
            { normalImporter.textureType=TextureImporterType.NormalMap;normalImporter.SaveAndReimport(); }
            var maskImporter=AssetImporter.GetAtPath(ImprintArt+"Imprint_MetallicSmoothness.png") as TextureImporter;
            if(maskImporter && maskImporter.sRGBTexture) { maskImporter.sRGBTexture=false;maskImporter.SaveAndReimport(); }
            material=new Material(Shader.Find("Standard")){name="ImprintFinish"};
            material.SetTexture("_MainTex",AssetDatabase.LoadAssetAtPath<Texture2D>(ImprintArt+"Imprint_BaseColor.jpg"));
            material.SetTexture("_BumpMap",AssetDatabase.LoadAssetAtPath<Texture2D>(ImprintArt+"Imprint_Normal.jpg"));
            material.SetTexture("_MetallicGlossMap",AssetDatabase.LoadAssetAtPath<Texture2D>(ImprintArt+"Imprint_MetallicSmoothness.png"));
            material.SetFloat("_GlossMapScale",.9f);
            material.EnableKeyword("_NORMALMAP");material.EnableKeyword("_METALLICGLOSSMAP");
            AssetDatabase.CreateAsset(material,path);
            return material;
        }
    }

    sealed class ImprintModelImport : AssetPostprocessor
    {
        void OnPreprocessModel()
        {
            if(!assetPath.StartsWith("Assets/Astral/Art/Weapons/Imprint/",StringComparison.Ordinal)) return;
            var importer=(ModelImporter)assetImporter;
            importer.materialImportMode=ModelImporterMaterialImportMode.None;
            importer.importAnimation=false;importer.importCameras=false;importer.importLights=false;
            importer.animationType=ModelImporterAnimationType.None;
        }
    }
}
