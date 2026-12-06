using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Astral.Editor
{
    internal static class VibrationHammerArt
    {
        const string Root="Assets/Astral/Art/Weapons/GravihammerProgression/Vibration/";
        static readonly string[] Names={"Vibration","Irritation","Carapace"};

        internal static void Bind(GravihammerAsset spec)
        {
            GameObject Load(string name) => AssetDatabase.LoadAssetAtPath<GameObject>(Root+name+".prefab");
            if(Names.Any(n=>!Load(n))) BakeModels();
            spec.VibrationModel=Load(Names[0]);spec.IrritationModel=Load(Names[1]);spec.CarapaceModel=Load(Names[2]);
        }

        [MenuItem("Astral/Art/Bake vibration hammers")]
        public static void Bake()
        {
            BakeModels();
            var spec=AssetDatabase.LoadAssetAtPath<GravihammerAsset>("Assets/Astral/Content/Gravihammer.asset");
            Bind(spec);EditorUtility.SetDirty(spec);AssetDatabase.SaveAssets();
        }

        static Texture2D Texture(string name,int size,TextureImporterType type,bool color)
        {
            string path=Root+name;
            var importer=(TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType=type;importer.sRGBTexture=color;importer.mipmapEnabled=true;
            importer.isReadable=false;importer.maxTextureSize=size;importer.anisoLevel=4;
            importer.alphaSource=name=="MetalSmooth.png" ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
            importer.textureCompression=TextureImporterCompression.CompressedHQ;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static void BakeModels()
        {
            string path=Root+"VibrationHammers.fbx";
            var importer=(ModelImporter)AssetImporter.GetAtPath(path);
            importer.isReadable=false;importer.importAnimation=false;importer.addCollider=false;
            importer.materialImportMode=ModelImporterMaterialImportMode.None;
            importer.importNormals=ModelImporterNormals.Import;importer.importTangents=ModelImporterTangents.CalculateMikk;
            importer.SaveAndReimport();
            var source=AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var meshes=source.GetComponentsInChildren<MeshFilter>();
            string matPath=Root+"HammerAtlas.mat";
            var mat=AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if(!mat) { mat=new Material(Shader.Find("Standard"));AssetDatabase.CreateAsset(mat,matPath); }
            mat.mainTexture=Texture("Color.jpg",2048,TextureImporterType.Default,true);
            mat.SetTexture("_BumpMap",Texture("Normal.png",1024,TextureImporterType.NormalMap,false));
            mat.SetTexture("_MetallicGlossMap",Texture("MetalSmooth.png",1024,TextureImporterType.Default,false));
            mat.EnableKeyword("_NORMALMAP");mat.EnableKeyword("_METALLICGLOSSMAP");
            mat.SetFloat("_GlossMapScale",.85f);EditorUtility.SetDirty(mat);
            foreach(var name in Names)
            {
                var part=meshes.Single(m=>m.name==name);
                var root=new GameObject(name){layer=2};
                try
                {
                    Transform Child(string label,Vector3 position)
                    {
                        var go=new GameObject(label){layer=2};go.transform.SetParent(root.transform,false);
                        go.transform.localPosition=position;return go.transform;
                    }
                    var body=Child("Body",source.transform.InverseTransformPoint(part.transform.position));
                    body.localRotation=Quaternion.Inverse(source.transform.rotation)*part.transform.rotation;
                    body.localScale=part.transform.lossyScale;
                    body.gameObject.AddComponent<MeshFilter>().sharedMesh=part.sharedMesh;
                    var renderer=body.gameObject.AddComponent<MeshRenderer>();renderer.sharedMaterial=mat;
                    Bounds bounds=renderer.bounds;
                    if(Mathf.Abs(bounds.size.y-2.72f)>.04f || bounds.size.x<1.6f || bounds.size.z>.8f)
                        throw new InvalidOperationException(name+" has unexpected weapon bounds "+bounds);
                    Vector3 OnShaft(float height) => Vector3.up*(bounds.min.y+bounds.size.y*height);
                    Child("Grip_Main",OnShaft(.54f));Child("Grip_Offhand",OnShaft(.17f));
                    var head=OnShaft(.80f);Child("Core_Origin",head);
                    Child("Impact_Left",head+Vector3.right*bounds.min.x);
                    Child("Impact_Right",head+Vector3.right*bounds.max.x);
                    if(!PrefabUtility.SaveAsPrefabAsset(root,Root+name+".prefab")) throw new InvalidOperationException(name);
                }
                finally { Object.DestroyImmediate(root); }
            }
            AssetDatabase.SaveAssets();
        }
    }
}
