using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Astral.Editor
{
    public static partial class PrototypeSetup
    {
        static void EnsureGravihammerContent(GameCatalog catalog)
        {
            if(!catalog.Gravihammer) catalog.Gravihammer=Asset<GravihammerAsset>(Root+"/Gravihammer.asset");
            GravihammerProgressionArt.Bind(catalog.Gravihammer);
            catalog.Gravihammer.ChargeLimit=8;
            EditorUtility.SetDirty(catalog.Gravihammer);EditorUtility.SetDirty(catalog);
        }
        static GameObject BuildGravihammerModel()
        {
            const string source="Assets/Astral/Art/Weapons/Gravihammer/Gravihammer.fbx";
            const string meshPath="Assets/Astral/Art/Weapons/Gravihammer/RuntimeMeshes.asset";
            AssetDatabase.ImportAsset(source,ImportAssetOptions.ForceSynchronousImport);
            var importer=(ModelImporter)AssetImporter.GetAtPath(source);
            importer.isReadable=true;importer.importAnimation=false;importer.materialImportMode=ModelImporterMaterialImportMode.ImportStandard;
            importer.SaveAndReimport();
            var original=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(source));
            var prefab=new GameObject("Gravihammer");
            EnsureFolder(Root+"/Materials/Gravihammer");
            var groups=new Dictionary<string,List<CombineInstance>>();var materials=new Dictionary<string,Material>();
            Vector3 core=original.GetComponentsInChildren<Transform>().First(t=>t.name.StartsWith("Core_Origin")).position;
            foreach(var renderer in original.GetComponentsInChildren<MeshRenderer>())
            {
                var filter=renderer.GetComponent<MeshFilter>();if(!filter || !filter.sharedMesh) continue;
                string category=renderer.name.Contains("stellar seed") ? "Core" : renderer.name.ToLowerInvariant().Contains("accretion") ? "Orbit" : renderer.name.Contains("mote") || renderer.name.Contains("spark") ? "Motes" : "Body";
                for(int sub=0;sub<filter.sharedMesh.subMeshCount;sub++)
                {
                    var sourceMat=renderer.sharedMaterials[Mathf.Min(sub,renderer.sharedMaterials.Length-1)];
                    string matName=sourceMat ? sourceMat.name : "stone";
                    string key=category+" / "+matName;
                    if(!groups.ContainsKey(key)) groups[key]=new List<CombineInstance>();
                    groups[key].Add(new CombineInstance{mesh=filter.sharedMesh,subMeshIndex=sub,
                        transform=Matrix4x4.Translate(category=="Body" ? Vector3.zero : -core)*renderer.localToWorldMatrix});
                    if(!materials.ContainsKey(key)) materials[key]=HammerMaterial(matName);
                }
            }
            AssetDatabase.DeleteAsset(meshPath);
            bool first=true;
            foreach(var pair in groups)
            {
                var mesh=new Mesh{name=pair.Key,indexFormat=IndexFormat.UInt32};mesh.CombineMeshes(pair.Value.ToArray(),true,true);mesh.RecalculateBounds();
                if(first) { AssetDatabase.CreateAsset(mesh,meshPath);first=false; } else AssetDatabase.AddObjectToAsset(mesh,meshPath);
                string category=pair.Key.Split('/')[0].Trim();
                var group=prefab.transform.Find(category);
                if(!group) { group=new GameObject(category).transform;group.SetParent(prefab.transform,false);if(category!="Body") group.localPosition=core; }
                var part=new GameObject(pair.Key.Split('/')[1].Trim());part.transform.SetParent(group,false);part.layer=2;
                part.AddComponent<MeshFilter>().sharedMesh=mesh;var renderer=part.AddComponent<MeshRenderer>();renderer.sharedMaterial=materials[pair.Key];renderer.shadowCastingMode=category=="Body" ? ShadowCastingMode.On : ShadowCastingMode.Off;
            }
            foreach(string name in new[]{"Grip_Main","Grip_Offhand","Core_Origin"})
            {
                var anchor=new GameObject(name).transform;anchor.SetParent(prefab.transform,false);
                anchor.position=original.GetComponentsInChildren<Transform>().First(t=>t.name.StartsWith(name)).position;
            }
            foreach(var child in prefab.GetComponentsInChildren<Transform>()) child.gameObject.layer=2;
            var saved=PrefabUtility.SaveAsPrefabAsset(prefab,"Assets/Astral/Prefabs/Gravihammer.prefab");
            Object.DestroyImmediate(original);Object.DestroyImmediate(prefab);AssetDatabase.SaveAssets();
            return saved;
        }
        static Material HammerMaterial(string name)
        {
            string lower=name.ToLowerInvariant();
            bool core=lower.Contains("stellar seed"),stone=lower.Contains("basalt"),leather=lower.Contains("leather") || lower.Contains("grip seam");
            bool emissive=lower.Contains("amber") || lower.Contains("accretion") || lower.Contains("mote") || lower.Contains("particle");
            var shader=Shader.Find(core ? "Astral/GravihammerCore" : stone ? "Astral/GravihammerStone" : "Standard");
            if(!shader) throw new System.Exception("Missing Gravihammer shader: "+name);
            string safe=new string(name.Select(c=>char.IsLetterOrDigit(c) ? c : '_').ToArray());
            string path=Root+"/Materials/Gravihammer/"+safe+".mat";
            var material=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(!material) { material=new Material(shader);AssetDatabase.CreateAsset(material,path); }
            material.shader=shader;
            Color color=core ? new Color(.27f,.045f,.55f) : stone ? new Color(.12f,.075f,.18f) : leather ? new Color(.075f,.027f,.08f) : lower.Contains("steel") || lower.Contains("recess") ? new Color(.055f,.045f,.07f) : lower.Contains("violet") ? new Color(.45f,.09f,1) : new Color(.58f,.31f,.1f);
            material.color=color;
            if(material.HasProperty("_Metallic")) material.SetFloat("_Metallic",leather || stone ? .05f : .72f);
            if(material.HasProperty("_Glossiness")) material.SetFloat("_Glossiness",leather || stone ? .22f : .5f);
            if(lower.Contains("polished bronze edge"))
            {
                material.color=new Color(.8f,.57f,.32f);
                material.SetFloat("_Metallic",.58f); material.SetFloat("_Glossiness",.46f);
            }
            if(emissive) { material.color=lower.Contains("violet") || lower.Contains("pale") ? new Color(.6f,.19f,1) : new Color(1,.37f,.055f);material.EnableKeyword("_EMISSION");material.SetColor("_EmissionColor",material.color*2.5f); }
            EditorUtility.SetDirty(material);return material;
        }
    }
}
