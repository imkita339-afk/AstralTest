using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Astral.MenuKit;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Astral
{
    // A working menu built from the approved, separate PNG artwork. Gameplay HUD stays independent.
    public sealed partial class AstralMenu : MonoBehaviour
    {
        // The closing picture can finish after gameplay input has resumed.
        public bool IsOpen => canvas && menuOpen;
        public string Page { get; private set; } = "Main";
        MenuKitAssets art;
        Canvas canvas;
        MenuKitTransition canvasTransition, dimTransition;
        const float TitleMusicVolume = .55f;
        AudioSource titleMusic;
        bool menuOpen;
        GameObject retiringPage, retiringModal, retiringShade;
        RectTransform settingsPanel, settingsContent;
        readonly List<Button> categoryTabs = new List<Button>();
        static readonly string[] CategoryIds = { "Display", "Audio", "Controls", "Camera", "Game", "Accessibility" };
        static readonly string[] CategoryNames = { "Экран", "Звук", "Управление", "Камера", "Игра", "Доступность" };
        Material nebulaFlow;
        float nebulaClock;
        static readonly int ClockId = Shader.PropertyToID("_Clock"), MotionId = Shader.PropertyToID("_Motion");
        RectTransform stage, page, modal;
        GameObject modalShade;
        AstralHUD hud;
        Text status, party, endpoint, confirmCountdown, pauseNotice;
        InputField address;
        Button join;
        readonly List<Text> slots = new List<Text>();
        string category = "Display", previousPage = "Main";
        string returnFocus;
        GameObject dialogFocus;
        Action dialogAction;
        bool lastConnected, lastPlayer, displayPending;
        float confirmUntil;
        string notice;
        float noticeUntil;
        Settings applied, draft, beforeDisplay;
        readonly List<Vector2Int> resolutions = new List<Vector2Int>();
        static readonly Color Ink = new Color32(230, 245, 245, 255), Muted = new Color32(158, 194, 204, 255), Gold = new Color32(223, 197, 144, 255);
        AstralSession Session => AstralSession.Instance;

        [Serializable] sealed class Settings
        {
            public int width, height, mode, vsync = 1, fps = 120;
            public float volume = 1, sensitivity = 2.2f, shake = 1;
            public bool invert, reduced, enemyHealth = true, damageNumbers = true, hideDiscord;
            // Camera: rigid = nailed to the hero; otherwise the usual follow plus this much extra smoothing (0..1).
            public bool cameraRigid;
            public float cameraSmooth;
            public string seed = "";
            public Settings Copy() => (Settings)MemberwiseClone();
        }

        void Awake()
        {
            art = Resources.Load<MenuKitAssets>("UI/MenuKit");
            if (!art) { Debug.LogError("Menu artwork missing. Run Astral > UI > Connect menu artwork to game."); enabled = false; return; }
            var flowShader = Resources.Load<Shader>("MenuNebulaFlow");
            if (flowShader && flowShader.isSupported)
                nebulaFlow = new Material(flowShader) { name = "Living menu nebula", hideFlags = HideFlags.HideAndDontSave };
            hud = GetComponent<AstralHUD>();
            if (!EventSystem.current) new GameObject("Menu EventSystem", typeof(EventSystem), typeof(StandaloneInputModule)).transform.SetParent(transform, false);
            var root = new GameObject("Astral menus", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            root.transform.SetParent(transform, false); canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 100;
            canvasTransition = Transition(root.GetComponent<RectTransform>());
            var scaler = root.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1440, 900); scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            var dim = new GameObject("World dimmer", typeof(RectTransform), typeof(Image)); dim.transform.SetParent(root.transform, false);
            Stretch(dim.GetComponent<RectTransform>()); dim.GetComponent<Image>().sprite = art.Scrim; dim.GetComponent<Image>().raycastTarget = true;
            dimTransition = Transition(dim.GetComponent<RectTransform>());
            CreateTitleBackdrop(root.transform);
            stage = Rect(root.transform, "Safe menu area", 0, 0, 1440, 900);
            stage.anchorMin = stage.anchorMax = stage.pivot = new Vector2(.5f, .5f); stage.anchoredPosition = Vector2.zero;
            applied = new Settings { width = Screen.width, height = Screen.height, mode = (int)Screen.fullScreenMode, reduced = Session.ReducedEffects };
            try { var json = PlayerPrefs.GetString("Astral.MenuSettings", ""); if (json.Length > 0) JsonUtility.FromJsonOverwrite(json, applied); }
            catch (Exception e) { Debug.LogWarning("Menu settings reset: " + e.Message); }
            applied.width = Mathf.Max(960, applied.width); applied.height = Mathf.Max(540, applied.height);
            applied.mode = Mathf.Clamp(applied.mode, 0, 3); applied.volume = Mathf.Clamp01(applied.volume);
            applied.sensitivity = Mathf.Clamp(applied.sensitivity, .3f, 6); applied.shake = Mathf.Clamp01(applied.shake);
            ApplyNonDisplay(applied);
            CreateTitleMusic();
            if (PlayerPrefs.HasKey("Astral.MenuSettings") && !Environment.GetCommandLineArgs().Any(a => a == "-screen-width" || a == "-astral-menu-review"))
                Screen.SetResolution(applied.width, applied.height, (FullScreenMode)applied.mode);
            lastConnected = Session.Connected; lastPlayer = AstralPlayer.Local;
            Show(lastConnected ? "Pause" : "Main"); if (lastConnected && lastPlayer) HideMenu(true);
        }

        void Update()
        {
            if (!canvas || !Session) return;
            bool connected = Session.Connected, player = AstralPlayer.Local;
            UpdateTravel();
            if (TravelVisible) return;
            if (connected != lastConnected || player != lastPlayer)
            {
                lastConnected = connected; lastPlayer = player;
                if (connected && (player || TravelVisible)) HideMenu(true);
                else if (connected) Show("Connecting");
                else Show("Main");
            }
            if (IsOpen)
            {
                if (status) status.text = Time.unscaledTime < noticeUntil ? notice : Session.Status;
                if (pauseNotice) pauseNotice.text = PauseNotice();
                if (Page == "Coop") RefreshParty();
                if (displayPending)
                {
                    int seconds = Mathf.CeilToInt(confirmUntil - Time.unscaledTime);
                    if (confirmCountdown) confirmCountdown.text = "Экран вернётся к прежнему режиму через " + seconds + " с.";
                    if (seconds <= 0) CloseModal(false);
                }
                if (Input.GetKeyDown(KeyCode.Tab))
                    CycleFocus(Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift));
            }
        }

        void LateUpdate()
        {
            if (!Session) return;
            UpdateTitleMusic();
            bool reduced = Session.ReducedEffects;
            if (!reduced) nebulaClock += Time.unscaledDeltaTime;
            UpdateBackdropMotion(reduced);
            if (!IsOpen || !nebulaFlow) return;
            nebulaFlow.SetFloat(ClockId, nebulaClock);
            nebulaFlow.SetFloat(MotionId, reduced ? 0 : 1);
        }

        void CreateTitleMusic()
        {
            var clip = Resources.Load<AudioClip>("UI/TowerMenu/MainMenuTheme");
            if (!clip) return;
            // Keep the source outside the canvas so it can finish fading during travel.
            var music = new GameObject("Main menu music");
            music.transform.SetParent(transform, false);
            titleMusic = music.AddComponent<AudioSource>();
            titleMusic.clip = clip;
            titleMusic.playOnAwake = false;
            titleMusic.loop = true;
            titleMusic.spatialBlend = 0;
            titleMusic.volume = 0;
        }

        void UpdateTitleMusic()
        {
            if (!titleMusic || AudioListener.pause) return;
            bool onTitle = Page == "Main" || Page == "Coop" || (Page == "Settings" && previousPage == "Main");
            bool wanted = IsOpen && onTitle && !Session.Connected && !TravelVisible;
            if (wanted && !titleMusic.isPlaying) titleMusic.Play();
            float target = wanted ? TitleMusicVolume : 0;
            float duration = wanted ? .9f : .65f;
            // A long frame while the expedition starts should not skip the fade.
            float step = Mathf.Min(Time.unscaledDeltaTime, .1f);
            titleMusic.volume = Mathf.MoveTowards(titleMusic.volume, target, TitleMusicVolume * step / duration);
            if (!wanted && titleMusic.isPlaying && titleMusic.volume == 0) titleMusic.Stop();
        }

        void OnDisable()
        {
            if (hud) hud.SetPauseOpen(false);
            if (!titleMusic) return;
            titleMusic.Stop();
            titleMusic.volume = 0;
        }

        void OnDestroy()
        {
            if (nebulaFlow) Destroy(nebulaFlow);
            if (titleMusic) Destroy(titleMusic.gameObject);
            DisposeBackdrops();
        }

        public void Escape()
        {
            if (!enabled || TravelVisible) return;
            // A dropdown owns the first Escape, before any screen or confirmation.
            if (IsOpen && canvas.GetComponentsInChildren<Transform>().Any(t => t.name == "Dropdown List"))
            { foreach (var dropdown in canvas.GetComponentsInChildren<Dropdown>()) dropdown.Hide(); return; }
            if (modal) { CloseModal(false); return; }
            if (!IsOpen) { Show("Pause"); return; }
            if (Page == "Settings") { draft = null; Show(previousPage, returnFocus); }
            else if (Page == "Coop") Show(Session.Connected ? "Pause" : "Main", returnFocus);
            else if (Page == "Pause") Resume();
            else if (Page == "Connecting") Session.Leave();
        }

        public void Show(string name, string focus = null)
        {
            if (!canvas) return;
            if (modal) CloseModal(false);
            bool opening = !IsOpen;
            string oldPage = Page;
            if (EventSystem.current) EventSystem.current.SetSelectedGameObject(null);
            if (page) Retire(page, ref retiringPage, new Vector2(oldPage == "Settings" || oldPage == "Coop" ? 14 : -14, 0));
            settingsPanel = settingsContent = null; categoryTabs.Clear();
            status = party = endpoint = pauseNotice = null; address = null; join = null; slots.Clear();
            canvas.gameObject.SetActive(true); menuOpen = true; Page = name;
            titleBackdrop.gameObject.SetActive(!Session.Connected || name == "Connecting");
            titleBackdrop.color = name == "Main" ? Color.white : new Color(.53f,.52f,.61f);
            if (livingTitle) livingTitle.SetTint(titleBackdrop.color);
            if (name == "Pause") hud.SetPauseOpen(true);
            else if (name == "Main" || name == "Connecting") hud.SetPauseOpen(false);
            canvasTransition.Group.interactable = canvasTransition.Group.blocksRaycasts = true;
            canvasTransition.FadeTo(1, .16f, Vector2.zero);
            if (opening) dimTransition.Reveal(Vector2.zero, .22f, .55f);
            page = Rect(stage, name, 0, 0, 1440, 900);
            if (name == "Main") Main();
            else if (name == "Pause") Pause();
            else if (name == "Settings") SettingsPage();
            else if (name == "Coop") Coop();
            else Connecting();
            Transition(page, PaintedLayers(page)).Reveal(new Vector2(name == "Settings" || name == "Coop" ? 18 : -18, 0), .22f);
            Canvas.ForceUpdateCanvases();
            var first = page.GetComponentsInChildren<Selectable>().FirstOrDefault(s => s.IsInteractable());
            if (name == "Settings") first = page.GetComponentsInChildren<Selectable>().FirstOrDefault(s => s.name == "Tab-" + category) ?? first;
            // Old screens are recreated, so restore by stable control name.
            if (!string.IsNullOrEmpty(focus)) first = page.GetComponentsInChildren<Selectable>().FirstOrDefault(s => s.name == focus) ?? first;
            EventSystem.current.SetSelectedGameObject(first ? first.gameObject : null);
        }

        void Resume() => HideMenu(false);

        void HideMenu(bool immediate)
        {
            if (modal) CloseModal(false);
            menuOpen = false;
            // Release input and pointer ownership at the action, never at the end
            // of the fade. A rapid Escape retargets this very same CanvasGroup.
            canvasTransition.Group.interactable = canvasTransition.Group.blocksRaycasts = false;
            if (EventSystem.current) EventSystem.current.SetSelectedGameObject(null);
            if (page) foreach (var dropdown in page.GetComponentsInChildren<Dropdown>()) dropdown.Hide();
            hud.SetPauseOpen(false);
            if (immediate) { FinishHiding(); return; }
            canvasTransition.FadeTo(0, .12f, Vector2.zero, FinishHiding);
        }

        void FinishHiding()
        {
            // Child exits can finish on the same frame as the root fade. Purge
            // them before deactivation cancels their callbacks, so reopening
            // never revives an abandoned shell or dimmer at full opacity.
            ClearRetired(ref retiringPage); ClearRetired(ref retiringModal); ClearRetired(ref retiringShade);
            canvas.gameObject.SetActive(false);
        }

        static void ClearRetired(ref GameObject surface)
        {
            if (surface) { surface.SetActive(false); Destroy(surface); }
            surface = null;
        }
        void OpenSettings()
        {
            previousPage = Page; returnFocus = EventSystem.current.currentSelectedGameObject ? EventSystem.current.currentSelectedGameObject.name : null;
            // The OS/command line may resolve a requested display mode asynchronously.
            // Opening another category must not reapply a stale startup resolution.
            applied.width = Screen.width; applied.height = Screen.height; applied.mode = (int)Screen.fullScreenMode;
            draft = applied.Copy(); category = "Display"; Show("Settings");
        }
        void OpenCoop() { returnFocus = EventSystem.current.currentSelectedGameObject ? EventSystem.current.currentSelectedGameObject.name : null; Show("Coop"); }

        void Pause()
        {
            var p = Panel(art.EscPanel, page, "PausePanel", 34, 80);
            Label(p, "Title", "Меню", 70, 66, 420, 70, 46, true, TextAnchor.MiddleCenter);
            pauseNotice = Label(p, "NetworkNotice", PauseNotice(), 70, 145, 420, 48, 19, false, TextAnchor.MiddleCenter);
            pauseNotice.color = Muted;
            Button(p, "Continue", "Продолжить", 60, 220, 440, Resume, true);
            Button(p, "Settings", "Настройки", 60, 294, 440, OpenSettings);
            Button(p, "Coop", "Совместная игра", 60, 368, 440, OpenCoop);
            Button(p, "Leave", "Покинуть экспедицию", 60, 466, 440, () => ConfirmExit(false));
            Button(p, "Quit", "Выйти из игры", 60, 540, 440, () => ConfirmExit(true));
            Label(p, "BackHint", "Esc — вернуться", 70, 618, 420, 40, 18, false, TextAnchor.MiddleCenter).color = Muted;
        }
        string PauseNotice() => AstralSession.SimulationPaused ? "Экспедиция на паузе" : "Сетевая игра продолжается";
        void Connecting()
        {
            var p = Panel(art.DialogPanel, page, "ConnectingPanel", 340, 250);
            Label(p, "Title", "Подключение к экспедиции…", 60, 80, 640, 90, 32, true, TextAnchor.MiddleCenter);
            status = Label(p, "Status", Session.Status, 70, 174, 620, 72, 20, false, TextAnchor.MiddleCenter);
            Button(p, "Cancel", "Отменить подключение", 190, 286, 380, () => Session.Leave());
        }

        void Coop()
        {
            var p = WidePanel("Совместная игра");
            Label(p, "Provider", "Локальная сеть / Radmin VPN", 90, 137, 1100, 36, 20).color = Muted;
            party = Label(p, "Party", "", 90, 204, 480, 48, 28, true);
            for (int i = 0; i < 4; i++) slots.Add(Label(p, "Player-" + i, "", 110, 267 + i * 64, 470, 52, 22));
            Label(p, "ShareTitle", "Адрес для подключения", 650, 204, 570, 48, 28, true);
            var endpoints = LocalEndpoints();
            if (Session.Connected && Session.Manager.IsHost)
            {
                if (endpoints.Count > 0)
                {
                    endpoint = Label(p, "Endpoint", endpoints[0], 660, 258, 540, 44, 24);
                    var adapter = Drop(p, "NetworkAdapter", endpoints.ToArray(), 0, 650, 310, 560);
                    adapter.onValueChanged.AddListener(i => endpoint.text = endpoints[i]);
                    Button(p, "CopyAddress", "Копировать адрес", 650, 378, 560, () => { GUIUtility.systemCopyBuffer = endpoint.text; notice = "Адрес скопирован."; noticeUntil = Time.unscaledTime + 2; }, true);
                    Label(p, "Help", "Выберите адрес общей сети с другом. Для Radmin VPN нужен адрес его адаптера.", 660, 454, 550, 90, 20).color = Muted;
                }
                else Label(p, "Help", "Нет доступного IPv4-адреса. Подключите сетевой адаптер или Radmin VPN.", 650, 270, 550, 130, 22);
            }
            else if (Session.Connected)
            {
                Label(p, "Endpoint", Session.Address, 660, 270, 540, 50, 24);
                Label(p, "Help", "Вы уже в экспедиции. Адрес для приглашения доступен у хозяина.", 660, 342, 540, 100, 21).color = Muted;
            }
            else
            {
                Label(p, "Help", "Введите IP хозяина и порт. Для игры с другого компьютера используйте адрес общей сети.", 650, 262, 560, 92, 21).color = Muted;
                address = Field(p, "JoinAddress", Session.Address, "Адрес хозяина:порт", 650, 366, 560);
                address.onValueChanged.AddListener(v => Session.Address = v.Trim());
                join = Button(p, "Join", "Подключиться", 650, 446, 560, Join, true);
                Button(p, "Host", "Создать экспедицию", 90, 515, 260, () => Session.StartSession(true));
                Button(p, "HostEndless", "Бесконечный забег", 362, 515, 260, () => Session.StartSession(true, RunMode.Endless));
            }
            status = Label(p, "Status", Session.Status, 650, 531, 560, 68, 18); status.color = Muted;
            Button(p, "Back", "Назад", 90, 591, 260, () => Show(Session.Connected ? "Pause" : "Main", returnFocus));
            RefreshParty();
        }
        void RefreshParty()
        {
            var players = RunDirector.Players.OrderBy(p => p.OwnerClientId).ToArray();
            party.text = "Экспедиция " + players.Length + " / 4";
            for (int i = 0; i < slots.Count; i++)
            {
                slots[i].text = i < players.Length ? (players[i].IsOwner ? "Вы" : "Путник " + (players[i].OwnerClientId + 1)) + (players[i].OwnerClientId == 0 ? " · хозяин" : " · в экспедиции") : "Свободное место";
                slots[i].color = i < players.Length ? Ink : Muted;
            }
        }
        List<string> LocalEndpoints()
        {
            var result = new List<string>();
            try
            {
                foreach (var nic in NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback))
                    foreach (var ip in nic.GetIPProperties().UnicastAddresses.Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork && !System.Net.IPAddress.IsLoopback(a.Address)))
                        result.Add(ip.Address + ":" + Session.Port);
            }
            catch (Exception e) { Debug.LogWarning("Network adapter lookup: " + e.Message); }
            return result.Distinct().ToList();
        }
        void Join()
        {
            if (!SessionEndpoint.TryParse(address.text, 7777, out _, out _))
            {
                Session.Status = "Неверный адрес. Пример: 192.168.0.10:7777. Проверьте IP и порт.";
                status.color = new Color32(238, 142, 142, 255); address.Select(); return;
            }
            Session.Address = address.text.Trim(); Session.StartSession(false);
            if (Session.Connected) Show("Connecting");
        }

        void SettingsPage()
        {
            if (draft == null) draft = applied.Copy();
            settingsPanel = WidePanel("Настройки");
            for (int i = 0; i < CategoryIds.Length; i++)
            {
                string id = CategoryIds[i];
                categoryTabs.Add(Button(settingsPanel, "Tab-" + id, CategoryNames[i], 74, 173 + i * 67, 292, () => ChangeCategory(id), category == id));
            }
            BuildCategory();
            Button(settingsPanel, "ResetCategory", "По умолчанию", 75, 576, 300, ResetCategory);
            Button(settingsPanel, "Cancel", "Отмена", 810, 576, 180, () => { draft = null; Show(previousPage, returnFocus); });
            Button(settingsPanel, "Apply", "Применить", 1010, 576, 225, ApplySettings, true);
        }

        void ChangeCategory(string id, bool rebuild = false)
        {
            if (modal || (!rebuild && category == id)) return;
            category = id;
            // Keep the shell and navigation in place. Only the right-hand content
            // changes; no whole-window flash or repeated entrance on each tab.
            if (settingsContent)
            {
                foreach (var dropdown in settingsContent.GetComponentsInChildren<Dropdown>()) dropdown.Hide();
                settingsContent.gameObject.SetActive(false); Destroy(settingsContent.gameObject);
            }
            BuildCategory();
            foreach (var tab in categoryTabs)
            {
                var source = (tab.name == "Tab-" + category ? art.Primary : art.Secondary).GetComponent<Button>();
                var image = (Image)tab.targetGraphic;
                image.overrideSprite = null; image.sprite = ((Image)source.targetGraphic).sprite;
                tab.spriteState = source.spriteState;
            }
            // The active tab receives keyboard focus in the same event, before
            // the short content fade has completed.
            EventSystem.current.SetSelectedGameObject(categoryTabs.First(t => t.name == "Tab-" + category).gameObject);
            Transition(settingsContent).Reveal(Vector2.zero, .12f, .88f);
        }

        void BuildCategory()
        {
            var c = settingsContent = Rect(settingsPanel, "Category-" + category, 400, 157, 820, 420);
            Label(c, "Title", CategoryNames[Array.IndexOf(CategoryIds, category)], 0, 0, 820, 55, 32, true);
            if (category == "Display")
            {
                resolutions.Clear();
                foreach (var r in Screen.resolutions) { var size = new Vector2Int(r.width, r.height); if (r.width >= 960 && r.height >= 540 && !resolutions.Contains(size)) resolutions.Add(size); }
                var current = new Vector2Int(Screen.width, Screen.height); if (!resolutions.Contains(current)) resolutions.Add(current);
                var saved = new Vector2Int(draft.width, draft.height); if (!resolutions.Contains(saved)) resolutions.Add(saved);
                resolutions.Sort((a, b) => (a.x * a.y).CompareTo(b.x * b.y));
                Option(c, 0, "Разрешение", resolutions.Select(r => r.x + " × " + r.y).ToArray(), resolutions.IndexOf(saved), i => { draft.width = resolutions[i].x; draft.height = resolutions[i].y; });
                int[] modes = { (int)FullScreenMode.FullScreenWindow, (int)FullScreenMode.ExclusiveFullScreen, (int)FullScreenMode.Windowed };
                Option(c, 1, "Режим экрана", new[] { "Без рамки", "Полноэкранный", "В окне" }, Mathf.Max(0, Array.IndexOf(modes, draft.mode)), i => draft.mode = modes[i]);
                Switch(c, 2, "Вертикальная синхронизация", draft.vsync > 0, v => draft.vsync = v ? 1 : 0);
                int[] caps = { 60, 120, 144, -1 };
                var cap = Option(c, 3, "Лимит кадров", new[] { "60 FPS", "120 FPS", "144 FPS", "Без ограничения" }, Mathf.Max(0, Array.IndexOf(caps, draft.fps)), i => draft.fps = caps[i]);
                cap.interactable = draft.vsync == 0;
                // Refresh dependency immediately without destroying the active toggle.
                c.Find("Toggle-2").GetComponent<Toggle>().onValueChanged.AddListener(v => cap.interactable = !v);
                Label(c, "Help", "При VSync частоту задаёт монитор. Новый режим экрана нужно подтвердить за 15 секунд.", 0, 350, 800, 64, 19).color = Muted;
            }
            else if (category == "Audio")
            {
                Slide(c, 0, "Общая громкость", draft.volume, 0, 1, v => draft.volume = v, v => Mathf.RoundToInt(v * 100) + "%");
                Label(c, "Help", "Изменение общей громкости применяется после подтверждения настроек.", 0, 160, 800, 85, 20).color = Muted;
            }
            else if (category == "Controls")
            {
                Slide(c, 0, "Чувствительность мыши", draft.sensitivity, .3f, 6, v => draft.sensitivity = v, v => v.ToString("0.0"));
                Switch(c, 1, "Инверсия по вертикали", draft.invert, v => draft.invert = v);
                Label(c, "Keys", "WASD — движение    Shift — спринт\nSpace — двойной прыжок    Ctrl — рывок\nЛКМ — атака    ПКМ — особая атака    F — блок\nE — взаимодействие    Q — к старту\nTab — поле    Esc — меню    F1 — админ-панель", 0, 206, 810, 190, 21).color = Muted;
            }
            else if (category == "Camera")
            {
                Switch(c, 0, "Жёсткость камеры", draft.cameraRigid, v => draft.cameraRigid = v);
                var smooth = Slide(c, 1, "Плавность следования", draft.cameraSmooth, 0, 1, v => draft.cameraSmooth = v, v => Mathf.RoundToInt(v * 100) + "%");
                smooth.interactable = !draft.cameraRigid;
                c.Find("Toggle-0").GetComponent<Toggle>().onValueChanged.AddListener(v => smooth.interactable = !v);
                Label(c, "Help", "Вкл — камера жёстко закреплена за героем, без задержки.\nВыкл — обычное следование; ползунок добавляет плавности сверху (0% — как обычно, 100% — самая мягкая).\nПредметы между камерой и героем становятся прозрачными.", 0, 222, 800, 150, 20).color = Muted;
            }
            else if (category == "Game")
            {
                Switch(c, 0, "Полоска HP врагов", draft.enemyHealth, v => draft.enemyHealth = v);
                Switch(c, 1, "Числа урона", draft.damageNumbers, v => draft.damageNumbers = v);
                Label(c, "SeedLabel", "Seed новой экспедиции", 0, 208, 390, 48, 21);
                var seed = Field(c, "Seed", draft.seed, "Случайный", 420, 206, 370); seed.characterLimit = 11;
                seed.onValueChanged.AddListener(v => draft.seed = v.Trim());
                bool discordReady = Session.GetComponent<AstralDiscordPresence>().Configured;
                var sharing = Switch(c, 3, "Показывать игру в Discord", discordReady && !draft.hideDiscord, v => draft.hideDiscord = !v);
                sharing.interactable = discordReady;
                string help = "Оставьте seed пустым для случайного этажа.";
                if (!discordReady) help += "\nДля карточки Discord нужен Application ID игры.";
                Label(c, "Help", help, 0, 345, 800, 68, 19).color = Muted;
            }
            else
            {
                Switch(c, 0, "Сократить визуальные эффекты", draft.reduced, v => draft.reduced = v);
                Slide(c, 1, "Дрожание камеры", draft.shake, 0, 1, v => draft.shake = v, v => Mathf.RoundToInt(v * 100) + "%");
                Label(c, "Help", "Сокращённые эффекты отключают декоративное движение и свечение. Значения ресурсов и опасности остаются видимыми.", 0, 217, 800, 125, 21).color = Muted;
            }
        }
        void ResetCategory()
        {
            var defaults = new Settings();
            if (category == "Display") { draft.width = Screen.currentResolution.width; draft.height = Screen.currentResolution.height; draft.mode = (int)FullScreenMode.FullScreenWindow; draft.vsync = 1; draft.fps = 120; }
            else if (category == "Audio") draft.volume = defaults.volume;
            else if (category == "Controls") { draft.sensitivity = defaults.sensitivity; draft.invert = false; }
            else if (category == "Camera") { draft.cameraRigid = defaults.cameraRigid; draft.cameraSmooth = defaults.cameraSmooth; }
            else if (category == "Game") { draft.seed = ""; draft.hideDiscord = false; draft.enemyHealth = draft.damageNumbers = true; }
            else { draft.reduced = false; draft.shake = defaults.shake; }
            ChangeCategory(category, true);
        }
        void ApplySettings()
        {
            if (draft.seed.Length > 0 && !int.TryParse(draft.seed, out _)) { Dialog("Проверьте seed", "Нужно целое число от −2147483648 до 2147483647 или пустое поле.", "Понятно", null); return; }
            bool display = draft.width != Screen.width || draft.height != Screen.height || draft.mode != (int)Screen.fullScreenMode;
            if (display)
            {
                beforeDisplay = applied.Copy(); beforeDisplay.width = Screen.width; beforeDisplay.height = Screen.height; beforeDisplay.mode = (int)Screen.fullScreenMode;
                Screen.SetResolution(draft.width, draft.height, (FullScreenMode)draft.mode);
                Dialog("Сохранить настройки экрана?", "", "Сохранить", () => { applied = draft.Copy(); ApplyNonDisplay(applied); SaveSettings(); Show("Settings"); });
                displayPending = true; confirmUntil = Time.unscaledTime + 15;
                confirmCountdown = modal.Find("Message").GetComponent<Text>();
            }
            else { applied = draft.Copy(); ApplyNonDisplay(applied); SaveSettings(); Show(previousPage, returnFocus); }
        }
        void ApplyNonDisplay(Settings value)
        {
            QualitySettings.vSyncCount = value.vsync; Application.targetFrameRate = value.fps; AudioListener.volume = value.volume;
            Session.SetReducedEffects(value.reduced);
            Session.GetComponent<AstralDiscordPresence>().SetSharing(!value.hideDiscord);
            AstralHUD.ShowEnemyHealth = value.enemyHealth; AstralHUD.ShowDamageNumbers = value.damageNumbers;
            PlayerPrefs.SetFloat("Astral.MouseSensitivity", value.sensitivity); PlayerPrefs.SetInt("Astral.InvertMouse", value.invert ? 1 : 0); PlayerPrefs.SetFloat("Astral.CameraShake", value.shake);
            PlayerPrefs.SetInt("Astral.CameraRigid", value.cameraRigid ? 1 : 0); PlayerPrefs.SetFloat("Astral.CameraSmooth", value.cameraSmooth);
            if (value.seed.Length > 0 && int.TryParse(value.seed, out int seed)) Session.RequestedSeed = seed;
            else if (!Environment.GetCommandLineArgs().Contains("-astralSeed")) Session.RequestedSeed = null;
        }
        void SaveSettings() { PlayerPrefs.SetString("Astral.MenuSettings", JsonUtility.ToJson(applied)); PlayerPrefs.Save(); }

        void ConfirmExit(bool quit)
        {
            string consequence = Session.Connected ? Session.Manager.IsHost ? "Вы хозяин. Соединение остальных игроков будет прервано." : "Вы покинете текущую экспедицию." : "Игра будет закрыта.";
            Dialog(quit ? "Выйти из игры?" : "Покинуть экспедицию?", consequence, quit ? "Выйти" : "Покинуть", () => { if (quit) Application.Quit(); else Session.Leave(); }, true);
        }
        void Dialog(string title, string message, string accept, Action action, bool danger = false)
        {
            if (modal) CloseModal(false);
            dialogFocus = EventSystem.current.currentSelectedGameObject;
            var shade = Rect(stage, "Modal dimmer", 0, 0, 1440, 900); modalShade = shade.gameObject;
            var dim = shade.gameObject.AddComponent<Image>(); dim.sprite = art.Scrim; dim.raycastTarget = true;
            // Disable keyboard navigation into the screen below the modal.
            var pageGroup = page.GetComponent<CanvasGroup>();
            pageGroup.interactable = pageGroup.blocksRaycasts = false;
            modal = Panel(art.DialogPanel, stage, "Confirmation", 340, 250);
            Label(modal, "Title", title, 60, 70, 640, 104, 32, true, TextAnchor.MiddleCenter);
            Label(modal, "Message", message, 65, 180, 630, 88, 21, false, TextAnchor.MiddleCenter).color = Muted;
            dialogAction = action;
            var cancel = Button(modal, "Stay", action == null ? accept : "Отмена", 58, 292, 310, () => CloseModal(false), true);
            if (action != null) Button(modal, "Confirm", accept, 390, 292, 310, () => CloseModal(true), false, danger);
            EventSystem.current.SetSelectedGameObject(cancel.gameObject);
            Transition(shade).Reveal(Vector2.zero, .16f, .6f);
            // A small lift of the painted matter distinguishes a protected
            // confirmation from lateral navigation. Its controls never travel.
            Transition(modal, PaintedLayers(modal)).Reveal(new Vector2(0, -10), .18f);
        }
        void CloseModal(bool accepted)
        {
            if (!modal) return;
            var action = dialogAction; dialogAction = null;
            if (displayPending && !accepted)
            {
                Screen.SetResolution(beforeDisplay.width, beforeDisplay.height, (FullScreenMode)beforeDisplay.mode);
                draft.width = beforeDisplay.width; draft.height = beforeDisplay.height; draft.mode = beforeDisplay.mode;
            }
            displayPending = false; confirmCountdown = null;
            Retire(modal, ref retiringModal, new Vector2(0, -6)); modal = null;
            if (retiringShade) { retiringShade.SetActive(false); Destroy(retiringShade); }
            retiringShade = modalShade; modalShade = null;
            var shade = retiringShade;
            var shadeTransition = Transition(shade.GetComponent<RectTransform>());
            shadeTransition.Group.interactable = shadeTransition.Group.blocksRaycasts = false;
            shadeTransition.FadeTo(0, .1f, Vector2.zero, () => Destroy(shade));
            var group = page.GetComponent<CanvasGroup>(); group.interactable = group.blocksRaycasts = true;
            if (dialogFocus && dialogFocus.activeInHierarchy) EventSystem.current.SetSelectedGameObject(dialogFocus);
            if (accepted) action?.Invoke();
        }

        MenuKitTransition Transition(RectTransform surface, params RectTransform[] layers)
        {
            var transition = surface.GetComponent<MenuKitTransition>();
            if (transition) return transition;
            transition = surface.gameObject.AddComponent<MenuKitTransition>();
            transition.Configure(() => Session && Session.ReducedEffects, layers);
            return transition;
        }

        static RectTransform[] PaintedLayers(RectTransform surface)
        {
            return surface.GetComponentsInChildren<Image>(true)
                .Where(i => i.name == "Body" || i.name == "Rim")
                .Select(i => i.rectTransform).ToArray();
        }

        void Retire(RectTransform surface, ref GameObject previous, Vector2 offset)
        {
            // Bound outgoing surfaces even when users switch faster than a frame.
            if (previous) { previous.SetActive(false); Destroy(previous); }
            previous = surface.gameObject;
            var transition = Transition(surface, PaintedLayers(surface));
            transition.Group.interactable = transition.Group.blocksRaycasts = false;
            foreach (var dropdown in surface.GetComponentsInChildren<Dropdown>(true)) dropdown.Hide();
            // Remove stale content and controls at once. Only the old organic
            // shell dissolves behind the new, immediately usable page.
            foreach (var control in surface.GetComponentsInChildren<Selectable>(true)) control.gameObject.SetActive(false);
            foreach (var text in surface.GetComponentsInChildren<Text>(true)) text.gameObject.SetActive(false);
            foreach (var image in surface.GetComponentsInChildren<RawImage>(true)) image.gameObject.SetActive(false);
            var retired = surface.gameObject;
            transition.FadeTo(0, .12f, offset, () => Destroy(retired));
        }

        RectTransform WidePanel(string title)
        {
            var p = Panel(art.MainPanel, page, "MainPanel", 60, 90);
            Label(p, "Title", title, 90, 65, 1140, 64, 42, true);
            var line = Rect(p, "HeaderRule", 90, 132, 1140, 16).gameObject.AddComponent<Image>(); line.sprite = art.Separator; line.raycastTarget = false;
            return p;
        }
        RectTransform Panel(GameObject prefab, Transform parent, string name, float x, float y)
        {
            var go = Instantiate(prefab, parent, false); go.name = name;
            // Only the painted cosmic surfaces flow. Text, controls, and hit regions
            // retain their original transforms and standard interaction materials.
            if (nebulaFlow)
                foreach (string layer in new[] { "Body", "Rim" })
                {
                    var image = go.transform.Find(layer).GetComponent<Image>();
                    image.material = nebulaFlow;
                }
            var r = go.GetComponent<RectTransform>(); Place(r, x, y, r.sizeDelta.x, r.sizeDelta.y); return r;
        }
        static RectTransform Rect(Transform parent, string name, float x, float y, float w, float h)
        {
            var r = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>(); r.SetParent(parent, false); Place(r, x, y, w, h); return r;
        }
        static void Place(RectTransform r, float x, float y, float w, float h)
        {
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0, 1); r.anchoredPosition = new Vector2(x, -y); r.sizeDelta = new Vector2(w, h);
        }
        static void Stretch(RectTransform r) { r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero; }
        Text Label(Transform p, string name, string value, float x, float y, float w, float h, int size = 22, bool heading = false, TextAnchor align = TextAnchor.MiddleLeft)
        {
            var label = Rect(p, name, x, y, w, h).gameObject.AddComponent<Text>(); label.font = heading ? art.Heading : art.Body;
            label.fontSize = size; label.text = value; label.color = Ink; label.alignment = align; label.supportRichText = false; label.raycastTarget = false; return label;
        }
        T Control<T>(GameObject prefab, Transform p, string name, float x, float y, float w, float h) where T : Component
        {
            var go = Instantiate(prefab, p, false); go.name = name; Place(go.GetComponent<RectTransform>(), x, y, w, h); return go.GetComponent<T>();
        }
        Button Button(Transform p, string name, string value, float x, float y, float w, Action action, bool primary = false, bool danger = false)
        {
            var b = Control<Button>(danger ? art.Danger : primary ? art.Primary : art.Secondary, p, name, x, y, w, 58);
            b.GetComponentInChildren<Text>().text = value; b.onClick.RemoveAllListeners(); b.onClick.AddListener(() => action()); return b;
        }
        InputField Field(Transform p, string name, string value, string hint, float x, float y, float w)
        {
            var input = Control<InputField>(art.Field, p, name, x, y, w, 64); input.text = value; ((Text)input.placeholder).text = hint; return input;
        }
        Dropdown Drop(Transform p, string name, string[] options, int selected, float x, float y, float w)
        {
            var drop = Control<Dropdown>(art.Dropdown, p, name, x, y, w, 48); drop.ClearOptions(); drop.AddOptions(options.ToList()); drop.value = selected; drop.RefreshShownValue(); return drop;
        }
        void Row(Transform p, int row, string label)
        {
            Label(p, "Label-" + row, label, 0, 72 + row * 68, 405, 54, 21);
        }
        Dropdown Option(Transform p, int row, string label, string[] options, int selected, Action<int> change)
        {
            Row(p, row, label); var d = Drop(p, "Option-" + row, options, selected, 430, 76 + row * 68, 360); d.onValueChanged.AddListener(v => change(v)); return d;
        }
        Toggle Switch(Transform p, int row, string label, bool value, Action<bool> change)
        {
            Row(p, row, label); var toggle = Control<Toggle>(art.Toggle, p, "Toggle-" + row, 430, 76 + row * 68, 104, 56); toggle.isOn = value;
            toggle.onValueChanged.AddListener(v => change(v));
            return toggle;
        }
        Slider Slide(Transform p, int row, string label, float value, float min, float max, Action<float> change, Func<float, string> format)
        {
            Row(p, row, label); var slider = Control<Slider>(art.Slider, p, "Slider-" + row, 430, 76 + row * 68, 280, 48);
            slider.minValue = min; slider.maxValue = max; slider.value = value;
            var number = Label(p, "Value-" + row, format(value), 722, 72 + row * 68, 84, 54, 20, false, TextAnchor.MiddleRight); number.color = Gold;
            slider.onValueChanged.AddListener(v => { change(v); number.text = format(v); });
            return slider;
        }
        void CycleFocus(bool backwards)
        {
            var scope = modal ? modal : page;
            var controls = scope.GetComponentsInChildren<Selectable>().Where(s => s.IsInteractable() && s.gameObject.activeInHierarchy).ToArray();
            if (controls.Length == 0) return;
            int current = Array.FindIndex(controls, s => s.gameObject == EventSystem.current.currentSelectedGameObject);
            EventSystem.current.SetSelectedGameObject(controls[(current + (backwards ? controls.Length - 1 : 1) + controls.Length) % controls.Length].gameObject);
        }
    }
}
