using System;
using UnityEngine;

namespace Core.Layout
{
    /// <summary>Sits on the hidden root canvas of <see cref="ScreenLayoutService"/> and reports resizes. Contains no
    /// views. Created by the service; don't add it by hand.</summary>
    [AddComponentMenu("")]
    [DisallowMultipleComponent]
    public sealed class ScreenLayoutDetector : MonoBehaviour
    {
        private Action _safeAreaCheck;
        private Rect _lastSafeArea;

        public event Action DimensionsChanged;

        private void OnRectTransformDimensionsChange() => DimensionsChanged?.Invoke();

        internal void StartSafeAreaChecks(float interval, Action onChanged)
        {
            _safeAreaCheck = onChanged;
            _lastSafeArea = Screen.safeArea;
            InvokeRepeating(nameof(CheckSafeArea), interval, interval);
        }

        private void CheckSafeArea()
        {
            var safeArea = Screen.safeArea;
            if (safeArea == _lastSafeArea)
                return;

            _lastSafeArea = safeArea;
            _safeAreaCheck?.Invoke();
        }
    }
}
