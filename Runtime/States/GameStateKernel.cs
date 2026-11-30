using UnityEngine;
using Zenject;

namespace Core.States
{
    /// <summary>Ticks a state's <c>ITickable</c>, <c>IFixedTickable</c> and <c>ILateTickable</c> bindings while the
    /// state is active. Added to the state's root by the machine; don't add it by hand.</summary>
    [AddComponentMenu("")]
    [DisallowMultipleComponent]
    public sealed class GameStateKernel : MonoBehaviour
    {
        private TickableManager _tickables;

        internal void Bind(TickableManager tickables)
        {
            _tickables = tickables;
            enabled = false;
        }

        private void Update() => _tickables?.Update();
        private void FixedUpdate() => _tickables?.FixedUpdate();
        private void LateUpdate() => _tickables?.LateUpdate();
    }
}
