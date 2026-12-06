using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Astral.Editor
{
    // Bake the reviewed Blender exports into ordinary Unity assets. The player needs
    // only three mesh renderers per weapon, shared materials and the gameplay anchors.
    internal static class GravihammerProgressionArt
    {
        const string Source="Docs/Models/Gravihammer-v3";
        const string Art="Assets/Astral/Art/Weapons/GravihammerProgression";
        static readonly string[] Stages={"01-Gravihammer","02-Boomerang","03-Airburst","04-Axe","05-Rotation","06-Ricochet"};

        [Serializable] class Library { public Finish[] materials; }
        [Serializable] class Finish { public string name; public Pbr pbrMetallicRoughness; public float[] emissiveFactor; public Extensions extensions; }
        [Serializable] class Extensions { public Glow KHR_materials_emissive_strength; }
        [Serializable] class Glow { public float emissiveStrength=1; }
        [Serializable] class Pbr { public float[] baseColorFactor; public float metallicFactor=1,roughnessFactor=1; }

        static string PrefabPath(string stage) => Art+"/"+stage+".prefab";
        static void Folder(string path)
        {
            if(AssetDatabase.IsValidFolder(path)) return;
            var parent=Path.GetDirectoryName(path).Replace('\\','/');
            Folder(parent);AssetDatabase.CreateFolder(parent,Path.GetFileName(path));
        }
        internal static void Bind(GravihammerAsset spec)
        {
            var models=Stages.Select(s=>AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath(s))).ToArray();
            if(models.Any(m=>!m)) { Bake();models=Stages.Select(s=>AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath(s))).ToArray(); }
            spec.Model=models[0];spec.BoomerangModel=models[1];spec.AirburstModel=models[2];
            spec.AxeModel=models[3];spec.SpinModel=models[4];spec.RicochetModel=models[5];
            VibrationHammerArt.Bind(spec);
            EditorUtility.SetDirty(spec);
        }

        [MenuItem("Astral/Art/Bake gravihammer progression")]
        public static void Bake()
        {
            Folder(Art);Folder(Art+"/Materials");Folder(Art+"/Textures");
            var temporary=AssetDatabase.GenerateUniqueAssetPath("Assets/GravihammerImport");
            Folder(temporary);
            var finishes=new Dictionary<string,Material>();
            try
            {
                foreach(var stage in Stages)
                {
                    // FBX carries the meshes. Its companion GLB records the explicit PBR factors.
                    using(var reader=new BinaryReader(File.OpenRead(Source+"/GLB/"+stage+".glb")))
                    {
                        reader.BaseStream.Position=12;
                        int size=reader.ReadInt32();reader.ReadUInt32();
                        var library=JsonUtility.FromJson<Library>(Encoding.UTF8.GetString(reader.ReadBytes(size)));
                        foreach(var finish in library.materials)
                            if(!finishes.ContainsKey(finish.name)) finishes.Add(finish.name,MaterialFor(finish));
                    }
                    string path=temporary+"/"+stage+".fbx";
                    File.Copy(Source+"/FBX/"+stage+".fbx",path);
                    AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
                    var importer=(ModelImporter)AssetImporter.GetAtPath(path);
                    importer.isReadable=true;importer.importAnimation=false;
                    importer.materialImportMode=ModelImporterMaterialImportMode.ImportStandard;
                    importer.materialName=ModelImporterMaterialName.BasedOnMaterialName;
                    importer.materialLocation=ModelImporterMaterialLocation.InPrefab;
                    importer.SaveAndReimport();
                    BakePrefab(stage,AssetDatabase.LoadAssetAtPath<GameObject>(path),finishes);
                }
                AssetDatabase.SaveAssets();
            }
            finally { AssetDatabase.DeleteAsset(temporary); }
        }

        static Texture2D Map(string name,string suffix)
        {
            string source=Source+"/Textures/"+name+"-"+suffix+".png";
            if(!File.Exists(source)) return null;
            bool mask=suffix=="ORM",normal=suffix=="Normal";
            string path=Art+"/Textures/"+name+"-"+(mask ? "MetallicSmoothness" : suffix)+".png";
            if(mask)
            {
                var image=new Texture2D(2,2,TextureFormat.RGBA32,false,true);
                try
                {
                    image.LoadImage(File.ReadAllBytes(source));
                    var pixels=image.GetPixels32();
                    for(int i=0;i<pixels.Length;i++) pixels[i]=new Color32(pixels[i].b,0,0,(byte)(255-pixels[i].g));
                    // RGB PNGs can decode to RGB24. Preserve smoothness in the new alpha channel.
                    int w=image.width,h=image.height;
                    image.Reinitialize(w,h,TextureFormat.RGBA32,false);
                    image.SetPixels32(pixels);image.Apply();
                    File.WriteAllBytes(path,image.EncodeToPNG());
                }
                finally { Object.DestroyImmediate(image); }
            }
            else File.Copy(source,path,true);
            AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
            var importer=(TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType=normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.sRGBTexture=!normal && !mask;importer.alphaIsTransparency=false;
            importer.npotScale=TextureImporterNPOTScale.None;importer.maxTextureSize=1024;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static Color ColorFactor(float[] values) => values==null ? Color.white : new Color(values[0],values[1],values[2],1);
        static Material MaterialFor(Finish data)
        {
            string path=Art+"/Materials/"+data.name+".mat";
            var mat=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(!mat) { mat=new Material(Shader.Find("Standard"));AssetDatabase.CreateAsset(mat,path); }
            var pbr=data.pbrMetallicRoughness;
            mat.color=ColorFactor(pbr.baseColorFactor).gamma;
            mat.mainTexture=Map(data.name,"BaseColor");
            var normal=Map(data.name,"Normal");var mask=Map(data.name,"ORM");
            mat.SetTexture("_BumpMap",normal);mat.SetTexture("_MetallicGlossMap",mask);
            if(normal) mat.EnableKeyword("_NORMALMAP");else mat.DisableKeyword("_NORMALMAP");
            if(mask) mat.EnableKeyword("_METALLICGLOSSMAP");else mat.DisableKeyword("_METALLICGLOSSMAP");
            mat.SetFloat("_Metallic",pbr.metallicFactor);mat.SetFloat("_Glossiness",1-pbr.roughnessFactor);
            mat.SetFloat("_GlossMapScale",1);
            mat.SetTexture("_EmissionMap",Map(data.name,"Emission"));
            if(data.emissiveFactor!=null)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor",ColorFactor(data.emissiveFactor).gamma*(data.extensions?.KHR_materials_emissive_strength?.emissiveStrength ?? 1));
                mat.globalIlluminationFlags=MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            else mat.DisableKeyword("_EMISSION");
            EditorUtility.SetDirty(mat);return mat;
        }

        static void BakePrefab(string stage,GameObject source,Dictionary<string,Material> finishes)
        {
            var original=Object.Instantiate(source);
            var prefab=new GameObject(stage);
            try
            {
                var nodes=original.GetComponentsInChildren<Transform>();
                Transform Anchor(string key) => nodes.Single(t=>t.name==key || t.name.StartsWith(key+".",StringComparison.Ordinal));
                bool thrown=stage==Stages[1] || stage==Stages[2] || stage==Stages[5];
                Vector3 center=Anchor("Core_Origin").position;
                // The combat animations lead with the upper wrap on two-handed weapons.
                void Place(string name,Vector3 position)
                {
                    var anchor=new GameObject(name).transform;
                    anchor.SetParent(prefab.transform,false);anchor.localPosition=position;
                }
                Place("Grip_Main",Anchor(thrown ? "Grip_Main" : "Grip_Offhand").position);
                if(!thrown) Place("Grip_Offhand",Anchor("Grip_Main").position);
                Place("Core_Origin",center);
                var a=Anchor("Impact_Left").position;var b=Anchor("Impact_Right").position;
                Place("Impact_Left",a.x<b.x ? a : b);Place("Impact_Right",a.x<b.x ? b : a);
                if(center.y<.6f || center.y>3 || Mathf.Abs(center.x)>.01f || Mathf.Abs(center.z)>.01f || Mathf.Abs(b.x-a.x)<2f)
                    throw new InvalidDataException(stage+" FBX units or axes: "+center+" / "+a+" / "+b);

                var parts=original.GetComponentsInChildren<MeshFilter>().GroupBy(f=>
                    f.name.StartsWith("Free stellar core",StringComparison.Ordinal) ? "Core" :
                    f.name.StartsWith("Cosmetic amber orbit",StringComparison.Ordinal) ? "Orbit" : "Body").ToArray();
                if(parts.Length!=3) throw new InvalidDataException("Missing core or orbit on "+stage);
                foreach(var category in parts)
                {
                    Vector3 pivot=category.Key=="Body" ? Vector3.zero : center;
                    var slots=new SortedDictionary<string,List<CombineInstance>>(StringComparer.Ordinal);
                    foreach(var filter in category)
                    {
                        var materials=filter.GetComponent<MeshRenderer>().sharedMaterials;
                        for(int i=0;i<filter.sharedMesh.subMeshCount;i++)
                        {
                            string key=materials[i].name;
                            if(!finishes.ContainsKey(key)) throw new InvalidDataException(stage+" unmapped material "+key);
                            if(!slots.TryGetValue(key,out var meshes)) slots.Add(key,meshes=new List<CombineInstance>());
                            meshes.Add(new CombineInstance {mesh=filter.sharedMesh,subMeshIndex=i,
                                transform=Matrix4x4.Translate(-pivot)*filter.transform.localToWorldMatrix});
                        }
                    }
                    var batches=new List<Mesh>();
                    foreach(var group in slots.Values)
                    {
                        var batch=new Mesh {indexFormat=IndexFormat.UInt32};batch.CombineMeshes(group.ToArray(),true,true);batches.Add(batch);
                    }
                    var mesh=new Mesh {name=stage+"-"+category.Key,indexFormat=IndexFormat.UInt32};
                    mesh.CombineMeshes(batches.Select(m=>new CombineInstance {mesh=m}).ToArray(),false,false);
                    foreach(var batch in batches) Object.DestroyImmediate(batch);
                    mesh.RecalculateBounds();mesh.RecalculateTangents();
                    string path=Art+"/"+mesh.name+".asset";
                    var existing=AssetDatabase.LoadAssetAtPath<Mesh>(path);
                    if(existing) { EditorUtility.CopySerialized(mesh,existing);Object.DestroyImmediate(mesh);mesh=existing;EditorUtility.SetDirty(mesh); }
                    else AssetDatabase.CreateAsset(mesh,path);
                    var go=new GameObject(category.Key);go.transform.SetParent(prefab.transform,false);go.transform.localPosition=pivot;
                    go.AddComponent<MeshFilter>().sharedMesh=mesh;
                    go.AddComponent<MeshRenderer>().sharedMaterials=slots.Keys.Select(k=>finishes[k]).ToArray();
                }
                foreach(var part in prefab.GetComponentsInChildren<Transform>()) part.gameObject.layer=2;
                if(!PrefabUtility.SaveAsPrefabAsset(prefab,PrefabPath(stage))) throw new IOException("Could not save "+stage);
            }
            finally { Object.DestroyImmediate(prefab);Object.DestroyImmediate(original); }
        }
    }
}
