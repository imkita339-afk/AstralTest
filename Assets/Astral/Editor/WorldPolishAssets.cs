using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Astral.Editor
{
    public static class WorldPolishAssets
    {
        public const string CrystalPrefab="Assets/Astral/Art/Environment/Polish-v1/Prefabs/CrystalCluster.prefab";
        public const string TexturePath="Assets/Astral/Art/Environment/Polish-v1/Textures/CemeteryCrystalEmission.png";
        static readonly string[] MaterialNames={"CemeteryCrystal","CemeteryCrystalLight"};
        [MenuItem("Astral/Polish/World/Bind and validate authored crystal emission")]
        public static void Install()
        {
            var texture=AssetDatabase.LoadAssetAtPath<Texture2D>(TexturePath);
            if(!texture)throw new InvalidDataException("Missing saved imagegen emission map. Run package_world_polish.py.");
            for(int i=0;i<MaterialNames.Length;i++)
            {
                var material=Resources.Load<Material>("WorldPolish/"+MaterialNames[i]);
                if(!material)throw new InvalidDataException("Missing authored WorldPolish material "+MaterialNames[i]);
                material.SetTexture("_EmissionMap",texture);
                material.SetColor("_EmissionColor",i==0 ? new Color(.68f,.32f,1.45f) : new Color(.90f,.48f,1.65f));
                material.EnableKeyword("_EMISSION");
                material.globalIlluminationFlags=MaterialGlobalIlluminationFlags.BakedEmissive;
                EditorUtility.SetDirty(material);
            }
            var library=AssetDatabase.LoadAssetAtPath<EnvironmentLibrary>("Assets/Astral/Content/Environment.asset");
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(CrystalPrefab);
            if(!library || !prefab || library.Find("CrystalCluster")==null)throw new InvalidDataException("Missing existing crystal library entry/variant.");
            library.Find("CrystalCluster").Model=prefab;EditorUtility.SetDirty(library);AssetDatabase.SaveAssets();
            ValidatePersistence();
        }
        [MenuItem("Astral/Polish/World/Verify crystal save and reimport persistence")]
        public static void ValidatePersistence()
        {
            AssetDatabase.SaveAssets();
            foreach(string name in MaterialNames)
            {
                string path="Assets/Astral/Resources/WorldPolish/"+name+".mat";
                AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceUpdate);
                var material=AssetDatabase.LoadAssetAtPath<Material>(path);
                if(!material || !material.IsKeywordEnabled("_EMISSION") || !material.GetTexture("_EmissionMap") ||
                   material.GetTexture("_EmissionMap")!=AssetDatabase.LoadAssetAtPath<Texture2D>(TexturePath) ||
                   Resources.Load<Material>("WorldPolish/"+name)!=material ||
                   (material.globalIlluminationFlags&MaterialGlobalIlluminationFlags.BakedEmissive)==0 ||
                   (material.globalIlluminationFlags&MaterialGlobalIlluminationFlags.EmissiveIsBlack)!=0 || material.GetColor("_EmissionColor").maxColorComponent<1)
                    throw new InvalidDataException("Crystal authored emission did not survive save/reimport: "+name);
            }
            Debug.Log("WORLD POLISH PASS: 2 crystal materials retain authored emission map, HDR color, keyword and nonblack GI flags after Save/reimport.");
        }
    }
}
