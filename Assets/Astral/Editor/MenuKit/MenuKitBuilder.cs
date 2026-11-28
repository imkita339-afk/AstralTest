using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using Astral.MenuKit;

namespace Astral.Editor.MenuKit
{
    [Serializable] public sealed class SpriteEntry
    {
        public string id, file, category, usage;
        public int width, height;
        public int[] border;
    }
    [Serializable] public sealed class SpriteManifest { public SpriteEntry[] sprites; }

    public sealed class MenuKitSpriteImporter : AssetPostprocessor
    {
        void OnPreprocessTexture()
        {
            const string prefix = MenuKitBuilder.Root + "/Sprites/";
            if (!assetPath.StartsWith(prefix, StringComparison.Ordinal)) return;
            var texture = (TextureImporter)assetImporter;
            texture.textureType = TextureImporterType.Sprite;
            texture.spriteImportMode = SpriteImportMode.Single;
            texture.spritePixelsPerUnit = 100;
            texture.alphaSource = TextureImporterAlphaSource.FromInput;
            texture.alphaIsTransparency = true;
            texture.mipmapEnabled = false;
            texture.sRGBTexture = true;
            texture.isReadable = false;
            texture.maxTextureSize = 2048;
            texture.npotScale = TextureImporterNPOTScale.None;
            texture.textureCompression = TextureImporterCompression.Uncompressed;
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Bilinear;
            var manifestPath = MenuKitBuilder.Root + "/manifest.json";
            if (!File.Exists(manifestPath)) return;
            var manifest = JsonUtility.FromJson<SpriteManifest>(File.ReadAllText(manifestPath));
            string relative = assetPath.Substring(prefix.Length);
            var item = manifest.sprites.FirstOrDefault(s => s.file == relative);
            if (item?.border?.Length == 4)
                texture.spriteBorder = new Vector4(item.border[0], item.border[1], item.border[2], item.border[3]);
        }
    }

    public static class MenuKitBuilder
    {
        public const string Root = "Assets/Astral/Art/UI/Menus-v1";
        const string Docs = "Docs/Concepts/Menus-v1/Components-v1";
        static readonly Color Ink = new Color32(230, 245, 245, 255), Muted = new Color32(158, 194, 204, 255), Gold = new Color32(223, 197, 144, 255);
        static Font body, heading;
        static readonly Dictionary<string, Sprite> sprites = new Dictionary<string, Sprite>();
        static readonly List<string> saved = new List<string>();
        static Sprite S(string id) => sprites[id];

        [MenuItem("Astral/UI/Build menu component kit")]
        public static void Build()
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            var manifest = JsonUtility.FromJson<SpriteManifest>(File.ReadAllText(Root + "/manifest.json"));
            sprites.Clear(); saved.Clear();
            foreach (var item in manifest.sprites)
            {
                string path = Root + "/Sprites/" + item.file;
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
                var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                if (!sprite) throw new InvalidOperationException("Sprite missing: " + path);
                sprites[item.id] = sprite;
            }
            body = AssetDatabase.LoadAssetAtPath<Font>(Root + "/Fonts/GolosText-Regular.ttf");
            heading = AssetDatabase.LoadAssetAtPath<Font>(Root + "/Fonts/Lora-SemiBold.ttf");
            if (!body || !heading) throw new InvalidOperationException("Menu kit fonts are missing");
            Directory.CreateDirectory(Root + "/Prefabs/Controls");
            Directory.CreateDirectory(Root + "/Prefabs/Panels");
            Directory.CreateDirectory(Root + "/Prefabs/Settings");
            Directory.CreateDirectory(Root + "/Prefabs/Screens");
            foreach (string kind in new[] { "secondary", "primary", "danger" })
                Save(Button(null, "Button-" + kind, "Кнопка / Button", kind).gameObject, "Controls/Button-" + kind);
            Save(Field(null, "AddressInput", "26.12.34.56:7777").gameObject, "Controls/AddressInput");
            Save(Dropdown(null, "Dropdown", new[] { "Русский", "English" }).gameObject, "Controls/Dropdown");
            Save(Switch(null, "ToggleSwitch", true).gameObject, "Controls/ToggleSwitch");
            Save(Slider(null, "Slider", .5f).gameObject, "Controls/Slider");
            Save(Check(null).gameObject, "Controls/Checkbox");
            Save(Scroll(null, "ScrollView", 400, 260).gameObject, "Controls/ScrollView");
            Save(FriendRow(null, "Луна", "В сети", "online"), "Controls/FriendRow");
            Save(EmptySlot(null), "Controls/EmptyPartySlot");
            var cap = Image(null, "KeyHint", "keycap", 72, 56); Label(cap.transform, "Key", "Esc", 0, 0, 72, 56, 18, false, TextAnchor.MiddleCenter); Save(cap.gameObject, "Controls/KeyHint");
            foreach (string kind in new[] { "esc", "main", "dialog" }) Save(Panel(kind), "Panels/Panel-" + kind);
            foreach (string kind in new[] { "Display", "Audio", "Controls", "Game", "Accessibility" })
            {
                var category = SettingsCategory(kind);
                Save(category, "Settings/Category-" + kind);
            }
            Save(EscScreen(false), "Screens/ESC-RU"); Save(EscScreen(true), "Screens/ESC-EN");
            Save(SettingsScreen(), "Screens/Settings");
            Save(CoOpScreen(), "Screens/LocalCoop");
            Save(FriendsScreen(), "Screens/SteamFriends-Future");
            Save(Dialog("Покинуть экспедицию?", "Вы хозяин. Соединение остальных игроков будет прервано.", "Остаться", "Покинуть", true), "Screens/Dialog-LeaveHost");
            Save(Dialog("Сохранить настройки экрана?", "Возврат через {seconds} с", "Сохранить", "Вернуть", false), "Screens/Dialog-DisplayConfirm");
            Save(Dialog("Не удалось подключиться", "Проверьте адрес и доступность хоста.", "Повторить", "Назад", false), "Screens/Dialog-ConnectionError");
            Save(Dialog("Приглашение в экспедицию", "{name} приглашает вас в игру.", "Принять", "Отклонить", false), "Screens/Dialog-Invitation");
            var canvas = RootObject("MenuCanvas", 1440, 900);
            var c = canvas.AddComponent<Canvas>(); c.renderMode = RenderMode.ScreenSpaceOverlay; c.sortingOrder = 100;
            var scaler = canvas.AddComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1440, 900); scaler.matchWidthOrHeight = .5f;
            canvas.AddComponent<GraphicRaycaster>();
            var scrim = Image(canvas.transform, "WorldDimmer", "scrim", 1440, 900); Stretch(scrim.rectTransform); scrim.raycastTarget = true;
            var esc = EscScreen(false); esc.transform.SetParent(canvas.transform, false); Stretch(esc.GetComponent<RectTransform>());
            Save(canvas, "MenuCanvas");
            AssetDatabase.SaveAssets(); AssetDatabase.Refresh();
            Directory.CreateDirectory(Docs);
            Verify();
            AssetDatabase.ExportPackage(new[] { Root, "Assets/Astral/UI/MenuKit", "Assets/Astral/Editor/MenuKit" }, Docs + "/Astral-Menu-Components-v1.unitypackage", ExportPackageOptions.Recurse);
            Debug.Log("ASTRAL MENU KIT PASSED: " + sprites.Count + " sprites, " + saved.Count + " prefabs");
        }

        static GameObject RootObject(string name, float w, float h)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var r = go.GetComponent<RectTransform>(); r.sizeDelta = new Vector2(w, h); return go;
        }
        static RectTransform Rect(Transform parent, string name, float x, float y, float w, float h)
        {
            var go = RootObject(name, w, h); var r = go.GetComponent<RectTransform>(); r.SetParent(parent, false);
            r.anchorMin = r.anchorMax = new Vector2(0, 1); r.pivot = new Vector2(0, 1); r.anchoredPosition = new Vector2(x, -y); return r;
        }
        static void Stretch(RectTransform r)
        {
            r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero;
        }
        static Image Image(Transform parent, string name, string sprite, float w, float h, float x = 0, float y = 0)
        {
            var r = Rect(parent, name, x, y, w, h); var image = r.gameObject.AddComponent<Image>(); image.sprite = S(sprite);
            image.type = image.sprite.border.sqrMagnitude > 0 ? UnityEngine.UI.Image.Type.Sliced : UnityEngine.UI.Image.Type.Simple;
            image.raycastTarget = false; return image;
        }
        static Text Label(Transform parent, string name, string text, float x, float y, float w, float h, int size = 22, bool title = false, TextAnchor align = TextAnchor.MiddleLeft)
        {
            var r = Rect(parent, name, x, y, w, h); var label = r.gameObject.AddComponent<Text>();
            label.text = text; label.font = title ? heading : body; label.fontSize = size; label.color = Ink;
            label.alignment = align; label.raycastTarget = false; label.supportRichText = false;
            label.horizontalOverflow = HorizontalWrapMode.Wrap; label.verticalOverflow = VerticalWrapMode.Truncate; return label;
        }
        static void Icon(Transform parent, string name, float x, float y, int size = 32)
        { Image(parent, name, "icon-" + name, size, size, x, y); }
        static Button Button(Transform parent, string name, string text, string kind = "secondary", float x = 0, float y = 0, float w = 280)
        {
            var image = Image(parent, name, "button-" + kind + "-normal", w, 64, x, y); image.raycastTarget = true;
            var button = image.gameObject.AddComponent<Button>(); button.targetGraphic = image; button.transition = Selectable.Transition.SpriteSwap;
            button.spriteState = new SpriteState { highlightedSprite = S("button-" + kind + "-hover"), pressedSprite = S("button-" + kind + "-pressed"), selectedSprite = S("button-" + kind + "-hover"), disabledSprite = S("button-" + kind + "-disabled") };
            var label=Label(image.transform, "Label", text, 20, 4, w - 40, 56, 22, false, TextAnchor.MiddleCenter);Stretch(label.rectTransform);label.rectTransform.offsetMin=new Vector2(20,4);label.rectTransform.offsetMax=new Vector2(-20,-4);return button;
        }
        static InputField Field(Transform parent, string name, string placeholder)
        {
            var image = Image(parent, name, "field-normal", 400, 64); image.raycastTarget = true;
            var input = image.gameObject.AddComponent<InputField>(); input.targetGraphic = image; input.transition = Selectable.Transition.SpriteSwap;
            input.spriteState = new SpriteState { highlightedSprite = S("field-hover"), selectedSprite = S("field-focus"), pressedSprite = S("field-focus"), disabledSprite = S("field-disabled") };
            input.textComponent = Label(image.transform, "Text", "", 22, 6, 356, 52, 20);
            var hint = Label(image.transform, "Placeholder", placeholder, 22, 6, 356, 52, 20); hint.color = Muted; input.placeholder = hint;
            foreach(var text in new[]{input.textComponent,hint}){Stretch(text.rectTransform);text.rectTransform.offsetMin=new Vector2(22,6);text.rectTransform.offsetMax=new Vector2(-22,-6);}
            input.contentType = InputField.ContentType.Standard; input.characterLimit = 128; return input;
        }
        static DefaultControls.Resources Resources() => new DefaultControls.Resources { standard = S("field-normal"), background = S("field-normal"), inputField = S("field-normal"), knob = S("slider-thumb-normal"), checkmark = S("icon-check"), dropdown = S("icon-chevron-down"), mask = S("white") };
        static void StyleDefault(GameObject go)
        {
            foreach (var label in go.GetComponentsInChildren<Text>(true)) { label.font = body; label.fontSize = 20; label.color = Ink; label.supportRichText = false; }
            foreach (var image in go.GetComponentsInChildren<Image>(true)) image.color = Color.white;
        }
        static Dropdown Dropdown(Transform parent, string name, string[] options)
        {
            var go = DefaultControls.CreateDropdown(Resources()); go.name = name; var rect = go.GetComponent<RectTransform>(); rect.SetParent(parent, false); rect.sizeDelta = new Vector2(400, 64);
            StyleDefault(go); var dropdown = go.GetComponent<Dropdown>(); dropdown.options = options.Select(s => new Dropdown.OptionData(s)).ToList(); dropdown.value = 0; dropdown.RefreshShownValue();
            var caption = dropdown.captionText.rectTransform; caption.offsetMin = new Vector2(22, 8); caption.offsetMax = new Vector2(-54, -8);
            var arrow = go.transform.Find("Arrow").GetComponent<RectTransform>(); arrow.sizeDelta = new Vector2(28, 28); arrow.anchoredPosition = new Vector2(-27, 0);
            var template = dropdown.template; template.sizeDelta = new Vector2(0, 220); template.anchoredPosition = Vector2.zero;
            var item = template.Find("Viewport/Content/Item").GetComponent<RectTransform>(); item.sizeDelta = new Vector2(0, 48);
            template.Find("Viewport/Content").GetComponent<RectTransform>().sizeDelta = new Vector2(0, 48);
            var itemBackground = item.Find("Item Background").GetComponent<Image>(); itemBackground.sprite = S("row-selected"); itemBackground.type = UnityEngine.UI.Image.Type.Sliced;
            var itemToggle = item.GetComponent<Toggle>(); var itemColors = itemToggle.colors;
            itemColors.normalColor = new Color(1,1,1,0); itemColors.highlightedColor = itemColors.selectedColor = Color.white; itemColors.pressedColor = new Color(1,1,1,.7f); itemToggle.colors = itemColors;
            var popupBar = template.Find("Scrollbar"); popupBar.GetComponent<Image>().sprite = S("scrollbar-track"); popupBar.Find("Sliding Area/Handle").GetComponent<Image>().sprite = S("scrollbar-thumb");
            dropdown.transition = Selectable.Transition.SpriteSwap; dropdown.spriteState = new SpriteState { highlightedSprite=S("field-hover"),selectedSprite=S("field-focus"),pressedSprite=S("field-focus"),disabledSprite=S("field-disabled") };
            return dropdown;
        }
        static Toggle Switch(Transform parent, string name, bool value)
        {
            var track = Image(parent, name, "toggle-track-" + (value ? "on" : "off"), 104, 56); track.raycastTarget = true;
            var toggle = track.gameObject.AddComponent<Toggle>(); toggle.targetGraphic = track; toggle.transition = Selectable.Transition.None; toggle.isOn = value;
            var thumb = Image(track.transform, "Thumb", "toggle-thumb", 44, 44); thumb.rectTransform.anchorMin = thumb.rectTransform.anchorMax = new Vector2(value ? 1 : 0, .5f); thumb.rectTransform.pivot = new Vector2(.5f, .5f); thumb.rectTransform.anchoredPosition = new Vector2(value ? -28 : 28, 0);
            var visual = track.gameObject.AddComponent<MenuKitSwitch>(); visual.track = track; visual.thumb = thumb; visual.offSprite = S("toggle-track-off"); visual.onSprite = S("toggle-track-on"); visual.disabledSprite = S("toggle-track-disabled"); return toggle;
        }
        static Slider Slider(Transform parent, string name, float value)
        {
            var root = Rect(parent, name, 0, 0, 400, 48); var slider = root.gameObject.AddComponent<Slider>();
            var track = Image(root, "Track", "slider-track", 400, 24, 0, 12); track.raycastTarget = true;
            var fillArea = Rect(root, "FillArea", 6, 12, 388, 24); var fill = Image(fillArea, "Fill", "slider-fill", 388, 24); Stretch(fill.rectTransform);
            var handleArea = Rect(root, "HandleArea", 6, 0, 388, 48); var thumb = Image(handleArea, "Handle", "slider-thumb-normal", 48, 48); thumb.rectTransform.pivot = new Vector2(.5f, .5f); thumb.raycastTarget = true;
            track.rectTransform.anchorMin=new Vector2(0,.5f);track.rectTransform.anchorMax=new Vector2(1,.5f);track.rectTransform.pivot=new Vector2(.5f,.5f);track.rectTransform.sizeDelta=new Vector2(0,24);track.rectTransform.anchoredPosition=Vector2.zero;
            fillArea.anchorMin=new Vector2(0,.5f);fillArea.anchorMax=new Vector2(1,.5f);fillArea.pivot=new Vector2(.5f,.5f);fillArea.sizeDelta=new Vector2(-12,24);fillArea.anchoredPosition=Vector2.zero;
            handleArea.anchorMin=Vector2.zero;handleArea.anchorMax=Vector2.one;handleArea.offsetMin=new Vector2(24,0);handleArea.offsetMax=new Vector2(-24,0);
            thumb.rectTransform.sizeDelta=new Vector2(48,0);thumb.rectTransform.anchoredPosition=Vector2.zero;
            slider.fillRect = fill.rectTransform; slider.handleRect = thumb.rectTransform; slider.targetGraphic = thumb; slider.value = value;
            slider.transition = Selectable.Transition.SpriteSwap; slider.spriteState = new SpriteState { highlightedSprite=S("slider-thumb-hover"), selectedSprite=S("slider-thumb-hover"),pressedSprite=S("slider-thumb-pressed"),disabledSprite=S("slider-thumb-disabled") }; return slider;
        }
        static Toggle Check(Transform parent)
        {
            var image = Image(parent, "Checkbox", "checkbox-off", 48, 48); image.raycastTarget = true; var t = image.gameObject.AddComponent<Toggle>(); t.targetGraphic = image;
            var mark = Image(image.transform, "Check", "icon-check", 32, 32, 8, 8); t.graphic = mark; return t;
        }
        static ScrollRect Scroll(Transform parent, string name, float w, float h)
        {
            var root = Rect(parent, name, 0, 0, w, h); var scroll = root.gameObject.AddComponent<ScrollRect>(); scroll.horizontal = false;
            var viewport = Image(root, "Viewport", "white", w - 24, h); viewport.raycastTarget = true; viewport.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            Stretch(viewport.rectTransform);viewport.rectTransform.offsetMax=new Vector2(-24,0);
            var content = Rect(viewport.transform, "Content", 0, 0, w - 24, h);content.anchorMin=new Vector2(0,1);content.anchorMax=new Vector2(1,1);content.sizeDelta=new Vector2(0,h);scroll.viewport = viewport.rectTransform; scroll.content = content;
            var bar = Image(root, "Scrollbar", "scrollbar-track", 24, h, w - 24, 0); var sb = bar.gameObject.AddComponent<Scrollbar>(); bar.raycastTarget = true;
            bar.rectTransform.anchorMin=new Vector2(1,0);bar.rectTransform.anchorMax=new Vector2(1,1);bar.rectTransform.pivot=new Vector2(1,.5f);bar.rectTransform.sizeDelta=new Vector2(24,0);bar.rectTransform.anchoredPosition=Vector2.zero;
            var area = Rect(bar.transform, "SlidingArea", 0, 6, 24, h - 12); var handle = Image(area, "Handle", "scrollbar-thumb", 24, 80); handle.rectTransform.sizeDelta=Vector2.zero;handle.rectTransform.anchoredPosition=Vector2.zero;sb.handleRect = handle.rectTransform; sb.targetGraphic = handle; sb.direction = Scrollbar.Direction.BottomToTop;
            Stretch(area);area.offsetMin=new Vector2(0,6);area.offsetMax=new Vector2(0,-6);
            scroll.verticalScrollbar = sb; scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide; scroll.movementType = ScrollRect.MovementType.Clamped; return scroll;
        }
        static GameObject FriendRow(Transform parent, string name, string status, string state)
        {
            var go = RootObject("FriendRow", 760, 80); go.transform.SetParent(parent, false); Icon(go.transform, "friends", 12, 24);
            Label(go.transform, "PlayerName", name, 58, 6, 380, 34); Label(go.transform, "PresenceText", status, 86, 40, 350, 28, 18).color = Muted;
            Image(go.transform, "PresenceMarker", "status-" + state, 24, 24, 58, 42); var invite = Button(go.transform, "Invite", "Пригласить", "secondary", 510, 8, 240);invite.GetComponent<RectTransform>().anchorMin=invite.GetComponent<RectTransform>().anchorMax=new Vector2(1,1);invite.GetComponent<RectTransform>().pivot=new Vector2(1,1);invite.GetComponent<RectTransform>().anchoredPosition=new Vector2(-10,-8);invite.interactable = state != "offline"; return go;
        }
        static GameObject EmptySlot(Transform parent)
        {
            var go=RootObject("EmptyPartySlot", 480, 72); go.transform.SetParent(parent,false); Icon(go.transform,"empty-party",12,18,36);Label(go.transform,"Label","Свободное место",64,8,390,56);return go;
        }
        static GameObject Panel(string kind)
        {
            var sprite=S("panel-"+kind+"-full"); float w=kind=="esc"?560:kind=="main"?1320:760;float h=w*sprite.rect.height/sprite.rect.width;
            var go=RootObject("Panel-"+kind,w,h);var bodyImage=Image(go.transform,"Body","panel-"+kind+"-body",w,h);Stretch(bodyImage.rectTransform);var rim=Image(go.transform,"Rim","panel-"+kind+"-rim",w,h);Stretch(rim.rectTransform);
            var content=Rect(go.transform,"Content",w*.09f,h*.12f,w*.82f,h*.76f);content.anchorMin=new Vector2(.09f,.12f);content.anchorMax=new Vector2(.91f,.88f);content.offsetMin=content.offsetMax=Vector2.zero;return go;
        }
        static GameObject Screen(string name, string title)
        {
            var screen=RootObject(name,1440,900);var panel=Panel("main");panel.transform.SetParent(screen.transform,false);var r=panel.GetComponent<RectTransform>();r.anchorMin=r.anchorMax=new Vector2(.5f,.5f);r.anchoredPosition=Vector2.zero;
            Label(panel.transform,"Title",title,90,65,1000,64,42,true);Image(panel.transform,"HeaderRule","separator-h",1140,16,90,132);return screen;
        }
        static GameObject EscScreen(bool en)
        {
            var screen=RootObject(en?"ESC-EN":"ESC-RU",1440,900);var panel=Panel("esc");panel.transform.SetParent(screen.transform,false);var r=panel.GetComponent<RectTransform>();r.anchorMin=r.anchorMax=new Vector2(0,1);r.pivot=new Vector2(0,1);r.anchoredPosition=new Vector2(30,-70);
            Label(panel.transform,"Title",en?"Menu":"Меню",70,66,420,70,46,true,TextAnchor.MiddleCenter);Label(panel.transform,"NetworkNotice",en?"Online game continues":"Сетевая игра продолжается",70,142,420,48,19,false,TextAnchor.MiddleCenter).color=Muted;
            string[] ru={"Продолжить","Настройки","Совместная игра","Вернуться в хаб","Выйти из игры"};string[] eng={"Continue","Settings","Co-op","Return to hub","Quit game"};string[] hooks={"Continue","Settings","Coop","ReturnToHub","Quit"};
            for(int i=0;i<5;i++)Button(panel.transform,hooks[i],en?eng[i]:ru[i],i==0?"primary":"secondary",60,220+i*74+(i>2?24:0),440);
            Label(panel.transform,"BackHint",en?"Esc — back":"Esc — вернуться",70,618,420,40,18,false,TextAnchor.MiddleCenter).color=Muted;return screen;
        }
        static GameObject SettingsCategory(string kind)
        {
            var root=RootObject("Category-"+kind,850,500);string title=kind=="Display"?"Экран":kind=="Audio"?"Звук":kind=="Controls"?"Управление":kind=="Game"?"Игра":"Доступность";Label(root.transform,"Title",title,0,0,820,58,32,true);
            if(kind=="Display") { Option(root.transform,0,"Разрешение",new[]{"1920 × 1080","1280 × 720"});Option(root.transform,1,"Режим экрана",new[]{"Без рамки","Полноэкранный","В окне"});Option(root.transform,2,"Качество графики",new[]{"Высокое","Среднее","Низкое"});ToggleRow(root.transform,3,"Вертикальная синхронизация",true);Option(root.transform,4,"Лимит кадров",new[]{"120 FPS","60 FPS","Без ограничения"});SliderRow(root.transform,5,"Яркость",.5f);SliderRow(root.transform,6,"Масштаб интерфейса",1);}
            if(kind=="Audio"){string[] names={"Общая громкость","Музыка","Эффекты","Голоса"};float[] v={.8f,.5f,.85f,.75f};for(int i=0;i<4;i++)SliderRow(root.transform,i,names[i],v[i]);ToggleRow(root.transform,4,"Звук в фоне",false);}
            if(kind=="Controls"){SliderRow(root.transform,0,"Чувствительность мыши",.55f);ToggleRow(root.transform,1,"Инверсия по вертикали",false);RowLabel(root.transform,2,"Переназначить клавиши");Place(Button(root.transform,"RebindKeys","Открыть"),490,164,330,48);RowLabel(root.transform,3,"Настройки геймпада");Place(Button(root.transform,"GamepadSettings","Открыть"),490,214,330,48);}
            if(kind=="Game"){Option(root.transform,0,"Язык интерфейса",new[]{"Русский","English"});ToggleRow(root.transform,1,"Субтитры",true);Option(root.transform,2,"Размер субтитров",new[]{"Средний","Крупный"});ToggleRow(root.transform,3,"Подсказки управления",true);}
            if(kind=="Accessibility"){SliderRow(root.transform,0,"Размер текста",1);ToggleRow(root.transform,1,"Сократить вспышки",true);SliderRow(root.transform,2,"Дрожание камеры",.2f);ToggleRow(root.transform,3,"Движение фона",false);Option(root.transform,4,"Контраст маркеров",new[]{"Высокий","Обычный"});}return root;
        }
        static void RowLabel(Transform parent,int row,string label){Label(parent,"Label-"+row,label,0,64+row*50,465,48,20);Image(parent,"Rule-"+row,"separator-h",820,12,0,108+row*50);}
        static void Place(Component component,float x,float y,float w,float h){var r=component.GetComponent<RectTransform>();r.anchorMin=r.anchorMax=new Vector2(0,1);r.pivot=new Vector2(0,1);r.anchoredPosition=new Vector2(x,-y);r.sizeDelta=new Vector2(w,h);}
        static void Option(Transform p,int row,string label,string[] options){RowLabel(p,row,label);Place(Dropdown(p,"Option-"+row,options),490,64+row*50,330,48);}
        static void ToggleRow(Transform p,int row,string label,bool value){RowLabel(p,row,label);Place(Switch(p,"Toggle-"+row,value),490,64+row*50,104,48);}
        static void SliderRow(Transform p,int row,string label,float value){RowLabel(p,row,label);Place(Slider(p,"Slider-"+row,value),490,64+row*50,320,48);}
        static GameObject SettingsScreen()
        {
            var screen=Screen("Settings","Настройки");var panel=screen.transform.GetChild(0);var content=new List<GameObject>();var nav=new List<Button>();string[] kinds={"Display","Audio","Controls","Game","Accessibility"};string[] names={"Экран","Звук","Управление","Игра","Доступность"};
            for(int i=0;i<5;i++){var c=SettingsCategory(kinds[i]);c.transform.SetParent(panel,false);Place(c.GetComponent<RectTransform>(),390,154,850,500);c.SetActive(i==0);content.Add(c);nav.Add(Button(panel,"Tab-"+kinds[i],names[i],"secondary",74,173+i*67,292));}
            for(int i=0;i<5;i++)for(int j=0;j<5;j++)UnityEventTools.AddBoolPersistentListener(nav[i].onClick,content[j].SetActive,i==j);
            Button(panel,"ResetCategory","По умолчанию","secondary",75,576,300);Button(panel,"Cancel","Отмена","secondary",840,576,180);Button(panel,"Apply","Применить","primary",1020,576,225);return screen;
        }
        static GameObject CoOpScreen()
        {
            var screen=Screen("LocalCoop","Совместная игра");var panel=screen.transform.GetChild(0);Label(panel,"ConnectionMode","Локальная сеть / Radmin VPN",90,132,1000,40,20).color=Muted;
            Label(panel,"PartyTitle","Экспедиция 2 / 4",90,190,480,48,28,true);var r1=FriendRow(panel,"Вы — хозяин","В экспедиции","online");Place(r1.GetComponent<RectTransform>(),85,250,510,80);r1.transform.Find("Invite").gameObject.SetActive(false);var r2=FriendRow(panel,"Луна","В экспедиции","online");Place(r2.GetComponent<RectTransform>(),85,335,510,80);r2.transform.Find("Invite").gameObject.SetActive(false);
            for(int i=0;i<2;i++){var slot=EmptySlot(panel);Place(slot.GetComponent<RectTransform>(),85,425+i*75,480,72);}
            Label(panel,"ShareTitle","Пригласить по адресу",650,190,570,48,28,true);Label(panel,"Endpoint","26.12.34.56:7777",650,245,570,48,24);Button(panel,"CopyAddress","Копировать адрес","primary",640,302,570);Label(panel,"ConnectionHelp","Подключитесь к одной сети Radmin VPN и передайте другу этот адрес.",650,375,550,90,20).color=Muted;
            var address=Field(panel,"JoinAddress","Адрес хозяина:порт");Place(address,640,475,570,64);Button(panel,"Join","Подключиться","secondary",640,546,570);return screen;
        }
        static GameObject FriendsScreen()
        {
            var screen=Screen("SteamFriends-Future","Друзья и приглашения");var panel=screen.transform.GetChild(0);Label(panel,"FutureProvider","Концепт будущей интеграции Steam",90,132,1100,40,20).color=Muted;
            var field=Field(panel,"SearchFriends","Поиск друзей");Place(field,90,190,750,64);Icon(panel,"search",792,206);
            var list=Scroll(panel,"FriendsList",770,310);Place(list,90,270,770,310);list.content.sizeDelta=new Vector2(0,270);
            string[] names={"Луна","Комета","Орбита"};string[] status={"В сети","В игре","Не в сети"};string[] state={"online","busy","offline"};for(int i=0;i<3;i++){var row=FriendRow(list.content,names[i],status[i],state[i]);Place(row.GetComponent<RectTransform>(),0,i*90,740,80);row.transform.Find("Invite").GetComponent<Button>().interactable=false;}
            Label(panel,"PartyTitle","Ваша экспедиция 1 / 4",900,200,330,80,26,true);Label(panel,"ProviderHint","Приглашения станут доступны после подключения Steamworks.",900,310,330,130,20).color=Muted;
            Button(panel,"AddSteamFriend","Добавить в друзья","secondary",880,485,350).interactable=false;Button(panel,"OpenSteam","Открыть Steam","secondary",880,556,350).interactable=false;return screen;
        }
        static GameObject Dialog(string title,string copy,string primary,string secondary,bool danger)
        {
            var root=Panel("dialog");root.name="Dialog";float w=root.GetComponent<RectTransform>().sizeDelta.x;Image(root.transform,"Ornament","header-ornament",w*.6f,36,w*.2f,26);
            Label(root.transform,"Title",title,60,83,w-120,90,32,true,TextAnchor.MiddleCenter);Label(root.transform,"Message",copy,65,176,w-130,90,21,false,TextAnchor.MiddleCenter).color=Muted;
            Button(root.transform,"Primary",primary,"primary",58,286,310);Button(root.transform,"Secondary",secondary,danger?"danger":"secondary",390,286,310);return root;
        }
        static void Save(GameObject go,string relative)
        {
            // Root pivots stay centered for easy drag-and-drop under an existing Canvas.
            var r=go.GetComponent<RectTransform>();r.anchorMin=r.anchorMax=new Vector2(.5f,.5f);r.pivot=new Vector2(.5f,.5f);r.anchoredPosition=Vector2.zero;
            var path=Root+"/Prefabs/"+relative+".prefab";PrefabUtility.SaveAsPrefabAsset(go,path);saved.Add(path);UnityEngine.Object.DestroyImmediate(go);
        }
        static void Verify()
        {
            foreach(string path in saved){var go=AssetDatabase.LoadAssetAtPath<GameObject>(path);if(!go)throw new Exception("Missing prefab: "+path);foreach(var t in go.GetComponentsInChildren<Transform>(true)){if(GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject)>0)throw new Exception("Missing script: "+path+"/"+t.name);}foreach(var label in go.GetComponentsInChildren<Text>(true))if(!label.font)throw new Exception("Missing font: "+path);foreach(var image in go.GetComponentsInChildren<Image>(true))if(!image.sprite)throw new Exception("Missing sprite: "+path);}
            File.WriteAllText(Docs+"/unity-verification.json",JsonUtility.ToJson(new Verification{unity=Application.unityVersion,sprites=sprites.Count,prefabs=saved.Count,missingReferences=0,verifiedPrefabs=saved.ToArray()},true));
        }
        [Serializable] sealed class Verification{public string unity;public int sprites,prefabs,missingReferences;public string[] verifiedPrefabs;}

        public static void BuildAndRender() { Build(); RenderPreviews(); }

        [MenuItem("Astral/UI/Render menu component previews")]
        public static void RenderPreviews()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                throw new InvalidOperationException("Preview rendering needs a graphics device; launch without -nographics");
            string folder=Docs+"/previews";Directory.CreateDirectory(folder);
            var scene=EditorSceneManager.NewPreviewScene();
            var cameraGO=new GameObject("KitPreviewCamera",typeof(Camera));SceneManager.MoveGameObjectToScene(cameraGO,scene);
            var camera=cameraGO.GetComponent<Camera>();camera.scene=scene;camera.orthographic=true;camera.orthographicSize=450;camera.transform.position=new Vector3(0,0,-10);camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color32(24,22,38,255);camera.cullingMask=1<<5;
            var canvasGO=new GameObject("KitPreviewCanvas",typeof(RectTransform),typeof(Canvas));SceneManager.MoveGameObjectToScene(canvasGO,scene);canvasGO.layer=5;
            var canvas=canvasGO.GetComponent<Canvas>();canvas.renderMode=RenderMode.WorldSpace;canvas.worldCamera=camera;canvas.GetComponent<RectTransform>().sizeDelta=new Vector2(1440,900);
            try
            {
                string[] names={"ESC-RU","ESC-EN","Settings","LocalCoop","SteamFriends-Future","Dialog-LeaveHost","Dialog-DisplayConfirm","Dialog-ConnectionError","Dialog-Invitation"};
                foreach(string name in names)
                {
                    var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(Root+"/Prefabs/Screens/"+name+".prefab");var instance=UnityEngine.Object.Instantiate(prefab,canvas.transform,false);foreach(var t in instance.GetComponentsInChildren<Transform>(true))t.gameObject.layer=5;
                    if(name=="Settings")
                    {
                        string[] cats={"Display","Audio","Controls","Game","Accessibility"};
                        foreach(string cat in cats){foreach(var t in instance.GetComponentsInChildren<RectTransform>(true))if(t.name.StartsWith("Category-",StringComparison.Ordinal))t.gameObject.SetActive(t.name=="Category-"+cat);Capture(camera,folder+"/Settings-"+cat+"-1440.png",1440,900);}
                        Capture(camera,folder+"/Settings-Accessibility-1280.png",1280,720);
                        Capture(camera,folder+"/Settings-Accessibility-1920.png",1920,1080);
                    }
                    else Capture(camera,folder+"/"+name+"-1440.png",1440,900);
                    UnityEngine.Object.DestroyImmediate(instance);
                }
            }
            finally {EditorSceneManager.ClosePreviewScene(scene);}
            Debug.Log("ASTRAL MENU KIT PREVIEWS PASSED: "+folder);
        }
        static void Capture(Camera camera,string path,int w,int h)
        {
            camera.aspect=w/(float)h;camera.orthographicSize=450;Canvas.ForceUpdateCanvases();
            var rt=new RenderTexture(w,h,24,RenderTextureFormat.ARGB32);rt.Create();var old=RenderTexture.active;camera.targetTexture=rt;
            var bitmap=new Texture2D(w,h,TextureFormat.RGBA32,false);
            try{camera.Render();RenderTexture.active=rt;bitmap.ReadPixels(new Rect(0,0,w,h),0,0);bitmap.Apply();File.WriteAllBytes(path,bitmap.EncodeToPNG());}
            finally{RenderTexture.active=old;camera.targetTexture=null;UnityEngine.Object.DestroyImmediate(bitmap);rt.Release();UnityEngine.Object.DestroyImmediate(rt);}
        }
    }
}
