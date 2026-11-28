using System;
using UnityEditor;
using UnityEditor.Build.Reporting;

namespace Astral.Editor
{
    // Use Play in two isolated graphical editors, passing the host/client arguments
    // from Run-InventoryPolishReview. Build produces its standalone development player.
    public static class InventoryTransferPlaytest
    {
        public static void Play()
        {
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene(PrototypeSetup.ScenePath);
            var view=EditorWindow.GetWindow(typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView"));
            view.position=new UnityEngine.Rect(50,50,1440,930);
            view.Show();
            EditorApplication.EnterPlaymode();
        }
        public static void Build()
        {
            var build=BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes=new[]{PrototypeSetup.ScenePath},
                locationPathName="Builds/InventoryTransfer/Astral.exe",
                target=BuildTarget.StandaloneWindows64,options=BuildOptions.Development
            });
            if(build.summary.result!=BuildResult.Succeeded) throw new Exception(build.summary.result.ToString());
        }
    }
}
