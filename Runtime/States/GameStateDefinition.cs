using System;
using System.Collections.Generic;
using Core.Utilities;
using UI;
using UnityEngine;
using Zenject;

namespace Core.States
{
    /// <summary>
    /// One game state: its controllers (installers), optional scenes, entry view, declared transitions and modules.
    /// It holds no direct references to heavy assets. Listed in a <see cref="GameStatesConfig"/>.
    /// </summary>
    /// <remarks>
    /// Prefabs and scenes never reference these assets; code asks for a state change by <see cref="Id"/> or gets the
    /// definition from the container (see the Game States design, §7.1).
    /// </remarks>
    [SingleInstanceAsset]
    [CreateAssetMenu(fileName = "Game State", menuName = "Game States/State", order = 0)]
    public class GameStateDefinition : ScriptableObject
    {
        [Tooltip("Stable id used in code, saves, logs and the states graph. Filled with the asset name when empty; doesn't follow renames")]
        [SerializeField] private string _id;

        [Header("Controllers")]
        [Tooltip("Installed into the state's container when it is entered")]
        [SerializeField] private ScriptableObjectInstaller[] _installers = Array.Empty<ScriptableObjectInstaller>();
        [Tooltip("Instantiated under the state's root and installed when it is entered; destroyed on exit")]
        [SerializeField] private MonoInstaller[] _installerPrefabs = Array.Empty<MonoInstaller>();

        [Header("Scenes")]
        [Tooltip("Optional. The first scene replaces the loaded scenes and becomes active; the others load additively")]
        [SerializeField] private List<StateScene> _scenes = new();

        [Header("Views")]
        [Tooltip("Shown when the state finishes entering (optional)")]
        [SerializeField] private TypeReference<IView> _entryView = new();

        [Header("Transitions")]
        [Tooltip("Outgoing transitions, one per target state")]
        [SerializeField] private List<GameStateTransition> _transitions = new();

        [SerializeReference] private List<GameStateModule> _modules = new();

        /// <summary>Stable id. Falls back to the asset name when the field is empty.</summary>
        public string Id => string.IsNullOrEmpty(_id) ? name : _id;

        public IReadOnlyList<ScriptableObjectInstaller> Installers => _installers;
        public IReadOnlyList<MonoInstaller> InstallerPrefabs => _installerPrefabs;
        public IReadOnlyList<StateScene> Scenes => _scenes;
        /// <summary>The entry view type, or null.</summary>
        public Type EntryView => _entryView != null && _entryView.IsSet ? _entryView.Get() : null;
        public IReadOnlyList<GameStateTransition> Transitions => _transitions;
        public IReadOnlyList<GameStateModule> Modules => _modules;

        /// <summary>The first module of type <typeparamref name="T"/>, or null.</summary>
        public T GetModule<T>() where T : GameStateModule
        {
            foreach (var module in _modules)
            {
                if (module is T typed)
                    return typed;
            }

            return null;
        }

        /// <summary>The declared transition to <paramref name="target"/>, or null.</summary>
        public GameStateTransition GetTransition(GameStateDefinition target)
        {
            if (target == null)
                return null;

            foreach (var transition in _transitions)
            {
                if (transition != null && transition.Target == target)
                    return transition;
            }

            return null;
        }

        public override string ToString() => Id;

        #region Building in code

        /// <summary>Creates a definition in code (tests, generated states). Not saved as an asset.</summary>
        public static GameStateDefinition Create(string id)
        {
            var definition = CreateInstance<GameStateDefinition>();
            definition.name = id;
            definition._id = id;
            definition.hideFlags = HideFlags.DontSave;
            return definition;
        }

        public GameStateDefinition WithInstallers(params ScriptableObjectInstaller[] installers)
        {
            _installers = installers ?? Array.Empty<ScriptableObjectInstaller>();
            return this;
        }

        public GameStateDefinition WithInstallerPrefabs(params MonoInstaller[] prefabs)
        {
            _installerPrefabs = prefabs ?? Array.Empty<MonoInstaller>();
            return this;
        }

        public GameStateDefinition WithScenes(params StateScene[] scenes)
        {
            _scenes = new List<StateScene>(scenes ?? Array.Empty<StateScene>());
            return this;
        }

        public GameStateDefinition WithEntryView(Type viewType)
        {
            _entryView = new TypeReference<IView>(viewType);
            return this;
        }

        public GameStateDefinition WithTransitions(params GameStateTransition[] transitions)
        {
            _transitions = new List<GameStateTransition>(transitions ?? Array.Empty<GameStateTransition>());
            return this;
        }

        public GameStateDefinition WithModules(params GameStateModule[] modules)
        {
            _modules = new List<GameStateModule>(modules ?? Array.Empty<GameStateModule>());
            return this;
        }

        #endregion

#if UNITY_EDITOR
        protected virtual void Reset() => _id = name;

        protected virtual void OnValidate()
        {
            _modules ??= new List<GameStateModule>();
            _modules.RemoveAll(m => m == null);
        }

        /// <summary>Problems with this definition (empty scenes, missing transition targets, unknown types), for the
        /// inspector and the states graph.</summary>
        public void Editor_CollectProblems(List<string> problems)
        {
            for (int i = 0; i < _scenes.Count; i++)
            {
                var scene = _scenes[i];
                if (scene == null || scene.IsSet == false)
                {
                    problems.Add($"Scene {i} is empty.");
                    continue;
                }

                if (scene.Source == StateSceneSource.Addressable)
                {
                    if (scene.Addressable.editorAsset is not UnityEditor.SceneAsset)
                        problems.Add($"Scene {i} is not a scene asset.");
                }
                else if (Array.Exists(UnityEditor.EditorBuildSettings.scenes,
                             s => s.enabled && s.path == scene.ScenePath) == false)
                {
                    problems.Add($"Scene {i} ({scene.SceneName}) is not enabled in Build Settings.");
                }
            }

            for (int i = 0; i < _installers.Length; i++)
            {
                if (_installers[i] == null)
                    problems.Add($"Installer {i} is missing.");
            }

            for (int i = 0; i < _installerPrefabs.Length; i++)
            {
                if (_installerPrefabs[i] == null)
                    problems.Add($"Installer prefab {i} is missing.");
            }

            var targets = new HashSet<GameStateDefinition>();
            for (int i = 0; i < _transitions.Count; i++)
            {
                var transition = _transitions[i];
                if (transition?.Target == null)
                    problems.Add($"Transition {i} has no target.");
                else if (targets.Add(transition.Target) == false)
                    problems.Add($"More than one transition to '{transition.Target.Id}'; the first one is used.");
            }

            if (_entryView != null && _entryView.IsSet && _entryView.Get() == null)
                problems.Add($"Entry view type '{_entryView}' was not found.");
        }
#endif
    }
}
