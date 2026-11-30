using System.Collections.Generic;
using Core.States;
using UnityEditor;

namespace Core.Editor.States
{
    [CustomEditor(typeof(GameStateDefinition), true)]
    public class GameStateDefinitionEditor : UnityEditor.Editor
    {
        private readonly List<string> _problems = new();

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            DrawPropertiesExcluding(serializedObject, "_modules");
            ModuleListGUI.Draw(serializedObject.FindProperty("_modules"), typeof(GameStateModule), "Modules");
            serializedObject.ApplyModifiedProperties();

            _problems.Clear();
            ((GameStateDefinition)target).Editor_CollectProblems(_problems);
            DrawProblems(_problems);
        }

        internal static void DrawProblems(List<string> problems)
        {
            if (problems.Count == 0)
                return;

            EditorGUILayout.Space();
            EditorGUILayout.HelpBox(string.Join("\n", problems), MessageType.Warning);
        }
    }

    [CustomEditor(typeof(GameStatesConfig), true)]
    public class GameStatesConfigEditor : UnityEditor.Editor
    {
        private readonly List<string> _problems = new();

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            DrawPropertiesExcluding(serializedObject, "_modules");
            ModuleListGUI.Draw(serializedObject.FindProperty("_modules"), typeof(GameStatesConfigModule), "Modules");
            serializedObject.ApplyModifiedProperties();

            _problems.Clear();
            ((GameStatesConfig)target).Editor_CollectProblems(_problems);
            GameStateDefinitionEditor.DrawProblems(_problems);
        }
    }
}
