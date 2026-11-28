using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Astral.Editor
{
    // Rebuilds the shipped native assets after editing the Blender source.
    // No setup hook or gameplay asset is modified. Never runs a Unity import process.
    public static class CemeteryEnemyArtImporter
    {
        public const int ModelVersion=2;
        public const int WindingRevision=1;
        const string Art="Assets/Astral/Art/Enemies/Cemetery/v2/";
        const string Prefabs="Assets/Astral/Resources/CemeteryEnemies/";
        static string PrefabPath(string id) => id=="flying-star" ? Art+"Archive/flying-star.prefab" : Prefabs+id+".prefab";
        static GameObject LoadPrefab(string id) => id=="flying-star" ? AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath(id)) : Resources.Load<GameObject>("CemeteryEnemies/"+id);
        [Serializable] sealed class ModelData { public string id; public int version,windingRevision; public Part[] parts; }
        [Serializable] sealed class Part
        {
            public string name;
            public float[] positions,normals,tangents,uv,pivot;
            public int[] indices;
        }
        [MenuItem("Astral/Art/Reimport Cemetery Enemies")]
        public static void ImportAll()
        {
            foreach(string id in new[]{"flying-star","energy-cube","star-slime"}) Import(id);
            AssetDatabase.SaveAssets();
            VerifyEmissionPersistence();
        }
        static Vector3 Vector(float[] a,int i) => new Vector3(a[i],a[i+1],a[i+2]);
        static void Import(string id)
        {
            var data=JsonUtility.FromJson<ModelData>(File.ReadAllText(Art+id+".unitymesh.json"));
            if(data==null || data.id!=id || data.version!=ModelVersion || data.windingRevision!=WindingRevision || data.parts==null)
                throw new InvalidDataException("Expected cemetery rework v2 / winding revision 1 model: "+id);
            var material=AssetDatabase.LoadAssetAtPath<Material>(Art+id+".mat");
            if(!material) throw new InvalidDataException("Missing baked material: "+id);
            EnsureAuthoredMaterialKeywords(material,id);
            string meshPath=Art+id+"-meshes.asset";
            var existing=AssetDatabase.LoadAllAssetsAtPath(meshPath);
            var root=new GameObject(id){layer=2};
            try
            {
                foreach(var part in data.parts)
                {
                    int count=part.positions.Length/3;
                    if(part.normals.Length!=count*3 || part.tangents==null || part.tangents.Length!=count*4 || part.uv.Length!=count*2 || part.indices.Length%3!=0)
                        throw new InvalidDataException("Invalid mesh channels: "+id+" / "+part.name);
                    var vertices=new Vector3[count];var normals=new Vector3[count];var tangents=new Vector4[count];var uv=new Vector2[count];
                    for(int i=0;i<count;i++)
                    {
                        vertices[i]=Vector(part.positions,i*3);normals[i]=Vector(part.normals,i*3);
                        tangents[i]=new Vector4(part.tangents[i*4],part.tangents[i*4+1],part.tangents[i*4+2],part.tangents[i*4+3]);
                        uv[i]=new Vector2(part.uv[i*2],part.uv[i*2+1]);
                    }
                    var replacement=new Mesh{name=part.name,indexFormat=IndexFormat.UInt32};
                    replacement.vertices=vertices;replacement.normals=normals;replacement.uv=uv;replacement.triangles=part.indices;replacement.tangents=tangents;
                    replacement.RecalculateBounds();
                    AssertOutwardTriangles(replacement,id+"/"+part.name);
                    var mesh=Array.Find(existing,a=>a is Mesh && a.name==part.name) as Mesh;
                    if(mesh) { EditorUtility.CopySerialized(replacement,mesh);UnityEngine.Object.DestroyImmediate(replacement);EditorUtility.SetDirty(mesh); }
                    else
                    {
                        mesh=replacement;
                        if(!File.Exists(meshPath)) AssetDatabase.CreateAsset(mesh,meshPath);
                        else AssetDatabase.AddObjectToAsset(mesh,meshPath);
                    }
                    var go=new GameObject(part.name){layer=2};go.transform.SetParent(root.transform,false);go.transform.localPosition=Vector(part.pivot,0);
                    go.AddComponent<MeshFilter>().sharedMesh=mesh;go.AddComponent<MeshRenderer>().sharedMaterial=material;
                }
                PrefabUtility.SaveAsPrefabAsset(root,PrefabPath(id));
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        [MenuItem("Astral/Art/Validate Cemetery Enemies")]
        public static void Validate()
        {
            foreach(string id in new[]{"flying-star","energy-cube","star-slime"})
            {
                var prefab=LoadPrefab(id);
                if(!prefab || prefab.GetComponentsInChildren<Collider>().Length!=0) throw new InvalidDataException("Missing visual or unexpected collider: "+id);
                int triangles=0;
                foreach(var f in prefab.GetComponentsInChildren<MeshFilter>())
                {
                    if(!f.sharedMesh || f.sharedMesh.vertexCount==0) throw new InvalidDataException("Empty cemetery mesh: "+id);
                    AssertOutwardTriangles(f.sharedMesh,id+"/"+f.name);
                    triangles+=f.sharedMesh.triangles.Length/3;
                    if(f.sharedMesh.tangents.Length!=f.sharedMesh.vertexCount || !AssetDatabase.GetAssetPath(f.sharedMesh).StartsWith(Art,StringComparison.Ordinal))
                        throw new InvalidDataException("Expected rework v2 mesh with baked tangent basis: "+id);
                    var material=f.GetComponent<Renderer>().sharedMaterial;
                    if(!material || !material.GetTexture("_BumpMap") || !material.IsKeywordEnabled("_NORMALMAP") || !AssetDatabase.GetAssetPath(material).StartsWith(Art,StringComparison.Ordinal))
                        throw new InvalidDataException("Missing v2 cemetery PBR material: "+id);
                    AssertAuthoredEmission(material,id);
                }
                Debug.Log("Cemetery visual v2 winding-r1 validated: "+id+", "+triangles+" triangles; positive triangle-cross/outward-normal agreement; tangent normals; authored emission keyword/map/color; collider-free; v2 Resources prefab loaded.");
            }
        }

        static void EnsureAuthoredMaterialKeywords(Material material,string id)
        {
            if(!material.GetTexture("_BumpMap") || !material.GetTexture("_EmissionMap"))
                throw new InvalidDataException("Missing authored cemetery texture: "+id);
            bool changed=false;
            var flags=material.globalIlluminationFlags;
            var restored=flags&~MaterialGlobalIlluminationFlags.EmissiveIsBlack;
            if(restored!=flags) { material.globalIlluminationFlags=restored;changed=true; }
            foreach(string keyword in new[]{"_NORMALMAP","_EMISSION"})
                if(!material.IsKeywordEnabled(keyword)) { material.EnableKeyword(keyword);changed=true; }
            // Clear only the explicit-black bit. No GI mode is enabled, and no
            // colors, maps, coefficients, bloom or light sources are modified.
            if(changed) EditorUtility.SetDirty(material);
            AssertAuthoredEmission(material,id);
        }

        static void AssertAuthoredEmission(Material material,string id)
        {
            if((material.globalIlluminationFlags&MaterialGlobalIlluminationFlags.EmissiveIsBlack)!=0)
                throw new InvalidDataException("Authored emission explicitly disabled by EmissiveIsBlack: "+id+"; "+EmissionState(material));
            if(!material.GetTexture("_EmissionMap") || !material.IsKeywordEnabled("_EMISSION"))
                throw new InvalidDataException("Authored emission shader keyword/map is disabled: "+id+"; "+EmissionState(material));
            float authored=id=="star-slime" ? .35f : id=="energy-cube" ? 1.35f : 1.15f;
            Color color=material.GetColor("_EmissionColor");
            if(Mathf.Abs(color.r-authored)>1e-5f || Mathf.Abs(color.g-authored)>1e-5f || Mathf.Abs(color.b-authored)>1e-5f || Mathf.Abs(color.a-1)>1e-5f)
                throw new InvalidDataException("Authored emission coefficient changed: "+id);
        }

        static string EmissionState(Material material) =>
            "asset="+AssetDatabase.GetAssetPath(material)+", instance="+material.GetInstanceID()+
            ", GI="+material.globalIlluminationFlags+", keyword="+material.IsKeywordEnabled("_EMISSION")+
            ", map="+(material.GetTexture("_EmissionMap") ? material.GetTexture("_EmissionMap").name : "null")+
            ", color="+material.GetColor("_EmissionColor");

        [MenuItem("Astral/Art/Verify Cemetery Emission Persistence")]
        public static void VerifyEmissionPersistence()
        {
            // No repairs below: a failed save/reimport/Resources roundtrip must
            // fail the build, rather than being hidden by re-enabling a keyword.
            var options=ImportAssetOptions.ForceUpdate|ImportAssetOptions.ForceSynchronousImport;
            foreach(string id in new[]{"flying-star","energy-cube","star-slime"})
            {
                AssetDatabase.ImportAsset(Art+id+".mat",options);
                AssetDatabase.ImportAsset(PrefabPath(id),options);
                var canonical=AssetDatabase.LoadAssetAtPath<Material>(Art+id+".mat");
                if(!canonical) throw new InvalidDataException("Missing saved cemetery material: "+id);
                AssertAuthoredEmission(canonical,id);
                var prefab=LoadPrefab(id);
                if(!prefab) throw new InvalidDataException("Missing reimported cemetery prefab at "+PrefabPath(id));
                foreach(var renderer in prefab.GetComponentsInChildren<MeshRenderer>())
                {
                    if(renderer.sharedMaterial!=canonical)
                        throw new InvalidDataException("Stale/different Resources material reference: "+id+"/"+renderer.name);
                    AssertAuthoredEmission(renderer.sharedMaterial,id);
                }
                Debug.Log("Cemetery authored emission survived SaveAssets/reimport/"+(id=="flying-star" ? "archive" : "Resources")+": "+id+"; "+EmissionState(canonical));
            }
        }

        // Calibrated by the integrator's real Unity 6000.3.29f1 builtin Cube:
        // cross(v1-v0,v2-v0) agrees with its outward vertex normal on all 12 faces.
        static void AssertOutwardTriangles(Mesh mesh,string label)
        {
            var vertices=mesh.vertices;var normals=mesh.normals;var indices=mesh.triangles;
            if(normals.Length!=vertices.Length) throw new InvalidDataException("Missing outward normals: "+label);
            for(int i=0;i<indices.Length;i+=3)
            {
                int a=indices[i],b=indices[i+1],c=indices[i+2];
                Vector3 face=Vector3.Cross(vertices[b]-vertices[a],vertices[c]-vertices[a]);
                if(!(Vector3.Dot(face,normals[a]+normals[b]+normals[c])>0) || !(Vector3.Dot(face,normals[a])>0))
                    throw new InvalidDataException("Triangle winding contradicts outward normals: "+label+" triangle "+(i/3));
            }
        }
    }
}
