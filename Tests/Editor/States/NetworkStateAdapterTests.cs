using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using Core.States;
using Core.States.Networking;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Zenject;
using Object = UnityEngine.Object;

namespace Core.Editor.Tests.States
{
    /// <summary>
    /// <see cref="NetworkStateAdapter"/> with a fake network session and clock: host loads, client follow, timeouts
    /// and session end, without a running network or player loop.
    /// </summary>
    public class NetworkStateAdapterTests
    {
        private const string LOBBY = "Assets/Scenes/Lobby.unity";
        private const string LOBBY_UI = "Assets/Scenes/LobbyUI.unity";
        private const string LEVEL = "Assets/Scenes/Level.unity";

        private readonly List<Object> _created = new();
        private TestLog _log;
        private FakePresenter _presenter;
        private FakeNetworkSession _session;
        private FakeClock _clock;
        private GameStateDefinition _menu;
        private GameStateDefinition _lobby;
        private GameStateDefinition _level;
        private GameStatesConfig _config;
        private NetworkStateAdapter _adapter;
        private GameStateMachine _machine;

        [SetUp]
        public void SetUp()
        {
            _log = new TestLog();
            _presenter = new FakePresenter(_log);
            _session = new FakeNetworkSession();
            _clock = new FakeClock();

            _menu = State("Menu");
            _lobby = State("Lobby").WithScenes(new StateScene(StateSceneSource.Network, LOBBY),
                new StateScene(StateSceneSource.Network, LOBBY_UI));
            _level = State("Level").WithScenes(new StateScene(StateSceneSource.Network, LEVEL));
            _config = GameStatesConfig.Create(_menu, _menu, _lobby, _level).WithAnyStateTransitions(
                new GameStateTransition(_menu), new GameStateTransition(_lobby), new GameStateTransition(_level));
            _created.Add(_config);
        }

        [TearDown]
        public void TearDown()
        {
            _machine?.Dispose();
            _adapter?.Dispose();
            _adapter = null;
            _machine = null;
            SceneContext.ParentContainers = null;
            foreach (var created in _created)
            {
                if (created != null)
                    Object.DestroyImmediate(created);
            }

            _created.Clear();
        }

        #region Scene map

        [Test]
        public void SceneMapComesFromTheStateDefinitions()
        {
            Create(new NetworkStateSettings());

            Assert.AreSame(_lobby, _adapter.GetStateForScene("Lobby"));
            Assert.AreSame(_lobby, _adapter.GetStateForScene(LOBBY_UI));
            Assert.AreSame(_level, _adapter.GetStateForScene("Level"));
            Assert.IsNull(_adapter.GetStateForScene("Menu"));
            Assert.IsTrue(NetworkStateAdapter.IsNetworkState(_lobby));
            Assert.IsFalse(NetworkStateAdapter.IsNetworkState(_menu));
        }

        [Test]
        public void ASceneInTwoStatesIsReported()
        {
            var copy = State("Copy").WithScenes(new StateScene(StateSceneSource.Network, LEVEL));
            _config.WithAnyStateTransitions(new GameStateTransition(copy));
            var config = GameStatesConfig.Create(_menu, _menu, _level, copy);
            _created.Add(config);

            LogAssert.Expect(LogType.Error, new Regex("'Level' belongs to both 'Level' and 'Copy'"));
            var adapter = new NetworkStateAdapter(_session, config, new NetworkStateSettings(), null, _clock.Delay);

            Assert.AreSame(_level, adapter.GetStateForScene("Level"));
            adapter.Dispose();
        }

        #endregion

        #region Host

        [Test]
        public void HostLoadsThroughTheNetworkAndWaitsForEveryClient()
        {
            AsHost(0, 1, 2);
            Create(new NetworkStateSettings());
            Enter(_menu);

            var toLevel = _machine.GoTo(_level);

            CollectionAssert.AreEqual(new[] { $"load {LEVEL} Single" }, _session.Calls);
            Assert.IsNotNull(_session.ParentAtLoad, "The state container must be the scene parent during the load");
            _session.Raise(Complete("Level", 0));
            _session.Raise(Complete("Level", 1));
            Assert.AreEqual(UniTaskStatus.Pending, toLevel.Status, "Waits for every client");

            _session.Raise(Complete("Level", 2));
            _session.Raise(new NetworkSceneEvent(NetworkSceneEventType.LoadEventCompleted, "Level", LoadSceneMode.Single, 0));

            Assert.IsTrue(Result(toLevel).Succeeded);
            Assert.AreSame(_level, _machine.Current);
            Assert.AreSame(_machine.CurrentContext.Container, _session.ParentAtLoad);
        }

        [Test]
        public void HostGoesOnWithoutClientsAfterTheTimeoutAndReportsThem()
        {
            AsHost(0, 1, 2);
            Create(new NetworkStateSettings().WithClientLoadTimeout(5f));
            Enter(_menu);
            var reports = new List<NetworkClientsTimedOut>();
            _adapter.ClientsTimedOut += reports.Add;

            var toLevel = _machine.GoTo(_level);
            _session.Raise(Complete("Level", 0));
            _session.Raise(Complete("Level", 1));
            Assert.AreEqual(UniTaskStatus.Pending, toLevel.Status);

            LogAssert.Expect(LogType.Warning, new Regex("1 client\\(s\\) timed out loading Level"));
            _clock.Fire(5f);

            Assert.IsTrue(Result(toLevel).Succeeded);
            Assert.AreEqual(1, reports.Count);
            CollectionAssert.AreEqual(new ulong[] { 2 }, reports[0].ClientIds);
            Assert.IsTrue(reports[0].ByAdapterTimeout);
            Assert.AreSame(_level, reports[0].State);
        }

        [Test]
        public void HostReportsClientsThatNetcodeTimedOut()
        {
            AsHost(0, 1);
            Create(new NetworkStateSettings().WithClientLoadTimeout(0f));
            Enter(_menu);
            var reports = new List<NetworkClientsTimedOut>();
            _adapter.ClientsTimedOut += reports.Add;

            var toLevel = _machine.GoTo(_level);
            _session.Raise(Complete("Level", 0));
            LogAssert.Expect(LogType.Warning, new Regex("timed out loading Level"));
            _session.Raise(new NetworkSceneEvent(NetworkSceneEventType.LoadEventCompleted, "Level", LoadSceneMode.Single,
                0, clientsTimedOut: new ulong[] { 1 }));

            Assert.IsTrue(Result(toLevel).Succeeded);
            Assert.IsFalse(reports[0].ByAdapterTimeout);
            CollectionAssert.AreEqual(new ulong[] { 1 }, reports[0].ClientIds);
            Assert.IsEmpty(_clock.Pending, "No adapter timeout with 0");
        }

        [Test]
        public void HostWaitsWhileAnotherSceneEventRuns()
        {
            AsHost(0);
            Create(new NetworkStateSettings());
            Enter(_menu);
            _session.LoadResults.Enqueue(new NetworkSceneEventStart(NetworkSceneEventStatus.Busy));

            var toLevel = _machine.GoTo(_level);
            Assert.AreEqual(1, _session.Calls.Count);

            _clock.Fire(0.1f);
            Assert.AreEqual(2, _session.Calls.Count, "Retried");
            _session.Raise(Complete("Level", 0));
            _session.Raise(new NetworkSceneEvent(NetworkSceneEventType.LoadEventCompleted, "Level", LoadSceneMode.Single, 0));

            Assert.IsTrue(Result(toLevel).Succeeded);
        }

        [Test]
        public void HostLoadThatNetcodeRefusesFailsTheTransition()
        {
            AsHost(0);
            Create(new NetworkStateSettings());
            Enter(_menu);
            _session.LoadResults.Enqueue(new NetworkSceneEventStart(NetworkSceneEventStatus.Failed, "InvalidSceneName"));

            LogAssert.Expect(LogType.Error, new Regex("Menu → Level failed; no state is active.*InvalidSceneName"));
            var result = Result(_machine.GoTo(_level));

            Assert.AreEqual(StateTransitionStatus.Failed, result.Status);
        }

        [Test]
        public void EnteringANetworkStateWithoutASessionFails()
        {
            _session.IsActive = false;
            Create(new NetworkStateSettings());
            Enter(_menu);

            LogAssert.Expect(LogType.Error, new Regex("No network session runs"));
            var result = Result(_machine.GoTo(_level));

            Assert.AreEqual(StateTransitionStatus.Failed, result.Status);
        }

        #endregion

        #region Client

        [Test]
        public void ClientFollowsTheHostWithTheSceneHeldUntilTheStateContainerExists()
        {
            AsClient();
            Create(new NetworkStateSettings());
            Enter(_menu);
            var transitions = new List<StateTransition>();
            _machine.TransitionStarted += transitions.Add;
            var activation = new FakeActivation();

            _session.Raise(new NetworkSceneEvent(NetworkSceneEventType.Load, "Level", LoadSceneMode.Single, 5,
                activation: activation));

            CollectionAssert.AreEqual(new[] { "hold", "release" }, activation.Calls);
            Assert.IsNotNull(activation.ParentAtRelease, "The scene activates with the state container as parent");
            Assert.IsTrue(_machine.IsTransitioning, "Waits for the client's own load");
            Assert.IsEmpty(_session.Calls, "A client never starts loads itself");

            _session.Raise(Complete("Level", 5));

            Assert.AreSame(_level, _machine.Current);
            Assert.AreSame(_machine.CurrentContext.Container, activation.ParentAtRelease);
            Assert.IsTrue(transitions[0].ScenesLoadedExternally);
            Assert.IsNull(SceneContext.ParentContainers);
        }

        [Test]
        public void ClientIgnoresOtherClientsAndUnmappedScenes()
        {
            AsClient();
            Create(new NetworkStateSettings());
            Enter(_menu);
            var activation = new FakeActivation();

            _session.Raise(new NetworkSceneEvent(NetworkSceneEventType.Load, "Unrelated", LoadSceneMode.Single, 5,
                activation: activation));

            Assert.IsEmpty(activation.Calls);
            Assert.AreSame(_menu, _machine.Current);
            Assert.IsFalse(_machine.IsTransitioning);
        }

        [Test]
        public void ClientTakesTheStatesAdditiveScenesWhenTheHostLoadsThem()
        {
            AsClient();
            Create(new NetworkStateSettings());
            Enter(_menu);

            _session.Raise(new NetworkSceneEvent(NetworkSceneEventType.Load, "Lobby", LoadSceneMode.Single, 5,
                activation: new FakeActivation()));
            _session.Raise(Complete("Lobby", 5));
            Assert.IsTrue(_machine.IsTransitioning, "Waits for the host to load LobbyUI");

            var additive = new FakeActivation();
            _session.Raise(new NetworkSceneEvent(NetworkSceneEventType.Load, "LobbyUI", LoadSceneMode.Additive, 5,
                activation: additive));
            Assert.IsFalse(additive.Calls.Contains("hold"), "The state is at its scene step already");

            _session.Raise(Complete("LobbyUI", 5));

            Assert.AreSame(_lobby, _machine.Current);
            Assert.AreEqual(2, _machine.CurrentContext.Scenes.Count);
        }

        [Test]
        public void ClientReleasesAHeldSceneAfterTheHoldTimeout()
        {
            AsClient();
            Create(new NetworkStateSettings().WithActivationHoldTimeout(10f));
            var menuController = Controller(_menu, "Menu controller");
            menuController.Gate = new UniTaskCompletionSource();
            var toMenu = _machine.GoTo(_menu);
            var activation = new FakeActivation();

            _session.Raise(new NetworkSceneEvent(NetworkSceneEventType.Load, "Level", LoadSceneMode.Single, 5,
                activation: activation));
            CollectionAssert.AreEqual(new[] { "hold" }, activation.Calls, "Queued behind Menu, so still held");

            LogAssert.Expect(LogType.Warning, new Regex("'Level' waited 10 s"));
            _clock.Fire(10f);
            CollectionAssert.AreEqual(new[] { "hold", "release" }, activation.Calls);

            _session.Raise(Complete("Level", 5));
            menuController.Gate.TrySetResult();

            Assert.IsTrue(Result(toMenu).Succeeded);
            Assert.AreSame(_level, _machine.Current, "The follow still enters the state once the queue gets to it");
        }

        [Test]
        public void FailedFollowLetsTheHeldSceneActivate()
        {
            AsClient();
            Create(new NetworkStateSettings());
            Enter(_menu);
            _presenter.ThrowOnShowTransition = true;
            var activation = new FakeActivation();

            LogAssert.Expect(LogType.Error, new Regex("Menu → Level failed"));
            _session.Raise(new NetworkSceneEvent(NetworkSceneEventType.Load, "Level", LoadSceneMode.Single, 5,
                activation: activation));

            CollectionAssert.AreEqual(new[] { "hold", "release" }, activation.Calls);
            Assert.AreSame(_menu, _machine.Current);
        }

        [Test]
        public void FollowPayloadIsPassedToTheFollowedState()
        {
            AsClient();
            Create(new NetworkStateSettings());
            Enter(_menu);
            var payload = new TestPayload("from network variables");
            _adapter.FollowPayload = state => state == _level ? payload : null;

            _session.Raise(new NetworkSceneEvent(NetworkSceneEventType.Load, "Level", LoadSceneMode.Single, 5,
                activation: new FakeActivation()));
            _session.Raise(Complete("Level", 5));

            Assert.AreSame(payload, _machine.CurrentContext.Payload);
        }

        #endregion

        #region Session end

        [Test]
        public void SessionEndGoesToTheOfflineStateWithTheReason()
        {
            AsClient();
            Create(new NetworkStateSettings().WithOfflineState(_menu));
            Enter(_menu);
            _session.Raise(new NetworkSceneEvent(NetworkSceneEventType.Load, "Level", LoadSceneMode.Single, 5,
                activation: new FakeActivation()));
            _session.Raise(Complete("Level", 5));
            Assert.AreSame(_level, _machine.Current);

            _session.End(new NetworkSessionEnded(NetworkSessionEndReason.Disconnected, "Kicked"));

            Assert.AreSame(_menu, _machine.Current);
            var payload = (NetworkSessionEnded)_machine.CurrentContext.Payload;
            Assert.AreEqual(NetworkSessionEndReason.Disconnected, payload.Reason);
            Assert.AreEqual("Kicked", payload.Message);
        }

        [Test]
        public void SessionEndDoesNothingWhenAlreadyOffline()
        {
            AsClient();
            Create(new NetworkStateSettings().WithOfflineState(_menu));
            Enter(_menu);
            var changes = 0;
            _machine.StateChanged += (_, _) => changes++;

            _session.End(new NetworkSessionEnded(NetworkSessionEndReason.ConnectionFailed));

            Assert.AreEqual(0, changes);
            Assert.AreSame(_menu, _machine.Current);
        }

        [Test]
        public void SessionEndWhileTheApplicationExitsKeepsTheState()
        {
            AsClient();
            Create(new NetworkStateSettings().WithOfflineState(_menu));
            Enter(_menu);
            _session.Raise(new NetworkSceneEvent(NetworkSceneEventType.Load, "Level", LoadSceneMode.Single, 5,
                activation: new FakeActivation()));
            _session.Raise(Complete("Level", 5));
            Assert.AreSame(_level, _machine.Current);
            NetworkStateAdapter.IsApplicationExiting = true;
            try
            {
                _session.End(new NetworkSessionEnded(NetworkSessionEndReason.LocalShutdown));
            }
            finally
            {
                NetworkStateAdapter.IsApplicationExiting = false;
            }

            Assert.AreSame(_level, _machine.Current);
            Assert.IsFalse(_machine.IsTransitioning);
        }

        [Test]
        public void SessionEndWithoutOfflineStateKeepsTheState()
        {
            AsHost(0);
            Create(new NetworkStateSettings());
            Enter(_menu);

            _session.End(new NetworkSessionEnded(NetworkSessionEndReason.LocalShutdown, wasHost: true));

            Assert.AreSame(_menu, _machine.Current);
            Assert.IsFalse(_machine.IsTransitioning);
        }

        [Test]
        public void SessionEndWhileTheHostWaitsFailsTheLoadThenGoesOffline()
        {
            AsHost(0, 1);
            Create(new NetworkStateSettings().WithOfflineState(_menu));
            Enter(_menu);
            var toLevel = _machine.GoTo(_level);

            LogAssert.Expect(LogType.Error, new Regex("Menu → Level failed; no state is active.*session ended"));
            _session.End(new NetworkSessionEnded(NetworkSessionEndReason.TransportFailure, wasHost: true));

            Assert.AreEqual(StateTransitionStatus.Failed, Result(toLevel).Status);
            Assert.AreSame(_menu, _machine.Current);
            Assert.AreEqual(NetworkSessionEndReason.TransportFailure,
                ((NetworkSessionEnded)_machine.CurrentContext.Payload).Reason);
        }

        [Test]
        public void SessionEndWhileAClientFollowsReleasesTheSceneAndGoesOffline()
        {
            AsClient();
            Create(new NetworkStateSettings().WithOfflineState(_menu));
            Enter(_menu);
            var activation = new FakeActivation();
            _session.Raise(new NetworkSceneEvent(NetworkSceneEventType.Load, "Lobby", LoadSceneMode.Single, 5,
                activation: activation));
            _session.Raise(Complete("Lobby", 5));
            Assert.IsTrue(_machine.IsTransitioning, "Waiting for LobbyUI");

            LogAssert.Expect(LogType.Error, new Regex("Menu → Lobby failed; no state is active"));
            _session.End(new NetworkSessionEnded(NetworkSessionEndReason.Disconnected));

            Assert.AreSame(_menu, _machine.Current);
            Assert.IsFalse(_machine.IsTransitioning);
        }

        #endregion

        #region Helpers

        private GameStateDefinition State(string id)
        {
            var state = GameStateDefinition.Create(id);
            _created.Add(state);
            return state;
        }

        private TestController Controller(GameStateDefinition state, string name)
        {
            var controller = new TestController(name, _log);
            var installer = ScriptableObject.CreateInstance<TestInstaller>();
            installer.OnInstall = container =>
            {
                container.BindInterfacesAndSelfTo<TestController>().FromInstance(controller);
                container.QueueForInject(controller);
            };
            _created.Add(installer);
            state.WithInstallers(installer);
            return controller;
        }

        private void AsHost(params ulong[] clients)
        {
            _session.IsServer = true;
            _session.LocalClientId = 0;
            _session.Connected.AddRange(clients);
        }

        private void AsClient()
        {
            _session.IsServer = false;
            _session.LocalClientId = 5;
        }

        private void Create(NetworkStateSettings settings)
        {
            _adapter = new NetworkStateAdapter(_session, _config, settings, null, _clock.Delay);
            _machine = new GameStateMachine(_config, new DiContainer(), _presenter,
                new List<IStateSceneLoader> { _adapter }, new FakeContentBackend());
            _adapter.Attach(_machine);
        }

        private void Enter(GameStateDefinition state) => Assert.IsTrue(Result(_machine.GoTo(state)).Succeeded);

        private static NetworkSceneEvent Complete(string scene, ulong client) =>
            new(NetworkSceneEventType.LoadComplete, scene, LoadSceneMode.Single, client);

        private static StateTransitionResult Result(UniTask<StateTransitionResult> task)
        {
            Assert.AreEqual(UniTaskStatus.Succeeded, task.Status, "The transition should have finished");
            return task.GetAwaiter().GetResult();
        }

        #endregion
    }

    internal sealed class FakeNetworkSession : INetworkSceneSession
    {
        public bool IsActive { get; set; } = true;
        public bool IsServer { get; set; }
        public ulong LocalClientId { get; set; }
        public readonly List<ulong> Connected = new();
        public IReadOnlyList<ulong> ConnectedClientIds => Connected;
        public readonly List<string> Calls = new();
        public readonly Queue<NetworkSceneEventStart> LoadResults = new();
        public DiContainer ParentAtLoad { get; private set; }

        public event Action<NetworkSceneEvent> SceneEvent;
        public event Action<NetworkSessionEnded> Ended;

        public NetworkSceneEventStart LoadScene(string sceneNameOrPath, LoadSceneMode mode)
        {
            Calls.Add($"load {sceneNameOrPath} {mode}");
            ParentAtLoad = SceneContext.ParentContainers?.FirstOrDefault();
            return LoadResults.Count > 0 ? LoadResults.Dequeue() : NetworkSceneEventStart.Started;
        }

        public NetworkSceneEventStart UnloadScene(Scene scene)
        {
            Calls.Add($"unload {scene.name}");
            return NetworkSceneEventStart.Started;
        }

        public bool IsSceneLoaded(Scene scene) => false;

        public void Raise(NetworkSceneEvent e) => SceneEvent?.Invoke(e);

        public void End(NetworkSessionEnded ended)
        {
            IsActive = false;
            Ended?.Invoke(ended);
        }
    }

    internal sealed class FakeActivation : ISceneActivation
    {
        public readonly List<string> Calls = new();
        public DiContainer ParentAtRelease { get; private set; }

        public void Hold() => Calls.Add("hold");

        public void Release()
        {
            Calls.Add("release");
            ParentAtRelease = SceneContext.ParentContainers?.FirstOrDefault();
        }
    }

    /// <summary>Delays that finish when the test fires them.</summary>
    internal sealed class FakeClock
    {
        public readonly List<(float seconds, UniTaskCompletionSource source)> Pending = new();

        public UniTask Delay(TimeSpan time, CancellationToken ct)
        {
            if (ct.IsCancellationRequested)
                return UniTask.FromCanceled(ct);

            var source = new UniTaskCompletionSource();
            var entry = ((float)time.TotalSeconds, source);
            Pending.Add(entry);
            ct.Register(() =>
            {
                Pending.Remove(entry);
                source.TrySetCanceled();
            });
            return source.Task;
        }

        public void Fire(float seconds)
        {
            var due = Pending.FindAll(p => Mathf.Approximately(p.seconds, seconds));
            foreach (var entry in due)
            {
                Pending.Remove(entry);
                entry.source.TrySetResult();
            }
        }
    }
}
