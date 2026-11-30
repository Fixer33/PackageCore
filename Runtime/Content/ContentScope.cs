using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Core.Content
{
    /// <summary>A required asset or scene could not be loaded. Nothing is left held, so loading it again is safe.</summary>
    public sealed class ContentLoadException : Exception
    {
        public ContentLoadException(object key, string owner, string reason)
            : base($"Could not load '{key}' for '{owner}': {reason}")
        {
            Key = key;
            Owner = owner;
        }

        public object Key { get; }
        public string Owner { get; }
    }

    /// <summary>
    /// Loads content on behalf of one owner (the global scope, a game state, a view) and releases all of it when
    /// disposed. Loads of the same key from different scopes share one copy; it unloads when the last scope lets go.
    /// </summary>
    /// <remarks>
    /// <para>Every game state owns one scope, bound in its container; the global scope owns one too (bound with the id
    /// <see cref="GlobalId"/> as well). Leaving a state disposes its scope, which releases everything it loaded.</para>
    /// <para>Failed, cancelled and late loads (finished after the scope was disposed) are released, never leaked.
    /// There are no synchronous loads, because WebGL can't wait for one.</para>
    /// </remarks>
    public sealed class ContentScope : IDisposable
    {
        /// <summary>Zenject id of the global scope's binding, for code inside a state that needs the global scope.</summary>
        public const string GlobalId = "Global";

        private static readonly List<ContentScope> ActiveScopes = new();

        private readonly IContentBackend _backend;
        private readonly List<(object key, IContentOperation operation)> _held = new();
        private readonly List<(object key, ISceneContentOperation operation)> _scenes = new();
        private bool _disposed;

        public ContentScope(string owner, IContentBackend backend = null)
        {
            Owner = owner;
            _backend = backend ?? AddressablesContentBackend.Instance;
            ActiveScopes.Add(this);
        }

        public string Owner { get; }
        /// <summary>Number of assets held (each load counts once).</summary>
        public int HeldCount => _held.Count;
        /// <summary>Number of scenes loaded through this scope and not yet unloaded.</summary>
        public int SceneCount => _scenes.Count;
        public bool IsDisposed => _disposed;

        /// <summary>All scopes that are not disposed yet, oldest first.</summary>
        public static IReadOnlyList<ContentScope> Active => ActiveScopes;

        /// <summary>Loads an asset and holds it until the scope is disposed or <see cref="Release"/> is called.</summary>
        /// <param name="key">Address, label or AssetReference.</param>
        /// <exception cref="ContentLoadException">The load failed.</exception>
        /// <exception cref="OperationCanceledException">Cancelled, or the scope was disposed while loading.</exception>
        public async UniTask<T> LoadAsync<T>(object key, IProgress<float> progress = null,
            CancellationToken cancellationToken = default) where T : Object
        {
            ThrowIfDisposed();
            cancellationToken.ThrowIfCancellationRequested();

            IContentOperation operation;
            try
            {
                operation = _backend.Load<T>(key);
            }
            catch (Exception e)
            {
                throw new ContentLoadException(key, Owner, e.Message);
            }

            try
            {
                await WaitAsync(operation.WhenDone, () => operation.IsDone, () => operation.Progress, progress,
                    cancellationToken);
            }
            catch (OperationCanceledException)
            {
                // Let the load finish before releasing it
                operation.WhenDone(operation.Release);
                throw;
            }

            if (_disposed)
            {
                operation.Release();
                throw new OperationCanceledException($"'{Owner}' was released while loading '{key}'.");
            }

            if (operation.Succeeded == false || operation.Result is not T result)
            {
                var reason = operation.Error ?? "unknown error";
                operation.Release();
                throw new ContentLoadException(key, Owner, reason);
            }

            _held.Add((key, operation));
            progress?.Report(1f);
            return result;
        }

        /// <summary>Releases one load of <paramref name="asset"/> made through this scope, before the scope is
        /// disposed (for example when a view that is destroyed on hide goes away).</summary>
        /// <returns>False when this scope holds no load of that asset.</returns>
        public bool Release(Object asset)
        {
            if (asset == null)
                return false;

            for (int i = _held.Count - 1; i >= 0; i--)
            {
                if (_held[i].operation.Result != asset)
                    continue;

                var operation = _held[i].operation;
                _held.RemoveAt(i);
                operation.Release();
                return true;
            }

            return false;
        }

        /// <summary>
        /// Loads an Addressable scene and holds it until <see cref="UnloadSceneAsync"/> or <see cref="Dispose"/>.
        /// The scene is activated as soon as it is loaded.
        /// </summary>
        /// <param name="key">Address or AssetReference of the scene.</param>
        /// <param name="mode">Single replaces every loaded scene. Note that Addressables releases other Addressable
        /// scenes replaced by a Single load on its own.</param>
        /// <exception cref="ContentLoadException">The load failed; no scene is left loaded.</exception>
        /// <exception cref="OperationCanceledException">Cancelled, or the scope was disposed while loading. The scene
        /// is unloaded once its load finishes.</exception>
        public async UniTask<Scene> LoadSceneAsync(object key, LoadSceneMode mode = LoadSceneMode.Additive,
            IProgress<float> progress = null, CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            cancellationToken.ThrowIfCancellationRequested();

            ISceneContentOperation operation;
            try
            {
                operation = _backend.LoadScene(key, mode);
            }
            catch (Exception e)
            {
                throw new ContentLoadException(key, Owner, e.Message);
            }

            try
            {
                await WaitAsync(operation.WhenDone, () => operation.IsDone, () => operation.Progress, progress,
                    cancellationToken);
            }
            catch (OperationCanceledException)
            {
                operation.WhenDone(() => operation.Unload());
                throw;
            }

            if (_disposed)
            {
                operation.Unload();
                throw new OperationCanceledException($"'{Owner}' was released while loading scene '{key}'.");
            }

            if (operation.Succeeded == false)
            {
                var reason = operation.Error ?? "unknown error";
                operation.Unload();
                throw new ContentLoadException(key, Owner, reason);
            }

            _scenes.Add((key, operation));
            progress?.Report(1f);
            return operation.Scene;
        }

        /// <summary>Unloads a scene loaded through this scope and releases its content.</summary>
        /// <returns>Completes when the scene is unloaded. Completes right away when the scope doesn't hold it.</returns>
        public UniTask UnloadSceneAsync(Scene scene)
        {
            for (int i = 0; i < _scenes.Count; i++)
            {
                if (_scenes[i].operation.Scene != scene)
                    continue;

                var operation = _scenes[i].operation;
                _scenes.RemoveAt(i);
                var done = new UniTaskCompletionSource();
                operation.Unload(() => done.TrySetResult());
                return done.Task;
            }

            return UniTask.CompletedTask;
        }

        /// <summary>Releases every asset and unloads every scene this scope still holds (scene unloads finish
        /// asynchronously; use <see cref="UnloadSceneAsync"/> first when you need to wait for them).</summary>
        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;
            foreach (var (_, operation) in _held)
                operation.Release();
            _held.Clear();

            foreach (var (_, operation) in _scenes)
                operation.Unload();
            _scenes.Clear();

            ActiveScopes.Remove(this);
        }

        /// <summary>Who currently holds what, for finding content that is never released.</summary>
        public static string DescribeActive()
        {
            var text = new StringBuilder();
            foreach (var scope in ActiveScopes)
                scope.Describe(text);

            return text.ToString();
        }

        /// <summary>What this scope holds, one key per line.</summary>
        public string Describe()
        {
            var text = new StringBuilder();
            Describe(text);
            return text.ToString();
        }

        private void Describe(StringBuilder text)
        {
            text.Append(Owner).Append(": ").Append(HeldCount).Append(" assets, ").Append(SceneCount)
                .Append(" scenes\n");
            foreach (var (key, _) in _held)
                text.Append("  ").Append(key).Append('\n');
            foreach (var (key, _) in _scenes)
                text.Append("  scene ").Append(key).Append('\n');
        }

        private void ThrowIfDisposed()
        {
            if (_disposed)
                throw new ObjectDisposedException(Owner);
        }

        private static async UniTask WaitAsync(Action<Action> whenDone, Func<bool> isDone, Func<float> getProgress,
            IProgress<float> progress, CancellationToken cancellationToken)
        {
            var done = new UniTaskCompletionSource();
            whenDone(() => done.TrySetResult());

            while (progress != null && isDone() == false)
            {
                progress.Report(getProgress());
                await UniTask.Yield(PlayerLoopTiming.Update, cancellationToken);
            }

            if (cancellationToken.CanBeCanceled)
                await done.Task.AttachExternalCancellation(cancellationToken);
            else
                await done.Task;
        }
    }
}
