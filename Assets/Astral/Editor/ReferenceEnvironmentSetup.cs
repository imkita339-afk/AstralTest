using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Astral.Editor
{
    public static partial class PrototypeSetup
    {
        static void EnsureReferenceEnvironment(GameCatalog catalog)
        {
            EnsureFolder(Root+"/Materials/Environment");
            var definitions=new[]{
                ("Stone",new Color(.44f,.42f,.48f),0f,0f,"Cemetery bedrock"),
                ("DarkStone",new Color(.2f,.2f,.27f),0f,0f,"Cemetery bedrock"),
                ("Bronze",new Color(.65f,.44f,.24f),.65f,0f,"Corroded alloy"),
                ("Metal",new Color(.49f,.51f,.54f),.7f,0f,"Corroded alloy"),
                ("Rust",new Color(.66f,.38f,.21f),.4f,0f,"Scrap grit"),
                ("Ivory",new Color(.64f,.58f,.43f),0f,0f,"Mycelium dust"),
                ("Moss",new Color(.4f,.52f,.27f),0f,0f,"Cosmic moss"),
                ("Cap",new Color(.38f,.19f,.52f),0f,0f,"Violet ash"),
                ("Glass",new Color(.3f,.57f,.47f,.22f),.15f,0f,""),
                ("Amber",new Color(1,.48f,.13f),.1f,2.1f,""),
                ("Violet",new Color(.58f,.3f,.94f),.05f,1.1f,""),
                ("Waste",new Color(.42f,.9f,.28f),0f,1.4f,"")};
            var materials=new Dictionary<string,Material>();
            foreach(var d in definitions)
            {
                string path=Root+"/Materials/Environment/env_"+d.Item1+".mat";
                var material=AssetDatabase.LoadAssetAtPath<Material>(path);
                if(!material)
                {
                    material=new Material(Shader.Find("Standard"));material.color=d.Item2;
                    material.SetFloat("_Metallic",d.Item3);material.SetFloat("_Glossiness",d.Item1=="Glass" ? .8f : .23f);
                    if(d.Item5!="")
                    {
                        material.mainTexture=AssetDatabase.LoadAssetAtPath<Texture2D>(Root+"/Textures/Terrain/"+d.Item5+".png");
                        material.SetTexture("_BumpMap",AssetDatabase.LoadAssetAtPath<Texture2D>(Root+"/Textures/Terrain/"+d.Item5+" normal.png"));material.EnableKeyword("_NORMALMAP");
                    }
                    if(d.Item4>0) { material.EnableKeyword("_EMISSION");material.SetColor("_EmissionColor",d.Item2*d.Item4); }
                    if(d.Item1=="Glass")
                    {
                        material.SetFloat("_Mode",3);material.SetInt("_SrcBlend",(int)UnityEngine.Rendering.BlendMode.One);material.SetInt("_DstBlend",(int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                        material.SetInt("_ZWrite",0);material.EnableKeyword("_ALPHAPREMULTIPLY_ON");material.renderQueue=3000;
                    }
                    material.enableInstancing=true;AssetDatabase.CreateAsset(material,path);
                }
                materials["env_"+d.Item1]=material;
            }
            var props=new[]{
                ("RockCluster",new Vector3(4,2.4f,3)),("Sarcophagus",new Vector3(1.6f,.8f,3.4f)),
                ("CrystalCluster",new Vector3(1.2f,1.5f,1.2f)),("StellarRemnant",new Vector3(3,1.2f,3)),
                ("GiantMushroom",new Vector3(1.4f,5,1.4f)),("MushroomCluster",new Vector3(.7f,1.8f,.7f)),
                ("MyceliumRock",new Vector3(4,2.8f,3.8f)),("BrokenDuct",new Vector3(3.5f,3.6f,1)),
                ("WasteTank",new Vector3(1.6f,2.6f,1.6f)),("ScrapHeap",new Vector3(4.4f,2.3f,3.6f)),
                ("Beacon",Vector3.zero),("TowerPillar",new Vector3(3,9,3)),("TowerArcade",Vector3.zero)};
            var entries=new List<EnvironmentProp>();
            foreach(var p in props)
            {
                string path="Assets/Astral/Art/Environment/Models/"+p.Item1+".fbx";
                var importer=AssetImporter.GetAtPath(path) as ModelImporter;
                if(!importer) throw new Exception("Missing Blender model "+path+". Run Tools/Blender/build_environment.py.");
                bool dirty=importer.importAnimation || importer.importCameras || importer.importLights || !importer.isReadable;
                importer.importAnimation=false;importer.importCameras=false;importer.importLights=false;importer.isReadable=true;
                var mappings=importer.GetExternalObjectMap();
                foreach(var m in materials)
                {
                    var key=new AssetImporter.SourceAssetIdentifier(typeof(Material),m.Key);
                    if(!mappings.TryGetValue(key,out var current) || current!=m.Value) { importer.AddRemap(key,m.Value);dirty=true; }
                }
                if(dirty) importer.SaveAndReimport();
                entries.Add(new EnvironmentProp{Id=p.Item1,Model=AssetDatabase.LoadAssetAtPath<GameObject>(path),ColliderSize=p.Item2});
            }
            if(!catalog.Environment) catalog.Environment=Asset<EnvironmentLibrary>(Root+"/Environment.asset");
            var saved=catalog.Environment.Props ?? Array.Empty<EnvironmentProp>();
            catalog.Environment.Props=saved.Concat(entries.Where(p=>!saved.Any(s=>s.Id==p.Id))).ToArray();
            EditorUtility.SetDirty(catalog.Environment);EditorUtility.SetDirty(catalog);
            foreach(var b in catalog.Biomes)
            {
                if(b.ReferenceArtVersion<4)
                {
                    b.BoundaryHeight=Mathf.Max(14,b.BoundaryHeight);
                    b.Fog=b.Id==Core.BiomeId.StarCemetery ? new Color(.12f,.105f,.18f) : b.Id==Core.BiomeId.Mycelium ? new Color(.08f,.13f,.16f) : new Color(.12f,.14f,.18f);
                    if(b.TerrainMaterial)
                    {
                        b.TerrainMaterial.SetFloat("_BumpStrength",b.Id==Core.BiomeId.WasteChute ? .35f : .28f);
                        b.TerrainMaterial.SetFloat("_Scale",b.Id==Core.BiomeId.StarCemetery ? .45f : b.Id==Core.BiomeId.Mycelium ? .32f : .25f);
                        EditorUtility.SetDirty(b.TerrainMaterial);
                    }
                    foreach(var m in materials.Values) { m.SetFloat("_BumpScale",.35f);EditorUtility.SetDirty(m); }
                    materials["env_Cap"].color=new Color(.75f,.48f,.9f);
                    materials["env_Amber"].color=new Color(.72f,.32f,.1f);materials["env_Amber"].SetColor("_EmissionColor",new Color(1,.34f,.07f)*.85f);
                    materials["env_Violet"].color=new Color(.38f,.17f,.65f);materials["env_Violet"].SetColor("_EmissionColor",new Color(.55f,.26f,.9f)*.6f);
                    materials["env_Waste"].color=new Color(.32f,.62f,.18f);materials["env_Waste"].SetColor("_EmissionColor",new Color(.3f,.8f,.18f)*.45f);
                    b.ReferenceArtVersion=4;EditorUtility.SetDirty(b);
                }
                if(b.BoundaryMaterial) { b.BoundaryMaterial.renderQueue=2000;EditorUtility.SetDirty(b.BoundaryMaterial); }
            }
        }
    }
}
