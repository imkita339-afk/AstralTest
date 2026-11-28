using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Astral.Editor
{
    public sealed class MovementWorkbenchWindow : EditorWindow
    {
        GameCatalog catalog;
        UnityEditor.Editor editor;
        Object selected;
        Vector2 scroll;
        [MenuItem("Astral/5. Movement, trail and foot IK")]
        static void Open() { GetWindow<MovementWorkbenchWindow>("Мувмент и IK").minSize=new Vector2(560,550); }
        void OnEnable() { catalog=AssetDatabase.LoadAssetAtPath<GameCatalog>(PrototypeSetup.CatalogPath); }
        void OnDisable() { if(editor) DestroyImmediate(editor); }
        void OnGUI()
        {
            if(!catalog) { EditorGUILayout.HelpBox("Создайте каталог через Astral Setup.",MessageType.Info);return; }
            EditorGUILayout.LabelField("Мувмент · шлейф · постановка лапок",EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("Базовые скорости и высота прыжка — в GameCatalog. Здесь редактируются ускорения, инерция, IK и эффекты камеры. Остановите Play перед сохранением баланса.",MessageType.Info);
            EditorGUILayout.BeginHorizontal();
            if(GUILayout.Button("Физика и камера")) Select(catalog.Movement);
            if(GUILayout.Button("Foot IK")) Select(catalog.FootIK);
            if(GUILayout.Button("Шлейф героя")) Select(catalog.HeroAppearance);
            EditorGUILayout.EndHorizontal();
            if(!selected) Select(catalog.Movement);
            scroll=EditorGUILayout.BeginScrollView(scroll);
            if(editor) editor.OnInspectorGUI();
            EditorGUILayout.EndScrollView();
            EditorGUILayout.HelpBox("У заготовки Enemy.prefab уже есть ProceduralFootIK. Для модели назначьте Feet, а для скелета — ещё UpperLeg, LowerLeg и Pole. Для четвероногих задайте две диагональные группы 0 / 1.",MessageType.None);
            if(GUILayout.Button("Подготовить IK на выбранной модели")) PrepareSelectedRig();
            if(GUILayout.Button("Запустить 64 проверки движения / IK / эффектов")) MovementVerification.Run();
        }
        void Select(Object value)
        {
            selected=value;if(editor) DestroyImmediate(editor);
            if(value) editor=UnityEditor.Editor.CreateEditor(value);
        }
        [MenuItem("GameObject/Astral/Prepare foot IK",false,30)]
        static void PrepareSelectedRig()
        {
            var root=Selection.activeGameObject;if(!root) { Debug.LogWarning("Astral: выберите корень модели.");return; }
            var catalog=AssetDatabase.LoadAssetAtPath<GameCatalog>(PrototypeSetup.CatalogPath);
            var ik=root.GetComponent<ProceduralFootIK>() ?? Undo.AddComponent<ProceduralFootIK>(root);
            Undo.RecordObject(ik,"Prepare foot IK");ik.Root=root.transform;ik.Profile=catalog.FootIK;
            if(ik.Feet==null || ik.Feet.Length==0)
            {
                var candidates=root.GetComponentsInChildren<Transform>(true).Where(t=>
                {
                    string name=t.name.ToLowerInvariant();
                    return name=="leftfoot" || name=="rightfoot" || name=="foot_l" || name=="foot_r" || name.StartsWith("floating foot ");
                }).ToArray();
                ik.Feet=candidates.Select((foot,index)=>new FootRig{Foot=foot,Home=root.transform.InverseTransformPoint(foot.position),StepGroup=index%2}).ToArray();
            }
            EditorUtility.SetDirty(ik);Selection.activeObject=ik;
            Debug.Log("Astral: IK подготовлен. Проверьте стопы, Home и группы шага; кости и Pole назначаются вручную для конкретного скелета.",ik);
        }
    }
}
