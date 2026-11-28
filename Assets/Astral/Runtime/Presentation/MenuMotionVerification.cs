#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.IO;
using System.Linq;
using Astral.MenuKit;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Astral
{
    // Separate opt-in review so the existing networking/menu regression can be
    // run unchanged. Only the integration owner launches the shared Unity build.
    sealed class MenuMotionVerification : MonoBehaviour
    {
        string output;
        AstralMenu menu;
        bool originalReduced;
        float originalScale;
        GameObject probe;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Initialize()
        {
            var args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, "-astral-menu-motion-review");
            if (index < 0 || index + 1 >= args.Length || FindFirstObjectByType<MenuMotionVerification>()) return;
            if (args.Contains("-astral-menu-review"))
            { Debug.LogError("Run menu-motion and menu-network reviews in separate player launches."); return; }
            new GameObject("Menu motion review").AddComponent<MenuMotionVerification>().output = args[index + 1];
        }

        IEnumerator Start()
        {
            Directory.CreateDirectory(output);
            File.WriteAllText(Path.Combine(output, "motion-verification.txt"), "");
            while (!UnityEngine.Rendering.SplashScreen.isFinished) yield return null;
            yield return new WaitForSecondsRealtime(1);
            menu = AstralSession.Instance.GetComponent<AstralMenu>();
            originalReduced = AstralSession.Instance.ReducedEffects; originalScale = Time.timeScale;
            Check(menu && menu.IsOpen && !AstralSession.Instance.Connected, "Review starts at a disconnected main menu");
            try
            {
                AstralSession.Instance.SetReducedEffects(false);
                yield return VerifyInterruption();
                foreach (var size in new[] { new Vector2Int(1280, 720), new Vector2Int(1440, 900), new Vector2Int(1920, 1080), new Vector2Int(2560, 1080) })
                {
                    Screen.SetResolution(size.x, size.y, FullScreenMode.Windowed);
                    yield return new WaitForSecondsRealtime(.5f);
                    menu.Show("Main"); yield return new WaitForSecondsRealtime(.3f);
                    Click("Settings");
                    Check(Active<Button>("Apply").IsInteractable(), "Settings input is available in its opening event: " + size);
                    var applyPosition = Active<Button>("Apply").transform.position;
                    yield return Capture("Settings-" + size.x + "-early");
                    yield return new WaitForSecondsRealtime(.08f);
                    yield return Capture("Settings-" + size.x + "-middle");
                    yield return new WaitForSecondsRealtime(.2f);
                    Check(Active<Button>("Apply").transform.position == applyPosition, "Opening never moves control hit regions: " + size);
                    CheckBounds(); yield return Capture("Settings-" + size.x + "-settled");
                }

                var shell = Active<Transform>("MainPanel");
                var tab = Active<Button>("Tab-Audio");
                for (int i = 0; i < 20; i++) Click(i % 2 == 0 ? "Tab-Audio" : "Tab-Controls");
                Check(Active<Transform>("MainPanel") == shell && Active<Button>("Tab-Audio") == tab, "Rapid category switching retains the same shell and tabs");
                Check(menu.GetComponentsInChildren<Transform>().Count(t => t.name.StartsWith("Category-")) == 1, "Only the latest category remains active");
                Check(EventSystem.current.currentSelectedGameObject == Active<Button>("Tab-Controls").gameObject, "Focus follows the latest category without waiting");
                Click("Cancel"); Click("Quit");
                Check(EventSystem.current.currentSelectedGameObject == Active<Button>("Stay").gameObject && !Active<Button>("Start").IsInteractable(), "Confirmation immediately holds safe focus and blocks the lower page");
                yield return Capture("Dialog-early");
                menu.Escape(); Click("Quit"); menu.Escape(); Click("Quit");
                Check(menu.GetComponentsInChildren<Button>().Count(b => b.name == "Confirm") == 1, "Repeated confirmations keep exactly one active accept action");
                menu.Escape();
                Check(!Active<Button>("Confirm") && Active<Button>("Start").IsInteractable(), "Modal close immediately removes its action and restores the page");
                Check(EventSystem.current.currentSelectedGameObject == Active<Button>("Quit").gameObject, "Modal close restores its invoking control");

                menu.Show("Pause"); Click("Continue");
                Check(!menu.IsOpen && !Active<Button>("Continue").IsInteractable(), "Closing immediately releases logical menu ownership and disables actions");
                menu.Escape();
                Check(menu.IsOpen && menu.Page == "Pause" && Active<Button>("Continue").IsInteractable(), "Escape reopens before the closing fade finishes");
                yield return new WaitForSecondsRealtime(.3f);
                Check(menu.IsOpen, "An obsolete closing callback cannot hide the reopened menu");
                Click("Continue"); yield return new WaitForSecondsRealtime(.2f); menu.Escape();
                Check(menu.GetComponentsInChildren<Button>().Count(b => b.name == "Continue") == 1 && Active<Button>("Continue").IsInteractable(), "Reopening a fully hidden canvas leaves one usable set of controls");
                Click("Leave"); menu.Escape(); Click("Continue");
                yield return new WaitForSecondsRealtime(.2f); menu.Escape();
                Check(!menu.GetComponentsInChildren<Transform>().Any(t => t.name == "Confirmation" || t.name == "Modal dimmer"), "Hiding with a modal exit in flight never revives retired modal layers");
                menu.Show("Main");
                var portrait = Active<RawImage>("Hero portrait");
                Check(!portrait.enabled || portrait.texture != null, "A newly opened main menu never draws an unbound portrait texture");
                var replacedPages = new Transform[20];
                var stage = Active<Transform>("Safe menu area");
                for (int i = 0; i < replacedPages.Length; i++)
                {
                    // Keep actual page identities. The main menu also has a
                    // button named Settings, so a descendant-name count would
                    // mistake that live control for an abandoned page.
                    var control = Active<Button>(menu.Page == "Main" ? "Start" : "Apply");
                    replacedPages[i] = control.GetComponentInParent<MenuKitTransition>().transform;
                    menu.Show(i % 2 == 0 ? "Settings" : "Main");
                }
                Check(menu.GetComponentsInChildren<Button>().Count(b => b.name == "Start") == 1, "Rapid page replacement leaves one usable main menu");
                yield return new WaitForSecondsRealtime(.3f);
                int pageRoots = stage.Cast<Transform>().Count(t => t.name == "Main" || t.name == "Settings");
                var remaining = replacedPages.Where(p => p).Select(p => p.name).ToArray();
                Check(remaining.Length == 0 && pageRoots == 1, "Retired pages are destroyed after the bounded exit (remaining: " + remaining.Length + "; stage roots: " + pageRoots + "; names: " + string.Join(", ", remaining) + ")");

                AstralSession.Instance.SetReducedEffects(true);
                Click("Settings");
                var body = Active<Transform>("Settings").GetComponentsInChildren<Image>().First(i => i.name == "Body").rectTransform;
                var position = body.anchoredPosition;
                yield return Capture("Reduced-early");
                yield return new WaitForSecondsRealtime(.1f);
                Check(body.anchoredPosition == position, "Reduced-effects entrance contains no spatial travel");
                Check(Active<Transform>("Settings").GetComponent<CanvasGroup>().alpha == 1, "Reduced-effects fade settles within 80 ms plus a frame");
                yield return Capture("Reduced-settled");
                menu.Escape();
                File.AppendAllText(Path.Combine(output, "motion-verification.txt"), "COMPLETE\n");
            }
            finally
            {
                if (probe) Destroy(probe);
                Time.timeScale = originalScale;
                AstralSession.Instance.SetReducedEffects(originalReduced);
            }
        }

        IEnumerator VerifyInterruption()
        {
            probe = new GameObject("Transition probe", typeof(RectTransform), typeof(CanvasGroup));
            var motion = probe.AddComponent<MenuKitTransition>();
            var layer = new GameObject("Painted probe", typeof(RectTransform)).GetComponent<RectTransform>();
            layer.SetParent(probe.transform, false); layer.anchoredPosition = new Vector2(27, 42);
            motion.Configure(() => AstralSession.Instance.ReducedEffects, layer);
            bool obsolete = false, latest = false;
            motion.FadeTo(0, .12f, Vector2.left * 12, () => obsolete = true);
            yield return new WaitForSecondsRealtime(.03f);
            float alpha = motion.Group.alpha;
            motion.FadeTo(1, .12f, Vector2.zero, () => latest = true);
            Check(motion.Group.alpha == alpha, "Retarget preserves current opacity");
            Time.timeScale = 0;
            yield return new WaitForSecondsRealtime(.2f);
            Check(!obsolete && latest && motion.Group.alpha == 1 && layer.anchoredPosition == new Vector2(27, 42), "Only the latest callback fires; animation finishes while game time is stopped");
            Time.timeScale = originalScale;
            motion.Reveal(Vector2.left * 18, .22f);
            AstralSession.Instance.SetReducedEffects(true);
            yield return null;
            yield return new WaitForSecondsRealtime(.1f);
            Check(!motion.IsRunning && layer.anchoredPosition == new Vector2(27, 42), "Enabling reduced effects mid-transition removes travel and settles");
            motion.FadeTo(0, .12f, Vector2.zero, () => obsolete = true);
            probe.SetActive(false); probe.SetActive(true);
            yield return new WaitForSecondsRealtime(.15f);
            Check(!obsolete && motion.Group.alpha == 1, "Disable and re-enable discard completion and restore the default visible state");
            AstralSession.Instance.SetReducedEffects(false);
            Destroy(probe); probe = null;
        }

        T Active<T>(string name) where T : Component => menu.GetComponentsInChildren<T>().FirstOrDefault(c => c.name == name);
        void Click(string name)
        {
            var button = Active<Button>(name);
            Check(button && button.IsInteractable(), "Action available: " + name);
            EventSystem.current.SetSelectedGameObject(button.gameObject); button.onClick.Invoke();
        }
        void Check(bool ok, string message)
        {
            File.AppendAllText(Path.Combine(output, "motion-verification.txt"), (ok ? "PASS " : "FAIL ") + message + "\n");
            if (!ok) throw new InvalidOperationException(message);
        }
        void CheckBounds()
        {
            var corners = new Vector3[4]; Canvas.ForceUpdateCanvases();
            foreach (var control in menu.GetComponentsInChildren<Selectable>().Where(s => s.IsInteractable()))
            {
                control.GetComponent<RectTransform>().GetWorldCorners(corners);
                Check(corners.All(p => p.x >= -1 && p.y >= -1 && p.x <= Screen.width + 1 && p.y <= Screen.height + 1), "Control fits viewport: " + control.name);
            }
        }
        IEnumerator Capture(string name)
        {
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(output, name + ".png"));
            yield return null;
        }
    }
}
#endif
