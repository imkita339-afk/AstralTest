using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Astral.Editor
{
    // Props v3: the textured prop kits (Tools/Blender/split_kit.py). Each kit shares one atlas.
    // Replaced props keep their prefab asset (and GUID): the new model is fitted to the old
    // prop's footprint, so placement, spacing and colliders stay as tuned. New props are
    // added to the environment library.
    //   Unity -batchmode -quit -executeMethod Astral.Editor.KitPropsImporter.Run
    public static class KitPropsImporter
    {
        const string Root="Assets/Astral/Art/Environment/Props-v3";
        const string OldPrefabs="Assets/Astral/Art/Environment/Props-v2/Prefabs";
        const string Library="Assets/Astral/Content/Environment.asset";

        // id, kit, replaces an existing prefab?, target size when new (metres, largest footprint side or height)
        static readonly (string Id,string Kit,bool Replace,float Size,bool ByHeight)[] Props=
        {
            ("Sarcophagus","stone",true,0,false),
            ("StellarRemnant","stone",true,0,false),
            ("CrystalCluster","stone",true,0,false),
            ("RockCluster","stone",true,0,false),
            ("BrokenDuct","rust",true,0,false),
            ("ScrapHeap","rust",true,0,false),
            ("RuinColumn","stone",false,2.9f,true),
            ("FoldedStone","stone",false,3.2f,false),
            ("SalvageCrate","rust",false,1.7f,false),
        };

        [MenuItem("Astral/Import prop kits (v3)")]
        public static void Run()
        {
            AssetDatabase.Refresh();
            foreach(string folder in new[]{Root+"/Materials",Root+"/Prefabs"})
                if(!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder(Root,folder.Substring(Root.Length+1));
            ConfigureTextures();
            var materials=new Dictionary<string,Material>{{"stone",KitMaterial("stone",true)},{"rust",KitMaterial("rust",false)}};
            var library=AssetDatabase.LoadAssetAtPath<EnvironmentLibrary>(Library);
            if(!library) throw new Exception("Environment library missing: "+Library);
            var entries=(library.Props ?? Array.Empty<EnvironmentProp>()).ToList();
            foreach(var p in Props)
            {
                string modelPath=Root+"/Models/"+p.Id+".fbx";
                ConfigureModel(modelPath);
                var meshes=AssetDatabase.LoadAllAssetsAtPath(modelPath).OfType<Mesh>().ToArray();
                if(meshes.Length==0) throw new Exception("No mesh in "+modelPath);
                var bounds=meshes[0].bounds;foreach(var m in meshes.Skip(1)) bounds.Encapsulate(m.bounds);
                string prefabPath=p.Replace ? OldPrefabs+"/"+p.Id+".prefab" : Root+"/Prefabs/"+p.Id+".prefab";
                float scale;
                if(p.Replace)
                {
                    var old=AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
                    if(!old) throw new Exception("Missing prefab "+prefabPath);
                    var oldBounds=RendererBounds(old);
                    float target=Mathf.Max(oldBounds.size.x,oldBounds.size.z);
                    scale=target/Mathf.Max(1e-4f,Mathf.Max(bounds.size.x,bounds.size.z));
                    // Taller new silhouettes may not tower over the prop they replace.
                    float heightCap=oldBounds.size.y*1.45f/Mathf.Max(1e-4f,bounds.size.y);
                    scale=Mathf.Min(scale,Mathf.Max(heightCap,scale*.55f));
                    Debug.Log($"KitProps: {p.Id} old prop {oldBounds.size.x:0.##}x{oldBounds.size.y:0.##}x{oldBounds.size.z:0.##} m");
                }
                else scale=p.Size/Mathf.Max(1e-4f,p.ByHeight ? bounds.size.y : Mathf.Max(bounds.size.x,bounds.size.z));
                var root=new GameObject(p.Id);
                foreach(var mesh in meshes)
                {
                    var part=new GameObject(p.Id+" / "+p.Kit+"Kit");part.transform.SetParent(root.transform,false);
                    part.transform.localScale=Vector3.one*scale;
                    part.transform.localPosition=new Vector3(-bounds.center.x,-bounds.min.y,-bounds.center.z)*scale;
                    part.AddComponent<MeshFilter>().sharedMesh=mesh;
                    var renderer=part.AddComponent<MeshRenderer>();renderer.sharedMaterial=materials[p.Kit];
                }
                var saved=PrefabUtility.SaveAsPrefabAsset(root,prefabPath);
                UnityEngine.Object.DestroyImmediate(root);
                Vector3 size=bounds.size*scale;
                var entry=entries.FirstOrDefault(e=>e.Id==p.Id);
                if(entry==null) { entry=new EnvironmentProp{Id=p.Id};entries.Add(entry); }
                entry.Model=saved;
                if(!p.Replace) entry.ColliderSize=new Vector3(size.x*.85f,size.y,size.z*.85f);
                Debug.Log($"KitProps: {p.Id} <- {p.Kit} kit, scale {scale:0.###}, size {size.x:0.##}x{size.y:0.##}x{size.z:0.##} m, {meshes.Sum(m=>m.triangles.Length/3)} tris");
            }
            library.Props=entries.ToArray();
            EditorUtility.SetDirty(library);
            AssetDatabase.SaveAssets();
            Debug.Log("KitProps: done");
        }

        static Bounds RendererBounds(GameObject prefab)
        {
            var instance=(GameObject)PrefabUtility.InstantiatePrefab(prefab);
            try
            {
                var renderers=instance.GetComponentsInChildren<Renderer>();
                var b=renderers[0].bounds;foreach(var r in renderers.Skip(1)) b.Encapsulate(r.bounds);
                return b;
            }
            finally { UnityEngine.Object.DestroyImmediate(instance); }
        }

        static void ConfigureTextures()
        {
            foreach(string kit in new[]{"stone","rust"})
            {
                Texture(Root+"/Textures/"+kit+"_BaseColor.jpg",TextureImporterType.Default,true);
                Texture(Root+"/Textures/"+kit+"_Normal.jpg",TextureImporterType.NormalMap,false);
                Texture(Root+"/Textures/"+kit+"_MetallicSmoothness.png",TextureImporterType.Default,false);
            }
            Texture(Root+"/Textures/stone_Emission.png",TextureImporterType.Default,true);
        }
        static void Texture(string path,TextureImporterType type,bool srgb)
        {
            var importer=AssetImporter.GetAtPath(path) as TextureImporter;
            if(!importer) throw new Exception("Missing texture "+path);
            importer.textureType=type;importer.sRGBTexture=srgb;importer.maxTextureSize=2048;importer.mipmapEnabled=true;
            importer.textureCompression=TextureImporterCompression.CompressedHQ;importer.anisoLevel=4;
            importer.SaveAndReimport();
        }
        static void ConfigureModel(string path)
        {
            var importer=AssetImporter.GetAtPath(path) as ModelImporter;
            if(!importer) throw new Exception("Missing model "+path);
            importer.materialImportMode=ModelImporterMaterialImportMode.None;
            importer.importAnimation=false;importer.animationType=ModelImporterAnimationType.None;
            importer.importNormals=ModelImporterNormals.Import;importer.importTangents=ModelImporterTangents.CalculateMikk;
            importer.meshCompression=ModelImporterMeshCompression.Medium;importer.isReadable=true; // decoration is combined at runtime
            importer.SaveAndReimport();
        }
        static Material KitMaterial(string kit,bool emissive)
        {
            string path=Root+"/Materials/env_v3_"+kit+"Kit.mat";
            var material=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(!material) { material=new Material(Shader.Find("Standard"));AssetDatabase.CreateAsset(material,path); }
            material.name="env_v3_"+kit+"Kit";
            material.SetTexture("_MainTex",AssetDatabase.LoadAssetAtPath<Texture2D>(Root+"/Textures/"+kit+"_BaseColor.jpg"));
            material.SetColor("_Color",Color.white);
            material.SetTexture("_BumpMap",AssetDatabase.LoadAssetAtPath<Texture2D>(Root+"/Textures/"+kit+"_Normal.jpg"));
            material.SetFloat("_BumpScale",1);material.EnableKeyword("_NORMALMAP");
            material.SetTexture("_MetallicGlossMap",AssetDatabase.LoadAssetAtPath<Texture2D>(Root+"/Textures/"+kit+"_MetallicSmoothness.png"));
            material.SetFloat("_GlossMapScale",.85f);material.EnableKeyword("_METALLICGLOSSMAP");
            if(emissive)
            {
                material.SetTexture("_EmissionMap",AssetDatabase.LoadAssetAtPath<Texture2D>(Root+"/Textures/"+kit+"_Emission.png"));
                material.SetColor("_EmissionColor",new Color(1.6f,1.45f,1.6f));material.EnableKeyword("_EMISSION");
                material.globalIlluminationFlags=MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            else { material.DisableKeyword("_EMISSION");material.SetColor("_EmissionColor",Color.black); }
            material.enableInstancing=true;
            EditorUtility.SetDirty(material);
            return material;
        }
    }
}
