using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Astral.Editor
{
    // Explicit editor utility. No auto-import/InitializeOnLoad hook and no gameplay changes.
    // Native meshes/materials/prefabs are shipped; ImportAll is for source regeneration only.
    public static class EnvironmentPropsV2Importer
    {
        const string Art = "Assets/Astral/Art/Environment/Props-v2/";
        const string ConceptArt = "Assets/Astral/Art/Environment/ConceptModels/";
        static string ArtFor(string id) => File.Exists(ConceptArt + "Models/" + id + ".unitymesh.json") ? ConceptArt : Art;
        const string LibraryPath = "Assets/Astral/Content/Environment.asset";
        public static readonly string[] FamilyIds = {
            "RockCluster", "Sarcophagus", "CrystalCluster", "StellarRemnant",
            "GiantMushroom", "MushroomCluster", "MyceliumRock", "BrokenDuct",
            "WasteTank", "ScrapHeap", "Beacon", "TowerPillar", "TowerArcade"
        };

        [Serializable] sealed class ModelData
        {
            public string id;
            public Part[] parts;
            public float[] dimensions_unity;
            public int triangles;
        }
        [Serializable] sealed class Part
        {
            public string name, material;
            public float[] positions, normals, uv;
            public int[] indices;
        }

        [MenuItem("Astral/Art/Environment v2/Rebuild native meshes and prefabs")]
        public static void ImportAll()
        {
            foreach (string id in FamilyIds) Import(id);
            AssetDatabase.SaveAssets();
            BindVisuals();
            Validate();
        }

        [MenuItem("Astral/Art/Environment v2/Bind visual references only")]
        public static void BindVisuals()
        {
            var library = AssetDatabase.LoadAssetAtPath<EnvironmentLibrary>(LibraryPath);
            if (!library || library.Props == null) throw new InvalidDataException("Missing existing environment library.");
            var colliders = library.Props.Select(p => (p.Id, p.ColliderSize)).ToArray();
            // Validate every target before mutating a single reference.
            var targets = FamilyIds.Select(id => (
                id,
                prop: library.Find(id),
                prefab: AssetDatabase.LoadAssetAtPath<GameObject>(ArtFor(id) + "Prefabs/" + id + ".prefab"))).ToArray();
            foreach (var target in targets)
                if (target.prop == null || !target.prefab || target.prefab.GetComponentsInChildren<Collider>(true).Length != 0)
                    throw new InvalidDataException("Missing or physical environment visual: " + target.id);
            foreach (var target in targets) target.prop.Model = target.prefab;
            for (int i = 0; i < colliders.Length; i++)
                if (library.Props[i].Id != colliders[i].Id || library.Props[i].ColliderSize != colliders[i].ColliderSize)
                    throw new InvalidDataException("Environment binding changed physics/order.");
            EditorUtility.SetDirty(library);
            AssetDatabase.SaveAssets();
            Debug.Log("ENVIRONMENT V2: bound 13 visual references; preserved every ColliderSize and family order.");
        }

        static Vector3 V(float[] a, int i) => new Vector3(a[i], a[i + 1], a[i + 2]);
        static float PartHeight(Part part)
        {
            float low = float.PositiveInfinity, high = float.NegativeInfinity;
            for (int i = 1; i < part.positions.Length; i += 3) { low = Mathf.Min(low, part.positions[i]); high = Mathf.Max(high, part.positions[i]); }
            return high - low;
        }
        static ModelData Read(string id)
        {
            var data = JsonUtility.FromJson<ModelData>(File.ReadAllText(ArtFor(id) + "Models/" + id + ".unitymesh.json"));
            if (data == null || data.id != id || data.parts == null || data.parts.Length == 0 || data.dimensions_unity == null || data.dimensions_unity.Length != 3)
                throw new InvalidDataException("Invalid environment source data: " + id);
            return data;
        }

        static float UnityCubeWindingSign()
        {
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                var mesh = cube.GetComponent<MeshFilter>().sharedMesh;
                var p = mesh.vertices; var n = mesh.normals; var triangles = mesh.triangles;
                float sign = 0;
                for (int i = 0; i < triangles.Length; i += 3)
                {
                    int a = triangles[i], b = triangles[i + 1], c = triangles[i + 2];
                    float value = Vector3.Dot(Vector3.Cross(p[b] - p[a], p[c] - p[a]).normalized, n[a]);
                    if (Mathf.Abs(value) < .99f || (sign != 0 && Mathf.Sign(value) != sign))
                        throw new InvalidDataException("Unexpected built-in Unity Cube winding.");
                    sign = Mathf.Sign(value);
                }
                Debug.Log("ENVIRONMENT V2: actual Unity Cube reference cross dot normal sign " + sign);
                return sign;
            }
            finally { Object.DestroyImmediate(cube); }
        }

        static void ValidateFaceWinding(Mesh mesh, float cubeSign)
        {
            var p = mesh.vertices; var n = mesh.normals; var indices = mesh.triangles;
            for (int i = 0; i < indices.Length; i += 3)
            {
                int a = indices[i], b = indices[i + 1], c = indices[i + 2];
                var cross = Vector3.Cross(p[b] - p[a], p[c] - p[a]);
                if (cross.sqrMagnitude < 1e-20f || Vector3.Dot(cross, n[a] + n[b] + n[c]) * cubeSign <= 0)
                    throw new InvalidDataException("Environment face disagrees with actual Unity Cube: " + mesh.name + " triangle " + i / 3);
            }
        }

        static void Import(string id)
        {
            var data = Read(id);
            string art = ArtFor(id);
            string path = art + "Meshes/" + id + ".asset";
            var existing = AssetDatabase.LoadAllAssetsAtPath(path);
            var root = new GameObject(id);
            try
            {
                // Keep the primary vertical silhouette first for existing scale probes.
                foreach (var p in data.parts.OrderByDescending(PartHeight))
                {
                    int count = p.positions.Length / 3;
                    if (count == 0 || p.positions.Length != count * 3 || p.normals.Length != count * 3 || p.uv.Length != count * 2 || p.indices.Length % 3 != 0 || p.indices.Any(i => i < 0 || i >= count))
                        throw new InvalidDataException("Invalid environment mesh channels: " + id + " / " + p.name);
                    string materialPath = "Materials/" + p.material + ".mat";
                    var material = AssetDatabase.LoadAssetAtPath<Material>((File.Exists(art + materialPath) ? art : Art) + materialPath);
                    if (!material) throw new InvalidDataException("Missing environment material: " + p.material);
                    var vertices = new Vector3[count]; var normals = new Vector3[count]; var uv = new Vector2[count];
                    for (int i = 0; i < count; i++)
                    {
                        vertices[i] = V(p.positions, i * 3); normals[i] = V(p.normals, i * 3);
                        uv[i] = new Vector2(p.uv[i * 2], p.uv[i * 2 + 1]);
                    }
                    var replacement = new Mesh { name = p.name, indexFormat = IndexFormat.UInt32 };
                    replacement.vertices = vertices; replacement.normals = normals; replacement.uv = uv; replacement.triangles = p.indices;
                    replacement.RecalculateBounds(); replacement.RecalculateTangents();
                    var mesh = existing.OfType<Mesh>().FirstOrDefault(m => m.name == p.name);
                    if (mesh)
                    {
                        EditorUtility.CopySerialized(replacement, mesh); Object.DestroyImmediate(replacement); EditorUtility.SetDirty(mesh);
                    }
                    else
                    {
                        mesh = replacement;
                        if (AssetDatabase.LoadMainAssetAtPath(path)) AssetDatabase.AddObjectToAsset(mesh, path);
                        else AssetDatabase.CreateAsset(mesh, path);
                    }
                    var go = new GameObject(p.name); go.transform.SetParent(root.transform, false);
                    go.AddComponent<MeshFilter>().sharedMesh = mesh; go.AddComponent<MeshRenderer>().sharedMaterial = material;
                }
                PrefabUtility.SaveAsPrefabAsset(root, art + "Prefabs/" + id + ".prefab");
            }
            finally { Object.DestroyImmediate(root); }
        }

        [MenuItem("Astral/Art/Environment v2/Validate library, meshes and physics invariants")]
        public static void Validate()
        {
            float cubeSign = UnityCubeWindingSign();
            var library = AssetDatabase.LoadAssetAtPath<EnvironmentLibrary>(LibraryPath);
            if (!library || library.Props == null) throw new InvalidDataException("Missing environment library.");
            var expectedColliders = new[] {
                new Vector3(4,2.4f,3), new Vector3(1.6f,.8f,3.4f), new Vector3(1.2f,1.5f,1.2f), new Vector3(3,1.2f,3),
                new Vector3(1.4f,5,1.4f), new Vector3(.7f,1.8f,.7f), new Vector3(4,2.8f,3.8f), new Vector3(3.5f,3.6f,1),
                new Vector3(1.6f,2.6f,1.6f), new Vector3(4.4f,2.3f,3.6f), Vector3.zero, new Vector3(3,9,3), Vector3.zero
            };
            for (int index = 0; index < FamilyIds.Length; index++)
            {
                string id = FamilyIds[index]; var data = Read(id); var entry = library.Find(id);
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ArtFor(id) + "Prefabs/" + id + ".prefab");
                if (entry == null || entry.Model != prefab || !prefab) throw new InvalidDataException("Environment v2 is not bound: " + id);
                if (entry.ColliderSize != expectedColliders[index]) throw new InvalidDataException("Changed ColliderSize: " + id);
                if (prefab.GetComponentsInChildren<Collider>(true).Length != 0 || prefab.GetComponentsInChildren<Rigidbody>(true).Length != 0 || prefab.GetComponentsInChildren<MonoBehaviour>(true).Length != 0)
                    throw new InvalidDataException("Unexpected physics/behaviour on visual prefab: " + id);
                if (prefab.transform.position != Vector3.zero || prefab.transform.localScale != Vector3.one || prefab.transform.rotation != Quaternion.identity)
                    throw new InvalidDataException("Nonidentity environment prefab pivot: " + id);
                var filters = prefab.GetComponentsInChildren<MeshFilter>(true); int triangles = 0;
                if (filters.Length != data.parts.Length) throw new InvalidDataException("Missing material groups: " + id);
                var bounds = new Bounds(); bool first = true;
                foreach (var filter in filters)
                {
                    var mesh = filter.sharedMesh; var renderer = filter.GetComponent<MeshRenderer>();
                    if (!mesh || !mesh.isReadable || mesh.vertexCount == 0 || mesh.tangents.Length != mesh.vertexCount || !renderer || !renderer.sharedMaterial || !renderer.sharedMaterial.name.StartsWith("env_v2_"))
                        throw new InvalidDataException("Unreadable/empty/untextured environment mesh: " + id);
                    if (mesh.subMeshCount != 1 || mesh.normals.Length != mesh.vertexCount || mesh.uv.Length != mesh.vertexCount)
                        throw new InvalidDataException("Invalid batching channels: " + id);
                    ValidateFaceWinding(mesh, cubeSign);
                    if (!renderer.sharedMaterial.mainTexture || !renderer.sharedMaterial.GetTexture("_BumpMap"))
                        throw new InvalidDataException("Missing environment material maps: " + id);
                    triangles += mesh.triangles.Length / 3;
                    if (first) { bounds = mesh.bounds; first = false; } else bounds.Encapsulate(mesh.bounds);
                }
                if (triangles != data.triangles || (bounds.size - V(data.dimensions_unity, 0)).sqrMagnitude > .0001f || Mathf.Abs(bounds.min.y) > .002f)
                    throw new InvalidDataException("Environment envelope/ground pivot/triangle mismatch: " + id);
                Debug.Log("ENVIRONMENT V2 PASS: " + id + "; " + triangles + " triangles; " + filters.Length + " material groups; preserved ColliderSize " + entry.ColliderSize);
            }
        }
    }
}
