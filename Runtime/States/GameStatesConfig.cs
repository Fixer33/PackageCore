using System;
using System.Collections.Generic;
using Core.Utilities;
using UI;
using UnityEngine;

namespace Core.States
{
    /// <summary>When the machine calls <c>Resources.UnloadUnusedAssets()</c> after a state exits.</summary>
    public enum UnloadUnusedAssetsMode
    {
        /// <summary>On Android, iOS and Web; off elsewhere.</summary>
        Auto = 0,
        Always = 1,
        Never = 2,
    }

    /// <summary>
    /// The project's list of game states: the single entry point that says which states (and so which assets) the
    /// game uses. Referenced by <see cref="GameStatesInstaller"/>.
    /// </summary>
    [SingleInstanceAsset]
    [CreateAssetMenu(fileName = "Game States Config", menuName = "Game States/Config", order = -1)]
    public class GameStatesConfig : ScriptableObject
    {
        [Tooltip("Every state of the game")]
        [SerializeField] private List<GameStateDefinition> _states = new();
        [Tooltip("Entered when the game starts, once services are initialized")]
        [SerializeField] private GameStateDefinition _initialState;
        [Tooltip("Enter the initial state automatically. Turn off to call GoTo yourself")]
        [SerializeField] private bool _enterInitialStateOnStart = true;

        [Header("Transitions")]
        [Tooltip("Used when neither the transition nor a \"from any state\" entry sets a view (usually Loading)")]
        [SerializeField] private TypeReference<IView> _defaultTransitionView = new();
        [Tooltip("Transitions allowed from every state (e.g. Any → Menu on disconnect)")]
        [SerializeField] private List<GameStateTransition> _anyStateTransitions = new();

        [Header("Memory")]
        [Tooltip("Call Resources.UnloadUnusedAssets() after a state exits")]
        [SerializeField] private UnloadUnusedAssetsMode _unloadUnusedAssets = UnloadUnusedAssetsMode.Auto;

        [SerializeReference] private List<GameStatesConfigModule> _modules = new();

        public IReadOnlyList<GameStateDefinition> States => _states;
        public GameStateDefinition InitialState => _initialState;
        public bool EnterInitialStateOnStart => _enterInitialStateOnStart;
        public Type DefaultTransitionView => _defaultTransitionView != null && _defaultTransitionView.IsSet ? _defaultTransitionView.Get() : null;
        public IReadOnlyList<GameStateTransition> AnyStateTransitions => _anyStateTransitions;
        public UnloadUnusedAssetsMode UnloadUnusedAssets => _unloadUnusedAssets;
        public IReadOnlyList<GameStatesConfigModule> Modules => _modules;

        /// <summary>Whether the machine should call <c>Resources.UnloadUnusedAssets()</c> on this platform.</summary>
        public bool ShouldUnloadUnusedAssets()
        {
            switch (_unloadUnusedAssets)
            {
                case UnloadUnusedAssetsMode.Always:
                    return true;
                case UnloadUnusedAssetsMode.Never:
                    return false;
                default:
#if UNITY_ANDROID || UNITY_IOS || UNITY_WEBGL
                    return true;
#else
                    return false;
#endif
            }
        }

        /// <summary>Finds a listed state by id.</summary>
        public bool TryGetState(string id, out GameStateDefinition state)
        {
            foreach (var candidate in _states)
            {
                if (candidate != null && candidate.Id == id)
                {
                    state = candidate;
                    return true;
                }
            }

            state = null;
            return false;
        }

        /// <summary>The first config module of type <typeparamref name="T"/>, or null.</summary>
        public T GetModule<T>() where T : GameStatesConfigModule
        {
            foreach (var module in _modules)
            {
                if (module is T typed)
                    return typed;
            }

            return null;
        }

        /// <summary>The "from any state" entry for <paramref name="target"/>, or null.</summary>
        public GameStateTransition GetAnyStateTransition(GameStateDefinition target)
        {
            if (target == null)
                return null;

            foreach (var transition in _anyStateTransitions)
            {
                if (transition != null && transition.Target == target)
                    return transition;
            }

            return null;
        }

        /// <summary>
        /// True when <paramref name="from"/> → <paramref name="to"/> is declared: in <paramref name="from"/>'s
        /// transitions or as a "from any state" transition. Entering a state when none is active is always declared.
        /// </summary>
        public bool IsTransitionDeclared(GameStateDefinition from, GameStateDefinition to)
        {
            if (from == null)
                return true;

            return from.GetTransition(to) != null || GetAnyStateTransition(to) != null;
        }

        /// <summary>The view to show for <paramref name="from"/> → <paramref name="to"/>: the pair's own view, then the
        /// "from any state" entry for the target, then <see cref="DefaultTransitionView"/>. Null when none is set.</summary>
        public Type GetTransitionView(GameStateDefinition from, GameStateDefinition to)
        {
            var own = from != null ? from.GetTransition(to)?.TransitionView : null;
            if (own != null)
                return own;

            return GetAnyStateTransition(to)?.TransitionView ?? DefaultTransitionView;
        }

        #region Building in code

        /// <summary>Creates a config in code (tests, tools). Not saved as an asset.</summary>
        public static GameStatesConfig Create(GameStateDefinition initialState, params GameStateDefinition[] states)
        {
            var config = CreateInstance<GameStatesConfig>();
            config.name = "Game States Config (code)";
            config.hideFlags = HideFlags.DontSave;
            config._initialState = initialState;
            config._states = new List<GameStateDefinition>(states ?? Array.Empty<GameStateDefinition>());
            if (initialState != null && config._states.Contains(initialState) == false)
                config._states.Insert(0, initialState);
            return config;
        }

        public GameStatesConfig WithAnyStateTransitions(params GameStateTransition[] transitions)
        {
            _anyStateTransitions = new List<GameStateTransition>(transitions ?? Array.Empty<GameStateTransition>());
            return this;
        }

        public GameStatesConfig WithDefaultTransitionView(Type viewType)
        {
            _defaultTransitionView = new TypeReference<IView>(viewType);
            return this;
        }

        public GameStatesConfig WithUnloadUnusedAssets(UnloadUnusedAssetsMode mode)
        {
            _unloadUnusedAssets = mode;
            return this;
        }

        public GameStatesConfig WithEnterInitialStateOnStart(bool enter)
        {
            _enterInitialStateOnStart = enter;
            return this;
        }

        public GameStatesConfig WithModules(params GameStatesConfigModule[] modules)
        {
            _modules = new List<GameStatesConfigModule>(modules ?? Array.Empty<GameStatesConfigModule>());
            return this;
        }

        #endregion

#if UNITY_EDITOR
        protected virtual void OnValidate()
        {
            _modules ??= new List<GameStatesConfigModule>();
            _modules.RemoveAll(m => m == null);
        }

        /// <summary>Problems with the config and its states, for the inspector, the states graph and build checks.</summary>
        public void Editor_CollectProblems(List<string> problems)
        {
            if (_initialState == null)
                problems.Add("No initial state.");
            else if (_states.Contains(_initialState) == false)
                problems.Add($"The initial state '{_initialState.Id}' is not in the list of states.");

            var ids = new HashSet<string>();
            foreach (var state in _states)
            {
                if (state == null)
                {
                    problems.Add("The list of states has an empty entry.");
                    continue;
                }

                if (ids.Add(state.Id) == false)
                    problems.Add($"More than one state has the id '{state.Id}'.");

                var stateProblems = new List<string>();
                state.Editor_CollectProblems(stateProblems);
                foreach (var problem in stateProblems)
                    problems.Add($"{state.Id}: {problem}");

                foreach (var transition in state.Transitions)
                {
                    if (transition?.Target != null && _states.Contains(transition.Target) == false)
                        problems.Add($"{state.Id}: transition target '{transition.Target.Id}' is not in the list of states.");
                }
            }

            foreach (var transition in _anyStateTransitions)
            {
                if (transition?.Target == null)
                    problems.Add("A \"from any state\" transition has no target.");
                else if (_states.Contains(transition.Target) == false)
                    problems.Add($"\"From any state\" target '{transition.Target.Id}' is not in the list of states.");
            }

            if (_defaultTransitionView != null && _defaultTransitionView.IsSet && _defaultTransitionView.Get() == null)
                problems.Add($"Default transition view type '{_defaultTransitionView}' was not found.");
        }
#endif
    }
}
