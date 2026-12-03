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
        const string CarbineDescription="II ступень лука. 7 патронов, ЛКМ — выстрел, ПКМ — прицел. Дальше: Сингулярность, Шквал, Картечь.";
        const string FirearmArt="Assets/Astral/Resources/Firearms/";

        static void EnsureFirearmContent(GameCatalog catalog)
        {
            PackagedWeaponMaterial(FirearmArt,"Firearms","Firearms");
            const string path=Root+"/Weapons/firearm.asset";
            var gun=AssetDatabase.LoadAssetAtPath<WeaponAsset>(path);
            if(!gun)
            {
                gun=Asset<WeaponAsset>(path);
                gun.Form=WeaponForm.Firearm;gun.DisplayName="Карабин";
                gun.Description=CarbineDescription;
                gun.Damage=FirearmRules.Carbine.Shot.Base;gun.Interval=FirearmRules.Carbine.Interval;gun.Range=FirearmRules.Carbine.MaxRange;
                gun.Arc=10;gun.FlowCost=0;gun.BlockReduction=.3f;gun.ParryWindow=.12f;gun.UnlockVictories=0;
                EditorUtility.SetDirty(gun);
            }
            if(gun.Description!=CarbineDescription) { gun.Description=CarbineDescription;EditorUtility.SetDirty(gun); }
            if(catalog.Weapons.Any(w=>w && w.Form==WeaponForm.Firearm)) return;
            catalog.Weapons=catalog.Weapons.Append(gun).ToArray();
            EditorUtility.SetDirty(catalog);
        }

        // The material of a packaged weapon sheet: <model>.fbx and Textures/<sheet>_*.
        static void PackagedWeaponMaterial(string folder,string model,string sheet)
        {
            if(!AssetDatabase.LoadAssetAtPath<GameObject>(folder+model+".fbx"))
                throw new InvalidOperationException("Missing weapon package "+folder+model+".fbx. Run Tools/Blender/package_"+model.ToLowerInvariant()+".py.");
            Texture2D Texture(string file,bool normal,bool linear)
            {
                string texturePath=folder+"Textures/"+sheet+file;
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
                if(!texture) throw new InvalidOperationException("Missing weapon texture "+texturePath);
                return texture;
            }
            var albedo=Texture("_BaseColor.jpg",false,false);
            var normalMap=Texture("_Normal.jpg",true,true);
            var metal=Texture("_MetalSmooth.png",false,true);
            string materialPath=folder+sheet+".mat";
            var material=AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if(!material) { material=new Material(Shader.Find("Standard")){name=sheet};AssetDatabase.CreateAsset(material,materialPath); }
            material.SetTexture("_MainTex",albedo);material.SetColor("_Color",Color.white);
            material.SetTexture("_BumpMap",normalMap);material.SetFloat("_BumpScale",1);material.EnableKeyword("_NORMALMAP");
            material.SetTexture("_MetallicGlossMap",metal);material.SetFloat("_GlossMapScale",.9f);material.EnableKeyword("_METALLICGLOSSMAP");
            EditorUtility.SetDirty(material);
        }
    }
}
