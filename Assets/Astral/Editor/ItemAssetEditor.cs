using UnityEditor;
using UnityEngine;

namespace Astral.Editor
{
    [CustomEditor(typeof(StarAsset))]
    public sealed class ItemAssetEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            serializedObject.Update();var spec=serializedObject.FindProperty("Spec");
            foreach(string name in new[]{"Id","Name","Kind","Rarity","Radius"}) EditorGUILayout.PropertyField(spec.FindPropertyRelative(name));
            bool planet=spec.FindPropertyRelative("Kind").enumValueIndex==1;
            if(planet) EditorGUILayout.PropertyField(spec.FindPropertyRelative("Planet"),true);
            else foreach(string name in new[]{"Attribute","Power","Ports","FieldExpansion"}) EditorGUILayout.PropertyField(spec.FindPropertyRelative(name));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("Tint"));EditorGUILayout.PropertyField(serializedObject.FindProperty("Description"));
            serializedObject.ApplyModifiedProperties();
            EditorGUILayout.HelpBox(planet ? "Для питания нужны звёзды из рецепта. Планетам-связкам также нужен подходящий сосед." :
                "За каждую питаемую планету остаётся 60% вклада. Лучшая напрямую связанная звезда I / II / III / IV повышает эту долю до 70 / 80 / 90 / 100%.",MessageType.Info);
        }
    }
}
