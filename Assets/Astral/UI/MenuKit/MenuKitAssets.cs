using UnityEngine;

namespace Astral.MenuKit
{
    // Direct references keep the original artwork and reusable controls in player builds.
    public sealed class MenuKitAssets : ScriptableObject
    {
        public Font Body, Heading;
        public GameObject EscPanel, MainPanel, DialogPanel;
        public GameObject Primary, Secondary, Danger, Field, Dropdown, Toggle, Slider;
        public Sprite Scrim, Separator, Ornament, SelectedRow;
    }
}
