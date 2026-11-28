using Astral.Core;
using UnityEditor;
using UnityEngine;

namespace Astral.Editor
{
    public sealed class HeroWorkbenchWindow : EditorWindow
    {
        HeroAppearanceAsset appearance;
        HeroPortraitRig rig;
        float speed;
        float yaw;
        bool planetActive;
        AttributeKind attribute=AttributeKind.Lux;
        [MenuItem("Astral/4. Hero — appearance and motion")]
        static void Open() { GetWindow<HeroWorkbenchWindow>("Облик героя").minSize=new Vector2(580,680); }
        void OnEnable()
        {
            var catalog=AssetDatabase.LoadAssetAtPath<GameCatalog>(PrototypeSetup.CatalogPath);
            if(catalog) appearance=catalog.HeroAppearance;
            EditorApplication.update+=Repaint;
        }
        void OnDisable() { EditorApplication.update-=Repaint;rig?.Dispose();rig=null; }
        void OnGUI()
        {
            var selected=(HeroAppearanceAsset)EditorGUILayout.ObjectField("Облик героя",appearance,typeof(HeroAppearanceAsset),false);
            if(selected!=appearance) { rig?.Dispose();rig=null;appearance=selected; }
            if(!appearance) { EditorGUILayout.HelpBox("Запусти Astral > 1. Create missing prototype assets.",MessageType.Info);return; }
            EditorGUILayout.Space(8);
            speed=EditorGUILayout.Slider("Скорость, м/с",speed,0,10);
            attribute=(AttributeKind)EditorGUILayout.EnumPopup("Преобладающий атрибут",attribute);
            planetActive=EditorGUILayout.Toggle("Есть активная планета",planetActive);
            yaw=EditorGUILayout.Slider("Поворот героя",yaw,-180,180);
            if(rig==null) rig=new HeroPortraitRig(appearance);
            rig.Visual.PreviewAccent=new HeroBuildAccent(attribute,planetActive);
            rig.Visual.PreviewSpeed=speed;
            rig.Render((float)EditorApplication.timeSinceStartup,yaw);
            float side=Mathf.Min(position.width-24,position.height-192);
            Rect rect=GUILayoutUtility.GetRect(side,side,GUILayout.ExpandWidth(true));
            EditorGUI.DrawRect(rect,new Color(.017f,.025f,.045f));GUI.DrawTexture(rect,rig.Texture,ScaleMode.ScaleToFit,true);
            if(GUILayout.Button("Редактировать материалы и эффекты")) Selection.activeObject=appearance;
            if(GUILayout.Button("Сохранить и проверить позы")) HeroCharacterVerification.RenderAndCheck();
        }
    }
}
