using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Astral.Editor
{
    public static partial class PrototypeSetup
    {
        const string CrescentMeshes = "Assets/Astral/Art/Weapons/Gravihammer/CrescentMeshes.asset";
        const string CrescentPrefab = "Assets/Astral/Prefabs/GravihammerCrescent.prefab";

        [MenuItem("Astral/Art/Bake gravihammer crescent")]
        public static void BakeConceptAxe()
        {
            var hammer = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Astral/Prefabs/Gravihammer.prefab");
            BuildCrescentModel(hammer);
        }

        static GameObject BuildCrescentModel(GameObject hammer)
        {
            var axe = Object.Instantiate(hammer);
            try
            {
                axe.name = "GravihammerCrescent";
                var body = axe.transform.Find("Body");
                var stone = body.Find("10 - fractured stellar basalt");
                var basalt = stone.GetComponent<Renderer>().sharedMaterial;
                var bronze = body.Find("02 - polished bronze edge").GetComponent<Renderer>().sharedMaterial;
                Object.DestroyImmediate(stone.gameObject);
                Object.DestroyImmediate(body.Find("09 - recesses and fracture beds").gameObject);

                // The bronze yoke, retainers, shaft and both grips are shared with tier I.
                var inlay = body.Find("06 - amber gravitational seams").GetComponent<MeshFilter>();
                inlay.sharedMesh = StoreCrescentMesh(PommelInlay(inlay.sharedMesh));
                var center = axe.transform.Find("Core_Origin").localPosition;
                foreach (int side in new[] { -1, 1 })
                {
                    var mesh = StoreCrescentMesh(CrescentBlade(side));
                    var blade = new GameObject(mesh.name) { layer = body.gameObject.layer };
                    blade.transform.SetParent(body, false);
                    blade.transform.localPosition = center;
                    blade.AddComponent<MeshFilter>().sharedMesh = mesh;
                    blade.AddComponent<MeshRenderer>().sharedMaterials = new[] { basalt, bronze };
                }
                var saved = PrefabUtility.SaveAsPrefabAsset(axe, CrescentPrefab);
                AssetDatabase.SaveAssets();
                return saved;
            }
            finally { Object.DestroyImmediate(axe); }
        }

        static Mesh StoreCrescentMesh(Mesh source)
        {
            if (!File.Exists(CrescentMeshes)) { AssetDatabase.CreateAsset(source, CrescentMeshes); return source; }
            var existing = AssetDatabase.LoadAllAssetsAtPath(CrescentMeshes).OfType<Mesh>().FirstOrDefault(m => m.name == source.name);
            if (!existing) { AssetDatabase.AddObjectToAsset(source, CrescentMeshes); return source; }
            EditorUtility.CopySerialized(source, existing);
            EditorUtility.SetDirty(existing);
            Object.DestroyImmediate(source);
            return existing;
        }

        static Mesh PommelInlay(Mesh source)
        {
            // The Blender export batches the striker cracks and pommel equator by material.
            var points = source.vertices;
            var normals = source.normals;
            int[] triangles = source.triangles;
            var vertices = new List<Vector3>();
            var shading = new List<Vector3>();
            var indices = new List<int>();
            var remap = new Dictionary<int, int>();
            for (int i = 0; i < triangles.Length; i += 3)
            {
                if (points[triangles[i]].y > 1.5f || points[triangles[i+1]].y > 1.5f || points[triangles[i+2]].y > 1.5f) continue;
                for (int j = i; j < i+3; j++)
                {
                    int old = triangles[j];
                    if (!remap.TryGetValue(old, out int index))
                    {
                        index = vertices.Count;
                        remap.Add(old, index);
                        vertices.Add(points[old]);
                        shading.Add(normals[old]);
                    }
                    indices.Add(index);
                }
            }
            // Unity names the main mesh after its asset file when importing it.
            var mesh = new Mesh { name = Path.GetFileNameWithoutExtension(CrescentMeshes) };
            mesh.SetVertices(vertices); mesh.SetNormals(shading); mesh.SetTriangles(indices, 0);
            return mesh;
        }

        static Mesh CrescentBlade(int side)
        {
            // The sector of greatest reach is the center of the cutting edge, in the existing strike plane.
            (float rise, float root, float edge, float ridge)[] sections = {
                (0,      .44f, HammerLightMotion.AxeEdgeOffset, .235f),
                (.18f,   .46f, 2.115f, .225f),
                (.30f,   .53f, 2.087f, .220f),
                (.34f,   .82f, 2.076f, .204f),
                (.42f,  1.02f, 2.052f, .192f),
                (.57f,  1.20f, 1.996f, .168f),
                (.77f,  1.32f, 1.890f, .143f),
                (.96f,  1.36f, 1.735f, .114f),
                (1.12f, 1.34f, 1.550f, .073f),
                (1.255f,1.30f, 1.314f, .011f)
            };
            float[] widths = {0, .43f, .79f, 1};
            float[] depths = {.50f, 1, .63f, .035f};
            int middle = sections.Length-1, last = middle*2;
            Vector3 Point(int row, int strip, int face)
            {
                var s = sections[Math.Abs(row-middle)];
                return new Vector3(side*Mathf.Lerp(s.root, s.edge, widths[strip]), Math.Sign(row-middle)*s.rise, face*depths[strip]*s.ridge);
            }
            var vertices = new List<Vector3>();
            var faces = new[] { new List<int>(), new List<int>() };
            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outside, int material)
            {
                int i = vertices.Count;
                if (Vector3.Dot(Vector3.Cross(b-a, c-a), outside) < 0) (b,d) = (d,b);
                vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
                faces[material].AddRange(new[] { i, i+1, i+2, i, i+2, i+3 });
            }
            for (int row = 0; row < last; row++)
            {
                for (int strip = 0; strip < 3; strip++)
                for (int face = -1; face <= 1; face += 2)
                    Quad(Point(row,strip,face),Point(row+1,strip,face),Point(row+1,strip+1,face),Point(row,strip+1,face),
                         Vector3.forward*face, strip==2 ? 1 : 0);
                for (int strip = 0; strip <= 3; strip += 3)
                    Quad(Point(row,strip,-1),Point(row,strip,1),Point(row+1,strip,1),Point(row+1,strip,-1),
                         Vector3.right*(strip==0 ? -side : side), strip==0 ? 0 : 1);
            }
            foreach (int row in new[] {0,last})
            for (int strip = 0; strip < 3; strip++)
                Quad(Point(row,strip,1),Point(row,strip,-1),Point(row,strip+1,-1),Point(row,strip+1,1),
                     row==0 ? Vector3.down : Vector3.up, strip==2 ? 1 : 0);
            var mesh = new Mesh { name = side<0 ? "Left crescent blade" : "Right crescent blade" };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0,vertices.Select(p=>new Vector2(p.x*side,p.y)).ToList());
            mesh.subMeshCount=2;
            mesh.SetTriangles(faces[0],0); mesh.SetTriangles(faces[1],1);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            return mesh;
        }
    }
}
