using System;
using UnityEditor;
using UnityEngine;

namespace Core.Editor.States
{
    /// <summary>Draws a <c>[SerializeReference]</c> list of modules with an "Add module" menu that lists every
    /// non-abstract subclass of the base type. Used by the state definition and config inspectors.</summary>
    public static class ModuleListGUI
    {
        public static void Draw(SerializedProperty list, Type baseType, string title)
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField(title, EditorStyles.boldLabel);

            if (list.arraySize == 0)
                EditorGUILayout.LabelField("No modules.", EditorStyles.miniLabel);

            for (int i = 0; i < list.arraySize; i++)
            {
                var element = list.GetArrayElementAtIndex(i);
                var value = element.managedReferenceValue;
                var typeName = value != null
                    ? ObjectNames.NicifyVariableName(value.GetType().Name)
                    : $"Missing type ({element.managedReferenceFullTypename})";

                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        EditorGUILayout.LabelField(typeName, EditorStyles.boldLabel);
                        if (GUILayout.Button("Remove", GUILayout.Width(70)))
                        {
                            list.DeleteArrayElementAtIndex(i);
                            break;
                        }
                    }

                    DrawChildren(element);
                }
            }

            if (GUILayout.Button("Add module"))
                ShowAddMenu(list, baseType);
        }

        private static void DrawChildren(SerializedProperty element)
        {
            var end = element.GetEndProperty();
            var child = element.Copy();
            EditorGUI.indentLevel++;
            if (child.NextVisible(true))
            {
                do
                {
                    if (SerializedProperty.EqualContents(child, end))
                        break;

                    EditorGUILayout.PropertyField(child, true);
                } while (child.NextVisible(false));
            }

            EditorGUI.indentLevel--;
        }

        private static void ShowAddMenu(SerializedProperty list, Type baseType)
        {
            var menu = new GenericMenu();
            foreach (var type in TypeCache.GetTypesDerivedFrom(baseType))
            {
                if (type.IsAbstract || type.IsGenericTypeDefinition || type.GetConstructor(Type.EmptyTypes) == null)
                    continue;

                var moduleType = type;
                menu.AddItem(new GUIContent(ObjectNames.NicifyVariableName(type.Name)), false, () =>
                {
                    var serializedObject = list.serializedObject;
                    serializedObject.Update();
                    list.arraySize++;
                    list.GetArrayElementAtIndex(list.arraySize - 1).managedReferenceValue =
                        Activator.CreateInstance(moduleType);
                    serializedObject.ApplyModifiedProperties();
                });
            }

            if (menu.GetItemCount() == 0)
                menu.AddDisabledItem(new GUIContent("No module types found (installed packages add them)"));

            menu.ShowAsContext();
        }
    }
}
