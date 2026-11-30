using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Core.States;
using UnityEngine;

namespace Core.Editor.States.Graph
{
    public enum GraphNodeKind
    {
        /// <summary>A game state.</summary>
        State = 0,
        /// <summary>Source of the config's "from any state" transitions.</summary>
        AnyState = 1,
        /// <summary>Info about the global scope: global views and config modules.</summary>
        Global = 2,
        /// <summary>Stands for transitions that have no target.</summary>
        MissingTarget = 3,
    }

    /// <summary>One node of the states graph. Plain data, no UI types: the surface (GraphView today, Graph Toolkit
    /// later) draws it.</summary>
    public sealed class GraphNode
    {
        public GraphNode(string key, GraphNodeKind kind, string title)
        {
            Key = key;
            Kind = kind;
            Title = title;
        }

        public string Key { get; }
        public GraphNodeKind Kind { get; }
        public string Title { get; }
        /// <summary>The asset behind a state node (also for states that are not in the config's list).</summary>
        public GameStateDefinition State { get; internal set; }
        public bool IsInitial { get; internal set; }
        /// <summary>No path leads here from the initial state (counting "from any state" transitions).</summary>
        public bool IsUnreachable { get; internal set; }
        /// <summary>A transition points at this state, but it is not in the config's list.</summary>
        public bool IsNotInConfig { get; internal set; }
        public bool IsDuplicateId { get; internal set; }

        /// <summary>Scenes, one line each: "Name [Source]".</summary>
        public List<string> Scenes { get; } = new();
        public List<string> Installers { get; } = new();
        /// <summary>Views summary (count and load/keep policies) when a module lists views.</summary>
        public string Views { get; internal set; }
        /// <summary>Other modules, from <c>Describe()</c>.</summary>
        public List<string> Modules { get; } = new();
        /// <summary>View names of the global scope (Global node only).</summary>
        public List<string> GlobalViews { get; } = new();
        public string EntryView { get; internal set; }
        public List<string> Problems { get; } = new();

        public bool HasProblem => IsUnreachable || Problems.Count > 0;

        /// <summary>Column of the layered layout.</summary>
        public int Layer { get; internal set; }
        public Vector2 Position { get; set; }

        public override string ToString() => Title;
    }

    /// <summary>One declared transition.</summary>
    public sealed class GraphEdge
    {
        public GraphEdge(GraphNode from, GraphNode to, string label, bool isAnyState, string problem = null)
        {
            From = from;
            To = to;
            Label = label;
            IsAnyState = isAnyState;
            Problem = problem;
        }

        public GraphNode From { get; }
        public GraphNode To { get; }
        /// <summary>The transition view's type name, or "default".</summary>
        public string Label { get; }
        public bool IsDefaultView => Label == GameStatesGraphModel.DefaultLabel;
        public bool IsAnyState { get; }
        /// <summary>Set when the target is missing or not in the config.</summary>
        public string Problem { get; }
        public bool HasProblem => Problem != null;

        public override string ToString() => $"{From} → {To} ({Label})";
    }

    /// <summary>
    /// The graph of a <see cref="GameStatesConfig"/>: nodes and edges built from the assets, with the problems found.
    /// Independent of any UI, so it is tested directly.
    /// </summary>
    public sealed class GameStatesGraphModel
    {
        public const string DefaultLabel = "default";

        private readonly Dictionary<GameStateDefinition, GraphNode> _byState = new();

        private GameStatesGraphModel(GameStatesConfig config)
        {
            Config = config;
        }

        public GameStatesConfig Config { get; }
        public List<GraphNode> Nodes { get; } = new();
        public List<GraphEdge> Edges { get; } = new();
        /// <summary>Everything wrong, one line each, for the problems list.</summary>
        public List<string> Problems { get; } = new();

        public GraphNode Global { get; private set; }
        /// <summary>Null when the config has no "from any state" transitions.</summary>
        public GraphNode AnyState { get; private set; }
        /// <summary>Null when the config has no initial state.</summary>
        public GraphNode Initial { get; private set; }
        /// <summary>Null when no transition lacks a target.</summary>
        public GraphNode MissingTarget { get; private set; }

        public GraphNode GetNode(GameStateDefinition state) =>
            state != null && _byState.TryGetValue(state, out var node) ? node : null;

        /// <summary>The edge that declares <paramref name="from"/> → <paramref name="to"/>: the pair's own, else the
        /// "from any state" one. Null when undeclared.</summary>
        public GraphEdge FindEdge(GameStateDefinition from, GameStateDefinition to)
        {
            var source = GetNode(from);
            var target = GetNode(to);
            if (target == null)
                return null;

            GraphEdge any = null;
            foreach (var edge in Edges)
            {
                if (edge.To != target)
                    continue;

                if (edge.IsAnyState)
                    any ??= edge;
                else if (edge.From == source)
                    return edge;
            }

            return any;
        }

        public static GameStatesGraphModel Build(GameStatesConfig config)
        {
            if (config == null)
                throw new ArgumentNullException(nameof(config));

            var model = new GameStatesGraphModel(config);
            model.BuildNodes();
            model.BuildEdges();
            model.FindUnreachable();
            model.CollectProblems();
            GameStatesGraphLayout.Apply(model);
            return model;
        }

        private void BuildNodes()
        {
            Global = new GraphNode("global", GraphNodeKind.Global, "Global");
            FillGlobal(Global);
            Nodes.Add(Global);

            var idCounts = new Dictionary<string, int>();
            foreach (var state in Config.States)
            {
                if (state == null)
                {
                    Problems.Add("The list of states has an empty entry.");
                    continue;
                }

                idCounts[state.Id] = idCounts.TryGetValue(state.Id, out var count) ? count + 1 : 1;
            }

            foreach (var state in Config.States)
            {
                if (state == null || _byState.ContainsKey(state))
                    continue;

                var node = CreateStateNode(state);
                if (idCounts[state.Id] > 1)
                {
                    node.IsDuplicateId = true;
                    node.Problems.Add($"Duplicate id '{state.Id}'.");
                }

                Nodes.Add(node);
            }

            var initial = Config.InitialState;
            if (initial != null)
            {
                // Not in the list: show it anyway, so the problem is visible
                Initial = GetNode(initial) ?? CreateOutsideNode(initial);
                Initial.IsInitial = true;
            }
        }

        private void BuildEdges()
        {
            if (Config.AnyStateTransitions.Count > 0)
            {
                AnyState = new GraphNode("any", GraphNodeKind.AnyState, "Any state");
                Nodes.Add(AnyState);
            }

            foreach (var state in Config.States)
            {
                var source = GetNode(state);
                if (source == null)
                    continue;

                foreach (var transition in state.Transitions)
                {
                    if (transition != null)
                        AddEdge(source, transition, false);
                }
            }

            foreach (var transition in Config.AnyStateTransitions)
            {
                if (transition != null)
                    AddEdge(AnyState, transition, true);
            }
        }

        private void AddEdge(GraphNode source, GameStateTransition transition, bool isAny)
        {
            var view = transition.TransitionView;
            var label = view != null ? view.Name : DefaultLabel;

            GraphNode target;
            string problem = null;
            if (transition.Target == null)
            {
                MissingTarget ??= AddMissingNode();
                target = MissingTarget;
                problem = $"{source.Title}: a transition has no target.";
            }
            else
            {
                target = GetNode(transition.Target) ?? CreateOutsideNode(transition.Target);
                if (target.IsNotInConfig)
                    problem = $"{source.Title}: transition target '{target.Title}' is not in the list of states.";
            }

            Edges.Add(new GraphEdge(source, target, label, isAny, problem));
        }

        private GraphNode AddMissingNode()
        {
            var node = new GraphNode("missing", GraphNodeKind.MissingTarget, "(no target)");
            Nodes.Add(node);
            return node;
        }

        private GraphNode CreateOutsideNode(GameStateDefinition state)
        {
            var node = CreateStateNode(state);
            node.IsNotInConfig = true;
            node.Problems.Add("Not in the config's list of states.");
            Nodes.Add(node);
            return node;
        }

        private GraphNode CreateStateNode(GameStateDefinition state)
        {
            var node = new GraphNode("state:" + state.GetInstanceID(), GraphNodeKind.State, state.Id) { State = state };
            _byState[state] = node;

            foreach (var scene in state.Scenes)
            {
                if (scene != null)
                    node.Scenes.Add($"{DescribeScene(scene)} [{scene.Source}]");
            }

            foreach (var installer in state.Installers)
                node.Installers.Add(installer != null ? installer.name : "(missing installer)");
            foreach (var prefab in state.InstallerPrefabs)
                node.Installers.Add(prefab != null ? prefab.name + " (prefab)" : "(missing installer prefab)");

            node.EntryView = state.EntryView?.Name;

            foreach (var module in state.Modules)
            {
                if (module == null)
                    continue;

                if (node.Views == null && TryDescribeViews(module, out var views, out _))
                    node.Views = views;
                else
                    node.Modules.Add(module.Describe());
            }

            // The same checks the inspector shows
            state.Editor_CollectProblems(node.Problems);
            AddNetworkProblems(state, node);
            return node;
        }

        private static string DescribeScene(StateScene scene)
        {
            if (scene.Source != StateSceneSource.Addressable)
                return scene.IsSet ? scene.SceneName : "(empty)";

            var asset = scene.Addressable?.editorAsset;
            if (asset != null)
                return asset.name;

            return scene.IsSet ? scene.Addressable.RuntimeKey.ToString() : "(empty)";
        }

        /// <summary>A state with Network scenes is a network state: the host loads its first scene (Single) through
        /// Netcode, and clients follow. It needs at least one filled-in Network scene, and the first one must be it.</summary>
        private static void AddNetworkProblems(GameStateDefinition state, GraphNode node)
        {
            var hasNetwork = false;
            var hasSetNetwork = false;
            foreach (var scene in state.Scenes)
            {
                if (scene == null || scene.Source != StateSceneSource.Network)
                    continue;

                hasNetwork = true;
                hasSetNetwork |= scene.IsSet;
            }

            if (hasNetwork == false)
                return;

            if (hasSetNetwork == false)
            {
                node.Problems.Add("Network state without a Network scene: its Network scene entries are empty.");
                return;
            }

            var first = state.Scenes.Count > 0 ? state.Scenes[0] : null;
            if (first == null || first.Source != StateSceneSource.Network)
                node.Problems.Add("The first scene of a network state should be a Network scene: the host loads it (Single) through Netcode.");
        }

        private void FillGlobal(GraphNode node)
        {
            foreach (var module in Config.Modules)
            {
                if (module == null)
                    continue;

                if (node.Views == null && TryDescribeViews(module, out var summary, out var names))
                {
                    node.Views = summary;
                    node.GlobalViews.AddRange(names);
                }
                else
                    node.Modules.Add(module.Describe());
            }
        }

        /// <summary>
        /// Reads a module's <c>Views</c> list without referencing the package that owns it (ui-core): the entries'
        /// <c>ToString()</c> are the view names, and their <c>Load</c> / <c>Keep</c> enums the policies.
        /// </summary>
        private static bool TryDescribeViews(object module, out string summary, out List<string> names)
        {
            summary = null;
            names = new List<string>();
            try
            {
                var property = module.GetType().GetProperty("Views", BindingFlags.Public | BindingFlags.Instance);
                if (property == null || property.GetValue(module) is not IEnumerable views)
                    return false;

                var count = 0;
                var preload = 0;
                var destroy = 0;
                foreach (var view in views)
                {
                    if (view == null)
                        continue;

                    count++;
                    names.Add(view.ToString());
                    var type = view.GetType();
                    if (type.GetProperty("Load")?.GetValue(view)?.ToString() == "Preload")
                        preload++;
                    if (type.GetProperty("Keep")?.GetValue(view)?.ToString() == "DestroyOnHide")
                        destroy++;
                }

                summary = $"{count} view{(count == 1 ? string.Empty : "s")}: {preload} preload, {count - preload} lazy; " +
                          $"{destroy} destroy on hide, {count - destroy} keep";
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private void FindUnreachable()
        {
            if (Initial == null || Initial.IsNotInConfig)
                return;

            var seen = new HashSet<GraphNode> { Initial };
            var queue = new Queue<GraphNode>();
            queue.Enqueue(Initial);

            // "From any state" transitions can be taken wherever the machine is
            if (AnyState != null)
            {
                seen.Add(AnyState);
                queue.Enqueue(AnyState);
            }

            while (queue.Count > 0)
            {
                var node = queue.Dequeue();
                foreach (var edge in Edges)
                {
                    if (edge.From == node && seen.Add(edge.To))
                        queue.Enqueue(edge.To);
                }
            }

            foreach (var node in Nodes)
            {
                if (node.Kind == GraphNodeKind.State && node.IsNotInConfig == false && seen.Contains(node) == false)
                    node.IsUnreachable = true;
            }
        }

        private void CollectProblems()
        {
            if (Config.InitialState == null)
                Problems.Add("No initial state.");
            else if (Initial.IsNotInConfig)
                Problems.Add($"The initial state '{Initial.Title}' is not in the list of states.");

            var reportedIds = new HashSet<string>();
            foreach (var node in Nodes)
            {
                if (node.IsDuplicateId && reportedIds.Add(node.Title))
                    Problems.Add($"More than one state has the id '{node.Title}'.");
            }

            foreach (var edge in Edges)
            {
                // A missing target is listed by its state's own checks
                if (edge.HasProblem && (edge.To != MissingTarget || edge.IsAnyState))
                    Problems.Add(edge.Problem);
            }

            foreach (var node in Nodes)
            {
                if (node.Kind != GraphNodeKind.State)
                    continue;

                if (node.IsUnreachable)
                    Problems.Add($"'{node.Title}' can't be reached from the initial state.");

                foreach (var problem in node.Problems)
                {
                    // Listed above already
                    if (node.IsDuplicateId && problem.StartsWith("Duplicate id") ||
                        node.IsNotInConfig && problem.StartsWith("Not in the config"))
                        continue;

                    Problems.Add($"{node.Title}: {problem}");
                }
            }
        }
    }
}
