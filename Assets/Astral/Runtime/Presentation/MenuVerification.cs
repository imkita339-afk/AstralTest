#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Astral
{
    // Opt-in test of actual menu bindings in the standalone game, with rendered screenshots.
    sealed class MenuVerification : MonoBehaviour
    {
        string output;
        int checks;
        AstralMenu menu;
        bool pauseOnly;
        string settingsBackup;
        float volumeBackup;
        int attemptsBackup;
        bool hadSettings;
        [Serializable] sealed class SavedAudio { public float volume; }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Initialize()
        {
            var args = Environment.GetCommandLineArgs(); int index = Array.IndexOf(args, "-astral-pause-review");
            bool pauseOnly = index >= 0;
            if (!pauseOnly) index = Array.IndexOf(args, "-astral-menu-review");
            if (index < 0 || index + 1 >= args.Length || FindFirstObjectByType<MenuVerification>()) return;
            var go = new GameObject("Menu integration review"); DontDestroyOnLoad(go);
            var review = go.AddComponent<MenuVerification>();
            review.output = args[index + 1]; review.pauseOnly = pauseOnly;
        }
        IEnumerator Start()
        {
            Directory.CreateDirectory(output); File.WriteAllText(Path.Combine(output, "verification.txt"), "");
            hadSettings = PlayerPrefs.HasKey("Astral.MenuSettings"); settingsBackup = PlayerPrefs.GetString("Astral.MenuSettings");
            volumeBackup = AudioListener.volume; attemptsBackup = AstralSession.Instance.Attempts;
            while (!UnityEngine.Rendering.SplashScreen.isFinished) yield return null;
            yield return new WaitForSecondsRealtime(1);
            if (pauseOnly)
            {
                yield return VerifySimulationPause();
                Finish();
                yield break;
            }
            // Present a real desktop frame before captures when Windows launched the
            // automated review hidden; the initial DX12 backbuffer can still be black.
            Screen.SetResolution(1438,898,FullScreenMode.Windowed);yield return new WaitForSecondsRealtime(.4f);
            Screen.SetResolution(1440,900,FullScreenMode.Windowed);yield return new WaitForSecondsRealtime(.4f);
            menu = AstralSession.Instance.GetComponent<AstralMenu>();
            Check(menu && menu.enabled && menu.IsOpen && menu.Page == "Main", "Artwork menu opens on game startup");
            Check(AstralHUD.CapturesInput && Cursor.visible, "Main menu releases pointer and captures combat input");
            yield return VerifyNebulaMotion();
            foreach (var size in new[] { new Vector2Int(1280, 720), new Vector2Int(1440, 900), new Vector2Int(1920, 1080), new Vector2Int(2560, 1080) })
            {
                Screen.SetResolution(size.x, size.y, FullScreenMode.Windowed); yield return new WaitForSecondsRealtime(.6f);
                CheckBounds(); yield return Capture("Main-" + size.x + "x" + size.y);
            }
            Screen.SetResolution(1440, 900, FullScreenMode.Windowed); yield return new WaitForSecondsRealtime(.6f);
            Click("Settings"); yield return null;
            foreach (string cat in new[] { "Display", "Audio", "Controls", "Game", "Accessibility" })
            {
                Click("Tab-" + cat); yield return null; CheckBounds(); yield return Capture("Settings-" + cat);
                Check(EventSystem.current.currentSelectedGameObject.name == "Tab-" + cat, "Category focus matches active page: " + cat);
            }
            Click("Tab-Audio"); yield return null;
            var slider = Active<Slider>("Slider-0"); slider.value = .34f;
            Click("Cancel"); yield return null;
            Check(Mathf.Abs(AudioListener.volume - volumeBackup) < .001f, "Cancel discards draft volume");
            Click("Settings"); yield return null; Click("Tab-Audio"); yield return null;
            Active<Slider>("Slider-0").value = .34f; Click("Apply"); yield return null;
            var persistedAudio=JsonUtility.FromJson<SavedAudio>(PlayerPrefs.GetString("Astral.MenuSettings","{}"));
            Check(Mathf.Abs(AudioListener.volume - .34f) < .001f && Mathf.Abs(persistedAudio.volume-.34f)<.001f, "Apply changes real audio and persists settings");
            Click("Settings"); yield return null; Click("Tab-Display"); yield return null;
            int oldWidth = Screen.width, oldHeight = Screen.height;
            var resolution = Active<Dropdown>("Option-0");
            resolution.value = resolution.value == 0 ? resolution.options.Count - 1 : 0;
            Click("Apply"); yield return new WaitForSecondsRealtime(.7f);
            Check(Active<Button>("Stay") && EventSystem.current.currentSelectedGameObject == Active<Button>("Stay").gameObject, "Display confirmation focuses safe cancel");
            yield return Capture("Display-confirmation");
            // Let the real deadline revert the actual display mode.
            yield return new WaitForSecondsRealtime(15.5f);
            Check(Screen.width == oldWidth && Screen.height == oldHeight && !Active<Button>("Confirm"), "Display mode automatically rolls back after timeout");
            menu.Escape(); yield return null;
            Check(menu.Page == "Main", "Escape closes settings only");
            Click("Coop"); yield return null;
            Active<InputField>("JoinAddress").text = "invalid:0"; Click("Join"); yield return null;
            Check(!AstralSession.Instance.Connected && Active<InputField>("JoinAddress").text == "invalid:0", "Invalid endpoint stays editable without starting network");
            yield return Capture("Coop-invalid-address");
            menu.Escape(); yield return null;
            Check(menu.Page == "Main", "Escape returns from co-op");
            Click("Quit"); yield return null; menu.Escape(); yield return null;
            Check(menu.IsOpen && menu.Page == "Main" && !Active<Button>("Confirm"), "Escape cancels quit confirmation");
            Click("Coop"); yield return null;
            Active<InputField>("JoinAddress").text = "127.0.0.1:7989"; Click("Join"); yield return new WaitForSecondsRealtime(.5f);
            Check(menu.Page == "Connecting" && Active<Button>("Cancel"), "Client attempt displays waiting state and cancel");
            yield return Capture("Connecting");
            Click("Cancel"); yield return new WaitForSecondsRealtime(3);
            menu = AstralSession.Instance.GetComponent<AstralMenu>();
            Check(menu && menu.Page == "Main" && !AstralSession.Instance.Connected, "Cancel shuts down pending client and returns to menu");
            AstralSession.Instance.Port = 7831;
            Click("Coop"); Click("Host"); float deadline = Time.realtimeSinceStartup + 30;
            while (!AstralPlayer.Local || RunDirector.WaitingForFloor || menu.TravelVisible) { if (Time.realtimeSinceStartup > deadline) { Check(false, "Host startup timed out"); yield break; } yield return null; }
            AstralPlayer.Local.ChooseStartingWeapon(Astral.Core.WeaponForm.Sword);
            yield return null;
            Check(!menu.IsOpen && !AstralHUD.CapturesInput, "Successful host enters gameplay and releases combat input");
            var hiddenFlow=menu.GetComponentsInChildren<Image>(true).First(i=>i.name=="Rim").material;
            float hiddenClock=hiddenFlow.GetFloat("_Clock");yield return new WaitForSecondsRealtime(.25f);
            Check(hiddenFlow.GetFloat("_Clock")==hiddenClock,"Hidden menu stops updating decorative flow");
            menu.Escape(); yield return null;
            Check(menu.IsOpen && menu.Page == "Pause" && AstralHUD.CapturesInput && Time.timeScale == 1, "Esc opens artwork pause menu without stopping network time");
            yield return Capture("Pause-1440x900");
            Click("Settings"); yield return null;
            Click("Tab-Controls"); yield return null;
            var inversion = Active<Toggle>("Toggle-1"); bool originalInversion = inversion.isOn; inversion.isOn = !originalInversion;
            Click("Cancel"); yield return null;
            Check((PlayerPrefs.GetInt("Astral.InvertMouse", 0) != 0) == originalInversion, "Cancel leaves camera control settings unchanged");
            Click("Coop"); yield return null;
            Check(Active<Text>("Party").text == "Экспедиция 1 / 4", "Party list uses actual connected players");
            var ep = Active<Text>("Endpoint");
            if (ep)
            {
                Click("CopyAddress");
                Check(GUIUtility.systemCopyBuffer == ep.text && ep.text.EndsWith(":" + AstralSession.Instance.Port) && !ep.text.StartsWith("127."), "Copy uses real non-loopback adapter and actual host port");
            }
            yield return Capture("Coop-host");
            menu.Escape(); yield return null; Click("Leave"); yield return null;
            yield return Capture("Leave-confirmation");
            Check(Active<Text>("Message").text.Contains("хозяин"), "Host exit explains disconnecting the other players");
            menu.Escape(); yield return null; Click("Continue"); yield return null;
            Check(!menu.IsOpen && !AstralHUD.CapturesInput, "Continue restores gameplay input");
            menu.Escape(); yield return null; Click("Leave"); yield return null; Click("Confirm");
            deadline = Time.realtimeSinceStartup + 20;
            while (menu && AstralSession.Instance.Connected) { if (Time.realtimeSinceStartup > deadline) { Check(false, "Leave timeout"); yield break; } yield return null; }
            yield return new WaitForSecondsRealtime(3);
            menu = AstralSession.Instance.GetComponent<AstralMenu>();
            Check(menu && menu.IsOpen && menu.Page == "Main" && !AstralSession.Instance.Connected, "Confirmed leave reloads clean main menu");
            yield return Capture("Returned-to-menu");
            Finish();
        }
        void Finish()
        {
            if (hadSettings) PlayerPrefs.SetString("Astral.MenuSettings", settingsBackup); else PlayerPrefs.DeleteKey("Astral.MenuSettings");
            PlayerPrefs.SetInt("Astral.Attempts", attemptsBackup); PlayerPrefs.Save(); AudioListener.volume = volumeBackup;
            File.AppendAllText(Path.Combine(output, "verification.txt"), "PASS: " + checks + " checks\n");
            Application.Quit();
        }

        IEnumerator VerifySimulationPause()
        {
            var session = AstralSession.Instance;
            menu = session.GetComponent<AstralMenu>();
            var hud = session.GetComponent<AstralHUD>();
            session.RequestedSeed = 71334;
            session.ForcedBiome = 0;
            Click("Start");
            yield return WaitFor(() => AstralPlayer.Local && !menu.IsOpen && RunDirector.Instance.Phase.Value == RunPhase.Sanctuary, "Solo startup");
            var player = AstralPlayer.Local;
            player.ChooseStartingWeapon(Astral.Core.WeaponForm.Sword);
            yield return WaitFor(() => !menu.TravelVisible && !AstralHUD.CapturesInput, "Solo gameplay after choosing a weapon");
            var world = SectorWorld.Instance;
            int room = Enumerable.Range(0, world.Layout.Rooms.Count).First(i => world.Layout.Rooms[i].Kind == Core.RoomKind.Combat);
            player.TeleportOwnerClientRpc(world.FindOpenPoint(room, world.Position(room), .6f) + Vector3.up * .15f);
            AstralEnemy enemy = null;
            yield return WaitFor(() => enemy = FindObjectsByType<AstralEnemy>(FindObjectsSortMode.None)
                .FirstOrDefault(e => e.IsSpawned && e.Attack.Value.Phase == EnemyAttackPhase.Windup), "Enemy starts a real combat windup");

            var body = new GameObject("Pause physics probe").AddComponent<Rigidbody>();
            body.position = Vector3.up * 100;
            player.Flow.Value = 0;
            hud.HandleEscape();
            Check(menu.IsOpen && menu.Page == "Pause" && AstralHUD.CapturesInput && Time.timeScale == 0, "Escape opens the pause menu and stops solo time");
            var attack = enemy.Attack.Value;
            var enemyPosition = enemy.transform.position;
            var bodyPosition = body.position;
            float flow = player.Flow.Value, health = player.Health.Value;
            double combatTime = player.CombatTime, gameTime = Time.timeAsDouble;

            Click("Settings"); yield return null;
            Check(menu.Page == "Settings" && Time.timeScale == 0, "Settings can be opened while the world is paused");
            hud.HandleEscape(); Click("Coop"); yield return null;
            Check(menu.Page == "Coop" && Time.timeScale == 0, "The co-op page preserves the solo pause");
            hud.HandleEscape(); Click("Leave"); hud.HandleEscape();
            Check(menu.Page == "Pause" && !Active<Button>("Confirm") && Time.timeScale == 0, "Escape dismisses the confirmation and keeps the pause");
            yield return new WaitForSecondsRealtime((float)Math.Max(.5, attack.At - combatTime + .25));
            Check(player.CombatTime == combatTime && Time.timeAsDouble == gameTime, "Combat and game clocks stay frozen past the attack deadline");
            Check(enemy && enemy.Attack.Value.Equals(attack) && enemy.transform.position == enemyPosition && player.Health.Value == health,
                "Enemy movement, attack and player health stay frozen");
            Check(body.position == bodyPosition && player.Flow.Value == flow, "Physics and resource regeneration stay frozen");

            Click("Continue");
            Check(!menu.IsOpen && !AstralHUD.CapturesInput && Time.timeScale == 1, "Continue immediately resumes gameplay");
            yield return WaitFor(() => enemy && !enemy.Attack.Value.Equals(attack) && body.position.y < bodyPosition.y && player.Flow.Value > flow,
                "Enemy attack, physics and resource regeneration resume");
            Destroy(body.gameObject);

            hud.HandleEscape(); hud.HandleEscape();
            Check(!menu.IsOpen && Time.timeScale == 1, "Escape also resumes solo gameplay");
            hud.HandleEscape(); Click("Leave"); Click("Confirm");
            yield return WaitFor(() => AstralSession.Instance && AstralSession.Instance != session && !AstralSession.Instance.Connected, "Leaving a paused expedition reloads the main menu");
            session = AstralSession.Instance;
            menu = session.GetComponent<AstralMenu>();
            yield return WaitFor(() => menu && menu.IsOpen && menu.Page == "Main", "Main menu after solo leave");
            Check(Time.timeScale == 1, "Time scale is restored after leaving a paused expedition");

            Click("Coop"); Click("Host");
            yield return WaitFor(() => AstralPlayer.Local && !menu.IsOpen && !menu.TravelVisible && !RunDirector.WaitingForFloor, "Co-op host startup");
            AstralPlayer.Local.ChooseStartingWeapon(Astral.Core.WeaponForm.Sword);
            session.GetComponent<AstralHUD>().HandleEscape();
            combatTime = AstralPlayer.Local.CombatTime;
            yield return new WaitForSecondsRealtime(.25f);
            Check(menu.IsOpen && Time.timeScale == 1 && AstralPlayer.Local.CombatTime > combatTime, "Co-op host menu keeps the simulation running while waiting for peers");
        }
        IEnumerator WaitFor(Func<bool> ready, string message)
        {
            float deadline = Time.realtimeSinceStartup + 25;
            while (!ready() && Time.realtimeSinceStartup < deadline) yield return null;
            Check(ready(), message);
        }
        T Active<T>(string name) where T : Component => menu.GetComponentsInChildren<T>().FirstOrDefault(c => c.name == name && c.gameObject.activeInHierarchy);

        IEnumerator VerifyNebulaMotion()
        {
            bool originalReduced=AstralSession.Instance.ReducedEffects;
            Click("Coop");yield return new WaitForSecondsRealtime(.25f);
            AstralSession.Instance.SetReducedEffects(false);yield return null;
            var images=menu.GetComponentsInChildren<Image>();
            var rim=images.First(i=>i.name=="Rim"); var body=images.First(i=>i.name=="Body");
            Check(rim.material && rim.material.shader.name=="Astral/Menu Nebula Flow" && rim.material==body.material,"Body and rim share the live nebula shader");
            var controls=menu.GetComponentsInChildren<Selectable>().Select(s=>(s.GetComponent<RectTransform>(),s.transform.localToWorldMatrix)).ToArray();
            float clock=rim.material.GetFloat("_Clock");
            yield return new WaitForSecondsRealtime(.3f);
            if(!AstralSession.Instance.ReducedEffects) Check(rim.material.GetFloat("_Clock")>clock,"Visible menu advances its unscaled flow clock");
            foreach(var control in controls) Check(control.Item1.localToWorldMatrix==control.Item2,"Flow keeps control geometry stationary: "+control.Item1.name);
            yield return Capture("Flow-live-menu");

            // Render the exact panel layers in isolation: world animation and the hero
            // cannot accidentally satisfy these pixel comparisons.
            var studio=new GameObject("Nebula motion render review");
            var cameraObject=new GameObject("Review camera",typeof(Camera));cameraObject.transform.SetParent(studio.transform,false);
            var camera=cameraObject.GetComponent<Camera>();camera.enabled=false;camera.orthographic=true;camera.orthographicSize=450;
            camera.transform.position=new Vector3(0,0,-10);camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.clear;camera.cullingMask=1<<30;
            var canvasObject=new GameObject("Isolated canvas",typeof(RectTransform),typeof(Canvas));canvasObject.transform.SetParent(studio.transform,false);
            canvasObject.layer=30;
            var canvas=canvasObject.GetComponent<Canvas>();canvas.renderMode=RenderMode.WorldSpace;canvas.worldCamera=camera;
            canvasObject.GetComponent<RectTransform>().sizeDelta=new Vector2(1440,900);
            var art=Resources.Load<Astral.MenuKit.MenuKitAssets>("UI/MenuKit");
            var panel=Instantiate(art.MainPanel,canvas.transform,false);
            foreach(var t in panel.GetComponentsInChildren<Transform>()) t.gameObject.layer=30;
            var material=new Material(rim.material);var layers=panel.GetComponentsInChildren<Image>();
            foreach(var layer in layers) layer.material=material;
            var rt=new RenderTexture(960,600,24,RenderTextureFormat.ARGB32);rt.Create();camera.targetTexture=rt;camera.aspect=1.6f;
            var texture=new Texture2D(960,600,TextureFormat.RGBA32,false);var previous=RenderTexture.active;
            try
            {
                Color32[] Render(float time,float motion,string file)
                {
                    material.SetFloat("_Clock",time);material.SetFloat("_Motion",motion);Canvas.ForceUpdateCanvases();camera.Render();
                    RenderTexture.active=rt;texture.ReadPixels(new Rect(0,0,960,600),0,0);texture.Apply();
                    if(file!=null) File.WriteAllBytes(Path.Combine(output,file+".png"),texture.EncodeToPNG());
                    return texture.GetPixels32();
                }
                int Changed(Color32[] a,Color32[] b)
                {
                    int count=0;for(int i=0;i<a.Length;i++) if(Math.Abs(a[i].r-b[i].r)>3 || Math.Abs(a[i].g-b[i].g)>3 || Math.Abs(a[i].b-b[i].b)>3 || Math.Abs(a[i].a-b[i].a)>3) count++;
                    return count;
                }
                var a=Render(0,1,"Flow-isolated-0");
                Check(a.Any(p=>p.a>8 && p.r>5),"Isolated canvas renders actual panel pixels");
                var b=Render(6,1,"Flow-isolated-6");int changed=Changed(a,b);
                Check(changed>1500,"Painted gas visibly advects over time: "+changed+" changing pixels");
                a=Render(0,0,"Flow-reduced");b=Render(6,0,null);
                Check(Changed(a,b)==0,"Reduced effects produce a completely stationary panel");
                foreach(var layer in layers) layer.material=null;
                b=Render(6,0,"Flow-original");
                Check(Changed(a,b)<100,"Stopped shader preserves original artwork and palette");
                foreach(var layer in layers) layer.material=material;
                for(int i=0;i<48;i++) Render(i/6f,1,"Flow-frame-"+i.ToString("D3"));
            }
            finally
            {
                RenderTexture.active=previous;camera.targetTexture=null;rt.Release();Destroy(rt);Destroy(texture);Destroy(material);Destroy(studio);
            }
            bool reduced=AstralSession.Instance.ReducedEffects;AstralSession.Instance.SetReducedEffects(true);yield return null;
            Check(rim.material.GetFloat("_Motion")==0,"Live reduced-effects preference stops menu advection");
            AstralSession.Instance.SetReducedEffects(reduced);yield return null;
            menu.Escape();yield return null;
            Click("Settings");yield return null;
            var wideRim=menu.GetComponentsInChildren<Image>().First(i=>i.name=="Rim");
            clock=wideRim.material.GetFloat("_Clock");
            Check(clock>0,"Changing page preserves the existing flow phase");
            Click("Cancel");yield return null;
            AstralSession.Instance.SetReducedEffects(originalReduced);yield return null;
        }
        void Click(string name)
        {
            var button = Active<Button>(name); Check(button && button.IsInteractable(), "Action available: " + name);
            EventSystem.current.SetSelectedGameObject(button.gameObject); button.onClick.Invoke();
        }
        void Check(bool ok, string message)
        {
            File.AppendAllText(Path.Combine(output, "verification.txt"), (ok ? "PASS " : "FAIL ") + message + "\n");
            if (!ok) { Debug.LogError(message); Application.Quit(1); throw new InvalidOperationException(message); }
            checks++;
        }
        void CheckBounds()
        {
            Canvas.ForceUpdateCanvases(); var corners = new Vector3[4];
            foreach (var item in menu.GetComponentsInChildren<Selectable>().Where(s => s.IsInteractable() && s.gameObject.activeInHierarchy))
            {
                item.GetComponent<RectTransform>().GetWorldCorners(corners);
                Check(corners.All(p => p.x >= -1 && p.y >= -1 && p.x <= Screen.width + 1 && p.y <= Screen.height + 1), "Control fits viewport: " + item.name);
            }
        }
        IEnumerator Capture(string name)
        {
            yield return new WaitForEndOfFrame(); ScreenCapture.CaptureScreenshot(Path.Combine(output, name + ".png"));
            yield return new WaitForSecondsRealtime(.2f);
        }
    }
}
#endif
