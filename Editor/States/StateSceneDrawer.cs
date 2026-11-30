using Core.States;
using UnityEditor;
using UnityEngine;

namespace Core.Editor.States
{
    /// <summary>Shows the field that matches the scene's source: an Addressable reference, or a scene asset picker
    /// that stores the scene path.</summary>
    [CustomPropertyDrawer(typeof(StateScene))]
    public class StateSceneDrawer : PropertyDrawer
    {
        private const float SPACING = 2f;

        public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
        {
            var source = property.FindPropertyRelative("_source");
            var second = source.enumValueIndex == (int)StateSceneSource.Addressable
                ? EditorGUI.GetPropertyHeight(property.FindPropertyRelative("_addressable"), true)
                : EditorGUIUtility.singleLineHeight;
            return EditorGUIUtility.singleLineHeight + SPACING + second;
        }

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            EditorGUI.BeginProperty(position, label, property);

            var source = property.FindPropertyRelative("_source");
            var line = new Rect(position.x, position.y, position.width, EditorGUIUtility.singleLineHeight);
            EditorGUI.PropertyField(line, source, label);

            EditorGUI.indentLevel++;
            line.y += EditorGUIUtility.singleLineHeight + SPACING;
            if (source.enumValueIndex == (int)StateSceneSource.Addressable)
            {
                var addressable = property.FindPropertyRelative("_addressable");
                line.height = EditorGUI.GetPropertyHeight(addressable, true);
                EditorGUI.PropertyField(line, addressable, new GUIContent("Scene"), true);
            }
            else
            {
                var path = property.FindPropertyRelative("_scenePath");
                var current = string.IsNullOrEmpty(path.stringValue)
                    ? null
                    : AssetDatabase.LoadAssetAtPath<SceneAsset>(path.stringValue);

                EditorGUI.BeginChangeCheck();
                var picked = (SceneAsset)EditorGUI.ObjectField(line,
                    new GUIContent("Scene", "Must be in Build Settings. Stored as a path"), current, typeof(SceneAsset), false);
                if (EditorGUI.EndChangeCheck())
                    path.stringValue = picked != null ? AssetDatabase.GetAssetPath(picked) : string.Empty;
            }

            EditorGUI.indentLevel--;
            EditorGUI.EndProperty();
        }
    }
}
