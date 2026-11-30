using System;
using System.Threading;
using Cysharp.Threading.Tasks;

namespace Core.States
{
    /// <summary>
    /// The flat game state machine: exactly one active state at a time. Bound in the global container by
    /// <see cref="GameStatesInstaller"/>.
    /// </summary>
    public interface IGameStateMachine
    {
        GameStatesConfig Config { get; }

        /// <summary>The active state, or null before the first state is entered, after a failed transition, and
        /// while a transition runs (from the moment the old state starts exiting).</summary>
        GameStateDefinition Current { get; }

        /// <summary>The runtime context of <see cref="Current"/>, or null.</summary>
        GameStateContext CurrentContext { get; }

        bool IsTransitioning { get; }

        /// <summary>A transition starts (before the transition view shows).</summary>
        event Action<StateTransition> TransitionStarted;

        /// <summary>(old state, new state) once the new state has fully entered. Old is null for the first state.</summary>
        event Action<GameStateDefinition, GameStateDefinition> StateChanged;

        /// <summary>A transition failed. The transition view stays shown; the project decides what to do (retry,
        /// go to the menu). See <see cref="StateTransitionFailure.StateLost"/>.</summary>
        event Action<StateTransitionFailure> TransitionFailed;

        /// <summary>
        /// Queues a transition to the state with this id (from the config). Calls made while a transition runs wait for
        /// it to finish, then run in call order.
        /// </summary>
        /// <param name="payload">Passed to the new state's <see cref="IAsyncInitializable"/>s and bound as
        /// <see cref="IStatePayload{T}"/> in its container.</param>
        /// <param name="ct">Cancels the request while it waits in the queue, or the entering of the new state.
        /// Exiting the old state is never interrupted.</param>
        /// <returns>Completes when this request is done; never throws. Don't await it from code that runs inside a
        /// transition (it would wait for itself); call <c>.Forget()</c> there instead.</returns>
        UniTask<StateTransitionResult> GoTo(string stateId, object payload = null, CancellationToken ct = default);

        /// <inheritdoc cref="GoTo(string, object, CancellationToken)"/>
        UniTask<StateTransitionResult> GoTo(GameStateDefinition state, object payload = null, CancellationToken ct = default);

        /// <summary>
        /// Queues entering a state whose first scene someone else is already loading in <c>Single</c> mode, for
        /// example a network client following the host (the Netcode adapter calls it). It runs like
        /// <see cref="GoTo(GameStateDefinition, object, CancellationToken)"/>, except:
        /// <list type="bullet">
        /// <item>The old state's scenes are not unloaded: the external Single load replaces them. Waiting for an
        /// unload here could block that load (Unity runs scene operations in order).</item>
        /// <item><c>Resources.UnloadUnusedAssets()</c> is skipped; a Single load does it anyway.</item>
        /// <item><see cref="StateTransition.ScenesLoadedExternally"/> is true.</item>
        /// </list>
        /// The state's scenes still go through the bound <see cref="IStateSceneLoader"/>s at the scene step, with
        /// <c>SceneContext.ParentContainers</c> set; the loader waits for the external load instead of starting one.
        /// </summary>
        UniTask<StateTransitionResult> GoToExternallyLoaded(GameStateDefinition state, object payload = null, CancellationToken ct = default);
    }

    /// <summary>One transition: where from, where to, with which payload and transition view.</summary>
    public readonly struct StateTransition
    {
        public StateTransition(GameStateDefinition from, GameStateDefinition to, object payload, Type transitionView,
            bool scenesLoadedExternally = false)
        {
            From = from;
            To = to;
            Payload = payload;
            TransitionView = transitionView;
            ScenesLoadedExternally = scenesLoadedExternally;
        }

        /// <summary>Null when no state was active.</summary>
        public GameStateDefinition From { get; }
        public GameStateDefinition To { get; }
        public object Payload { get; }
        /// <summary>The IView type to show during the transition, or null for none.</summary>
        public Type TransitionView { get; }
        /// <summary>True for <see cref="IGameStateMachine.GoToExternallyLoaded"/>: the new state's first scene is
        /// loaded by someone else (a network client following the host).</summary>
        public bool ScenesLoadedExternally { get; }

        public override string ToString() => $"{(From != null ? From.Id : "(none)")} → {(To != null ? To.Id : "(none)")}";
    }

    public enum StateTransitionStatus
    {
        Completed = 0,
        /// <summary>Failed; see <see cref="StateTransitionResult.Exception"/>. <see cref="IGameStateMachine.TransitionFailed"/> was raised.</summary>
        Failed = 1,
        /// <summary>Cancelled through the token, or the machine was disposed.</summary>
        Cancelled = 2,
    }

    public readonly struct StateTransitionResult
    {
        public StateTransitionResult(StateTransitionStatus status, StateTransition transition, Exception exception = null)
        {
            Status = status;
            Transition = transition;
            Exception = exception;
        }

        public StateTransitionStatus Status { get; }
        public StateTransition Transition { get; }
        public Exception Exception { get; }
        public bool Succeeded => Status == StateTransitionStatus.Completed;

        public override string ToString() => $"{Transition}: {Status}" + (Exception != null ? $" ({Exception.Message})" : "");
    }

    public sealed class StateTransitionFailure
    {
        public StateTransitionFailure(StateTransition transition, Exception exception, bool stateLost)
        {
            Transition = transition;
            Exception = exception;
            StateLost = stateLost;
        }

        public StateTransition Transition { get; }
        public Exception Exception { get; }

        /// <summary>True when the old state had already exited, so no state is active now
        /// (<see cref="IGameStateMachine.Current"/> is null). False when the failure happened before that, and the old
        /// state is still active.</summary>
        public bool StateLost { get; }

        public override string ToString() => $"{Transition} failed: {Exception?.Message}";
    }
}
