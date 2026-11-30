using System;
using System.Linq;
using Astral.Core;
using UnityEditor;
using UnityEngine;

namespace Astral.Editor
{
    // Carbine family: catalog entry and the material of the packaged guns
    // (Tools/Blender/package_firearms.py -> Assets/Astral/Resources/Firearms).
    public static partial class PrototypeSetup
    {
        const string FirearmArt="Assets/Astral/Resources/Firearms/";

        static void EnsureFirearmContent(GameCatalog catalog)
        {
            EnsureFirearmMaterial();
            const string path=Root+"/Weapons/firearm.asset";
            var gun=AssetDatabase.LoadAssetAtPath<WeaponAsset>(path);
            if(!gun)
            {
                gun=Asset<WeaponAsset>(path);
                gun.Form=WeaponForm.Firearm;gun.DisplayName="Карабин";
                gun.Description="7 патронов, ЛКМ — выстрел, ПКМ — прицел. Ветки: Сингулярность, Шквал, Картечь.";
                gun.Damage=FirearmRules.Carbine.Shot.Base;gun.Interval=FirearmRules.Carbine.Interval;gun.Range=FirearmRules.Carbine.MaxRange;
                gun.Arc=10;gun.FlowCost=0;gun.BlockReduction=.3f;gun.ParryWindow=.12f;gun.UnlockVictories=0;
                EditorUtility.SetDirty(gun);
            }
            if(catalog.Weapons.Any(w=>w && w.Form==WeaponForm.Firearm)) return;
            catalog.Weapons=catalog.Weapons.Append(gun).ToArray();
            EditorUtility.SetDirty(catalog);
        }

        static void EnsureFirearmMaterial()
        {
            if(!AssetDatabase.LoadAssetAtPath<GameObject>(FirearmArt+"Firearms.fbx"))
                throw new InvalidOperationException("Missing firearm package "+FirearmArt+"Firearms.fbx. Run Tools/Blender/package_firearms.py.");
            Texture2D Texture(string file,bool normal,bool linear)
            {
                string texturePath=FirearmArt+"Textures/"+file;
                if(AssetImporter.GetAtPath(texturePath) is TextureImporter importer)
                {
                    var type=normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                    if(importer.textureType!=type || importer.sRGBTexture==linear || importer.maxTextureSize!=2048)
                    {
                        importer.textureType=type;importer.sRGBTexture=!linear;importer.maxTextureSize=2048;
                        importer.SaveAndReimport();
                    }
                }
                var texture=AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
                if(!texture) throw new InvalidOperationException("Missing firearm texture "+texturePath);
                return texture;
            }
            var albedo=Texture("Firearms_BaseColor.jpg",false,false);
            var normalMap=Texture("Firearms_Normal.jpg",true,true);
            var metal=Texture("Firearms_MetalSmooth.png",false,true);
            string materialPath=FirearmArt+"Firearms.mat";
            var material=AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if(!material) { material=new Material(Shader.Find("Standard")){name="Firearms"};AssetDatabase.CreateAsset(material,materialPath); }
            material.SetTexture("_MainTex",albedo);material.SetColor("_Color",Color.white);
            material.SetTexture("_BumpMap",normalMap);material.SetFloat("_BumpScale",1);material.EnableKeyword("_NORMALMAP");
            material.SetTexture("_MetallicGlossMap",metal);material.SetFloat("_GlossMapScale",.9f);material.EnableKeyword("_METALLICGLOSSMAP");
            EditorUtility.SetDirty(material);
        }
    }
}
