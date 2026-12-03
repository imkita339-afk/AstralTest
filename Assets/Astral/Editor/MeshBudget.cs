using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Unity.Collections;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Astral.Editor
{
    // Triangle budgets for creature and weapon models, plus generated Mesh LODs.
    //
    // The source models came out of generators far denser than the game needs (up to 55k triangles
    // for a single mob, shown by the dozen). For every model under a rule:
    //  1. Unity's Mesh LOD generator (meshoptimizer) builds a simplification chain of the mesh;
    //  2. if the full mesh is over budget, the first chain level that fits becomes the new base mesh,
    //     and vertices no longer referenced are dropped (GPU skinning cost is per vertex);
    //  3. a fresh Mesh LOD chain is generated for the reduced mesh, so it keeps thinning with distance
    //     (selected at runtime through QualitySettings.meshLodThreshold, see PerformanceDirector).
    // FBX models go through the import postprocessor; meshes baked into .asset files are processed by
    // Apply(), which runs before every Windows build and is idempotent.
    public static class MeshBudget
    {
        const string Root="Assets/Astral/";

        // Budget: triangles allowed for the whole model (one FBX or one .asset file). PerMesh: the budget
        // applies to each mesh separately (sheets of interchangeable weapons, only one shown at a time).
        public readonly struct Rule
        {
            public readonly string Path;public readonly int Budget;public readonly bool PerMesh;
            public Rule(string path,int budget,bool perMesh=false) { Path=path;Budget=budget;PerMesh=perMesh; }
        }

        const int LodsOnly=int.MaxValue;

        public static readonly Rule[] Rules=
        {
            // Creatures
            new(Root+"Resources/DrillWorm/",26000),
            new(Root+"Resources/MyceliumWyrm/",26000),
            new(Root+"Resources/InfectedBeetle/",26000),
            new(Root+"Resources/MushroomEye/",14000),
            new(Root+"Resources/CoilRobot/",14000),
            // Hard bevelled plates: simplification flattens the bevels and streaks the shading even at half
            // detail, so the cube keeps its full base mesh and only gets distance LODs.
            new(Root+"Art/Enemies/Cemetery/v2/energy-cube",LodsOnly),
            new(Root+"Art/Enemies/Cemetery/energy-cube",LodsOnly),
            new(Root+"Art/Enemies/Cemetery/v2/flying-star",12000),
            new(Root+"Art/Enemies/Cemetery/v2/star-slime",7000), // comes in swarms
            new(Root+"Art/Enemies/Cemetery/",9000),              // v1 fallbacks
            new(Root+"Resources/CemeteryPolish/",9000),
            // Weapons
            new(Root+"Resources/Firearms/",10000,true),
            new(Root+"Resources/Bows/",10000,true),
            new(Root+"Art/Weapons/Imprint/",7000,true),
            new(Root+"Art/Weapons/OneHanded/",6000,true),
            new(Root+"Art/Weapons/GravihammerProgression/",9000),
            new(Root+"Art/Weapons/Gravihammer/",18000),
        };

        // Meshes smaller than this are left whole: simplifying them saves nothing and breaks silhouettes.
        const int MinTriangles=600;
        // A chain level is accepted as the new base when it is within this factor of the target.
        const float Slack=1.12f;

        public static Rule? RuleFor(string path)
        {
            // The most specific (longest) matching prefix wins.
            Rule? best=null;
            foreach(var rule in Rules)
                if(path.StartsWith(rule.Path,StringComparison.OrdinalIgnoreCase) && (best==null || rule.Path.Length>best.Value.Path.Length))
                    best=rule;
            return best;
        }

        // ---------------------------------------------------------------- core

        public static int Triangles(Mesh mesh)
        {
            long count=0;
            for(int s=0;s<mesh.subMeshCount;s++) if(mesh.GetTopology(s)==MeshTopology.Triangles) count+=mesh.GetIndexCount(s)/3;
            return (int)count;
        }

        // Processes a set of meshes that make up one model. Returns a line per mesh for the log.
        public static List<string> Process(IList<Mesh> meshes,Rule rule)
        {
            var log=new List<string>();
            var usable=meshes.Where(m => m && m.vertexCount>0 && Enumerable.Range(0,m.subMeshCount).All(s=>m.GetTopology(s)==MeshTopology.Triangles)).ToList();
            long total=usable.Sum(m=>(long)Triangles(m));
            float ratio=rule.PerMesh || total<=rule.Budget ? 1 : rule.Budget/(float)total;
            foreach(var mesh in usable)
            {
                int before=Triangles(mesh),verticesBefore=mesh.vertexCount;
                int target=rule.PerMesh ? rule.Budget : Mathf.Max(MinTriangles,Mathf.RoundToInt(before*ratio));
                bool reduced=before>MinTriangles && before>target*Slack && Reduce(mesh,target);
                if(mesh.lodCount<=1 || reduced) MeshLodUtility.GenerateMeshLods(mesh,-1);
                log.Add($"{mesh.name}: {before}->{Triangles(mesh)} tris, {verticesBefore}->{mesh.vertexCount} verts, {mesh.lodCount} LODs");
            }
            return log;
        }

        // Replaces the mesh with the first level of its simplification chain that fits the target.
        static bool Reduce(Mesh mesh,int target)
        {
            if(mesh.blendShapeCount>0) { Debug.LogWarning("MeshBudget: "+mesh.name+" has blend shapes; left at full detail."); return false; }
            // The chain is generated on the mesh itself (an instantiated copy of a non-readable import has no
            // CPU data); its vertices and base indices stay untouched until Rebuild replaces them.
            MeshLodUtility.GenerateMeshLods(mesh,-1);
            int level=-1;
            int[][] indices=null;
            for(int l=1;l<mesh.lodCount;l++)
            {
                var candidate=new int[mesh.subMeshCount][];
                long tris=0;
                for(int s=0;s<mesh.subMeshCount;s++) { candidate[s]=mesh.GetIndices(s,l,true);tris+=candidate[s].Length/3; }
                if(tris<MinTriangles/2) break;
                level=l;indices=candidate;
                if(tris<=target*Slack) break;
            }
            if(level<1) return false;
            var probe=new List<Vector3>();mesh.GetVertices(probe);
            if(probe.Count!=mesh.vertexCount) { Debug.LogWarning("MeshBudget: "+mesh.name+" has no CPU vertex data; left at full detail.");return false; }
            Rebuild(mesh,indices);
            return true;
        }

        // Rewrites the mesh with the given (absolute) index lists, keeping only referenced vertices and
        // every vertex channel: positions, normals, tangents, colors, all UV sets and skin weights.
        static void Rebuild(Mesh mesh,int[][] submeshIndices)
        {
            int n=mesh.vertexCount;
            var remap=new int[n];Array.Fill(remap,-1);
            var keep=new List<int>(n/2);
            foreach(var list in submeshIndices)
                foreach(int v in list)
                    if(remap[v]<0) { remap[v]=keep.Count;keep.Add(v); }

            List<T> Pick<T>(List<T> source) => source.Count==n ? keep.Select(i=>source[i]).ToList() : null;
            var positions=new List<Vector3>();mesh.GetVertices(positions);
            var normals=new List<Vector3>();mesh.GetNormals(normals);
            var tangents=new List<Vector4>();mesh.GetTangents(tangents);
            var colors=new List<Color32>();mesh.GetColors(colors);
            var uvs=new List<Vector4>[8];var uvDims=new int[8];
            for(int c=0;c<8;c++)
            {
                var attribute=(VertexAttribute)((int)VertexAttribute.TexCoord0+c);
                if(!mesh.HasVertexAttribute(attribute)) continue;
                uvDims[c]=mesh.GetVertexAttributeDimension(attribute);
                uvs[c]=new List<Vector4>();mesh.GetUVs(c,uvs[c]);
            }
            var bindposes=mesh.bindposes;
            byte[] bonesPerVertex=null;BoneWeight1[] weights=null;
            if(mesh.HasVertexAttribute(VertexAttribute.BlendWeight) || mesh.HasVertexAttribute(VertexAttribute.BlendIndices))
            {
                var perVertex=mesh.GetBonesPerVertex();var all=mesh.GetAllBoneWeights();
                var offsets=new int[n];
                for(int v=0,o=0;v<n;v++) { offsets[v]=o;o+=perVertex[v]; }
                bonesPerVertex=new byte[keep.Count];
                var picked=new List<BoneWeight1>(keep.Count*4);
                for(int k=0;k<keep.Count;k++)
                {
                    int v=keep[k];bonesPerVertex[k]=perVertex[v];
                    for(int b=0;b<perVertex[v];b++) picked.Add(all[offsets[v]+b]);
                }
                weights=picked.ToArray();
            }
            var bounds=mesh.bounds;
            var topology=Enumerable.Range(0,mesh.subMeshCount).Select(s=>mesh.GetTopology(s)).ToArray();

            string name=mesh.name;
            mesh.Clear();
            mesh.name=name;
            mesh.indexFormat=keep.Count>65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(Pick(positions));
            if(Pick(normals) is { } nl) mesh.SetNormals(nl);
            if(Pick(tangents) is { } tl) mesh.SetTangents(tl);
            if(Pick(colors) is { } cl) mesh.SetColors(cl);
            for(int c=0;c<8;c++)
            {
                if(uvs[c]==null || Pick(uvs[c]) is not { } ul) continue;
                switch(uvDims[c])
                {
                    case 2: mesh.SetUVs(c,ul.Select(u=>(Vector2)u).ToList());break;
                    case 3: mesh.SetUVs(c,ul.Select(u=>(Vector3)u).ToList());break;
                    default: mesh.SetUVs(c,ul);break;
                }
            }
            if(weights!=null)
            {
                using var perVertex=new NativeArray<byte>(bonesPerVertex,Allocator.Temp);
                using var all=new NativeArray<BoneWeight1>(weights,Allocator.Temp);
                mesh.SetBoneWeights(perVertex,all);
            }
            mesh.bindposes=bindposes;
            mesh.subMeshCount=submeshIndices.Length;
            for(int s=0;s<submeshIndices.Length;s++)
                mesh.SetIndices(submeshIndices[s].Select(i=>remap[i]).ToArray(),topology[s],s,false);
            mesh.bounds=bounds;
        }

        // ---------------------------------------------------------------- .asset meshes

        [MenuItem("Astral/Performance/Apply mesh budgets and LODs")]
        public static void Apply()
        {
            var report=new StringBuilder();
            foreach(var path in AssetDatabase.FindAssets("t:Mesh",new[]{"Assets/Astral"}).Select(AssetDatabase.GUIDToAssetPath).Distinct())
            {
                if(!path.EndsWith(".asset",StringComparison.OrdinalIgnoreCase) || path.Contains("/Archive/")) continue;
                if(RuleFor(path) is not { } rule) continue;
                var meshes=AssetDatabase.LoadAllAssetsAtPath(path).OfType<Mesh>().ToList();
                // Already processed: within budget and carrying LODs.
                if(meshes.All(m=>!m || m.lodCount>1 || Triangles(m)<MinTriangles) &&
                   (rule.PerMesh ? meshes.All(m=>!m || Triangles(m)<=rule.Budget*Slack) : meshes.Sum(m=>m ? Triangles(m) : 0)<=rule.Budget*Slack))
                    continue;
                foreach(var line in Process(meshes,rule)) report.AppendLine(path+" | "+line);
                foreach(var m in meshes) if(m) EditorUtility.SetDirty(m);
            }
            AssetDatabase.SaveAssets();
            Debug.Log(report.Length==0 ? "MeshBudget: all baked meshes already within budget." : "MeshBudget: processed\n"+report);
        }

        // ---------------------------------------------------------------- report

        [MenuItem("Astral/Performance/Mesh budget report")]
        public static void Report()
        {
            var rows=new List<(string path,string name,int tris,int verts,int lods)>();
            foreach(var guid in AssetDatabase.FindAssets("t:Mesh",new[]{"Assets/Astral"}))
            {
                var path=AssetDatabase.GUIDToAssetPath(guid);
                if(RuleFor(path)==null) continue;
                foreach(var mesh in AssetDatabase.LoadAllAssetsAtPath(path).OfType<Mesh>())
                    rows.Add((path,mesh.name,Triangles(mesh),mesh.vertexCount,mesh.lodCount));
            }
            var text=new StringBuilder("MESHBUDGET REPORT\n");
            foreach(var group in rows.Distinct().GroupBy(r=>r.path).OrderByDescending(g=>g.Sum(r=>r.tris)))
            {
                text.AppendLine($"{group.Sum(r=>r.tris),8} tris {group.Sum(r=>r.verts),8} verts  {group.Key}");
                foreach(var r in group.OrderByDescending(r=>r.tris).Take(6)) text.AppendLine($"         {r.tris,7} / {r.verts,7} v / LODs {r.lods}  {r.name}");
            }
            Debug.Log(text.ToString());
            var output=Environment.GetCommandLineArgs().SkipWhile(a=>a!="-astralReport").Skip(1).FirstOrDefault();
            if(!string.IsNullOrEmpty(output)) File.WriteAllText(output,text.ToString());
        }
    }
}
