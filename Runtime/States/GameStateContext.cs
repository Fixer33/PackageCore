using System.Collections.Generic;
using System.Threading;
using Core.Content;
using UnityEngine;
using UnityEngine.SceneManagement;
using Zenject;

namespace Core.States
{
    /// <summary>
    /// The runtime side of one entered (or entering) game state. Bound in the state container, so controllers can
    /// inject it. A new context is made every time a state is entered.
    /// </summary>
    public sealed class GameStateContext
    {
        private readonly CancellationTokenSource _lifetime = new();
        private readonly List<Scene> _scenes = new();
        internal readonly List<ILoadedStateScene> LoadedScenes = new();

        internal GameStateContext(GameStateDefinition definition, DiContainer container, ContentScope content,
            object payload, Transform root)
        {
            Definition = definition;
            Container = container;
            Content = content;
            Payload = payload;
            Root = root;
        }

        public GameStateDefinition Definition { get; }
        public string Id => Definition.Id;

        /// <summary>The state's child container. Its parent is the global container.</summary>
        public DiContainer Container { get; }

        /// <summary>Holds everything the state loads; disposed when the state exits.</summary>
        public ContentScope Content { get; }

        /// <summary>The payload passed to <c>GoTo</c>, or null.</summary>
        public object Payload { get; }

        /// <summary>A hidden object that lives as long as the state. Objects the state container creates without an
        /// explicit parent go under it. Destroyed on exit.</summary>
        public Transform Root { get; }

        /// <summary>Scenes loaded for this state, in load order. The first one is the active scene.</summary>
        public IReadOnlyList<Scene> Scenes => _scenes;

        /// <summary>Cancelled when the state starts exiting (or its entering fails).</summary>
        public CancellationToken Lifetime => _lifetime.Token;

        /// <summary>True once the state has fully entered and until it starts exiting.</summary>
        public bool IsActive { get; internal set; }

        /// <summary>Resolved once the state's installers ran; null while entering failed before that.</summary>
        internal DisposableManager Disposables { get; set; }
        internal GameStateKernel Kernel { get; set; }

        internal void AddScene(ILoadedStateScene loaded)
        {
            LoadedScenes.Add(loaded);
            _scenes.Add(loaded.Scene);
        }

        internal void ClearScenes()
        {
            LoadedScenes.Clear();
            _scenes.Clear();
        }

        internal void EndLifetime()
        {
            if (_lifetime.IsCancellationRequested == false)
                _lifetime.Cancel();
        }

        public override string ToString() => Id;
    }
}
