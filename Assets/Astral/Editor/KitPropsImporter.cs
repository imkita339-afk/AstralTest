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

        // One model of a kit inside a prop: where its footprint sits (metres), how it is turned, and how many
        // metres one unit of the kit sheet becomes. Sizes are explicit, so re-running never drifts.
        readonly struct Part
        {
            public readonly string Model;public readonly Vector3 At,Turn;public readonly float Scale;
            public Part(string model,float scale,float x=0,float y=0,float z=0,float pitch=0,float yaw=0,float roll=0)
            { Model=model;Scale=scale;At=new Vector3(x,y,z);Turn=new Vector3(pitch,yaw,roll); }
        }

        // id, kit, keeps the v2 prefab asset (and its GUID)?, parts
        static readonly (string Id,string Kit,bool Replace,Part[] Parts)[] Props=
        {
            ("Sarcophagus","stone",true,new[]{new Part("Sarcophagus",15.7f)}),
            ("StellarRemnant","stone",true,new[]{new Part("StellarRemnant",22.4f)}),
            ("CrystalCluster","stone",true,new[]{new Part("CrystalCluster",20f)}),
            ("RockCluster","stone",true,new[]{new Part("RockCluster",24f,-.5f),new Part("SmallRock",19f,2.2f,-.06f,-1.1f,yaw:70)}),
            ("BrokenDuct","rust",true,new[]{new Part("BrokenDuct",13.1f)}),
            ("ScrapHeap","rust",true,new[]
            {
                new Part("ScrapHeap",12.5f,-.75f,0,.35f,yaw:12),
                new Part("SalvageCrate",8.6f,1.5f,0,.95f,yaw:-28),
                new Part("ScrapPanelA",10.5f,1.2f,-.08f,-1.15f,pitch:-24,yaw:158),
                new Part("ScrapPanelB",10.5f,-1.2f,-.1f,-1.75f,pitch:-32,yaw:-160,roll:8)
            }),
            ("RuinColumn","stone",false,new[]{new Part("RuinColumn",18.8f)}),
            ("FoldedStone","stone",false,new[]{new Part("FoldedStone",18.2f)}),
            ("SalvageCrate","rust",false,new[]{new Part("SalvageCrate",9.6f)}),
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
            foreach(var model in Props.SelectMany(p=>p.Parts).Select(p=>p.Model).Distinct()) ConfigureModel(Root+"/Models/"+model+".fbx");
            foreach(var p in Props)
            {
                var root=new GameObject(p.Id);var total=new Bounds();bool any=false;int triangles=0;
                foreach(var part in p.Parts)
                {
                    var mesh=AssetDatabase.LoadAllAssetsAtPath(Root+"/Models/"+part.Model+".fbx").OfType<Mesh>().Single();
                    var turn=Quaternion.Euler(part.Turn);
                    var bounds=new Bounds();bool first=true;
                    foreach(var v in mesh.vertices)
                    {
                        Vector3 q=turn*(v*part.Scale);
                        if(first) { bounds=new Bounds(q,Vector3.zero);first=false; } else bounds.Encapsulate(q);
                    }
                    var go=new GameObject(p.Id+" / "+part.Model);go.transform.SetParent(root.transform,false);
                    go.transform.localScale=Vector3.one*part.Scale;go.transform.localRotation=turn;
                    go.transform.localPosition=part.At-new Vector3(bounds.center.x,bounds.min.y,bounds.center.z);
                    go.AddComponent<MeshFilter>().sharedMesh=mesh;
                    go.AddComponent<MeshRenderer>().sharedMaterial=materials[p.Kit];
                    bounds.center+=go.transform.localPosition;
                    if(any) total.Encapsulate(bounds); else { total=bounds;any=true; }
                    triangles+=MeshBudget.Triangles(mesh);
                }
                var saved=PrefabUtility.SaveAsPrefabAsset(root,(p.Replace ? OldPrefabs : Root+"/Prefabs")+"/"+p.Id+".prefab");
                UnityEngine.Object.DestroyImmediate(root);
                var entry=entries.FirstOrDefault(e=>e.Id==p.Id);
                if(entry==null) { entry=new EnvironmentProp{Id=p.Id};entries.Add(entry); }
                entry.Model=saved;
                if(!p.Replace) entry.ColliderSize=new Vector3(total.size.x*.85f,total.size.y,total.size.z*.85f);
                // Pipes, couplings and service decks are built at runtime and borrow these finishes by name.
                if(p.Id=="BrokenDuct") entry.Finishes=new[]{"Steel","Paint","Rust"}
                    .Select(n=>AssetDatabase.LoadAssetAtPath<Material>("Assets/Astral/Art/Environment/Props-v2/Materials/env_v2_"+n+".mat")).ToArray();
                Debug.Log($"KitProps: {p.Id} {total.size.x:0.##}x{total.size.y:0.##}x{total.size.z:0.##} m, {triangles} tris");
            }
            library.Props=entries.ToArray();
            EditorUtility.SetDirty(library);
            AssetDatabase.SaveAssets();
            Debug.Log("KitProps: done");
        }

        // Close-up renders of the finished prefabs (needs a GPU: no -nographics).
        //   Unity -batchmode -quit -executeMethod Astral.Editor.KitPropsImporter.Preview -kitPreview <dir>
        public static void Preview()
        {
            var args=Environment.GetCommandLineArgs();string dir=args[Array.IndexOf(args,"-kitPreview")+1];
            System.IO.Directory.CreateDirectory(dir);
            UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene);
            RenderSettings.ambientMode=UnityEngine.Rendering.AmbientMode.Flat;RenderSettings.ambientLight=new Color(.43f,.4f,.48f);
            var sun=new GameObject("sun").AddComponent<Light>();sun.type=LightType.Directional;sun.color=new Color(.96f,.85f,.77f);
            sun.intensity=1.15f;sun.shadows=LightShadows.Soft;sun.transform.rotation=Quaternion.Euler(42,-35,0);
            var floor=GameObject.CreatePrimitive(PrimitiveType.Plane);floor.transform.localScale=Vector3.one*4;
            var camera=new GameObject("camera").AddComponent<Camera>();camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.1f,.08f,.14f);camera.fieldOfView=40;
            var target=new RenderTexture(900,900,24){antiAliasing=4};camera.targetTexture=target;
            foreach(var p in Props)
            {
                var entry=AssetDatabase.LoadAssetAtPath<EnvironmentLibrary>(Library).Find(p.Id);
                var go=(GameObject)PrefabUtility.InstantiatePrefab(entry.Model);
                var bounds=new Bounds(Vector3.up,Vector3.zero);foreach(var r in go.GetComponentsInChildren<Renderer>()) bounds.Encapsulate(r.bounds);
                for(int view=0;view<2;view++)
                {
                    Vector3 d=Quaternion.Euler(24,view*180+35,0)*Vector3.back;
                    camera.transform.position=bounds.center+d*bounds.extents.magnitude*3.1f;camera.transform.LookAt(bounds.center);
                    camera.Render();RenderTexture.active=target;
                    var image=new Texture2D(900,900,TextureFormat.RGB24,false);image.ReadPixels(new Rect(0,0,900,900),0,0);image.Apply();
                    System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir,p.Id+"-"+view+".png"),image.EncodeToPNG());
                }
                UnityEngine.Object.DestroyImmediate(go);
            }
            Debug.Log("KitProps: previews written");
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
            importer.meshCompression=ModelImporterMeshCompression.Off;importer.isReadable=true; // decoration is combined at runtime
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
                material.SetColor("_EmissionColor",new Color(1.05f,.98f,1.05f));material.EnableKeyword("_EMISSION");
                material.globalIlluminationFlags=MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            else { material.DisableKeyword("_EMISSION");material.SetColor("_EmissionColor",Color.black); }
            material.enableInstancing=true;
            EditorUtility.SetDirty(material);
            return material;
        }
    }
}
