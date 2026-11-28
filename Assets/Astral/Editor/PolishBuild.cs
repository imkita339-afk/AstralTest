using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Astral.Editor
{
    // Explicit integrator entry point. Owner reports may gain documentation after this
    // snapshot; game source/resources must remain frozen throughout native import/build.
    public static class PolishBuild
    {
        const string Target="Builds/Polish-2026-11-26/Astral.exe";
        [Serializable] sealed class Input { public string file,sha256,snapshot;public bool beforeImportOnly; }
        [Serializable] sealed class Ready { public bool ready;public string revision;public Input[] reports,inputs; }
        [Serializable] sealed class Manifest
        {
            public string status="Integrated development build; actual player review is recorded separately; user artistic approval pending";
            public string builtUtc,unity,colorSpace,executable,executableSha256,runtimeSha256,coreSha256,readinessSha256;
            public Input[] reviewedReports,importedInputs;
        }
        static string Hash(string path)
        {
            using(var sha=SHA256.Create()) using(var stream=File.OpenRead(path))
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","").ToLowerInvariant();
        }
        static string Argument(string key)
        {
            var args=Environment.GetCommandLineArgs();int index=Array.IndexOf(args,key);
            if(index<0 || index+1>=args.Length) throw new InvalidDataException("Missing build argument: "+key);
            return args[index+1];
        }
        static Ready CheckReady(string path)
        {
            var ready=JsonUtility.FromJson<Ready>(File.ReadAllText(path));
            var owners=new[]{"planets","enemies","world","interface","inventory"};
            if(ready==null || !ready.ready || ready.reports==null || ready.reports.Length!=owners.Length ||
               owners.Any(owner=>ready.reports.Count(r=>Path.GetFileName(r.file)==owner+".md")!=1))
                throw new InvalidDataException("All five polish owner packages must be reviewed and frozen before import.");
            foreach(var report in ready.reports)
                if(string.IsNullOrEmpty(report.snapshot) || !File.Exists(report.snapshot) || Hash(report.snapshot)!=report.sha256)
                    throw new InvalidDataException("Missing frozen READY report: "+report.file);
            if(ready.inputs==null || ready.inputs.Length<20) throw new InvalidDataException("Missing real game input fingerprints.");
            foreach(var input in ready.inputs)
                if(!input.beforeImportOnly && (!File.Exists(input.file) || Hash(input.file)!=input.sha256))
                    throw new InvalidDataException("Frozen game source/resource changed: "+input.file);
            return ready;
        }
        public static void Build()
        {
            if(!string.Equals(Path.GetFullPath(Argument("-astralBuildPath")),Path.GetFullPath(Target),StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("PolishBuild only writes the new Polish-2026-11-26 target.");
            string readiness=Argument("-astralPolishReadiness");var ready=CheckReady(readiness);
            PrototypeSetup.Setup();
            CemeteryEnemyArtImporter.ImportAll();CemeteryEnemyArtImporter.Validate();
            CemeteryEnemyPolishImporter.ImportAll();CemeteryEnemyPolishImporter.Validate();
            // Legacy binding precedes the explicit polish override. A second Setup after
            // these owner installers is deliberately avoided; build the same scene directly.
            EnvironmentPropsV2Importer.BindVisuals();EnvironmentPropsV2Importer.Validate();
            WorldPolishAssets.Install();WorldPolishVerification.ValidateAssets();
            AssetDatabase.SaveAssets();AssetDatabase.Refresh();
            var catalog=AssetDatabase.LoadAssetAtPath<GameCatalog>(PrototypeSetup.CatalogPath);
            if(!catalog || catalog.BaseHealth!=60 || catalog.BaseFlow!=20 || catalog.FlowRegen!=3 ||
               !catalog.Gravihammer || !catalog.Gravihammer.Model || !catalog.Gravihammer.AxeModel)
                throw new InvalidDataException("Starting resources or original hammer/derived axe binding changed.");
            CheckReady(readiness);
            var result=BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes=new[]{PrototypeSetup.ScenePath},locationPathName=Target,
                target=BuildTarget.StandaloneWindows64,options=BuildOptions.Development
            });
            if(result.summary.result!=BuildResult.Succeeded) throw new InvalidDataException("Polish build failed: "+result.summary.result);
            CheckReady(readiness);
            var manifest=new Manifest {
                builtUtc=DateTime.UtcNow.ToString("O"),unity=Application.unityVersion,colorSpace=PlayerSettings.colorSpace.ToString(),executable=Target,
                executableSha256=Hash(Target),runtimeSha256=Hash("Builds/Polish-2026-11-26/Astral_Data/Managed/Astral.Runtime.dll"),
                coreSha256=Hash("Builds/Polish-2026-11-26/Astral_Data/Managed/Astral.Core.dll"),readinessSha256=Hash(readiness),
                reviewedReports=ready.reports,
                importedInputs=ready.inputs.Select(input=>new Input{file=input.file,sha256=Hash(input.file),beforeImportOnly=input.beforeImportOnly}).ToArray()
            };
            File.WriteAllText("Builds/Polish-2026-11-26/Polish-manifest.json",JsonUtility.ToJson(manifest,true));
            Debug.Log("POLISH BUILD: five reviewed owner packages imported, persisted, validated and built. Actual GPU/gameplay/network and visual review remain required.");
        }
    }
}
