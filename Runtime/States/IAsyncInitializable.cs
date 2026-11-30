using System.Threading;
using Cysharp.Threading.Tasks;

namespace Core.States
{
    /// <summary>
    /// A state controller that needs asynchronous setup before the state counts as entered. All of a state's
    /// <see cref="IAsyncInitializable"/>s run in parallel after its scenes are loaded; the transition view stays until
    /// they are all done. Bind the controller with <c>BindInterfacesAndSelfTo</c> in the state's installer.
    /// </summary>
    /// <remarks>Only bindings of the state container itself are run; global ones are not.</remarks>
    public interface IAsyncInitializable
    {
        /// <param name="payload">The payload passed to <c>GoTo</c>, or null.</param>
        /// <param name="ct">Cancelled when the transition is cancelled or fails elsewhere.</param>
        /// <returns>Throwing (other than cancellation) fails the transition.</returns>
        UniTask InitializeAsync(object payload, CancellationToken ct);
    }

    /// <summary>
    /// The payload of the state being entered, injectable into its controllers. Bound for the payload's runtime type,
    /// its base classes and its interfaces. Not bound when <c>GoTo</c> got no payload, so inject it with
    /// <c>[InjectOptional]</c> when the payload is optional.
    /// </summary>
    /// <remarks>Use classes as payloads. On IL2CPP, a struct payload may fail to bind (generic types are built at
    /// runtime); pass a class instead.</remarks>
    public interface IStatePayload<out T>
    {
        T Value { get; }
    }

    internal sealed class StatePayload<T> : IStatePayload<T>
    {
        public StatePayload(T value) => Value = value;
        public T Value { get; }
    }

}
