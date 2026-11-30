using System;
using Cysharp.Threading.Tasks;
using UnityEngine;
using Zenject;
using Object = UnityEngine.Object;

namespace Core.Layout
{
    public interface IScreenLayoutService
    {
        /// <summary>The layout as of the last check.</summary>
        ScreenLayout Current { get; }

        /// <summary>Raised once per frame at most, at the end of the frame in which the layout changed:
        /// (old layout, new layout). Any change counts, including a size change with the same orientation.</summary>
        event Action<ScreenLayout, ScreenLayout> LayoutChanged;

        /// <summary>Checks the screen now and raises <see cref="LayoutChanged"/> if it changed.</summary>
        void Refresh();
    }

    /// <summary>
    /// Detects screen layout changes without polling every frame. A hidden root canvas gets
    /// <c>OnRectTransformDimensionsChange</c> whenever the screen (or the editor's Game view) is resized; the check
    /// runs once at the end of that frame.
    /// </summary>
    /// <remarks>
    /// Turning a phone from landscape-left to landscape-right moves the safe area without resizing the screen. On
    /// Android and iOS players the service therefore also compares the safe area every
    /// <see cref="SafeAreaCheckInterval"/> seconds (0 turns it off). Nothing else is polled.
    /// </remarks>
    public sealed class ScreenLayoutService : IScreenLayoutService, IInitializable, IDisposable
    {
        private ScreenLayoutDetector _detector;
        private bool _checkQueued;
        private bool _disposed;

        public ScreenLayoutService()
        {
            Current = ScreenLayout.FromScreen();
        }

        public ScreenLayout Current { get; private set; }
        public event Action<ScreenLayout, ScreenLayout> LayoutChanged;

        /// <summary>Seconds between safe area checks on Android and iOS players. Set before Initialize.</summary>
        public float SafeAreaCheckInterval { get; set; } = 1f;

        public void Initialize()
        {
            if (Application.isPlaying == false || _detector != null)
                return;

            var gameObject = new GameObject("[ScreenLayoutDetector]")
            {
                hideFlags = HideFlags.HideInHierarchy | HideFlags.NotEditable
            };
            Object.DontDestroyOnLoad(gameObject);

            // A root canvas follows the screen size. It has no graphics, so it costs nothing to render.
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = short.MinValue;

            _detector = gameObject.AddComponent<ScreenLayoutDetector>();
            _detector.DimensionsChanged += QueueCheck;

#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
            if (SafeAreaCheckInterval > 0f)
                _detector.StartSafeAreaChecks(SafeAreaCheckInterval, QueueCheck);
#endif
            Refresh();
        }

        public void Refresh()
        {
            var layout = ScreenLayout.FromScreen();
            if (layout == Current)
                return;

            var old = Current;
            Current = layout;
            LayoutChanged?.Invoke(old, layout);
        }

        public void Dispose()
        {
            _disposed = true;
            LayoutChanged = null;
            if (_detector == null)
                return;

            _detector.DimensionsChanged -= QueueCheck;
            Object.Destroy(_detector.gameObject);
            _detector = null;
        }

        private void QueueCheck()
        {
            if (_checkQueued || _disposed)
                return;

            _checkQueued = true;
            CheckAtEndOfFrame().Forget();
        }

        private async UniTaskVoid CheckAtEndOfFrame()
        {
            // Debounce: several resize callbacks in one frame cause one check
            await UniTask.Yield(PlayerLoopTiming.PostLateUpdate);
            _checkQueued = false;
            if (_disposed == false)
                Refresh();
        }
    }
}
