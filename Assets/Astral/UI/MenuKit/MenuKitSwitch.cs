using UnityEngine;
using UnityEngine.UI;

namespace Astral.MenuKit
{
    // Visual adapter only. Settings values are owned by the game's settings service.
    [RequireComponent(typeof(Toggle))]
    public sealed class MenuKitSwitch : MonoBehaviour
    {
        public Image track;
        public Image thumb;
        public Sprite offSprite, onSprite, disabledSprite;
        Toggle toggle;
        bool previousValue, previousInteractable;

        void OnEnable()
        {
            toggle = GetComponent<Toggle>();
            toggle.onValueChanged.AddListener(RefreshValue);
            Refresh();
        }

        void OnDisable()
        {
            if (toggle) toggle.onValueChanged.RemoveListener(RefreshValue);
        }

        void LateUpdate()
        {
            if (toggle && (previousValue != toggle.isOn || previousInteractable != toggle.IsInteractable())) Refresh();
        }

        void RefreshValue(bool value) => Refresh();

        void Refresh()
        {
            if (!toggle || !track || !thumb) return;
            previousValue = toggle.isOn;
            previousInteractable = toggle.IsInteractable();
            track.sprite = previousInteractable ? (previousValue ? onSprite : offSprite) : disabledSprite;
            thumb.color = previousInteractable ? Color.white : new Color(1, 1, 1, .4f);
            var rect = thumb.rectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(previousValue ? 1 : 0, .5f);
            rect.anchoredPosition = new Vector2(previousValue ? -28 : 28, 0);
        }
    }
}
