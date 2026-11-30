using System;
using System.Collections.Generic;
using Core.Content;
using Core.States;
using UnityEditor;

namespace Core.Editor.States.Graph
{
    public enum TransitionRecordStatus
    {
        Running = 0,
        Completed = 1,
        Failed = 2,
    }

    /// <summary>One transition seen in Play Mode.</summary>
    public sealed class TransitionRecord
    {
        public TransitionRecord(GameStateDefinition from, GameStateDefinition to, DateTime time)
        {
            From = from;
            To = to;
            Time = time;
        }

        public GameStateDefinition From { get; }
        public GameStateDefinition To { get; }
        public DateTime Time { get; }
        public TransitionRecordStatus Status { get; internal set; }
        public string Error { get; internal set; }

        public override string ToString() =>
            $"{Time:HH:mm:ss}  {(From != null ? From.Id : "(none)")} → {(To != null ? To.Id : "(none)")}" +
            (Status == TransitionRecordStatus.Running ? "  running" : Status == TransitionRecordStatus.Failed ? "  failed" : string.Empty);
    }

    /// <summary>What the machine is doing now, for the graph's Play Mode overlay.</summary>
    public sealed class PlayModeSnapshot
    {
        public GameStateDefinition Current { get; set; }
        public TransitionRecord Running { get; set; }
        /// <summary>Newest last.</summary>
        public IReadOnlyList<TransitionRecord> History { get; set; } = Array.Empty<TransitionRecord>();
        /// <summary>Held assets and scenes per state, for the states that are entered.</summary>
        public Dictionary<GameStateDefinition, (int assets, int scenes)> Content { get; } = new();
        public (int assets, int scenes)? GlobalContent { get; set; }
    }

    /// <summary>
    /// Records the transitions of the running state machines (through <see cref="GameStateMachine.Created"/>, so the
    /// first transition is seen too) and builds <see cref="PlayModeSnapshot"/>s. Active whenever the editor runs, not
    /// only while the graph window is open.
    /// </summary>
    [InitializeOnLoad]
    public static class StatesPlayModeMonitor
    {
        private const int MaxRecords = 12;

        private static readonly Dictionary<GameStateMachine, List<TransitionRecord>> Records = new();

        static StatesPlayModeMonitor()
        {
            GameStateMachine.Created -= OnCreated;
            GameStateMachine.Created += OnCreated;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;

            // Machines that exist already (play mode entered without a domain reload)
            foreach (var machine in GameStateMachine.Running)
                Track(machine);
        }

        /// <summary>Raised when a transition starts, finishes or fails.</summary>
        public static event Action Changed;

        /// <summary>The running machine for this config, or null.</summary>
        public static GameStateMachine FindMachine(GameStatesConfig config)
        {
            if (EditorApplication.isPlaying == false || config == null)
                return null;

            var machines = GameStateMachine.Running;
            for (int i = machines.Count - 1; i >= 0; i--)
            {
                if (machines[i].Config == config)
                    return machines[i];
            }

            return null;
        }

        public static PlayModeSnapshot Capture(GameStatesConfig config)
        {
            var machine = FindMachine(config);
            if (machine == null)
                return null;

            var snapshot = new PlayModeSnapshot { Current = machine.Current };
            if (Records.TryGetValue(machine, out var records))
            {
                snapshot.History = records.ToArray();
                if (machine.IsTransitioning)
                    snapshot.Running = records.FindLast(r => r.Status == TransitionRecordStatus.Running);
            }

            foreach (var scope in ContentScope.Active)
            {
                if (scope.Owner == ContentScope.GlobalId)
                    snapshot.GlobalContent = (scope.HeldCount, scope.SceneCount);
                else if (scope.Owner.StartsWith("State ", StringComparison.Ordinal) &&
                         config.TryGetState(scope.Owner.Substring("State ".Length), out var state))
                    snapshot.Content[state] = (scope.HeldCount, scope.SceneCount);
            }

            return snapshot;
        }

        private static void OnCreated(GameStateMachine machine) => Track(machine);

        private static void Track(GameStateMachine machine)
        {
            // Edit Mode tests create machines too; only Play Mode is of interest
            if (EditorApplication.isPlaying == false || Records.ContainsKey(machine))
                return;

            var records = new List<TransitionRecord>();
            Records[machine] = records;

            machine.TransitionStarted += transition =>
            {
                records.Add(new TransitionRecord(transition.From, transition.To, DateTime.Now));
                if (records.Count > MaxRecords)
                    records.RemoveAt(0);
                Changed?.Invoke();
            };

            machine.StateChanged += (_, to) =>
            {
                var record = records.FindLast(r => r.Status == TransitionRecordStatus.Running && r.To == to);
                if (record != null)
                    record.Status = TransitionRecordStatus.Completed;
                Changed?.Invoke();
            };

            machine.TransitionFailed += failure =>
            {
                var record = records.FindLast(r => r.Status == TransitionRecordStatus.Running && r.To == failure.Transition.To);
                if (record != null)
                {
                    record.Status = TransitionRecordStatus.Failed;
                    record.Error = failure.Exception?.Message;
                }

                Changed?.Invoke();
            };
        }

        private static void OnPlayModeChanged(PlayModeStateChange change)
        {
            if (change != PlayModeStateChange.ExitingEditMode && change != PlayModeStateChange.EnteredEditMode)
                return;

            // A new session starts with an empty history
            Records.Clear();
            Changed?.Invoke();
        }
    }
}
