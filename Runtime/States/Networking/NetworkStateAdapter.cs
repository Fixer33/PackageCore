using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Core.Content;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;
using Zenject;

namespace Core.States.Networking
{
    /// <summary>
    /// Connects the local <see cref="IGameStateMachine"/> to a network session whose server decides the scenes (Game
    /// States design §8.1). Use <c>Core.States.Netcode.NetcodeStateAdapter</c> (assembly <c>Fixer33.Core.Netcode</c>,
    /// compiled when Netcode for GameObjects is installed); this class holds the library-independent part.
    /// </summary>
    /// <remarks>
    /// <list type="bullet">
    /// <item><b>Host/server:</b> loads the states' <see cref="StateSceneSource.Network"/> scenes through the network
    /// scene manager, so clients follow, and waits until every client loaded them, or
    /// <see cref="NetworkStateSettings.ClientLoadTimeout"/> (late clients are reported through
    /// <see cref="ClientsTimedOut"/>).</item>
    /// <item><b>Client:</b> when the host starts loading the first Network scene of a state (Single), the adapter
    /// holds that scene before it wakes up and calls <see cref="IGameStateMachine.GoToExternallyLoaded"/>. At the scene
    /// step the state container exists and is set as <c>SceneContext.ParentContainers</c>; the adapter then lets the
    /// scene activate and waits for the client's own load to finish. Late-joining clients go through the same path
    /// during Netcode's synchronization.</item>
    /// <item><b>Session end:</b> <c>GoTo(<see cref="NetworkStateSettings.OfflineState"/>)</c> with a
    /// <see cref="NetworkSessionEnded"/> payload, unless the machine is already there or heading there.</item>
    /// <item>The scene → state map comes from the config's state definitions. Payloads are not synced: clients get
    /// <see cref="FollowPayload"/>'s result (null by default) and read shared data the usual way (network variables,
    /// RPCs).</item>
    /// </list>
    /// </remarks>
    public class NetworkStateAdapter : IStateSceneLoader, IInitializable, IDisposable
    {
        private const string LOG_PREFIX = "[GameStates/Network] ";
        private const float BUSY_RETRY_SECONDS = 0.1f;
        // Netcode's own default scene event timeout is 120 s; a busy scene event never takes longer than that
        private const float BUSY_LIMIT_SECONDS = 180f;

        private readonly INetworkSceneSession _session;
        private readonly NetworkStateSettings _settings;
        private readonly DiContainer _container;
        private readonly Func<TimeSpan, CancellationToken, UniTask> _delay;
        private readonly Dictionary<string, SceneEntry> _scenes = new(StringComparer.Ordinal);
        private readonly Dictionary<string, ClientLoad> _clientLoads = new(StringComparer.Ordinal);
        private readonly Dictionary<string, UniTaskCompletionSource<ClientLoad>> _clientWaiters = new(StringComparer.Ordinal);
        private readonly CancellationTokenSource _lifetime = new();

        private IGameStateMachine _machine;
        private HostOperation _hostOperation;
        private GameStateDefinition _following;
        private GameStateDefinition _transitionTarget;
        private bool _disposed;

        /// <param name="session">The network library.</param>
        /// <param name="config">States whose Network scenes the adapter maps.</param>
        /// <param name="settings">Timeouts and the offline state.</param>
        /// <param name="container">Resolves the machine in <see cref="Initialize"/> (the machine depends on the adapter
        /// as a scene loader, so the adapter can't take it in its constructor). Optional when
        /// <see cref="Attach"/> is called instead.</param>
        /// <param name="delay">Waits; <c>UniTask.Delay</c> in real time by default. Tests pass a fake.</param>
        internal NetworkStateAdapter(INetworkSceneSession session, GameStatesConfig config, NetworkStateSettings settings,
            DiContainer container = null, Func<TimeSpan, CancellationToken, UniTask> delay = null)
        {
            _session = session ?? throw new ArgumentNullException(nameof(session));
            Config = config ? config : throw new ArgumentNullException(nameof(config));
            _settings = settings ?? new NetworkStateSettings();
            _container = container;
            _delay = delay ?? RealtimeDelay;

            BuildSceneMap();
            _session.SceneEvent += OnSceneEvent;
            _session.Ended += OnSessionEnded;
        }

        public GameStatesConfig Config { get; }
        public NetworkStateSettings Settings => _settings;

        /// <summary>Client: gives the payload for a state entered because the host loaded its scene (payloads are not
        /// synced). Null by default.</summary>
        public Func<GameStateDefinition, object> FollowPayload { get; set; }

        /// <summary>Host: clients didn't load a state's scene in time and the state went on without them.</summary>
        public event Action<NetworkClientsTimedOut> ClientsTimedOut;

        /// <summary>The state that owns this Network scene (scene name or path), or null.</summary>
        public GameStateDefinition GetStateForScene(string sceneNameOrPath) =>
            _scenes.TryGetValue(ToSceneName(sceneNameOrPath), out var entry) ? entry.State : null;

        /// <summary>True when the state has at least one <see cref="StateSceneSource.Network"/> scene.</summary>
        public static bool IsNetworkState(GameStateDefinition state)
        {
            if (state == null)
                return false;

            foreach (var scene in state.Scenes)
            {
                if (scene != null && scene.Source == StateSceneSource.Network)
                    return true;
            }

            return false;
        }

        public void Initialize()
        {
            if (_machine == null && _container != null)
                Attach(_container.Resolve<IGameStateMachine>());
        }

        /// <summary>Connects the adapter to the machine it drives (done by <see cref="Initialize"/> under Zenject).</summary>
        public void Attach(IGameStateMachine machine)
        {
            if (_machine != null)
                throw new InvalidOperationException("The adapter is already attached to a state machine.");

            _machine = machine ?? throw new ArgumentNullException(nameof(machine));
            _machine.TransitionStarted += OnTransitionStarted;
            _machine.StateChanged += OnStateChanged;
            _machine.TransitionFailed += OnTransitionFailed;
        }

        public virtual void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;
            _session.SceneEvent -= OnSceneEvent;
            _session.Ended -= OnSessionEnded;
            if (_machine != null)
            {
                _machine.TransitionStarted -= OnTransitionStarted;
                _machine.StateChanged -= OnStateChanged;
                _machine.TransitionFailed -= OnTransitionFailed;
            }

            _lifetime.Cancel();
            AbortAll("The network adapter was disposed.");
            (_session as IDisposable)?.Dispose();
        }

        #region Scene map

        private readonly struct SceneEntry
        {
            public SceneEntry(GameStateDefinition state, int index)
            {
                State = state;
                Index = index;
            }

            public GameStateDefinition State { get; }
            /// <summary>Position in the state's scene list; 0 = the first (Single) scene.</summary>
            public int Index { get; }
        }

        private void BuildSceneMap()
        {
            foreach (var state in Config.States)
            {
                if (state == null)
                    continue;

                var scenes = state.Scenes;
                for (int i = 0; i < scenes.Count; i++)
                {
                    var scene = scenes[i];
                    if (scene == null || scene.Source != StateSceneSource.Network || scene.IsSet == false)
                        continue;

                    var name = scene.SceneName;
                    if (_scenes.TryGetValue(name, out var existing))
                    {
                        if (existing.State != state)
                            Debug.LogError(LOG_PREFIX + $"Network scene '{name}' belongs to both '{existing.State.Id}' and " +
                                           $"'{state.Id}'. Clients follow the host to '{existing.State.Id}'.");
                        continue;
                    }

                    _scenes.Add(name, new SceneEntry(state, i));
                }
            }
        }

        private static string ToSceneName(string sceneNameOrPath)
        {
            if (string.IsNullOrEmpty(sceneNameOrPath))
                return string.Empty;

            return sceneNameOrPath.IndexOf('/') >= 0 || sceneNameOrPath.EndsWith(".unity", StringComparison.OrdinalIgnoreCase)
                ? Path.GetFileNameWithoutExtension(sceneNameOrPath)
                : sceneNameOrPath;
        }

        #endregion

        #region IStateSceneLoader

        public bool CanLoad(StateScene scene) => scene != null && scene.Source == StateSceneSource.Network;

        public async UniTask<ILoadedStateScene> LoadAsync(StateScene scene, LoadSceneMode mode, GameStateContext state,
            IProgress<float> progress, CancellationToken ct)
        {
            if (scene.IsSet == false)
                throw new ContentLoadException(scene, state.Id, "The scene path is empty.");

            if (_session.IsActive == false)
                throw new ContentLoadException(scene.ScenePath, state.Id,
                    "No network session runs. Start the host or the client before entering a state with Network scenes.");

            Scene loaded;
            if (_session.IsServer)
                loaded = await HostLoadAsync(scene, mode, state, progress, ct);
            else
                loaded = await ClientLoadAsync(scene, ct);

            progress?.Report(1f);
            return new LoadedNetworkScene(this, loaded, mode);
        }

        #endregion

        #region Host

        private sealed class HostOperation
        {
            public HostOperation(string sceneName, bool isLoad)
            {
                SceneName = sceneName;
                IsLoad = isLoad;
            }

            public string SceneName { get; }
            public bool IsLoad { get; }
            public readonly HashSet<ulong> Completed = new();
            public readonly UniTaskCompletionSource<Scene> Local = new();
            public readonly UniTaskCompletionSource<IReadOnlyList<ulong>> All = new();

            public void Fail(Exception e)
            {
                Local.TrySetException(e);
                All.TrySetException(e);
            }
        }

        private async UniTask<Scene> HostLoadAsync(StateScene scene, LoadSceneMode mode, GameStateContext state,
            IProgress<float> progress, CancellationToken ct)
        {
            var operation = new HostOperation(scene.SceneName, true);
            _hostOperation = operation;
            try
            {
                await StartHostEventAsync(() => _session.LoadScene(scene.ScenePath, mode), scene.ScenePath, state.Id, ct);

                // A scene load can't be cancelled; it finishes (and the machine unloads the state) before ct is checked
                var loaded = await operation.Local.Task;
                progress?.Report(0.5f);

                await WaitForClientsAsync(operation, state.Definition, true, ct);
                ct.ThrowIfCancellationRequested();
                return loaded;
            }
            finally
            {
                if (_hostOperation == operation)
                    _hostOperation = null;
            }
        }

        private async UniTask StartHostEventAsync(Func<NetworkSceneEventStart> start, string what, string owner,
            CancellationToken ct)
        {
            var waited = 0f;
            while (true)
            {
                var result = start();
                switch (result.Status)
                {
                    case NetworkSceneEventStatus.Started:
                        return;
                    case NetworkSceneEventStatus.Failed:
                        throw new ContentLoadException(what, owner, $"The network scene manager refused it: {result.Detail}.");
                }

                // Busy: an earlier scene event still waits for slow clients
                if (waited >= BUSY_LIMIT_SECONDS)
                    throw new ContentLoadException(what, owner, "Another network scene event is still running.");

                await _delay(TimeSpan.FromSeconds(BUSY_RETRY_SECONDS), ct);
                waited += BUSY_RETRY_SECONDS;
                if (_session.IsActive == false)
                    throw new ContentLoadException(what, owner, "The network session ended.");
            }
        }

        private async UniTask WaitForClientsAsync(HostOperation operation, GameStateDefinition state, bool report,
            CancellationToken ct)
        {
            IReadOnlyList<ulong> timedOut;
            bool byAdapter;
            var seconds = _settings.ClientLoadTimeout;
            if (seconds <= 0f)
            {
                timedOut = await operation.All.Task;
                byAdapter = false;
            }
            else
            {
                using var timer = CancellationTokenSource.CreateLinkedTokenSource(ct, _lifetime.Token);
                var (winner, reported, _) = await UniTask.WhenAny(operation.All.Task,
                    _delay(TimeSpan.FromSeconds(seconds), timer.Token).SuppressCancellationThrow());
                timer.Cancel();

                if (winner == 0)
                {
                    timedOut = reported;
                    byAdapter = false;
                }
                else
                {
                    ct.ThrowIfCancellationRequested();
                    timedOut = MissingClients(operation);
                    byAdapter = true;
                }
            }

            if (report && timedOut != null && timedOut.Count > 0)
                ReportTimedOut(new NetworkClientsTimedOut(state, operation.SceneName, timedOut, byAdapter));
        }

        private List<ulong> MissingClients(HostOperation operation)
        {
            var missing = new List<ulong>();
            foreach (var client in _session.ConnectedClientIds)
            {
                if (client != _session.LocalClientId && operation.Completed.Contains(client) == false)
                    missing.Add(client);
            }

            return missing;
        }

        private void ReportTimedOut(NetworkClientsTimedOut timedOut)
        {
            Debug.LogWarning(LOG_PREFIX + timedOut + ". The state continues without them.");
            try
            {
                ClientsTimedOut?.Invoke(timedOut);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
        }

        private void OnServerSceneEvent(NetworkSceneEvent e)
        {
            var operation = _hostOperation;
            if (operation == null || operation.SceneName != e.SceneName)
                return;

            switch (e.Type)
            {
                case NetworkSceneEventType.LoadComplete when operation.IsLoad:
                case NetworkSceneEventType.UnloadComplete when operation.IsLoad == false:
                    operation.Completed.Add(e.ClientId);
                    if (e.ClientId == _session.LocalClientId)
                        operation.Local.TrySetResult(e.Scene);
                    break;
                case NetworkSceneEventType.LoadEventCompleted when operation.IsLoad:
                case NetworkSceneEventType.UnloadEventCompleted when operation.IsLoad == false:
                    operation.All.TrySetResult(e.ClientsTimedOut);
                    break;
            }
        }

        #endregion

        #region Client

        /// <summary>A scene the host started loading on this client.</summary>
        private sealed class ClientLoad
        {
            private readonly ISceneActivation _activation;
            private readonly CancellationTokenSource _timer = new();

            public ClientLoad(string sceneName, ISceneActivation activation)
            {
                SceneName = sceneName;
                _activation = activation;
            }

            public string SceneName { get; }
            public bool IsHeld { get; private set; }
            public readonly UniTaskCompletionSource<Scene> Completed = new();
            public CancellationToken TimerToken => _timer.Token;

            public void Hold()
            {
                if (_activation == null || IsHeld)
                    return;

                _activation.Hold();
                IsHeld = true;
            }

            public void Release()
            {
                StopTimer();
                if (IsHeld == false)
                    return;

                IsHeld = false;
                _activation.Release();
            }

            public void StopTimer()
            {
                if (_timer.IsCancellationRequested == false)
                    _timer.Cancel();
            }
        }

        private void OnClientSceneEvent(NetworkSceneEvent e)
        {
            switch (e.Type)
            {
                case NetworkSceneEventType.Load:
                    OnClientLoadStarted(e);
                    break;
                case NetworkSceneEventType.LoadComplete when e.ClientId == _session.LocalClientId:
                    if (_clientLoads.TryGetValue(e.SceneName, out var load))
                        load.Completed.TrySetResult(e.Scene);
                    break;
            }
        }

        private void OnClientLoadStarted(NetworkSceneEvent e)
        {
            if (_scenes.TryGetValue(e.SceneName, out var entry) == false)
                return; // Not a state scene; Netcode loads it as usual

            if (_clientLoads.TryGetValue(e.SceneName, out var stale))
            {
                stale.Release();
                stale.Completed.TrySetCanceled();
            }

            var load = new ClientLoad(e.SceneName, e.Activation);
            _clientLoads[e.SceneName] = load;

            if (_clientWaiters.TryGetValue(e.SceneName, out var waiter))
            {
                // The state is already at its scene step with the parent container set: no need to hold
                _clientWaiters.Remove(e.SceneName);
                waiter.TrySetResult(load);
                return;
            }

            load.Hold();
            ReleaseAfterTimeoutAsync(load).Forget();

            if (e.Mode == LoadSceneMode.Single)
            {
                if (entry.Index != 0)
                {
                    Debug.LogWarning(LOG_PREFIX + $"The host loads '{e.SceneName}' as Single, but it is not the first " +
                                     $"scene of state '{entry.State.Id}'. Not following it.");
                    Forget(load);
                    return;
                }

                Follow(entry.State);
                return;
            }

            // Additive: one of the scenes of the state being entered (or the current one); its loader claims it
            var owner = _following ?? CurrentOrTarget();
            if (owner != entry.State)
            {
                Debug.LogWarning(LOG_PREFIX + $"The host loads '{e.SceneName}' of state '{entry.State.Id}' additively, but " +
                                 $"this client is in '{(owner != null ? owner.Id : "(none)")}'. Letting it load as is.");
                Forget(load);
            }
        }

        private void Forget(ClientLoad load)
        {
            load.Release();
            if (_clientLoads.TryGetValue(load.SceneName, out var current) && current == load)
                _clientLoads.Remove(load.SceneName);
        }

        private async UniTaskVoid ReleaseAfterTimeoutAsync(ClientLoad load)
        {
            var cancelled = await _delay(TimeSpan.FromSeconds(_settings.ActivationHoldTimeout), load.TimerToken)
                .SuppressCancellationThrow();
            if (cancelled || load.IsHeld == false)
                return;

            Debug.LogWarning(LOG_PREFIX + $"'{load.SceneName}' waited {_settings.ActivationHoldTimeout:0.#} s for its state " +
                             "to reach the scene step; letting it activate. Its SceneContext won't have the state " +
                             "container as parent.");
            load.Release();
        }

        private void Follow(GameStateDefinition state)
        {
            if (_machine == null)
            {
                Debug.LogError(LOG_PREFIX + $"The host loads state '{state.Id}', but the adapter has no state machine " +
                               "(Initialize or Attach wasn't called).");
                if (_clientLoads.TryGetValue(state.Scenes[0].SceneName, out var load))
                    Forget(load);
                return;
            }

            object payload = null;
            try
            {
                payload = FollowPayload?.Invoke(state);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }

            _following = state;
            FollowAsync(state, _machine.GoToExternallyLoaded(state, payload, _lifetime.Token)).Forget();
        }

        private async UniTaskVoid FollowAsync(GameStateDefinition state, UniTask<StateTransitionResult> transition)
        {
            var result = await transition;
            if (_following == state)
                _following = null;

            if (result.Succeeded)
                return;

            // Let the host's scenes finish, or Netcode would wait for this client forever
            foreach (var scene in state.Scenes)
            {
                if (scene != null && _clientLoads.TryGetValue(scene.SceneName, out var load))
                    Forget(load);
            }
        }

        private async UniTask<Scene> ClientLoadAsync(StateScene scene, CancellationToken ct)
        {
            var name = scene.SceneName;
            if (_clientLoads.TryGetValue(name, out var load) == false)
            {
                // The host hasn't started this scene yet (an additive scene after the first one)
                var waiter = new UniTaskCompletionSource<ClientLoad>();
                _clientWaiters[name] = waiter;
                try
                {
                    load = await waiter.Task.AttachExternalCancellation(ct);
                }
                finally
                {
                    if (_clientWaiters.TryGetValue(name, out var current) && current == waiter)
                        _clientWaiters.Remove(name);
                }
            }

            // The machine set SceneContext.ParentContainers to this state's container: let the scene wake up
            load.Release();
            try
            {
                return await load.Completed.Task.AttachExternalCancellation(ct);
            }
            finally
            {
                if (_clientLoads.TryGetValue(name, out var current) && current == load)
                    _clientLoads.Remove(name);
            }
        }

        #endregion

        #region Unload

        private sealed class LoadedNetworkScene : ILoadedStateScene
        {
            private readonly NetworkStateAdapter _adapter;

            public LoadedNetworkScene(NetworkStateAdapter adapter, Scene scene, LoadSceneMode mode)
            {
                _adapter = adapter;
                Scene = scene;
                Mode = mode;
            }

            public Scene Scene { get; }
            public LoadSceneMode Mode { get; }

            public UniTask UnloadAsync() => _adapter.UnloadAsync(this);
        }

        /// <summary>
        /// Host: additive scenes are unloaded through the network (clients follow); the first (Single) scene stays
        /// until the next Single load replaces it, because Netcode only unloads additive scenes. Client: nothing, the
        /// host decides. Without a session (after a disconnect) the scene is unloaded locally.
        /// </summary>
        private async UniTask UnloadAsync(LoadedNetworkScene loaded)
        {
            if (_session.IsSceneLoaded(loaded.Scene) == false)
                return;

            try
            {
                if (_session.IsActive == false)
                {
                    await UnloadLocallyAsync(loaded.Scene);
                    return;
                }

                if (_session.IsServer == false || loaded.Mode == LoadSceneMode.Single)
                    return;

                var operation = new HostOperation(loaded.Scene.name, false);
                _hostOperation = operation;
                try
                {
                    await StartHostEventAsync(() => _session.UnloadScene(loaded.Scene), loaded.Scene.name, "network",
                        _lifetime.Token);
                    await operation.Local.Task;
                    await WaitForClientsAsync(operation, null, false, _lifetime.Token);
                }
                finally
                {
                    if (_hostOperation == operation)
                        _hostOperation = null;
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception e)
            {
                Debug.LogWarning(LOG_PREFIX + $"Unloading '{loaded.Scene.name}' failed: {e.Message}");
            }
        }

        private static async UniTask UnloadLocallyAsync(Scene scene)
        {
            if (scene.IsValid() == false || scene.isLoaded == false)
                return;

            var operation = SceneManager.UnloadSceneAsync(scene);
            while (operation != null && operation.isDone == false)
                await UniTask.Yield();
        }

        #endregion

        #region Session and machine events

        private void OnSceneEvent(NetworkSceneEvent e)
        {
            if (_disposed)
                return;

            try
            {
                if (_session.IsServer)
                    OnServerSceneEvent(e);
                else
                    OnClientSceneEvent(e);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }
        }

        /// <summary>True while the application quits or the editor leaves Play Mode. The session that ends then is not
        /// routed to the offline state. Settable for tests.</summary>
        internal static bool IsApplicationExiting { get; set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void TrackApplicationExit()
        {
            IsApplicationExiting = false;
            Application.quitting -= OnApplicationQuitting;
            Application.quitting += OnApplicationQuitting;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
            UnityEditor.EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
#endif
        }

        private static void OnApplicationQuitting() => IsApplicationExiting = true;

#if UNITY_EDITOR
        private static void OnPlayModeStateChanged(UnityEditor.PlayModeStateChange change) =>
            IsApplicationExiting = change == UnityEditor.PlayModeStateChange.ExitingPlayMode;
#endif

        private void OnSessionEnded(NetworkSessionEnded ended)
        {
            if (_disposed)
                return;

            AbortAll($"The network session ended ({ended}).");
            _following = null;

            var offline = _settings.OfflineState;
            if (offline == null || _machine == null)
                return;

            if (CurrentOrTarget() == offline)
                return;

            // Quitting or leaving Play Mode shuts Netcode down too; scenes can't load any more, so don't route.
            if (IsApplicationExiting)
                return;

            Debug.Log(LOG_PREFIX + $"Session ended ({ended}); going to '{offline.Id}'.");
            _machine.GoTo(offline, ended).Forget();
        }

        private void AbortAll(string reason)
        {
            var error = new ContentLoadException("network", "network", reason);

            var loads = new List<ClientLoad>(_clientLoads.Values);
            _clientLoads.Clear();
            var waiters = new List<UniTaskCompletionSource<ClientLoad>>(_clientWaiters.Values);
            _clientWaiters.Clear();
            var operation = _hostOperation;
            _hostOperation = null;

            foreach (var load in loads)
            {
                load.Release();
                load.Completed.TrySetException(error);
            }

            foreach (var waiter in waiters)
                waiter.TrySetException(error);

            operation?.Fail(error);
        }

        /// <summary>The state being entered while the machine transitions, else the current one.</summary>
        private GameStateDefinition CurrentOrTarget()
        {
            if (_machine == null)
                return null;

            return _machine.IsTransitioning ? _transitionTarget : _machine.Current;
        }

        private void OnTransitionStarted(StateTransition transition) => _transitionTarget = transition.To;

        private void OnStateChanged(GameStateDefinition from, GameStateDefinition to) => _transitionTarget = null;

        private void OnTransitionFailed(StateTransitionFailure failure) => _transitionTarget = null;

        private static UniTask RealtimeDelay(TimeSpan time, CancellationToken ct) =>
            UniTask.Delay(time, DelayType.Realtime, PlayerLoopTiming.Update, ct);

        #endregion
    }
}
