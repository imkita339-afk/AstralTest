using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using UnityEditor;
using UnityEngine;

namespace Astral.Editor
{
    // Only the integrator invokes this, after all three owners have frozen their packages.
    public static class VisualReworkBuild
    {
        const string Readiness="Docs/Reports/2026-11-24/VisualReworkChecks/readiness.json";
        const string Target="Builds/VisualRework-2026-11-24/Astral.exe";
        [Serializable] sealed class Input { public string file,sha256,snapshot; public bool beforeImportOnly; }
        [Serializable] sealed class Ready { public bool ready; public Input[] reports,inputs; }
        [Serializable] sealed class Manifest
        {
            public string status="Reworked and ready for review; artistic approval remains with the user";
            public string builtUtc,unity,executable,executableSha256,runtimeSha256,shapesSha256,readinessSha256;
            public int cemeteryModelVersion,environmentFamilies;
            public Input[] reviewedReports;
        }
        static string Hash(string path)
        {
            using(var sha=SHA256.Create()) using(var stream=File.OpenRead(path))
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","").ToLowerInvariant();
        }
        static Ready CheckReady(bool afterImport=false)
        {
            if(!File.Exists(Readiness)) throw new InvalidDataException("Three new visual reports have not been frozen by the integrator.");
            var ready=JsonUtility.FromJson<Ready>(File.ReadAllText(Readiness));
            var expected=new[]{"enemies-rework.md","props-rework.md","vfx-rework.md"};
            if(ready==null || !ready.ready || ready.reports==null || ready.reports.Length!=3 ||
                expected.Any(name=>ready.reports.Count(r=>Path.GetFileName(r.file)==name)!=1))
                throw new InvalidDataException("Visual readiness must contain exactly the three reviewed owner reports.");
            foreach(var report in ready.reports)
                if(string.IsNullOrEmpty(report.snapshot) || !File.Exists(report.snapshot) || Hash(report.snapshot)!=report.sha256)
                    throw new InvalidDataException("Missing frozen snapshot of the reviewed owner report: "+report.file);
            if(ready.inputs==null || ready.inputs.Length<20) throw new InvalidDataException("Missing real package/code input manifest.");
            foreach(var input in ready.inputs)
                if((!afterImport || !input.beforeImportOnly) && (!File.Exists(input.file) || Hash(input.file)!=input.sha256))
                    throw new InvalidDataException("A frozen game input changed: "+input.file);
            return ready;
        }
        static void CheckFaceOrientation(GameObject prefab,string id)
        {
            int faces=0;float least=1;
            foreach(var filter in prefab.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh=filter.sharedMesh;var vertices=mesh.vertices;var normals=mesh.normals;var triangles=mesh.triangles;
                if(normals.Length!=vertices.Length) throw new InvalidDataException("Missing imported normals: "+id);
                for(int i=0;i<triangles.Length;i+=3)
                {
                    int a=triangles[i],b=triangles[i+1],c=triangles[i+2];
                    Vector3 cross=Vector3.Cross(vertices[b]-vertices[a],vertices[c]-vertices[a]);
                    if(cross.sqrMagnitude<1e-20f) continue;
                    Vector3 normal=normals[a]+normals[b]+normals[c];float signed=Vector3.Dot(cross,normal);
                    // Vector3.normalized deliberately returns zero for valid tiny face vectors.
                    // Compare the raw sign, then divide by actual lengths only for the diagnostic cosine.
                    if(!float.IsFinite(signed) || signed<=0) throw new InvalidDataException("Imported face opposes its outward normal: "+id+" / "+mesh.name+" / triangle "+i/3+" / "+signed);
                    float agreement=signed/(Mathf.Sqrt(cross.sqrMagnitude)*Mathf.Sqrt(normal.sqrMagnitude));
                    least=Mathf.Min(least,agreement);faces++;
                }
            }
            if(faces==0) throw new InvalidDataException("No imported mesh faces: "+id);
            Debug.Log("IMPORTED ORIENTATION PASS: "+id+" / "+faces+" faces / minimum cross.normal agreement "+least);
        }
        public static void Build()
        {
            // Unity has already performed its initial native refresh before executeMethod.
            // The launcher hashes native YAML before startup; here source/code hashes stay strict.
            var ready=CheckReady(true);
            var args=Environment.GetCommandLineArgs();int option=Array.IndexOf(args,"-astralBuildPath");
            if(option<0 || option+1>=args.Length || !string.Equals(Path.GetFullPath(args[option+1]),Path.GetFullPath(Target),StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("This build method targets only the new VisualRework folder.");
            PrototypeSetup.Setup();
            CemeteryEnemyArtImporter.ImportAll();CemeteryEnemyArtImporter.Validate();
            EnvironmentPropsV2Importer.BindVisuals();EnvironmentPropsV2Importer.Validate();
            // The independent control is Unity's actual primitive, not an exporter-specific signed-volume assumption.
            var cube=GameObject.CreatePrimitive(PrimitiveType.Cube);
            try { CheckFaceOrientation(cube,"Unity builtin Cube convention"); } finally { UnityEngine.Object.DestroyImmediate(cube); }
            foreach(string id in new[]{"flying-star","energy-cube","star-slime"}) CheckFaceOrientation(Resources.Load<GameObject>("CemeteryEnemies/"+id),id);
            var environment=AssetDatabase.LoadAssetAtPath<EnvironmentLibrary>("Assets/Astral/Content/Environment.asset");
            foreach(string id in EnvironmentPropsV2Importer.FamilyIds) CheckFaceOrientation(environment.Find(id).Model,id);
            AssetDatabase.SaveAssets();AssetDatabase.Refresh();
            var catalog=AssetDatabase.LoadAssetAtPath<GameCatalog>(PrototypeSetup.CatalogPath);
            if(!catalog || catalog.BaseHealth!=60 || catalog.BaseFlow!=20 || catalog.FlowRegen!=3)
                throw new InvalidDataException("Visual integration changed starting resource data.");
            foreach(string shader in new[]{"PlanetSurfaceVfx","PlanetVfxV2/FacetedMatter","PlanetVfxV2/FacetedMatterDepth","PlanetVfxV2/FlowMatter","PlanetVfxV2/ImpactMatter"})
                if(!Resources.Load<Shader>(shader)) throw new InvalidDataException("Missing visual shader: "+shader);
            if(!Resources.Load<TextAsset>("PlanetVfxV2/Shapes")) throw new InvalidDataException("Missing authored VFX shapes.");
            PrototypeSetup.BuildWindows();
            CheckReady(true);
            var manifest=new Manifest {
                builtUtc=DateTime.UtcNow.ToString("O"),unity=Application.unityVersion,executable=Target,
                executableSha256=Hash(Target),runtimeSha256=Hash("Builds/VisualRework-2026-11-24/Astral_Data/Managed/Astral.Runtime.dll"),
                shapesSha256=Hash("Assets/Astral/Resources/PlanetVfxV2/Shapes.json"),
                readinessSha256=Hash(Readiness),
                cemeteryModelVersion=CemeteryEnemyArtImporter.ModelVersion,environmentFamilies=EnvironmentPropsV2Importer.FamilyIds.Length,
                reviewedReports=ready.reports
            };
            File.WriteAllText("Builds/VisualRework-2026-11-24/VisualRework-manifest.json",JsonUtility.ToJson(manifest,true));
            Debug.Log("VISUAL REWORK: imported/validated v2 models, 13 prop families, VFX resources; new Windows player built. Actual GPU/gameplay review is still required.");
        }
    }
}
