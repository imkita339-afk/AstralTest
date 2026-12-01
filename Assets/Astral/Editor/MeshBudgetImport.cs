using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Astral.Editor
{
    // FBX side: reduce and add LODs during import, so the asset in the Library is already light.
    sealed class MeshBudgetImport : AssetPostprocessor
    {
        public override uint GetVersion() => 5;
        public override int GetPostprocessOrder() => 60;

        void OnPreprocessModel()
        {
            if(MeshBudget.RuleFor(assetPath)==null) return;
            var importer=(ModelImporter)assetImporter;
            // LODs are generated in OnPostprocessModel, after the budget pass.
            importer.generateMeshLods=false;
            // The budget pass rewrites the imported mesh, which Unity only allows on readable meshes.
            // After reduction the CPU copy is small.
            importer.isReadable=true;
        }

        void OnPostprocessModel(GameObject root)
        {
            if(MeshBudget.RuleFor(assetPath) is not { } rule) return;
            var meshes=root.GetComponentsInChildren<MeshFilter>(true).Select(f=>f.sharedMesh)
                .Concat(root.GetComponentsInChildren<SkinnedMeshRenderer>(true).Select(s=>s.sharedMesh))
                .Where(m=>m).Distinct().ToList();
            foreach(var line in MeshBudget.Process(meshes,rule)) Debug.Log("MeshBudget: "+assetPath+" | "+line);
        }
    }
}
