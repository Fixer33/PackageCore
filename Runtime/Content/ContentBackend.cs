using System;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.ResourceManagement.ResourceProviders;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Core.Content
{
    /// <summary>One running or finished asset load. Whoever started it must release it exactly once.</summary>
    public interface IContentOperation
    {
        bool IsDone { get; }
        bool Succeeded { get; }
        /// <summary>0..1.</summary>
        float Progress { get; }
        Object Result { get; }
        string Error { get; }
        /// <summary>Runs the callback when the load finishes, or right away if it already has.</summary>
        void WhenDone(Action callback);
        void Release();
    }

    /// <summary>One running or finished scene load. Whoever started it must unload it exactly once.</summary>
    public interface ISceneContentOperation
    {
        bool IsDone { get; }
        bool Succeeded { get; }
        /// <summary>0..1.</summary>
        float Progress { get; }
        /// <summary>The loaded scene. Only valid when <see cref="Succeeded"/>.</summary>
        Scene Scene { get; }
        string Error { get; }
        /// <summary>Runs the callback when the load finishes, or right away if it already has.</summary>
        void WhenDone(Action callback);
        /// <summary>Unloads the scene (if it loaded) and releases its content. <paramref name="onUnloaded"/> runs when
        /// that is done, or right away when there is nothing to unload. Calling it again does nothing but call back.</summary>
        void Unload(Action onUnloaded = null);
    }

    /// <summary>Where content comes from. Tests replace it to simulate slow, failed and cancelled loads.</summary>
    public interface IContentBackend
    {
        IContentOperation Load<T>(object key) where T : Object;
        ISceneContentOperation LoadScene(object key, LoadSceneMode mode);
    }

    /// <summary>Loads through Addressables, always asynchronously (WebGL can't wait for a load).</summary>
    public sealed class AddressablesContentBackend : IContentBackend
    {
        public static readonly AddressablesContentBackend Instance = new();

        public IContentOperation Load<T>(object key) where T : Object =>
            new AssetOperation<T>(Addressables.LoadAssetAsync<T>(key));

        public ISceneContentOperation LoadScene(object key, LoadSceneMode mode) =>
            new SceneOperation(Addressables.LoadSceneAsync(key, mode));

        private static float GetProgress(AsyncOperationHandle handle)
        {
            if (handle.IsValid() == false)
                return 0f;

            // While something downloads, the bytes say more than the operation's own step count
            var download = handle.GetDownloadStatus();
            return download.TotalBytes > 0 && download.IsDone == false ? download.Percent : handle.PercentComplete;
        }

        private sealed class AssetOperation<T> : IContentOperation where T : Object
        {
            private AsyncOperationHandle<T> _handle;
            private bool _released;

            public AssetOperation(AsyncOperationHandle<T> handle) => _handle = handle;

            public bool IsDone => _handle.IsValid() == false || _handle.IsDone;
            public bool Succeeded => _handle.IsValid() && _handle.Status == AsyncOperationStatus.Succeeded && _handle.Result != null;
            public float Progress => GetProgress(_handle);
            public Object Result => Succeeded ? _handle.Result : null;
            public string Error => _handle.IsValid() ? _handle.OperationException?.Message : "The load handle is not valid.";

            public void WhenDone(Action callback)
            {
                if (IsDone)
                    callback();
                else
                    _handle.Completed += _ => callback();
            }

            public void Release()
            {
                if (_released)
                    return;

                _released = true;
                if (_handle.IsValid())
                    Addressables.Release(_handle);
            }
        }

        private sealed class SceneOperation : ISceneContentOperation
        {
            private AsyncOperationHandle<SceneInstance> _handle;
            private bool _unloaded;

            public SceneOperation(AsyncOperationHandle<SceneInstance> handle) => _handle = handle;

            public bool IsDone => _handle.IsValid() == false || _handle.IsDone;
            public bool Succeeded => _handle.IsValid() && _handle.Status == AsyncOperationStatus.Succeeded && _handle.Result.Scene.IsValid();
            public float Progress => GetProgress(_handle);
            public Scene Scene => Succeeded ? _handle.Result.Scene : default;
            public string Error => _handle.IsValid() ? _handle.OperationException?.Message : "The load handle is not valid (the scene may have been replaced by a Single load).";

            public void WhenDone(Action callback)
            {
                if (IsDone)
                    callback();
                else
                    _handle.Completed += _ => callback();
            }

            public void Unload(Action onUnloaded = null)
            {
                if (_unloaded || _handle.IsValid() == false)
                {
                    _unloaded = true;
                    onUnloaded?.Invoke();
                    return;
                }

                _unloaded = true;
                if (Succeeded == false || _handle.Result.Scene.isLoaded == false)
                {
                    Addressables.Release(_handle);
                    onUnloaded?.Invoke();
                    return;
                }

                // Unloading the last loaded scene is not allowed; the caller makes sure another scene exists
                var unload = Addressables.UnloadSceneAsync(_handle, UnloadSceneOptions.None, true);
                if (unload.IsValid() == false || unload.IsDone)
                    onUnloaded?.Invoke();
                else
                    unload.Completed += _ => onUnloaded?.Invoke();
            }
        }
    }
}
