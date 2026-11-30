using System;
using System.Threading;
using Cysharp.Threading.Tasks;

namespace Core.States
{
    /// <summary>
    /// Shows the transition and entry views for the state machine. Core has no view service, so this is implemented
    /// elsewhere (ui-core binds one) and bound in the global container. Without a binding, transitions run with no
    /// views.
    /// </summary>
    public interface IStateTransitionPresenter
    {
        /// <summary>Step 1 of a transition: show <see cref="StateTransition.TransitionView"/> (may be null: show
        /// nothing). Throwing fails the transition while the old state is still active.</summary>
        UniTask ShowTransitionAsync(StateTransition transition, CancellationToken ct);

        /// <summary>Overall progress of the transition, 0..1, never going back. Called often; keep it cheap.</summary>
        void ReportProgress(StateTransition transition, float progress);

        /// <summary>Step 8: show the new state's entry view (<paramref name="entryView"/> is never null here). The
        /// state is already fully entered; the transition view is still shown. Throwing fails the transition.</summary>
        UniTask ShowEntryViewAsync(GameStateContext state, Type entryView, CancellationToken ct);

        /// <summary>Last step of a successful transition: hide the transition view. Not called after a failure (the
        /// transition view stays until the next transition). Exceptions are logged.</summary>
        UniTask HideTransitionAsync(StateTransition transition);
    }

    internal sealed class NullStateTransitionPresenter : IStateTransitionPresenter
    {
        public static readonly NullStateTransitionPresenter Instance = new();

        public UniTask ShowTransitionAsync(StateTransition transition, CancellationToken ct) => UniTask.CompletedTask;

        public void ReportProgress(StateTransition transition, float progress)
        {
        }

        public UniTask ShowEntryViewAsync(GameStateContext state, Type entryView, CancellationToken ct) => UniTask.CompletedTask;

        public UniTask HideTransitionAsync(StateTransition transition) => UniTask.CompletedTask;
    }
}
