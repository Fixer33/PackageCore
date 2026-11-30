using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using Core.Content;
using Core.Services;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;
using Zenject;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace Core.States
{
    /// <summary>
    /// Runs the game states of a <see cref="GameStatesConfig"/>: one active state at a time, each in its own child
    /// container of the global container. See <see cref="IGameStateMachine"/> and the Game States design (§4).
    /// </summary>
    /// <remarks>
    /// <para>Transition pipeline:</para>
    /// <list type="number">
    /// <item>Show the transition view (<see cref="IStateTransitionPresenter"/>).</item>
    /// <item>Exit the old state: modules' <see cref="GameStateModule.ExitAsync"/>, unload its scenes, dispose its
    /// container (controllers), modules' <see cref="GameStateModule.Release"/>, destroy its root, dispose its
    /// <see cref="ContentScope"/>.</item>
    /// <item><c>Resources.UnloadUnusedAssets()</c> when the config asks for it.</item>
    /// <item>Create the child container, bind the context, content scope and payload, run the installers and modules'
    /// <see cref="GameStateModule.InstallBindings"/>, resolve non-lazy bindings, run <c>IInitializable</c>s.</item>
    /// <item>Load the scenes (first one Single, the rest Additive) with <c>SceneContext.ParentContainers</c> set to the
    /// state container.</item>
    /// <item>Modules' <see cref="GameStateModule.EnterAsync"/> (e.g. preload views).</item>
    /// <item>All <see cref="IAsyncInitializable"/>s of the state container, in parallel.</item>
    /// <item>The state becomes current and starts ticking; show its entry view, hide the transition view, raise
    /// <see cref="StateChanged"/>.</item>
    /// </list>
    /// <para><see cref="GoToExternallyLoaded"/> skips unloading the old state's scenes and step 3: someone else's
    /// Single load (a network client following the host) replaces them.</para>
    /// <para>If a step fails, the transition view stays, the partly entered state is torn down, and
    /// <see cref="TransitionFailed"/> is raised.</para>
    /// </remarks>
    public sealed class GameStateMachine : IGameStateMachine, IInitializable, IDisposable
    {
        private const string LOG_PREFIX = "[GameStates] ";
        private const string EMPTY_SCENE_NAME = "[GameStates] Empty";

        private readonly DiContainer _globalContainer;
        private readonly IStateTransitionPresenter _presenter;
        private readonly List<IStateSceneLoader> _sceneLoaders = new();
        private readonly IContentBackend _contentBackend;
        private readonly ServiceInitializer _services;
        private readonly Queue<Request> _queue = new();
        private readonly CancellationTokenSource _lifetime = new();

        private static readonly List<GameStateMachine> RunningMachines = new();

        private GameStateContext _current;
        private bool _processing;
        private bool _waitingForServices;
        private bool _disposed;

        /// <param name="config">The project's states.</param>
        /// <param name="globalContainer">Parent of every state container (the container the machine is bound in).</param>
        /// <param name="presenter">Shows transition and entry views. Optional.</param>
        /// <param name="sceneLoaders">Extra scene loaders, asked before the built-in Addressable and BuildSettings ones.</param>
        /// <param name="contentBackend">Where state content scopes load from. Optional; Addressables by default.</param>
        /// <param name="services">When bound, the initial state waits for <see cref="ServiceInitializer.ServicesInitialized"/>.</param>
        [Inject]
        public GameStateMachine(GameStatesConfig config, DiContainer globalContainer,
            [InjectOptional] IStateTransitionPresenter presenter = null,
            [InjectOptional] List<IStateSceneLoader> sceneLoaders = null,
            [InjectOptional] IContentBackend contentBackend = null,
            [InjectOptional] ServiceInitializer services = null)
        {
            Config = config ? config : throw new ArgumentNullException(nameof(config));
            _globalContainer = globalContainer ?? throw new ArgumentNullException(nameof(globalContainer));
            _presenter = presenter ?? NullStateTransitionPresenter.Instance;
            _contentBackend = contentBackend;
            _services = services;

            if (sceneLoaders != null)
                _sceneLoaders.AddRange(sceneLoaders);
            _sceneLoaders.Add(new AddressableStateSceneLoader());
            _sceneLoaders.Add(new BuildSettingsStateSceneLoader());

            RunningMachines.Add(this);
            Created?.Invoke(this);
        }

        /// <summary>The machines that exist now (created and not disposed), oldest first. For tools such as the
        /// states graph window; game code gets <see cref="IGameStateMachine"/> from the container.</summary>
        public static IReadOnlyList<GameStateMachine> Running => RunningMachines;

        /// <summary>A machine was created, before it enters any state, so a tool can subscribe to its events from the
        /// first transition on. Static: unsubscribe when the tool goes away.</summary>
        public static event Action<GameStateMachine> Created;

        public GameStatesConfig Config { get; }
        public GameStateDefinition Current => _current?.Definition;
        public GameStateContext CurrentContext => _current;
        public bool IsTransitioning { get; private set; }

        public event Action<StateTransition> TransitionStarted;
        public event Action<GameStateDefinition, GameStateDefinition> StateChanged;
        public event Action<StateTransitionFailure> TransitionFailed;

        /// <summary>Enters the initial state once services are initialized, when the config asks for it.</summary>
        public void Initialize()
        {
            if (Config.EnterInitialStateOnStart == false)
                return;

            if (Config.InitialState == null)
            {
                Debug.LogError(LOG_PREFIX + $"'{Config.name}' has no initial state.");
                return;
            }

            if (_services == null || ServiceInitializer.AreServicesInitialized)
            {
                EnterInitialState();
                return;
            }

            _waitingForServices = true;
            ServiceInitializer.ServicesInitialized += OnServicesInitialized;
        }

        public UniTask<StateTransitionResult> GoTo(string stateId, object payload = null, CancellationToken ct = default)
        {
            if (Config.TryGetState(stateId, out var state))
                return GoTo(state, payload, ct);

            var error = new ArgumentException($"No state with id '{stateId}' in '{Config.name}'.", nameof(stateId));
            Debug.LogError(LOG_PREFIX + error.Message);
            return UniTask.FromResult(new StateTransitionResult(StateTransitionStatus.Failed,
                new StateTransition(Current, null, payload, null), error));
        }

        public UniTask<StateTransitionResult> GoTo(GameStateDefinition state, object payload = null, CancellationToken ct = default) =>
            Enqueue(state, payload, false, ct);

        public UniTask<StateTransitionResult> GoToExternallyLoaded(GameStateDefinition state, object payload = null,
            CancellationToken ct = default) =>
            Enqueue(state, payload, true, ct);

        private UniTask<StateTransitionResult> Enqueue(GameStateDefinition state, object payload, bool external, CancellationToken ct)
        {
            if (state == null)
            {
                var error = new ArgumentNullException(nameof(state));
                Debug.LogError(LOG_PREFIX + "GoTo got no state.");
                return UniTask.FromResult(new StateTransitionResult(StateTransitionStatus.Failed,
                    new StateTransition(Current, null, payload, null), error));
            }

            var request = new Request(state, payload, external, ct);
            if (_disposed)
            {
                request.Finish(StateTransitionStatus.Cancelled, Current);
                return request.Task;
            }

            _queue.Enqueue(request);
            if (_processing == false)
                ProcessQueueAsync().Forget();

            return request.Task;
        }

        /// <summary>Tears the current state down without awaiting anything (scenes are left to Unity). Called when the
        /// global container is disposed, e.g. on quit.</summary>
        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;
            RunningMachines.Remove(this);
            if (_waitingForServices)
                ServiceInitializer.ServicesInitialized -= OnServicesInitialized;

            _lifetime.Cancel();
            while (_queue.Count > 0)
                _queue.Dequeue().Finish(StateTransitionStatus.Cancelled, Current);

            if (_current != null)
            {
                var state = _current;
                _current = null;
                state.IsActive = false;
                state.EndLifetime();
                TearDown(state);
            }

            TransitionStarted = null;
            StateChanged = null;
            TransitionFailed = null;
        }

        #region Queue

        private void OnServicesInitialized()
        {
            ServiceInitializer.ServicesInitialized -= OnServicesInitialized;
            _waitingForServices = false;
            if (_disposed == false)
                EnterInitialState();
        }

        private void EnterInitialState()
        {
            // Somebody already went somewhere; don't override it
            if (_current != null || _processing || _queue.Count > 0)
                return;

            GoTo(Config.InitialState).Forget();
        }

        private async UniTaskVoid ProcessQueueAsync()
        {
            _processing = true;
            try
            {
                while (_queue.Count > 0 && _disposed == false)
                {
                    var request = _queue.Dequeue();
                    if (request.IsFinished)
                        continue;

                    if (request.Token.IsCancellationRequested)
                    {
                        request.Finish(StateTransitionStatus.Cancelled, Current);
                        continue;
                    }

                    request.Started = true;
                    StateTransitionResult result;
                    try
                    {
                        result = await RunTransitionAsync(request);
                    }
                    catch (Exception e)
                    {
                        Debug.LogException(e);
                        result = new StateTransitionResult(StateTransitionStatus.Failed,
                            new StateTransition(Current, request.Target, request.Payload, null), e);
                    }

                    request.Finish(result);
                }

                while (_queue.Count > 0)
                    _queue.Dequeue().Finish(StateTransitionStatus.Cancelled, Current);
            }
            finally
            {
                _processing = false;
            }
        }

        #endregion

        #region Transition

        private async UniTask<StateTransitionResult> RunTransitionAsync(Request request)
        {
            var from = Current;
            var to = request.Target;
            var external = request.ScenesLoadedExternally;
            var transition = new StateTransition(from, to, request.Payload, Config.GetTransitionView(from, to), external);
            ValidateTransition(from, to);

            using var linked = CancellationTokenSource.CreateLinkedTokenSource(request.Token, _lifetime.Token);
            var ct = linked.Token;
            var progress = new TransitionProgress(_presenter, transition);

            IsTransitioning = true;
            try
            {
                Raise(TransitionStarted, transition);

                // 1. Transition view. The old state is still active, so a failure here keeps it.
                try
                {
                    await _presenter.ShowTransitionAsync(transition, ct);
                    ct.ThrowIfCancellationRequested();
                }
                catch (OperationCanceledException e)
                {
                    await HideTransitionAsync(transition);
                    return new StateTransitionResult(StateTransitionStatus.Cancelled, transition, e);
                }
                catch (Exception e)
                {
                    Fail(transition, e, false);
                    return new StateTransitionResult(StateTransitionStatus.Failed, transition, e);
                }

                progress.Report(0.02f);

                // 2. Exit the old state. Never interrupted. When the new state's first scene is loaded externally
                // (Single), that load replaces the old scenes; waiting for their unload here could block it.
                if (_current != null)
                {
                    var old = _current;
                    _current = null;
                    await ExitAsync(old, unloadScenes: external == false);
                }

                progress.Report(0.1f);

                // 3. Free memory the old state left behind (an external Single load does it itself)
                if (from != null && external == false && Application.isPlaying && Config.ShouldUnloadUnusedAssets())
                    await Resources.UnloadUnusedAssets();

                // 4-7. Enter the new state
                GameStateContext entered;
                try
                {
                    entered = await EnterAsync(to, request.Payload, progress, ct);
                }
                catch (Exception e)
                {
                    return FailAfterExit(transition, e);
                }

                // 8. Active
                _current = entered;
                entered.IsActive = true;
                if (entered.Kernel != null)
                    entered.Kernel.enabled = true;

                var entryView = to.EntryView;
                if (entryView != null)
                {
                    try
                    {
                        await _presenter.ShowEntryViewAsync(entered, entryView, ct);
                        ct.ThrowIfCancellationRequested();
                    }
                    catch (Exception e)
                    {
                        _current = null;
                        await ExitAsync(entered);
                        return FailAfterExit(transition, e);
                    }
                }

                progress.Report(1f);
                await HideTransitionAsync(transition);
                RaiseStateChanged(from, to);
                return new StateTransitionResult(StateTransitionStatus.Completed, transition);
            }
            finally
            {
                IsTransitioning = false;
            }
        }

        private StateTransitionResult FailAfterExit(StateTransition transition, Exception e)
        {
            var cancelled = e is OperationCanceledException;
            Fail(transition, e, true);
            return new StateTransitionResult(cancelled ? StateTransitionStatus.Cancelled : StateTransitionStatus.Failed,
                transition, e);
        }

        private void Fail(StateTransition transition, Exception e, bool stateLost)
        {
            if (_disposed)
                return;

            if (e is OperationCanceledException)
                Debug.LogWarning(LOG_PREFIX + $"{transition} was cancelled" + (stateLost ? "; no state is active." : "."));
            else
                Debug.LogError(LOG_PREFIX + $"{transition} failed" + (stateLost ? "; no state is active" : "") + $": {e}");

            Raise(TransitionFailed, new StateTransitionFailure(transition, e, stateLost));
        }

        private async UniTask HideTransitionAsync(StateTransition transition)
        {
            try
            {
                await _presenter.HideTransitionAsync(transition);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
        }

        [Conditional("UNITY_EDITOR"), Conditional("DEVELOPMENT_BUILD")]
        private void ValidateTransition(GameStateDefinition from, GameStateDefinition to)
        {
            if (Config.IsTransitionDeclared(from, to) == false)
                Debug.LogError(LOG_PREFIX + $"Transition {from.Id} → {to.Id} is not declared in '{from.name}' or as a " +
                               $"\"from any state\" transition in '{Config.name}'. It runs anyway (allowed in release builds).");

            var listed = false;
            foreach (var state in Config.States)
                listed |= state == to;

            if (listed == false)
                Debug.LogError(LOG_PREFIX + $"State '{to.Id}' is not listed in '{Config.name}'. It runs anyway.");
        }

        #endregion

        #region Enter

        private async UniTask<GameStateContext> EnterAsync(GameStateDefinition definition, object payload,
            TransitionProgress progress, CancellationToken ct)
        {
            var container = _globalContainer.CreateSubContainer();
            var content = new ContentScope($"State {definition.Id}", _contentBackend);
            var root = CreateRoot(definition.Id);
            container.DefaultParent = root.transform;
            var state = new GameStateContext(definition, container, content, payload, root.transform);

            try
            {
                // 4. Container
                ct.ThrowIfCancellationRequested();
                Install(state);
                progress.Report(0.15f);

                // 5. Scenes
                ct.ThrowIfCancellationRequested();
                await LoadScenesAsync(state, progress.Range(0.15f, 0.6f), ct);

                // 6. Modules
                var modules = definition.Modules;
                for (int i = 0; i < modules.Count; i++)
                {
                    ct.ThrowIfCancellationRequested();
                    if (modules[i] == null)
                        continue;

                    var from = 0.6f + 0.15f * i / modules.Count;
                    await modules[i].EnterAsync(state, progress.Range(from, from + 0.15f / modules.Count), ct);
                }

                progress.Report(0.75f);

                // 7. Async initializables
                ct.ThrowIfCancellationRequested();
                await InitializeAsync(state, progress.Range(0.75f, 0.95f), ct);
                ct.ThrowIfCancellationRequested();
                return state;
            }
            catch
            {
                await ExitAsync(state);
                throw;
            }
        }

        private static GameObject CreateRoot(string id)
        {
            var root = new GameObject($"[State] {id}");
            if (Application.isPlaying)
                Object.DontDestroyOnLoad(root);
            else
                root.hideFlags = HideFlags.HideAndDontSave;
            return root;
        }

        private static void Install(GameStateContext state)
        {
            var container = state.Container;

            // ProjectContext copies its managers into sub-containers; a bare global container (tests) doesn't
            if (container.HasBindingId(typeof(InitializableManager), null, InjectSources.Local) == false)
                ZenjectManagersInstaller.Install(container);

            container.Bind<GameStateContext>().FromInstance(state);
            container.Bind<ContentScope>().FromInstance(state.Content);
            BindPayload(container, state.Payload);

            foreach (var installer in state.Definition.Installers)
            {
                if (installer == null)
                    throw new InvalidOperationException($"State '{state.Id}' has an empty installer slot.");

                container.Inject(installer);
                installer.InstallBindings();
            }

            foreach (var prefab in state.Definition.InstallerPrefabs)
            {
                if (prefab == null)
                    throw new InvalidOperationException($"State '{state.Id}' has an empty installer prefab slot.");

                var installer = container.InstantiatePrefabForComponent<MonoInstaller>(prefab, state.Root);
                installer.InstallBindings();
            }

            foreach (var module in state.Definition.Modules)
                module?.InstallBindings(state);

            container.ResolveRoots();

            // Resolved before Initialize so a failing IInitializable still gets its siblings disposed on exit
            state.Disposables = container.Resolve<DisposableManager>();
            var kernel = state.Root.gameObject.AddComponent<GameStateKernel>();
            kernel.Bind(container.Resolve<TickableManager>());
            state.Kernel = kernel;

            container.Resolve<InitializableManager>().Initialize();
        }

        /// <summary>Binds <see cref="IStatePayload{T}"/> for the payload's type, its base classes and interfaces.</summary>
        private static void BindPayload(DiContainer container, object payload)
        {
            if (payload == null)
                return;

            var contracts = new HashSet<Type>();
            for (var type = payload.GetType(); type != null && type != typeof(object); type = type.BaseType)
                contracts.Add(type);
            foreach (var type in payload.GetType().GetInterfaces())
                contracts.Add(type);
            contracts.Add(typeof(object));

            foreach (var type in contracts)
            {
                try
                {
                    var instance = Activator.CreateInstance(typeof(StatePayload<>).MakeGenericType(type), payload);
                    container.Bind(typeof(IStatePayload<>).MakeGenericType(type)).FromInstance(instance);
                }
                catch (Exception e)
                {
                    // IL2CPP can't build generic types over structs at runtime
                    Debug.LogWarning(LOG_PREFIX + $"Could not bind IStatePayload<{type.Name}>: {e.Message}. Use a class as the payload.");
                }
            }
        }

        private async UniTask LoadScenesAsync(GameStateContext state, IProgress<float> progress, CancellationToken ct)
        {
            var scenes = state.Definition.Scenes;
            for (int i = 0; i < scenes.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                var scene = scenes[i] ?? throw new InvalidOperationException($"State '{state.Id}' has an empty scene slot.");
                var loader = FindSceneLoader(scene) ?? throw new InvalidOperationException(
                    $"No scene loader for {scene.Source} scenes (state '{state.Id}'). " +
                    (scene.Source == StateSceneSource.Network ? "Install the Netcode adapter." : ""));

                var mode = i == 0 ? LoadSceneMode.Single : LoadSceneMode.Additive;
                var sceneProgress = new RangeProgress(progress, (float)i / scenes.Count, (float)(i + 1) / scenes.Count);

                SceneContext.ParentContainers = new[] { state.Container };
                ILoadedStateScene loaded;
                try
                {
                    loaded = await loader.LoadAsync(scene, mode, state, sceneProgress, ct);
                }
                finally
                {
                    // Used up by the scene's SceneContext, if it has one; never leak it to an unrelated scene
                    SceneContext.ParentContainers = null;
                }

                if (loaded == null)
                    throw new InvalidOperationException($"{loader.GetType().Name} returned no scene for {scene}.");

                state.AddScene(loaded);
                if (i == 0 && loaded.Scene.IsValid() && loaded.Scene.isLoaded)
                    SceneManager.SetActiveScene(loaded.Scene);
            }

            progress.Report(1f);
        }

        private IStateSceneLoader FindSceneLoader(StateScene scene)
        {
            foreach (var loader in _sceneLoaders)
            {
                if (loader != null && loader.CanLoad(scene))
                    return loader;
            }

            return null;
        }

        private static async UniTask InitializeAsync(GameStateContext state, IProgress<float> progress, CancellationToken ct)
        {
            var context = new InjectContext(state.Container, typeof(IAsyncInitializable))
            {
                SourceType = InjectSources.Local,
                Optional = true,
            };
            var initializables = state.Container.ResolveAll(context);
            if (initializables == null || initializables.Count == 0)
                return;

            var total = initializables.Count;
            var finished = 0;
            var tasks = new UniTask[total];
            for (int i = 0; i < total; i++)
            {
                var initializable = (IAsyncInitializable)initializables[i];
                tasks[i] = RunOne(initializable);
            }

            await UniTask.WhenAll(tasks);

            async UniTask RunOne(IAsyncInitializable initializable)
            {
                await initializable.InitializeAsync(state.Payload, ct);
                finished++;
                progress.Report((float)finished / total);
            }
        }

        #endregion

        #region Exit

        /// <param name="unloadScenes">False when an external Single load replaces the state's scenes: they are
        /// forgotten instead of unloaded.</param>
        private async UniTask ExitAsync(GameStateContext state, bool unloadScenes = true)
        {
            state.IsActive = false;
            state.EndLifetime();
            if (state.Kernel != null)
                state.Kernel.enabled = false;

            var modules = state.Definition.Modules;
            for (int i = modules.Count - 1; i >= 0; i--)
            {
                if (modules[i] == null)
                    continue;

                try
                {
                    await modules[i].ExitAsync(state);
                }
                catch (Exception e)
                {
                    Debug.LogException(e);
                }
            }

            if (unloadScenes)
                await UnloadScenesAsync(state);
            else
                state.ClearScenes();
            TearDown(state);
        }

        private static async UniTask UnloadScenesAsync(GameStateContext state)
        {
            if (state.LoadedScenes.Count == 0)
                return;

            if (Application.isPlaying)
                KeepAnotherSceneLoaded(state);

            for (int i = state.LoadedScenes.Count - 1; i >= 0; i--)
            {
                try
                {
                    await state.LoadedScenes[i].UnloadAsync();
                }
                catch (Exception e)
                {
                    Debug.LogException(e);
                }
            }

            state.ClearScenes();
        }

        /// <summary>Unity can't unload the last loaded scene. When the state owns every loaded scene, an empty scene
        /// takes over until the next state's first scene replaces it.</summary>
        private static void KeepAnotherSceneLoaded(GameStateContext state)
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (scene.isLoaded == false)
                    continue;

                var owned = false;
                foreach (var loaded in state.LoadedScenes)
                    owned |= loaded.Scene == scene;

                if (owned == false)
                    return;
            }

            var empty = SceneManager.CreateScene(EMPTY_SCENE_NAME);
            SceneManager.SetActiveScene(empty);
        }

        /// <summary>Synchronous end of exiting: controllers, modules, root, content.</summary>
        private static void TearDown(GameStateContext state)
        {
            if (state.Disposables != null)
            {
                try
                {
                    state.Disposables.Dispose();
                    state.Disposables.LateDispose();
                }
                catch (Exception e)
                {
                    Debug.LogException(e);
                }

                state.Disposables = null;
            }

            var modules = state.Definition.Modules;
            for (int i = modules.Count - 1; i >= 0; i--)
            {
                try
                {
                    modules[i]?.Release(state);
                }
                catch (Exception e)
                {
                    Debug.LogException(e);
                }
            }

            if (state.Root != null)
            {
                if (Application.isPlaying)
                    Object.Destroy(state.Root.gameObject);
                else
                    Object.DestroyImmediate(state.Root.gameObject);
            }

            state.Content.Dispose();
        }

        #endregion

        #region Helpers

        private void RaiseStateChanged(GameStateDefinition from, GameStateDefinition to)
        {
            if (_disposed || StateChanged == null)
                return;

            try
            {
                StateChanged.Invoke(from, to);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
        }

        private void Raise<T>(Action<T> handler, T args)
        {
            if (_disposed || handler == null)
                return;

            try
            {
                handler.Invoke(args);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
        }

        private sealed class Request
        {
            private readonly UniTaskCompletionSource<StateTransitionResult> _completion = new();
            private readonly CancellationTokenRegistration _registration;

            public Request(GameStateDefinition target, object payload, bool scenesLoadedExternally, CancellationToken token)
            {
                Target = target;
                Payload = payload;
                ScenesLoadedExternally = scenesLoadedExternally;
                Token = token;
                if (token.CanBeCanceled)
                    _registration = token.Register(OnCancelled);
            }

            public GameStateDefinition Target { get; }
            public object Payload { get; }
            public bool ScenesLoadedExternally { get; }
            public CancellationToken Token { get; }
            public bool Started { get; set; }
            public bool IsFinished { get; private set; }
            public UniTask<StateTransitionResult> Task => _completion.Task;

            public void Finish(StateTransitionStatus status, GameStateDefinition current) =>
                Finish(new StateTransitionResult(status, new StateTransition(current, Target, Payload, null)));

            public void Finish(StateTransitionResult result)
            {
                if (IsFinished)
                    return;

                IsFinished = true;
                _registration.Dispose();
                _completion.TrySetResult(result);
            }

            // While queued, cancelling finishes the request at once; once started, the transition handles it
            private void OnCancelled()
            {
                if (Started == false)
                    Finish(StateTransitionStatus.Cancelled, null);
            }
        }

        /// <summary>Overall transition progress; never goes back.</summary>
        private sealed class TransitionProgress : IProgress<float>
        {
            private readonly IStateTransitionPresenter _presenter;
            private readonly StateTransition _transition;
            private float _value;

            public TransitionProgress(IStateTransitionPresenter presenter, StateTransition transition)
            {
                _presenter = presenter;
                _transition = transition;
            }

            public void Report(float value)
            {
                value = Mathf.Clamp01(value);
                if (value <= _value)
                    return;

                _value = value;
                try
                {
                    _presenter.ReportProgress(_transition, value);
                }
                catch (Exception e)
                {
                    Debug.LogException(e);
                }
            }

            public IProgress<float> Range(float from, float to) => new RangeProgress(this, from, to);
        }

        private sealed class RangeProgress : IProgress<float>
        {
            private readonly IProgress<float> _target;
            private readonly float _from;
            private readonly float _to;

            public RangeProgress(IProgress<float> target, float from, float to)
            {
                _target = target;
                _from = from;
                _to = to;
            }

            public void Report(float value) => _target.Report(Mathf.Lerp(_from, _to, Mathf.Clamp01(value)));
        }

        #endregion
    }
}
