using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Astral
{
    public sealed partial class AstralMenu
    {
        static readonly Color Parchment = new Color32(249, 235, 211, 255);
        static readonly Color Brass = new Color32(229, 188, 132, 255);
        static readonly Color Starlight = new Color32(214, 218, 234, 255);
        RawImage titleBackdrop, travelBackdrop;
        Material titlePaint, travelPaint;
        TowerMenuPainting livingTitle;
        CanvasGroup travelCurtain;
        RectTransform travelFill, travelDial;
        Text destination, passage, loadStage, loadPercent;
        float coveredAt, releaseAt;
        int shownRevision;
        const float CurtainIn = .22f, CurtainOut = .34f;
        internal bool TravelVisible => travelCurtain && travelCurtain.gameObject.activeSelf;
        internal bool TravelCovered => TravelVisible && travelCurtain.alpha >= .999f;

        void CreateTitleBackdrop(Transform parent)
        {
            titleBackdrop = Backdrop(parent, "Башня", "Title", out titlePaint, false);
            livingTitle = TowerMenuPainting.Create(titleBackdrop);
        }

        RawImage Backdrop(Transform parent, string name, string painting, out Material material, bool loading)
        {
            var rect = Rect(parent, name, 0, 0, 0, 0);
            Stretch(rect);
            var image = rect.gameObject.AddComponent<RawImage>();
            image.raycastTarget = false;
            image.texture = Resources.Load<Texture2D>("UI/Expedition/" + painting);
            var shader = Resources.Load<Shader>("UI/Expedition/Backdrop");
            material = shader && shader.isSupported ? new Material(shader) : null;
            if (material)
            {
                material.SetFloat("_Loading", loading ? 1 : 0);
                image.material = material;
            }
            return image;
        }

        void UpdateBackdropMotion(bool reduced)
        {
            if (IsOpen && livingTitle) livingTitle.Animate(reduced);
            else if (IsOpen && titlePaint) titlePaint.SetFloat(ClockId, reduced ? 0 : nebulaClock);
            if (TravelVisible && travelPaint) travelPaint.SetFloat(ClockId, reduced ? 0 : nebulaClock);
        }

        void DisposeBackdrops()
        {
            if (titlePaint) Destroy(titlePaint);
            if (travelPaint) Destroy(travelPaint);
        }

        void Main()
        {
            var title = Label(page, "Title", "A\u2009S\u2009T\u2009R\u2009A\u2009L", 70, 141, 730, 156, 113, true);
            title.color = Parchment;
            Rule(page, "Линия названия", 82, 302, 345, 1.5f, new Color(.86f,.73f,.56f,.6f));
            Mark(page, 427, 297, 12, Brass);
            TitleChoice("Start", "Начать экспедицию", 350, () => Session.StartSolo());
            TitleChoice("StartEndless", "Бесконечный забег", 417, () => Session.StartSolo(RunMode.Endless));
            TitleChoice("Coop", "Совместная игра", 484, OpenCoop);
            TitleChoice("Settings", "Настройки", 569, OpenSettings);
            TitleChoice("Quit", "Выйти из игры", 636, () => ConfirmExit(true));
            status = Label(page, "Status", Session.Status, 83, 714, 640, 64, 18);
            status.color = Parchment;
            Label(page, "Navigation", "↑ ↓   Выбор       Enter   Подтвердить", 83, 813, 600, 40, 17).color = Starlight;
        }

        void TitleChoice(string name, string caption, float y, System.Action action)
        {
            var rect = Rect(page, name, 74, y, 465, 62);
            var hit = rect.gameObject.AddComponent<Image>();
            hit.color = Color.clear;
            var button = rect.gameObject.AddComponent<TitleMenuChoice>();
            var label = Label(rect, "Label", caption, 33, 0, 425, 62, 29);
            label.color = Color.white;
            var shadow = label.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(.05f,.03f,.08f,.75f);
            shadow.effectDistance = new Vector2(0,-1.25f);
            var mark = Mark(rect, 5, 23, 16, Brass);
            button.Configure(label, mark, Starlight, Parchment);
            button.onClick.AddListener(() => action());
        }

        static Image Rule(Transform parent, string name, float x, float y, float width, float height, Color color)
        {
            var image = Rect(parent, name, x, y, width, height).gameObject.AddComponent<Image>();
            image.raycastTarget = false;
            image.color = color;
            return image;
        }

        static OrbitMark Mark(Transform parent, float x, float y, float size, Color tint, bool orbits = false)
        {
            var mark = Rect(parent, "Звезда", x, y, size, size).gameObject.AddComponent<OrbitMark>();
            mark.raycastTarget = false;
            mark.color = tint;
            mark.Orbits = orbits;
            return mark;
        }

        void CreateTravelScreen()
        {
            var root = new GameObject("Переход между этажами", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup), typeof(GraphicRaycaster));
            root.transform.SetParent(transform, false);
            var cover = root.GetComponent<Canvas>();
            cover.renderMode = RenderMode.ScreenSpaceOverlay;
            cover.sortingOrder = 200;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1440, 900);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            travelCurtain = root.GetComponent<CanvasGroup>();
            travelBackdrop = Backdrop(root.transform, "Пейзаж локации", "Title", out travelPaint, true);
            travelBackdrop.raycastTarget = true;
            var safe = Rect(root.transform, "Пункт назначения", 0, 0, 1440, 900);
            safe.anchorMin = safe.anchorMax = safe.pivot = new Vector2(.5f, .5f);
            safe.anchoredPosition = Vector2.zero;
            destination = Label(safe, "Location", "", 73, 565, 1294, 117, 78, true);
            destination.color = Parchment;
            passage = Label(safe, "Passage", "", 80, 680, 1200, 48, 25);
            passage.color = Starlight;
            travelDial = Mark(safe, 76, 764, 40, Brass, true).rectTransform;
            travelDial.pivot = new Vector2(.5f, .5f);
            travelDial.anchoredPosition = new Vector2(96, -784);
            loadStage = Label(safe, "LoadStage", "", 130, 761, 760, 46, 20);
            loadStage.color = Starlight;
            loadPercent = Label(safe, "Progress", "", 1190, 761, 172, 46, 21, false, TextAnchor.MiddleRight);
            loadPercent.color = Parchment;
            Rule(safe, "Маршрут", 80, 821, 1280, 2, new Color(.72f,.73f,.82f,.34f));
            travelFill = Rule(safe, "Пройдено", 80, 820, 0, 4, Brass).rectTransform;
        }

        internal void BeginTravel(RunFloorState floor)
        {
            if (!canvas || (shownRevision == floor.Revision && TravelVisible)) return;
            bool alreadyCovered = TravelCovered;
            if (!travelCurtain) CreateTravelScreen();
            shownRevision = floor.Revision;
            coveredAt = Time.unscaledTime + (alreadyCovered ? 0 : CurtainIn);
            releaseAt = -1;
            travelCurtain.gameObject.SetActive(true);
            travelCurtain.alpha = alreadyCovered ? 1 : 0;
            travelFill.sizeDelta = new Vector2(0, 4);
            travelBackdrop.texture = Resources.Load<Texture2D>("UI/Expedition/" + floor.Biome) ?? titleBackdrop.texture;
            destination.text = Session.Catalog.Biome(floor.Biome).DisplayName;
            string route = floor.GlobalFloor == 1 ? "Начало экспедиции" : floor.LocalFloor == 1 ? "Переход через портал" : "Подъём на лифте";
            passage.text = "Этаж " + floor.GlobalFloor + "   ·   " + route;
            loadStage.text = "Прокладываем маршрут";
            loadPercent.text = "0 %";
            if (IsOpen)
            {
                canvasTransition.Group.interactable = canvasTransition.Group.blocksRaycasts = false;
                if (EventSystem.current) EventSystem.current.SetSelectedGameObject(null);
                hud.SetPauseOpen(false);
            }
        }

        void UpdateTravel()
        {
            var run = RunDirector.Instance;
            if (!Session.Connected || !run || !run.IsSpawned)
            {
                if (TravelVisible) travelCurtain.gameObject.SetActive(false);
                shownRevision = 0;
                return;
            }
            var floor = run.Floor.Value;
            if (floor.Revision > 0 && floor.Revision != shownRevision) BeginTravel(floor);
            if (!TravelVisible) return;
            var world = SectorWorld.Instance;
            float now = Time.unscaledTime;
            float progress = world ? world.BuildProgress : 0;
            bool ready = !RunDirector.WaitingForFloor && AstralPlayer.Local;
            if (ready && releaseAt < 0) releaseAt = Mathf.Max(now, coveredAt + .18f);
            travelCurtain.alpha = releaseAt >= 0 && now >= releaseAt
                ? 1 - Mathf.SmoothStep(0, 1, (now - releaseAt) / CurtainOut)
                : Mathf.SmoothStep(0, 1, 1 - (coveredAt - now) / CurtainIn);
            if (TravelCovered && IsOpen) HideMenu(true);
            if (!Session.ReducedEffects) travelDial.localRotation = Quaternion.Euler(0, 0, -nebulaClock * 32);
            else travelDial.localRotation = Quaternion.identity;
            loadStage.text = ready ? "Локация готова" : world && world.IsBuilding ? world.BuildLabel : "Ожидаем экспедицию";
            loadPercent.text = Mathf.FloorToInt(progress * 100) + " %";
            travelFill.sizeDelta = new Vector2(1280 * progress, 4);
            if (releaseAt >= 0 && now >= releaseAt + CurtainOut) travelCurtain.gameObject.SetActive(false);
        }
    }

    // Keep a generous invisible pointer target and the same focus treatment for mouse and keyboard.
    sealed class TitleMenuChoice : Button
    {
        Text caption;
        Graphic marker;
        Color idle, active;
        public void Configure(Text text, Graphic star, Color normal, Color focused)
        {
            caption = text; marker = star; idle = normal; active = focused;
            transition = Transition.None;
            DoStateTransition(currentSelectionState, true);
        }
        protected override void DoStateTransition(SelectionState state, bool instant)
        {
            if (!caption) return;
            bool focus = state == SelectionState.Selected || state == SelectionState.Highlighted || state == SelectionState.Pressed;
            float time = instant || (AstralSession.Instance && AstralSession.Instance.ReducedEffects) ? 0 : .12f;
            caption.CrossFadeColor(focus ? active : idle, time, true, true);
            marker.CrossFadeAlpha(focus ? 1 : 0, time, true);
        }
    }
}
