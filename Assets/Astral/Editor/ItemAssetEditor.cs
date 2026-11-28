using Astral.Core;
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
            var item=(StarAsset)target;
            EditorGUILayout.HelpBox(planet ? "Планета работает только при выполненных требованиях текущими связями." :
                $"Каждая прямая связь с планетой оставляет {StarProgression.RetainedPercentPerPlanet(item.Spec)}% от оставшегося вклада звезды.",MessageType.Info);
        }
    }
}
