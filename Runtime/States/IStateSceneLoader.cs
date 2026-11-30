using System;
using System.Threading;
using Core.Content;
using Cysharp.Threading.Tasks;
using UnityEngine.SceneManagement;

namespace Core.States
{
    /// <summary>
    /// Loads one kind of <see cref="StateScene"/>. Core loads <see cref="StateSceneSource.Addressable"/> and
    /// <see cref="StateSceneSource.BuildSettings"/> scenes itself. Bind more loaders in the global container (for
    /// example the Netcode adapter for <see cref="StateSceneSource.Network"/>); bound loaders are asked first, in
    /// binding order, so they can also replace the built-in ones.
    /// </summary>
    /// <remarks>
    /// Before each load the machine sets <c>SceneContext.ParentContainers</c> to the state container, so a
    /// <c>SceneContext</c> in the scene becomes a child of the state. A loader whose scene may wake up later (a
    /// network client that follows the host) sets it again itself at the right moment. After the load the machine
    /// clears it if the scene didn't use it.
    /// </remarks>
    public interface IStateSceneLoader
    {
        bool CanLoad(StateScene scene);

        /// <param name="mode">Single for the state's first scene, Additive for the others.</param>
        /// <exception cref="ContentLoadException">The scene could not be loaded; nothing is left loaded.</exception>
        UniTask<ILoadedStateScene> LoadAsync(StateScene scene, LoadSceneMode mode, GameStateContext state,
            IProgress<float> progress, CancellationToken ct);
    }

    /// <summary>A scene loaded by an <see cref="IStateSceneLoader"/>.</summary>
    public interface ILoadedStateScene
    {
        Scene Scene { get; }

        /// <summary>Unloads the scene. The machine makes sure it is never the last loaded scene. Must not throw for a
        /// scene that is already gone.</summary>
        UniTask UnloadAsync();
    }

    /// <summary>Loads <see cref="StateSceneSource.Addressable"/> scenes through the state's <see cref="ContentScope"/>.</summary>
    public sealed class AddressableStateSceneLoader : IStateSceneLoader
    {
        public bool CanLoad(StateScene scene) => scene.Source == StateSceneSource.Addressable;

        public async UniTask<ILoadedStateScene> LoadAsync(StateScene scene, LoadSceneMode mode, GameStateContext state,
            IProgress<float> progress, CancellationToken ct)
        {
            if (scene.IsSet == false)
                throw new ContentLoadException(scene, state.Id, "The scene reference is empty.");

            var loaded = await state.Content.LoadSceneAsync(scene.Addressable, mode, progress, ct);
            return new Loaded(state.Content, loaded);
        }

        private sealed class Loaded : ILoadedStateScene
        {
            private readonly ContentScope _content;

            public Loaded(ContentScope content, Scene scene)
            {
                _content = content;
                Scene = scene;
            }

            public Scene Scene { get; }

            public UniTask UnloadAsync() => _content.UnloadSceneAsync(Scene);
        }
    }

    /// <summary>Loads <see cref="StateSceneSource.BuildSettings"/> scenes with <c>SceneManager</c>, by path.</summary>
    public sealed class BuildSettingsStateSceneLoader : IStateSceneLoader
    {
        public bool CanLoad(StateScene scene) => scene.Source == StateSceneSource.BuildSettings;

        public async UniTask<ILoadedStateScene> LoadAsync(StateScene scene, LoadSceneMode mode, GameStateContext state,
            IProgress<float> progress, CancellationToken ct)
        {
            if (scene.IsSet == false)
                throw new ContentLoadException(scene, state.Id, "The scene path is empty.");

            if (SceneUtility.GetBuildIndexByScenePath(scene.ScenePath) < 0)
                throw new ContentLoadException(scene.ScenePath, state.Id, "The scene is not in Build Settings.");

            var operation = SceneManager.LoadSceneAsync(scene.ScenePath, mode);
            if (operation == null)
                throw new ContentLoadException(scene.ScenePath, state.Id, "SceneManager refused to load it.");

            // A scene load can't be cancelled; let it finish, then unload it
            while (operation.isDone == false)
            {
                progress?.Report(operation.progress);
                await UniTask.Yield();
            }

            var loaded = SceneManager.GetSceneByPath(scene.ScenePath);
            if (ct.IsCancellationRequested)
            {
                if (loaded.IsValid() && loaded.isLoaded && SceneManager.sceneCount > 1)
                    SceneManager.UnloadSceneAsync(loaded);
                ct.ThrowIfCancellationRequested();
            }

            if (loaded.IsValid() == false)
                throw new ContentLoadException(scene.ScenePath, state.Id, "The scene didn't load.");

            progress?.Report(1f);
            return new Loaded(loaded);
        }

        private sealed class Loaded : ILoadedStateScene
        {
            public Loaded(Scene scene) => Scene = scene;

            public Scene Scene { get; }

            public async UniTask UnloadAsync()
            {
                if (Scene.IsValid() == false || Scene.isLoaded == false)
                    return;

                var operation = SceneManager.UnloadSceneAsync(Scene);
                while (operation != null && operation.isDone == false)
                    await UniTask.Yield();
            }
        }
    }
}
