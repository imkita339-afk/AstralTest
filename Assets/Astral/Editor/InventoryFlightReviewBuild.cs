using System;
using UnityEditor;
using UnityEditor.Build.Reporting;

namespace Astral.Editor
{
    public static class InventoryFlightReviewBuild
    {
        public static void Build()
        {
            var args=Environment.GetCommandLineArgs();
            int path=Array.IndexOf(args,"-astralBuildPath");
            var result=BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes=new[]{PrototypeSetup.ScenePath},locationPathName=path>=0 && path+1<args.Length ? args[path+1] : "Builds/InventoryFlight/Astral.exe",
                target=BuildTarget.StandaloneWindows64,options=BuildOptions.Development
            });
            if(result.summary.result!=BuildResult.Succeeded) throw new Exception(result.summary.result.ToString());
        }
    }
}
