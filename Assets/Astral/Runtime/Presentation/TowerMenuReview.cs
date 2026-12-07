#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Astral
{
    // Standalone rendering check. Super-size capture renders a 4K frame even on a 1080p monitor.
    internal sealed class TowerMenuReview : MonoBehaviour
    {
        string output;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Initialize()
        {
            var args = Environment.GetCommandLineArgs();
            int at = Array.IndexOf(args, "-astral-title-review");
            if (at < 0 || at + 1 >= args.Length || FindFirstObjectByType<TowerMenuReview>()) return;
            var review = new GameObject("Title rendering review").AddComponent<TowerMenuReview>();
            review.output = args[at + 1];
        }

        IEnumerator Start()
        {
            Directory.CreateDirectory(output);
            float deadline = Time.realtimeSinceStartup + 45;
            while (!UnityEngine.Rendering.SplashScreen.isFinished || !FindFirstObjectByType<TowerMenuPainting>())
            {
                if (Time.realtimeSinceStartup > deadline) { Debug.LogError("Tower menu did not initialize."); Application.Quit(1); yield break; }
                yield return null;
            }
            var menu = FindFirstObjectByType<AstralMenu>();
            if (!menu || menu.Page != "Main" || !menu.IsOpen) { Application.Quit(1); yield break; }
            // Recreate the swap chain even when a hidden automation starts at Full HD.
            Screen.SetResolution(1598,898,FullScreenMode.Windowed);
            yield return new WaitForSecondsRealtime(.4f);
            Screen.SetResolution(1920,1080,FullScreenMode.Windowed);
            yield return new WaitForSecondsRealtime(1.0f);
            yield return new WaitForEndOfFrame();
            SaveFrame("FullHD",1);
            yield return new WaitForSecondsRealtime(.8f);
            yield return new WaitForEndOfFrame();
            SaveFrame("FullHD-motion",1);
            yield return new WaitForEndOfFrame();
            SaveFrame("4K",2);
            var settings = menu.GetComponentsInChildren<Button>().Single(b => b.name == "Settings");
            settings.onClick.Invoke();
            yield return new WaitForSecondsRealtime(.35f);
            if (menu.Page != "Settings") { Application.Quit(2); yield break; }
            menu.Escape();
            yield return new WaitForSecondsRealtime(.35f);
            if (menu.Page != "Main" || !menu.GetComponentsInChildren<Button>().Any(b => b.name == "Start" && b.IsInteractable()))
            { Application.Quit(3); yield break; }
            File.WriteAllText(Path.Combine(output,"result.txt"), "Main / Settings / Main passed. Screen: " + Screen.width + "x" + Screen.height);
            Application.Quit(0);
        }

        void SaveFrame(string label, int scale)
        {
            var image = ScreenCapture.CaptureScreenshotAsTexture(scale);
            File.WriteAllBytes(Path.Combine(output,label + ".png"), image.EncodeToPNG());
            Destroy(image);
        }
    }
}
#endif
