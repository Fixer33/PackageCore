using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading;
using Core.States;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Zenject;
using Object = UnityEngine.Object;

namespace Core.Editor.Tests.States
{
    /// <summary>
    /// The machine with fakes: every await completes synchronously unless a test holds a gate, so the tests run
    /// without the player loop.
    /// </summary>
    public class GameStateMachineTests
    {
        private readonly List<Object> _created = new();
        private TestLog _log;
        private FakePresenter _presenter;
        private FakeContentBackend _backend;
        private DiContainer _global;
        private GameStateMachine _machine;

        [SetUp]
        public void SetUp()
        {
            _log = new TestLog();
            _presenter = new FakePresenter(_log);
            _backend = new FakeContentBackend();
            _global = new DiContainer();
        }

        [TearDown]
        public void TearDown()
        {
            _machine?.Dispose();
            _machine = null;
            foreach (var created in _created)
            {
                if (created != null)
                    Object.DestroyImmediate(created);
            }

            _created.Clear();
        }

        [Test]
        public void TransitionRunsThePipelineInOrder()
        {
            var a = State("A");
            var b = State("B").WithEntryView(typeof(TestEntryView));
            a.WithTransitions(new GameStateTransition(b, typeof(TestTransitionView)));
            var controllerA = Controller(a, "A controller");
            Controller(b, "B controller");
            WithRecordingModule(a);
            WithRecordingModule(b);
            CreateMachine(a, b);

            Assert.IsTrue(Go(a).Succeeded);
            _machine.StateChanged += (from, to) => _log.Add($"changed {from?.Id} → {to.Id}");
            _log.Entries.Clear();

            var result = Go(b);

            Assert.IsTrue(result.Succeeded, result.ToString());
            Assert.AreSame(b, _machine.Current);
            CollectionAssert.AreEqual(new[]
            {
                "show transition A → B TestTransitionView",
                "A module exit",
                "A controller dispose",
                "A module release",
                "B module install",
                "B controller initialize",
                "B module enter",
                "B controller initialize async",
                "B controller initialized async",
                "entry view B TestEntryView",
                "hide transition A → B",
                "changed A → B",
            }, _log.Entries, _log.ToString());
            Assert.IsTrue(controllerA.IsDisposed);
            Assert.AreEqual(1f, _presenter.LastProgress);
        }

        [Test]
        public void TransitionViewFallsBackToAnyStateThenDefault()
        {
            var a = State("A");
            var b = State("B");
            var c = State("C");
            a.WithTransitions(new GameStateTransition(b), new GameStateTransition(c));
            CreateMachine(a, b, c);
            _machine.Config.WithDefaultTransitionView(typeof(TestTransitionView))
                .WithAnyStateTransitions(new GameStateTransition(c, typeof(TestEntryView)));

            Assert.AreEqual(typeof(TestTransitionView), _machine.Config.GetTransitionView(a, b));
            Assert.AreEqual(typeof(TestEntryView), _machine.Config.GetTransitionView(a, c));
            Assert.AreEqual(typeof(TestTransitionView), _machine.Config.GetTransitionView(null, a));
        }

        [Test]
        public void GoToDuringATransitionIsQueued()
        {
            var a = State("A");
            var b = State("B");
            var c = State("C");
            a.WithTransitions(new GameStateTransition(b));
            b.WithTransitions(new GameStateTransition(c));
            var controllerB = Controller(b, "B controller");
            controllerB.Gate = new UniTaskCompletionSource();
            CreateMachine(a, b, c);
            Assert.IsTrue(Go(a).Succeeded);
            var changes = new List<string>();
            _machine.StateChanged += (from, to) => changes.Add($"{from.Id} → {to.Id}");

            var toB = _machine.GoTo(b);
            var toC = _machine.GoTo("C");

            Assert.IsTrue(_machine.IsTransitioning);
            Assert.AreEqual(UniTaskStatus.Pending, toB.Status);
            Assert.AreEqual(UniTaskStatus.Pending, toC.Status);
            Assert.IsFalse(_log.Entries.Exists(e => e.Contains("C")), "C must wait for B");

            controllerB.Gate.TrySetResult();

            Assert.IsTrue(Result(toB).Succeeded);
            Assert.IsTrue(Result(toC).Succeeded);
            Assert.AreSame(c, _machine.Current);
            Assert.IsFalse(_machine.IsTransitioning);
            CollectionAssert.AreEqual(new[] { "A → B", "B → C" }, changes);
            Assert.IsTrue(controllerB.IsDisposed);
        }

        [Test]
        public void CancellingAQueuedGoToDropsIt()
        {
            var a = State("A");
            var b = State("B");
            a.WithTransitions(new GameStateTransition(b));
            var controllerA = Controller(a, "A controller");
            controllerA.Gate = new UniTaskCompletionSource();
            CreateMachine(a, b);
            var cts = new CancellationTokenSource();

            var toA = _machine.GoTo(a);
            var toB = _machine.GoTo(b, null, cts.Token);
            cts.Cancel();

            Assert.AreEqual(StateTransitionStatus.Cancelled, Result(toB).Status);
            controllerA.Gate.TrySetResult();
            Assert.IsTrue(Result(toA).Succeeded);
            Assert.AreSame(a, _machine.Current);
        }

        [Test]
        public void LeavingAStateDisposesItsContainerContentAndRoot()
        {
            var a = State("A");
            var b = State("B");
            a.WithTransitions(new GameStateTransition(b));
            var controller = Controller(a, "A controller");
            CreateMachine(a, b);
            Go(a);
            var context = _machine.CurrentContext;
            Assert.IsTrue(context.IsActive);
            Assert.AreSame(context.Container, controller.State.Container);
            Assert.AreSame(_global, context.Container.ParentContainers[0]);
            Assert.IsNotNull(context.Root);
            Assert.IsFalse(context.Content.IsDisposed);

            Go(b);

            Assert.IsTrue(controller.IsDisposed);
            Assert.IsTrue(context.Content.IsDisposed);
            Assert.IsTrue(context.Lifetime.IsCancellationRequested);
            Assert.IsFalse(context.IsActive);
            Assert.IsTrue(context.Root == null, "The state root must be destroyed");
            Assert.AreNotSame(context.Container, _machine.CurrentContext.Container);
        }

        [Test]
        public void FailedInitializationTearsTheNewStateDownAndKeepsTheTransitionView()
        {
            var a = State("A");
            var b = State("B");
            a.WithTransitions(new GameStateTransition(b));
            var controllerB = Controller(b, "B controller");
            controllerB.ThrowOnInitialize = new InvalidOperationException("Boom");
            CreateMachine(a, b);
            Go(a);
            StateTransitionFailure failure = null;
            _machine.TransitionFailed += f => failure = f;
            var changed = false;
            _machine.StateChanged += (_, _) => changed = true;
            _log.Entries.Clear();

            LogAssert.Expect(LogType.Error, new Regex("A → B failed; no state is active.*Boom"));
            var result = Go(b);

            Assert.AreEqual(StateTransitionStatus.Failed, result.Status);
            Assert.IsInstanceOf<InvalidOperationException>(result.Exception);
            Assert.IsNotNull(failure);
            Assert.IsTrue(failure.StateLost);
            Assert.AreSame(b, failure.Transition.To);
            Assert.IsNull(_machine.Current);
            Assert.IsFalse(changed);
            Assert.IsTrue(controllerB.IsDisposed, "The partly entered state must be disposed");
            Assert.IsFalse(_log.Entries.Exists(e => e.StartsWith("hide transition")), "The transition view stays");

            // The project can retry or go elsewhere; from no state every target is allowed
            controllerB.ThrowOnInitialize = null;
            Assert.IsTrue(Go(a).Succeeded);
            Assert.AreSame(a, _machine.Current);
        }

        [Test]
        public void FailureBeforeExitKeepsTheOldState()
        {
            var a = State("A");
            var b = State("B");
            a.WithTransitions(new GameStateTransition(b));
            var controllerA = Controller(a, "A controller");
            CreateMachine(a, b);
            Go(a);
            StateTransitionFailure failure = null;
            _machine.TransitionFailed += f => failure = f;
            _presenter.ThrowOnShowTransition = true;

            LogAssert.Expect(LogType.Error, new Regex("A → B failed:"));
            var result = Go(b);

            Assert.AreEqual(StateTransitionStatus.Failed, result.Status);
            Assert.IsFalse(failure.StateLost);
            Assert.AreSame(a, _machine.Current);
            Assert.IsFalse(controllerA.IsDisposed);
        }

        [Test]
        public void FailedEntryViewTearsTheNewStateDown()
        {
            var a = State("A").WithEntryView(typeof(TestEntryView));
            var controller = Controller(a, "A controller");
            CreateMachine(a);
            _presenter.ThrowOnEntryView = true;

            LogAssert.Expect(LogType.Error, new Regex("failed; no state is active.*Entry view broke"));
            var result = Go(a);

            Assert.AreEqual(StateTransitionStatus.Failed, result.Status);
            Assert.IsNull(_machine.Current);
            Assert.IsTrue(controller.IsDisposed);
        }

        [Test]
        public void UndeclaredTransitionLogsAnErrorButRuns()
        {
            var a = State("A");
            var b = State("B");
            CreateMachine(a, b);
            Go(a);

            LogAssert.Expect(LogType.Error, new Regex("Transition A → B is not declared"));
            var result = Go(b);

            Assert.IsTrue(result.Succeeded);
            Assert.AreSame(b, _machine.Current);
        }

        [Test]
        public void AnyStateTransitionCountsAsDeclared()
        {
            var a = State("A");
            var b = State("B");
            CreateMachine(a, b);
            _machine.Config.WithAnyStateTransitions(new GameStateTransition(b));
            Go(a);

            Assert.IsTrue(Go(b).Succeeded);
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void UnknownIdFails()
        {
            var a = State("A");
            CreateMachine(a);

            LogAssert.Expect(LogType.Error, new Regex("No state with id 'Nope'"));
            var result = Result(_machine.GoTo("Nope"));

            Assert.AreEqual(StateTransitionStatus.Failed, result.Status);
            Assert.IsNull(_machine.Current);
        }

        [Test]
        public void PayloadReachesInitializersAndInjection()
        {
            var a = State("A");
            var controller = Controller(a, "A controller");
            CreateMachine(a);
            var payload = new TestPayload("level 3");

            Assert.IsTrue(Go(a, payload).Succeeded);

            Assert.AreSame(payload, controller.ReceivedPayload);
            Assert.AreSame(payload, controller.Payload.Value);
            Assert.AreSame(payload, controller.PayloadByInterface.Value);
            Assert.AreSame(payload, _machine.CurrentContext.Payload);
        }

        [Test]
        public void SceneLoadersGetTheStateContainerAsSceneParent()
        {
            var a = State("A").WithScenes(new StateScene(StateSceneSource.Network, "Assets/Scenes/Lobby.unity"),
                new StateScene(StateSceneSource.Network, "Assets/Scenes/LobbyUI.unity"));
            var b = State("B");
            a.WithTransitions(new GameStateTransition(b));
            Controller(a, "A controller");
            var loader = new FakeNetworkSceneLoader(_log);
            CreateMachine(new List<IStateSceneLoader> { loader }, a, b);

            Assert.IsTrue(Go(a).Succeeded);
            var container = _machine.CurrentContext.Container;
            Assert.AreSame(container, loader.ParentAtLoad);
            Assert.IsNull(SceneContext.ParentContainers, "Must not leak to unrelated scenes");
            Assert.AreEqual(2, _machine.CurrentContext.Scenes.Count);

            Go(b);

            var unloads = _log.Entries.FindAll(e => e.StartsWith("unload scene"));
            CollectionAssert.AreEqual(new[] { "unload scene LobbyUI", "unload scene Lobby" }, unloads);
            var firstLoad = _log.Entries.FindIndex(e => e.StartsWith("load scene Lobby "));
            Assert.AreEqual("load scene Lobby Single", _log.Entries[firstLoad]);
            Assert.AreEqual("load scene LobbyUI Additive", _log.Entries[firstLoad + 1]);
            // Scenes go before the controllers they depend on
            Assert.Less(_log.Entries.IndexOf("unload scene Lobby"), _log.Entries.IndexOf("A controller dispose"));
        }

        [Test]
        public void ExternallyLoadedEntryLeavesOldScenesToTheExternalLoad()
        {
            var a = State("A").WithScenes(new StateScene(StateSceneSource.Network, "Assets/Scenes/Lobby.unity"));
            var b = State("B").WithScenes(new StateScene(StateSceneSource.Network, "Assets/Scenes/Level.unity"));
            a.WithTransitions(new GameStateTransition(b));
            b.WithTransitions(new GameStateTransition(a));
            Controller(a, "A controller");
            var loader = new FakeNetworkSceneLoader(_log);
            CreateMachine(new List<IStateSceneLoader> { loader }, a, b);
            Assert.IsTrue(Go(a).Succeeded);
            var transitions = new List<StateTransition>();
            _machine.TransitionStarted += transitions.Add;
            _log.Entries.Clear();

            var result = Result(_machine.GoToExternallyLoaded(b));

            Assert.IsTrue(result.Succeeded, result.ToString());
            Assert.AreSame(b, _machine.Current);
            Assert.IsTrue(transitions[0].ScenesLoadedExternally);
            Assert.IsTrue(result.Transition.ScenesLoadedExternally);
            Assert.IsFalse(_log.Entries.Exists(e => e.StartsWith("unload scene")), _log.ToString());
            Assert.Contains("A controller dispose", _log.Entries);
            // The new state's scenes still go through the loader, with the state container as parent
            Assert.Contains("load scene Level Single", _log.Entries);
            Assert.AreSame(_machine.CurrentContext.Container, loader.ParentAtLoad);
            Assert.AreEqual(1, _machine.CurrentContext.Scenes.Count);

            // A normal GoTo afterwards unloads again
            Go(a);
            Assert.Contains("unload scene Level", _log.Entries);
        }

        [Test]
        public void MissingSceneLoaderFailsTheTransition()
        {
            var a = State("A").WithScenes(new StateScene(StateSceneSource.Network, "Assets/Scenes/Lobby.unity"));
            CreateMachine(a);

            LogAssert.Expect(LogType.Error, new Regex("No scene loader for Network scenes"));
            var result = Go(a);

            Assert.AreEqual(StateTransitionStatus.Failed, result.Status);
        }

        [Test]
        public void InitializeEntersTheInitialStateWithoutServices()
        {
            var a = State("A");
            CreateMachine(a);

            _machine.Initialize();

            Assert.AreSame(a, _machine.Current);
        }

        [Test]
        public void DisposeTearsTheCurrentStateDown()
        {
            var a = State("A");
            var controller = Controller(a, "A controller");
            CreateMachine(a);
            Go(a);
            var context = _machine.CurrentContext;

            _machine.Dispose();

            Assert.IsTrue(controller.IsDisposed);
            Assert.IsTrue(context.Content.IsDisposed);
            Assert.IsNull(_machine.Current);
            Assert.AreEqual(StateTransitionStatus.Cancelled, Result(_machine.GoTo(a)).Status);
        }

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
                // FromInstance doesn't inject on its own
                container.QueueForInject(controller);
            };
            _created.Add(installer);
            var installers = new List<ScriptableObjectInstaller>(state.Installers) { installer };
            state.WithInstallers(installers.ToArray());
            return controller;
        }

        private void WithRecordingModule(GameStateDefinition state) =>
            state.WithModules(new RecordingModule { Log = _log });

        private void CreateMachine(params GameStateDefinition[] states) => CreateMachine(null, states);

        private void CreateMachine(List<IStateSceneLoader> loaders, params GameStateDefinition[] states)
        {
            var config = GameStatesConfig.Create(states[0], states);
            _created.Add(config);
            _machine = new GameStateMachine(config, _global, _presenter, loaders, _backend);
        }

        private StateTransitionResult Go(GameStateDefinition state, object payload = null) =>
            Result(_machine.GoTo(state, payload));

        private static StateTransitionResult Result(UniTask<StateTransitionResult> task)
        {
            Assert.AreEqual(UniTaskStatus.Succeeded, task.Status, "The transition should have finished synchronously");
            return task.GetAwaiter().GetResult();
        }

        #endregion
    }
}
