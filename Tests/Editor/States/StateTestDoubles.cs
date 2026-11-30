using System;
using System.Collections.Generic;
using System.Threading;
using Core.Content;
using Core.States;
using Cysharp.Threading.Tasks;
using UnityEngine.SceneManagement;
using Zenject;

namespace Core.Editor.Tests.States
{
    /// <summary>Shared log of everything the doubles do, in order.</summary>
    public sealed class TestLog
    {
        public readonly List<string> Entries = new();
        public void Add(string entry) => Entries.Add(entry);
        public override string ToString() => string.Join("\n", Entries);
    }

    public sealed class FakePresenter : IStateTransitionPresenter
    {
        private readonly TestLog _log;

        public FakePresenter(TestLog log) => _log = log;

        public bool ThrowOnShowTransition { get; set; }
        public bool ThrowOnEntryView { get; set; }
        public float LastProgress { get; private set; }

        public UniTask ShowTransitionAsync(StateTransition transition, CancellationToken ct)
        {
            _log.Add($"show transition {transition} {transition.TransitionView?.Name}");
            if (ThrowOnShowTransition)
                throw new InvalidOperationException("Transition view broke");
            return UniTask.CompletedTask;
        }

        public void ReportProgress(StateTransition transition, float progress) => LastProgress = progress;

        public UniTask ShowEntryViewAsync(GameStateContext state, Type entryView, CancellationToken ct)
        {
            _log.Add($"entry view {state.Id} {entryView.Name}");
            if (ThrowOnEntryView)
                throw new InvalidOperationException("Entry view broke");
            return UniTask.CompletedTask;
        }

        public UniTask HideTransitionAsync(StateTransition transition)
        {
            _log.Add($"hide transition {transition}");
            return UniTask.CompletedTask;
        }
    }

    [Serializable]
    public sealed class RecordingModule : GameStateModule
    {
        // Tests only: a real module keeps no per-run state in fields
        [NonSerialized] public TestLog Log;

        public override void InstallBindings(GameStateContext state) => Log.Add($"{state.Id} module install");

        public override UniTask EnterAsync(GameStateContext state, IProgress<float> progress, CancellationToken ct)
        {
            Log.Add($"{state.Id} module enter");
            return UniTask.CompletedTask;
        }

        public override UniTask ExitAsync(GameStateContext state)
        {
            Log.Add($"{state.Id} module exit");
            return UniTask.CompletedTask;
        }

        public override void Release(GameStateContext state) => Log.Add($"{state.Id} module release");
    }

    public interface ITestPayload
    {
        string Text { get; }
    }

    public sealed class TestPayload : ITestPayload
    {
        public TestPayload(string text) => Text = text;
        public string Text { get; }
    }

    public sealed class TestController : IInitializable, IAsyncInitializable, IDisposable
    {
        private readonly string _name;
        private readonly TestLog _log;

        [InjectOptional] public IStatePayload<TestPayload> Payload;
        [InjectOptional] public IStatePayload<ITestPayload> PayloadByInterface;
        [Inject] public GameStateContext State;

        public TestController(string name, TestLog log)
        {
            _name = name;
            _log = log;
        }

        /// <summary>When set, InitializeAsync waits for it.</summary>
        public UniTaskCompletionSource Gate { get; set; }
        public Exception ThrowOnInitialize { get; set; }
        public object ReceivedPayload { get; private set; }
        public bool IsDisposed { get; private set; }

        public void Initialize() => _log.Add($"{_name} initialize");

        public async UniTask InitializeAsync(object payload, CancellationToken ct)
        {
            ReceivedPayload = payload;
            _log.Add($"{_name} initialize async");
            if (Gate != null)
                await Gate.Task;
            if (ThrowOnInitialize != null)
                throw ThrowOnInitialize;
            _log.Add($"{_name} initialized async");
        }

        public void Dispose()
        {
            IsDisposed = true;
            _log.Add($"{_name} dispose");
        }
    }

    /// <summary>Stands in for the Netcode adapter: loads Network scenes without touching SceneManager.</summary>
    public sealed class FakeNetworkSceneLoader : IStateSceneLoader
    {
        private readonly TestLog _log;

        public FakeNetworkSceneLoader(TestLog log) => _log = log;

        public DiContainer ParentAtLoad { get; private set; }

        public bool CanLoad(StateScene scene) => scene.Source == StateSceneSource.Network;

        public UniTask<ILoadedStateScene> LoadAsync(StateScene scene, LoadSceneMode mode, GameStateContext state,
            IProgress<float> progress, CancellationToken ct)
        {
            foreach (var parent in SceneContext.ParentContainers ?? Array.Empty<DiContainer>())
                ParentAtLoad = parent;

            _log.Add($"load scene {scene.SceneName} {mode}");
            return UniTask.FromResult<ILoadedStateScene>(new Loaded(_log, scene.SceneName));
        }

        private sealed class Loaded : ILoadedStateScene
        {
            private readonly TestLog _log;
            private readonly string _name;

            public Loaded(TestLog log, string name)
            {
                _log = log;
                _name = name;
            }

            public Scene Scene => default;

            public UniTask UnloadAsync()
            {
                _log.Add($"unload scene {_name}");
                return UniTask.CompletedTask;
            }
        }
    }

    /// <summary>A content backend whose loads finish when the test says so.</summary>
    public sealed class FakeContentBackend : IContentBackend
    {
        public readonly List<FakeOperation> Loads = new();
        public readonly List<FakeSceneOperation> SceneLoads = new();

        public IContentOperation Load<T>(object key) where T : UnityEngine.Object
        {
            var operation = new FakeOperation(key);
            Loads.Add(operation);
            return operation;
        }

        public ISceneContentOperation LoadScene(object key, LoadSceneMode mode)
        {
            var operation = new FakeSceneOperation(key);
            SceneLoads.Add(operation);
            return operation;
        }
    }

    public sealed class FakeOperation : IContentOperation
    {
        private Action _done;

        public FakeOperation(object key) => Key = key;

        public object Key { get; }
        public int ReleaseCount { get; private set; }
        public bool IsDone { get; private set; }
        public bool Succeeded { get; private set; }
        public float Progress => IsDone ? 1f : 0f;
        public UnityEngine.Object Result { get; private set; }
        public string Error { get; private set; }

        public void Complete(UnityEngine.Object result)
        {
            Result = result;
            Succeeded = true;
            Finish();
        }

        public void Fail(string error)
        {
            Error = error;
            Finish();
        }

        public void WhenDone(Action callback)
        {
            if (IsDone)
                callback();
            else
                _done += callback;
        }

        public void Release() => ReleaseCount++;

        private void Finish()
        {
            IsDone = true;
            var done = _done;
            _done = null;
            done?.Invoke();
        }
    }

    public sealed class FakeSceneOperation : ISceneContentOperation
    {
        private Action _done;

        public FakeSceneOperation(object key) => Key = key;

        public object Key { get; }
        public int UnloadCount { get; private set; }
        public bool IsDone { get; private set; }
        public bool Succeeded { get; private set; }
        public float Progress => IsDone ? 1f : 0f;
        public Scene Scene => default;
        public string Error { get; private set; }

        public void Complete()
        {
            Succeeded = true;
            Finish();
        }

        public void Fail(string error)
        {
            Error = error;
            Finish();
        }

        public void WhenDone(Action callback)
        {
            if (IsDone)
                callback();
            else
                _done += callback;
        }

        public void Unload(Action onUnloaded = null)
        {
            UnloadCount++;
            onUnloaded?.Invoke();
        }

        private void Finish()
        {
            IsDone = true;
            var done = _done;
            _done = null;
            done?.Invoke();
        }
    }

    public sealed class TestTransitionView : UI.IView
    {
        public event EventHandler<UI.ViewVisibilityArgs> VisibilityChanged { add { } remove { } }
        public bool IsInHierarchy => false;
        public UnityEngine.GameObject GameObject => null;
        bool UI.IView.IsObjectAlive => false;
        public void Show(Action onComplete = null, Action onHide = null, UI.IViewData data = null) { }
        public void Hide(Action onComplete = null) { }
        public void ShowInstant(UI.IViewData data = null) { }
        public void HideInstant() { }
        public bool IsVisible() => false;
    }

    public sealed class TestEntryView : UI.IView
    {
        public event EventHandler<UI.ViewVisibilityArgs> VisibilityChanged { add { } remove { } }
        public bool IsInHierarchy => false;
        public UnityEngine.GameObject GameObject => null;
        bool UI.IView.IsObjectAlive => false;
        public void Show(Action onComplete = null, Action onHide = null, UI.IViewData data = null) { }
        public void Hide(Action onComplete = null) { }
        public void ShowInstant(UI.IViewData data = null) { }
        public void HideInstant() { }
        public bool IsVisible() => false;
    }
}
