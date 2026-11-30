using System;
using Core.Utilities;
using UI;
using UnityEngine;

namespace Core.States
{
    /// <summary>A declared transition to <see cref="Target"/>, with an optional transition view.</summary>
    /// <remarks>Declaring transitions doesn't block undeclared ones in release builds: the list is for validation, the
    /// states graph and picking the transition view.</remarks>
    [Serializable]
    public class GameStateTransition
    {
        [SerializeField] private GameStateDefinition _target;
        [Tooltip("Shown while this transition runs. Empty = the \"from any state\" entry for the target, else the config's default")]
        [SerializeField] private TypeReference<IView> _transitionView = new();

        public GameStateTransition()
        {
        }

        public GameStateTransition(GameStateDefinition target, Type transitionView = null)
        {
            _target = target;
            _transitionView = new TypeReference<IView>(transitionView);
        }

        public GameStateDefinition Target => _target;

        /// <summary>The transition view type, or null when none is set here.</summary>
        public Type TransitionView => _transitionView != null && _transitionView.IsSet ? _transitionView.Get() : null;
    }
}
