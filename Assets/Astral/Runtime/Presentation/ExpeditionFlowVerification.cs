#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.IO;
using System.Linq;
using Astral.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Astral
{
    // Run two players with -astral-flow-review <shared folder> and -astral-flow-peer on the second.
    // The files only coordinate assertions. Floor transitions use the ordinary networking path.
    sealed class ExpeditionFlowVerification : MonoBehaviour
    {
        string folder, role;
        bool peer, solo;
        AstralMenu menu;
        string Result(string name) => Path.Combine(folder, name);

        // The other player polls for the file and reads it immediately. Expose only closed files.
        void PublishReady(string name, string value)
        {
            string path = Result(name), pending = path + ".tmp";
            File.WriteAllText(pending, value);
            if (File.Exists(path)) File.Replace(pending, path, null);
            else File.Move(pending, path);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-astral-flow-review");
            if (i < 0 || i + 1 >= args.Length || FindFirstObjectByType<ExpeditionFlowVerification>()) return;
            var review = new GameObject("Expedition flow verification").AddComponent<ExpeditionFlowVerification>();
            DontDestroyOnLoad(review.gameObject);
            review.folder = args[i + 1];
            review.peer = args.Contains("-astral-flow-peer");
            review.solo = args.Contains("-astral-flow-solo");
            review.role = review.peer ? "peer" : review.solo ? "solo" : "host";
        }

        void Check(bool ok, string description)
        {
            File.AppendAllText(Result(role + ".log"), (ok ? "PASS " : "FAIL ") + description + "\n");
            if (!ok) { Application.Quit(1); throw new Exception(description); }
        }

        IEnumerator Until(Func<bool> done, string description)
        {
            float stop = Time.realtimeSinceStartup + 75;
            while (!done()) { if (Time.realtimeSinceStartup > stop) Check(false, description); yield return null; }
        }

        Button Choice(string name) => menu.GetComponentsInChildren<Button>().Single(b => b.name == name);
        void Click(string name)
        {
            var button = Choice(name);
            button.Select();
            button.onClick.Invoke();
        }

        IEnumerator Start()
        {
            Directory.CreateDirectory(folder);
            yield return Until(() => UnityEngine.Rendering.SplashScreen.isFinished && AstralSession.Instance && AstralSession.Instance.GetComponent<AstralMenu>(), "title created");
            int width = Screen.width, height = Screen.height;
            Screen.SetResolution(width - 2, height - 2, FullScreenMode.Windowed);
            yield return new WaitForSecondsRealtime(.4f);
            Screen.SetResolution(width, height, FullScreenMode.Windowed);
            yield return new WaitForSecondsRealtime(.6f);
            var session = AstralSession.Instance;
            bool checkingDiscord = Environment.GetCommandLineArgs().Contains("-astralDiscordPipe");
            if (checkingDiscord) session.GetComponent<AstralDiscordPresence>().SetSharing(true);
            int attempts = session.Attempts;
            menu = session.GetComponent<AstralMenu>();
            Check(menu.Page == "Main" && !SectorWorld.Instance.EffectsRoot, "title appears without constructing a floor");
            Check(EventSystem.current.currentSelectedGameObject == Choice("Start").gameObject, "default keyboard focus");
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            if (Environment.GetCommandLineArgs().Contains("-astral-check-desktop-ipc"))
            {
                // Open and close the actual desktop endpoint without publishing a test activity.
                using (var desktop = new Lachee.IO.NamedPipeClientStream(".", "discord-ipc-0"))
                {
                    try { desktop.Connect(); }
                    catch (Exception error) { Check(false, "desktop Discord IPC: " + error.Message); }
                    Check(desktop.IsConnected, "real Discord desktop IPC reachable");
                }
            }
#endif
            ScreenCapture.CaptureScreenshot(Result(role + "-title.png"));
            yield return new WaitForSecondsRealtime(.4f);
            Click("Settings"); yield return null; menu.Escape(); yield return null;
            Check(menu.Page == "Main" && EventSystem.current.currentSelectedGameObject == Choice("Settings").gameObject, "settings returns to the title selection");
            session.RequestedSeed = 71334;
            session.ForcedBiome = 1;
            session.Port = solo ? (ushort)7883 : (ushort)7863;
            if (solo) Click("StartEndless");
            else
            {
                Click("Coop");
                if (peer)
                {
                    yield return Until(() => File.Exists(Result("host-ready")), "host ready for late join");
                    menu.GetComponentsInChildren<InputField>().Single().text = File.ReadAllText(Result("host-ready"));
                    Click("Join");
                }
                else Click("HostEndless");
            }
            PlayerPrefs.SetInt("Astral.Attempts", attempts);
            for (int floor = 1; floor <= 3; floor++)
            {
                yield return Until(() => menu.TravelVisible && RunDirector.Instance.Floor.Value.GlobalFloor == floor, "enter floor " + floor);
                var world = SectorWorld.Instance;
                bool captured = false;
                int updates = 0;
                float last = -1, stop = Time.realtimeSinceStartup + 70;
                while (menu.TravelVisible || RunDirector.WaitingForFloor)
                {
                    if (Time.realtimeSinceStartup > stop) Check(false, "load timed out " + floor);
                    if (world.IsBuilding && world.BuildProgress != last)
                    {
                        if (world.BuildProgress < last) Check(false, "progress went backwards at floor " + floor);
                        last = world.BuildProgress; updates++;
                    }
                    if (!captured && menu.TravelCovered && world.BuildProgress > .15f && world.BuildProgress < 1)
                    {
                        Check(AstralHUD.CapturesInput, "loading screen holds input");
                        menu.Escape();
                        ScreenCapture.CaptureScreenshot(Result(role + "-floor-" + floor + ".png"));
                        captured = true;
                    }
                    yield return null;
                }
                yield return null;
                Check(captured && updates > 2, "visible progress across multiple rendered frames");
                var run = RunDirector.Instance;
                Check(world.ReadyRevision == run.Floor.Value.Revision && !menu.IsOpen, "ready floor dismisses the curtain");
                if (floor == 1) AstralPlayer.Local.ChooseStartingWeapon(WeaponForm.Sword);
                yield return Until(() => !AstralHUD.CapturesInput, "gameplay input after choosing a weapon");
                Check(world.RoomAt(AstralPlayer.Local.transform.position, 1) == 0, "owner arrives at the entrance");
                if (!solo)
                {
                    if (!peer && floor == 1) PublishReady("host-ready", "127.0.0.1:" + session.Port);
                    PublishReady(role + "-ready-" + floor, run.Seed.Value.ToString());
                    yield return Until(() => File.Exists(Result((peer ? "host" : "peer") + "-ready-" + floor)), "other peer ready");
                    Check(File.ReadAllText(Result((peer ? "host" : "peer") + "-ready-" + floor)) == run.Seed.Value.ToString(), "same floor on both peers");
                }
                if (floor < 3 && !peer)
                {
                    yield return Until(() => run.Phase.Value == RunPhase.Sanctuary, "arrival completed");
                    // This fixture skips the encounter and its mandatory weapon rewards.
                    foreach (var member in RunDirector.Players) member.Evolution.Value = 3;
                    run.ClearedRooms.Value |= 1 << world.Layout.End;
                    AstralPlayer.Local.TeleportOwnerClientRpc(world.PortalPosition);
                    Check(run.NextSector(AstralPlayer.Local) && !run.NextSector(AstralPlayer.Local), "exit advances once");
                }
            }
            if (solo)
            {
                menu.Escape();
                Check(AstralSession.SimulationPaused, "solo pause after travel");
                yield return new WaitForSecondsRealtime(5.5f);
                if (checkingDiscord)
                {
                    Click("Settings"); yield return null;
                    Click("Tab-Game"); yield return null;
                    var sharing = menu.GetComponentsInChildren<Toggle>().Single(t => t.name == "Toggle-3");
                    Check(sharing.interactable, "configured Discord control is available");
                    bool hadSettings = PlayerPrefs.HasKey("Astral.MenuSettings");
                    string previous = PlayerPrefs.GetString("Astral.MenuSettings");
                    try { sharing.isOn = false; Click("Apply"); }
                    finally
                    {
                        if (hadSettings) PlayerPrefs.SetString("Astral.MenuSettings", previous);
                        else PlayerPrefs.DeleteKey("Astral.MenuSettings");
                        PlayerPrefs.Save();
                    }
                    Check(menu.Page == "Pause", "Discord privacy change applies in the game menu");
                    yield return new WaitForSecondsRealtime(2.5f);
                }
                menu.Escape();
            }
            if (!peer && !solo) yield return Until(() => File.Exists(Result("peer-left")), "peer departure");
            session.Leave();
            yield return Until(() => AstralSession.Instance && AstralSession.Instance != session && AstralSession.Instance.GetComponent<AstralMenu>(), "return to title");
            menu = AstralSession.Instance.GetComponent<AstralMenu>();
            Check(menu.Page == "Main" && !menu.TravelVisible && !AstralSession.Instance.Connected, "clean return to title");
            if (peer) File.WriteAllText(Result("peer-left"), "ok");
            File.WriteAllText(Result(role + "-done"), "ok");
            Application.Quit(0);
        }
    }
}
#endif
