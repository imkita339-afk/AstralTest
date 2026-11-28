using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using Astral.MenuKit;

namespace Astral.Editor.MenuKit
{
    public sealed class MenuRuntimeAssets : IPreprocessBuildWithReport
    {
        public int callbackOrder => 0;
        public void OnPreprocessBuild(BuildReport report) => Prepare();

        [MenuItem("Astral/UI/Connect menu artwork to game")]
        public static void Prepare()
        {
            const string root = MenuKitBuilder.Root;
            const string path = "Assets/Astral/Resources/UI/MenuKit.asset";
            var assets = AssetDatabase.LoadAssetAtPath<MenuKitAssets>(path);
            if (!assets) { assets = ScriptableObject.CreateInstance<MenuKitAssets>(); AssetDatabase.CreateAsset(assets, path); }
            assets.Body = AssetDatabase.LoadAssetAtPath<Font>(root + "/Fonts/GolosText-Regular.ttf");
            assets.Heading = AssetDatabase.LoadAssetAtPath<Font>(root + "/Fonts/Lora-SemiBold.ttf");
            assets.EscPanel = Prefab("Panels/Panel-esc"); assets.MainPanel = Prefab("Panels/Panel-main"); assets.DialogPanel = Prefab("Panels/Panel-dialog");
            assets.Primary = Prefab("Controls/Button-primary"); assets.Secondary = Prefab("Controls/Button-secondary"); assets.Danger = Prefab("Controls/Button-danger");
            assets.Field = Prefab("Controls/AddressInput"); assets.Dropdown = Prefab("Controls/Dropdown"); assets.Toggle = Prefab("Controls/ToggleSwitch"); assets.Slider = Prefab("Controls/Slider");
            assets.Scrim = Sprite("utility/scrim"); assets.Separator = Sprite("decor/separator-h"); assets.Ornament = Sprite("decor/header-ornament"); assets.SelectedRow = Sprite("controls/row-selected");
            EditorUtility.SetDirty(assets); AssetDatabase.SaveAssets();
            Debug.Log("Astral: original menu artwork connected to runtime.");
        }
        static GameObject Prefab(string name)
        {
            var result = AssetDatabase.LoadAssetAtPath<GameObject>(MenuKitBuilder.Root + "/Prefabs/" + name + ".prefab");
            if (!result) throw new BuildFailedException("Missing menu prefab: " + name);
            return result;
        }
        static Sprite Sprite(string name) => AssetDatabase.LoadAssetAtPath<Sprite>(MenuKitBuilder.Root + "/Sprites/" + name + ".png");
    }
}
