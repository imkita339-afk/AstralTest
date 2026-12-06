using System;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Astral.Editor
{
    internal sealed class ImprintSummonArt : AssetPostprocessor
    {
        const string Root="Assets/Astral/Art/Summons/Imprint/";

        void OnPreprocessModel()
        {
            if(!assetPath.StartsWith(Root,StringComparison.Ordinal)) return;
            var model=(ModelImporter)assetImporter;
            model.materialImportMode=ModelImporterMaterialImportMode.None;
            model.importAnimation=false;model.importLights=false;model.importCameras=false;model.addCollider=false;
            model.animationType=ModelImporterAnimationType.Generic;
            model.optimizeGameObjects=false;model.optimizeBones=false;model.importBlendShapes=false;
            model.importNormals=ModelImporterNormals.Import;model.importTangents=ModelImporterTangents.CalculateMikk;
            model.isReadable=false;
        }

        void OnPreprocessTexture()
        {
            if(!assetPath.StartsWith(Root,StringComparison.Ordinal) && !assetPath.StartsWith(PrototypeSetup.ImprintSeals,StringComparison.Ordinal)) return;
            var tex=(TextureImporter)assetImporter;
            bool color=assetPath.EndsWith("/Color.jpg") || assetPath.EndsWith("/Emission.png"),normal=assetPath.EndsWith("/Normal.png");
            tex.textureType=normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            tex.sRGBTexture=color;tex.maxTextureSize=color ? 2048 : 1024;
            tex.alphaSource=color || normal ? TextureImporterAlphaSource.None : TextureImporterAlphaSource.FromInput;
            tex.mipmapEnabled=true;tex.isReadable=false;tex.textureCompression=TextureImporterCompression.CompressedHQ;
        }

        internal static Material Atlas(string dir,string name,bool emissive)
        {
            string path=dir+name+".mat";
            var mat=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(!mat) { mat=new Material(Shader.Find("Standard"));AssetDatabase.CreateAsset(mat,path); }
            Texture2D Texture(string file) => AssetDatabase.LoadAssetAtPath<Texture2D>(dir+file) ?? throw new InvalidOperationException(dir+file);
            mat.mainTexture=Texture("Color.jpg");mat.SetTexture("_BumpMap",Texture("Normal.png"));
            mat.SetTexture("_MetallicGlossMap",Texture("MetalSmooth.png"));mat.SetFloat("_GlossMapScale",.85f);
            mat.EnableKeyword("_NORMALMAP");mat.EnableKeyword("_METALLICGLOSSMAP");EditorUtility.SetDirty(mat);
            if(emissive)
            {
                mat.SetTexture("_EmissionMap",Texture("Emission.png"));
                mat.SetColor("_EmissionColor",Color.white*2.7f);
                mat.EnableKeyword("_EMISSION");
                mat.globalIlluminationFlags=MaterialGlobalIlluminationFlags.None;
            }
            return mat;
        }

        internal static void Bind(ImprintAsset spec)
        {
            var kinds=(ImprintKind[])Enum.GetValues(typeof(ImprintKind));
            int slots=(int)ImprintKind.PackHound+1;
            bool RigIsBound(ImprintKind k)
            {
                var art=spec.Summon(k);
                var skin=art ? art.GetComponentInChildren<SkinnedMeshRenderer>() : null;
                return skin && skin.sharedMaterial && skin.sharedMaterial.mainTexture &&
                    Array.Exists(skin.bones,b=>b && b.name==(ImprintForms.Sentry(k) ? "Crown" : "ForeLPaw"));
            }
            var sentries=Atlas(Root+"Sentries/","Sentries",true);var hounds=Atlas(Root+"Hounds/","Hounds",true);
            if(spec.SummonModels?.Length==slots && !spec.SummonModels[6] && Array.TrueForAll(kinds,RigIsBound)) return;
            var models=new GameObject[slots];
            foreach(var kind in kinds)
            {
                bool stone=kind==ImprintKind.Familiar || ImprintForms.Sentry(kind);
                string family=stone ? "Sentries/" : "Hounds/";
                string file=Root+family+kind;
                var source=AssetDatabase.LoadAssetAtPath<GameObject>(file+".fbx");
                if(!source) throw new InvalidOperationException("Missing summon mesh at "+file);
                var instance=(GameObject)PrefabUtility.InstantiatePrefab(source);
                try
                {
                    instance.name=kind.ToString();
                    foreach(var part in instance.GetComponentsInChildren<Transform>()) part.gameObject.layer=2;
                    var renderers=instance.GetComponentsInChildren<Renderer>();
                    if(renderers.Length!=1 || renderers[0].bounds.size.y<.3f || renderers[0].bounds.size.y>2 ||
                        Mathf.Abs(renderers[0].bounds.min.y)>.10f || !(renderers[0] is SkinnedMeshRenderer))
                        throw new InvalidOperationException("Invalid mesh, rig or ground pivot for "+kind);
                    renderers[0].sharedMaterial=stone ? sentries : hounds;
                    models[(int)kind]=PrefabUtility.SaveAsPrefabAsset(instance,file+".prefab");
                    if(!models[(int)kind]) throw new InvalidOperationException(file);
                }
                finally { Object.DestroyImmediate(instance); }
            }
            spec.SummonModels=models;EditorUtility.SetDirty(spec);
        }
    }
}
