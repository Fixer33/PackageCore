using System;
using System.Collections.Generic;
using UnityEditor.Experimental.GraphView;
using UnityEngine;
using UnityEngine.UIElements;

namespace Core.Editor.States.Graph
{
    /// <summary>Draws the states graph with <c>UnityEditor.Experimental.GraphView</c>. Read-only: nodes can be moved,
    /// nothing can be connected, deleted or renamed.</summary>
    internal sealed class GraphViewSurface : IStatesGraphSurface
    {
        // Same values as the tokens at the top of GameStatesGraph.uss (edge colors can't come from USS)
        private static readonly Color EdgeColor = Hex("#475066");
        private static readonly Color EdgeAnyColor = Hex("#2F5FB3");
        private static readonly Color EdgeProblemColor = Hex("#F87171");
        private static readonly Color EdgeHistoryColor = Hex("#3B82F6");
        private static readonly Color EdgeRunningColor = Hex("#FBBF24");

        private const int HistoryShown = 5;

        private readonly StatesGraphView _view = new();
        private readonly Dictionary<GraphNode, StateNodeView> _nodes = new();
        private readonly List<(GraphEdge model, LabeledEdge view)> _edges = new();
        private GameStatesGraphModel _model;

        public VisualElement Element => _view;
        public event Action<GraphNode, int> NodeClicked;

        public void SetModel(GameStatesGraphModel model, bool frame)
        {
            _model = model;
            _view.DeleteElements(new List<GraphElement>(_view.graphElements));
            _nodes.Clear();
            _edges.Clear();
            if (model == null)
                return;

            foreach (var node in model.Nodes)
            {
                var view = new StateNodeView(node, (n, count) => NodeClicked?.Invoke(n, count));
                view.SetPosition(new Rect(node.Position, Vector2.zero));
                _view.AddElement(view);
                _nodes[node] = view;
            }

            foreach (var edge in model.Edges)
            {
                var view = new LabeledEdge(edge, _nodes[edge.From].AddPort(Direction.Output),
                    _nodes[edge.To].AddPort(Direction.Input));
                _view.AddElement(view);
                _edges.Add((edge, view));
            }

            // Sizes are known after the first layout pass
            _view.schedule.Execute(() =>
            {
                Relayout();
                if (frame)
                    FrameAll();
            }).ExecuteLater(60);
        }

        public void Relayout()
        {
            if (_model == null)
                return;

            GameStatesGraphLayout.Apply(_model, node =>
            {
                var size = _nodes.TryGetValue(node, out var view) ? view.layout.size : Vector2.zero;
                return float.IsNaN(size.x) || size.y < 1f ? GameStatesGraphLayout.EstimateSize(node) : size;
            });

            foreach (var (node, view) in _nodes)
                view.SetPosition(new Rect(node.Position, view.layout.size));
        }

        public void FrameAll() => _view.FrameAll();

        public void SetPlayMode(PlayModeSnapshot snapshot)
        {
            foreach (var (node, view) in _nodes)
                view.SetPlayMode(snapshot, node);

            // Edges taken by the last transitions, numbered in order; the running one stands out
            var taken = new Dictionary<GraphEdge, List<int>>();
            GraphEdge running = null;
            if (snapshot != null)
            {
                var first = Mathf.Max(0, snapshot.History.Count - HistoryShown);
                for (int i = first; i < snapshot.History.Count; i++)
                {
                    var record = snapshot.History[i];
                    var edge = _model?.FindEdge(record.From, record.To);
                    if (edge == null)
                        continue;

                    if (taken.TryGetValue(edge, out var numbers) == false)
                        taken[edge] = numbers = new List<int>();
                    numbers.Add(i - first + 1);

                    if (record == snapshot.Running)
                        running = edge;
                }
            }

            foreach (var (model, view) in _edges)
            {
                taken.TryGetValue(model, out var numbers);
                view.SetPlayMode(numbers, model == running);
            }
        }

        private static Color Hex(string hex) => ColorUtility.TryParseHtmlString(hex, out var color) ? color : Color.white;

        private sealed class StatesGraphView : GraphView
        {
            public StatesGraphView()
            {
                SetupZoom(0.15f, 2f);
                this.AddManipulator(new ContentDragger());
                this.AddManipulator(new SelectionDragger());
                this.AddManipulator(new RectangleSelector());
                style.flexGrow = 1;

                var grid = new GridBackground();
                grid.AddToClassList("fgs-grid");
                Insert(0, grid);
                grid.StretchToParentSize();
            }

            public override List<Port> GetCompatiblePorts(Port startPort, NodeAdapter nodeAdapter) => new();
        }

        /// <summary>A node: title, a badge for the state's role, and a body of short sections.</summary>
        private sealed class StateNodeView : Node
        {
            private readonly GraphNode _model;
            private readonly Label _content = new();
            private readonly VisualElement _pinsIn = new();
            private readonly VisualElement _pinsOut = new();

            public StateNodeView(GraphNode model, Action<GraphNode, int> clicked)
            {
                _model = model;
                title = model.Title;
                capabilities = Capabilities.Selectable | Capabilities.Movable;
                AddToClassList("fgs-node");
                AddToClassList("fgs-node--" + model.Kind.ToString().ToLowerInvariant());
                if (model.IsInitial)
                    AddToClassList("fgs-node--initial");
                if (model.HasProblem)
                    AddToClassList("fgs-node--problem");
                if (model.IsUnreachable)
                    AddToClassList("fgs-node--unreachable");

                // Every edge gets its own pin, stacked down the node's left (in) and right (out) side, so the edges
                // between two columns don't all land on one line
                _pinsIn.AddToClassList("fgs-pins");
                _pinsIn.AddToClassList("fgs-pins--in");
                _pinsOut.AddToClassList("fgs-pins");
                _pinsOut.AddToClassList("fgs-pins--out");
                mainContainer.Add(_pinsIn);
                mainContainer.Add(_pinsOut);

                AddBadges(model);
                BuildBody(model);

                _content.AddToClassList("fgs-content");
                _content.style.display = DisplayStyle.None;
                extensionContainer.Add(_content);

                RefreshExpandedState();
                RefreshPorts();

                RegisterCallback<MouseDownEvent>(e =>
                {
                    if (e.button == 0)
                        clicked(_model, e.clickCount);
                });
            }

            public Port AddPort(Direction direction)
            {
                var port = InstantiatePort(Orientation.Horizontal, direction, Port.Capacity.Multi, typeof(bool));
                port.portName = string.Empty;
                port.pickingMode = PickingMode.Ignore; // read-only: no new edges
                port.AddToClassList("fgs-port");
                (direction == Direction.Input ? _pinsIn : _pinsOut).Add(port);
                return port;
            }

            private void AddBadges(GraphNode model)
            {
                if (model.IsInitial)
                    titleContainer.Insert(0, Badge("START", "fgs-badge--accent"));
                if (model.IsUnreachable)
                    titleContainer.Insert(0, Badge("UNREACHABLE", "fgs-badge--danger"));
                if (model.IsNotInConfig)
                    titleContainer.Insert(0, Badge("NOT IN CONFIG", "fgs-badge--danger"));
                if (model.IsDuplicateId)
                    titleContainer.Insert(0, Badge("DUPLICATE ID", "fgs-badge--danger"));
            }

            private void BuildBody(GraphNode model)
            {
                var body = new VisualElement();
                body.AddToClassList("fgs-body");
                extensionContainer.Add(body);

                switch (model.Kind)
                {
                    case GraphNodeKind.AnyState:
                        Row(body, "Transitions from any state", "fgs-muted");
                        return;
                    case GraphNodeKind.Global:
                        BuildGlobalBody(body, model);
                        return;
                    case GraphNodeKind.MissingTarget:
                        Row(body, "Transitions without a target state", "fgs-muted");
                        return;
                }

                if (model.Scenes.Count > 0)
                {
                    Section(body, "Scenes");
                    foreach (var scene in model.Scenes)
                        Row(body, scene);
                }

                if (model.Installers.Count > 0)
                {
                    Section(body, "Installers");
                    foreach (var installer in model.Installers)
                        Row(body, installer);
                }

                if (model.Views != null || model.Modules.Count > 0)
                {
                    Section(body, "Modules");
                    if (model.Views != null)
                        Row(body, model.Views);
                    foreach (var module in model.Modules)
                        Row(body, module);
                }

                if (model.EntryView != null)
                {
                    Section(body, "Entry view");
                    Row(body, model.EntryView);
                }

                if (model.Scenes.Count == 0 && model.Installers.Count == 0 && model.Views == null &&
                    model.Modules.Count == 0 && model.EntryView == null)
                    Row(body, "Empty state", "fgs-muted");

                if (model.Problems.Count > 0)
                {
                    Section(body, "Problems", "fgs-section--danger");
                    foreach (var problem in model.Problems)
                        Row(body, problem, "fgs-problem");
                }
            }

            private static void BuildGlobalBody(VisualElement body, GraphNode model)
            {
                if (model.Views != null)
                {
                    Section(body, "Global views");
                    Row(body, model.Views, "fgs-muted");
                    const int max = 12;
                    for (int i = 0; i < model.GlobalViews.Count && i < max; i++)
                        Row(body, model.GlobalViews[i]);
                    if (model.GlobalViews.Count > max)
                        Row(body, $"... and {model.GlobalViews.Count - max} more", "fgs-muted");
                }

                if (model.Modules.Count > 0)
                {
                    Section(body, "Config modules");
                    foreach (var module in model.Modules)
                        Row(body, module);
                }

                if (model.Views == null && model.Modules.Count == 0)
                    Row(body, "No global views or modules", "fgs-muted");
            }

            public void SetPlayMode(PlayModeSnapshot snapshot, GraphNode model)
            {
                EnableInClassList("fgs-node--current", snapshot != null && model.State != null && snapshot.Current == model.State);
                EnableInClassList("fgs-node--leaving", snapshot?.Running != null && model.State != null && snapshot.Running.From == model.State);
                EnableInClassList("fgs-node--entering", snapshot?.Running != null && model.State != null && snapshot.Running.To == model.State);

                string text = null;
                if (snapshot != null)
                {
                    if (model.State != null && snapshot.Content.TryGetValue(model.State, out var content))
                        text = $"Holding {content.assets} asset{(content.assets == 1 ? string.Empty : "s")}, {content.scenes} scene{(content.scenes == 1 ? string.Empty : "s")}";
                    else if (model.Kind == GraphNodeKind.Global && snapshot.GlobalContent.HasValue)
                        text = $"Holding {snapshot.GlobalContent.Value.assets} assets, {snapshot.GlobalContent.Value.scenes} scenes";
                    else if (model.State != null && snapshot.Current == model.State)
                        text = "Active";
                }

                _content.text = text;
                _content.style.display = text != null ? DisplayStyle.Flex : DisplayStyle.None;
            }

            private static Label Badge(string text, string cssClass)
            {
                var badge = new Label(text);
                badge.AddToClassList("fgs-badge");
                badge.AddToClassList(cssClass);
                return badge;
            }

            private static void Section(VisualElement parent, string text, string cssClass = null)
            {
                var label = new Label(text);
                label.AddToClassList("fgs-section");
                if (cssClass != null)
                    label.AddToClassList(cssClass);
                parent.Add(label);
            }

            private static void Row(VisualElement parent, string text, string cssClass = null)
            {
                var label = new Label(text);
                label.AddToClassList("fgs-row");
                if (cssClass != null)
                    label.AddToClassList(cssClass);
                parent.Add(label);
            }
        }

        /// <summary>An edge with the transition view as its label.</summary>
        private sealed class LabeledEdge : Edge
        {
            private readonly GraphEdge _model;
            private readonly Label _label;
            private string _suffix = string.Empty;
            private Color _color;
            private bool _highlighted;
            private Vector2 _lastMid = new(float.NaN, 0);

            public LabeledEdge(GraphEdge model, Port from, Port to)
            {
                _model = model;
                output = from;
                input = to;
                from.Connect(this);
                to.Connect(this);

                capabilities = Capabilities.Selectable;
                AddToClassList("fgs-edge");

                _label = new Label();
                _label.AddToClassList("fgs-edge-label");
                _label.pickingMode = PickingMode.Ignore;
                _label.style.position = Position.Absolute;
                Add(_label);

                _color = model.HasProblem ? EdgeProblemColor : model.IsAnyState ? EdgeAnyColor : EdgeColor;
                UpdateLabel();
                RegisterCallback<AttachToPanelEvent>(_ =>
                {
                    ApplyColors();
                    schedule.Execute(PlaceLabel).Every(80);
                });
                RegisterCallback<CustomStyleResolvedEvent>(_ => ApplyColors());
            }

            public void SetPlayMode(List<int> numbers, bool running)
            {
                _suffix = numbers != null && numbers.Count > 0 ? "  #" + string.Join(",", numbers) : string.Empty;
                if (running)
                    _suffix += "  running";

                _highlighted = numbers != null && numbers.Count > 0 || running;
                _color = running ? EdgeRunningColor
                    : _highlighted ? EdgeHistoryColor
                    : _model.HasProblem ? EdgeProblemColor
                    : _model.IsAnyState ? EdgeAnyColor
                    : EdgeColor;

                EnableInClassList("fgs-edge--highlight", _highlighted);
                UpdateLabel();
                ApplyColors();
            }

            private void UpdateLabel()
            {
                _label.text = _model.Label + _suffix;
                _label.EnableInClassList("fgs-edge-label--default", _model.IsDefaultView);
                _label.EnableInClassList("fgs-edge-label--highlight", _highlighted);
                _label.EnableInClassList("fgs-edge-label--problem", _model.HasProblem);
            }

            private void ApplyColors()
            {
                if (edgeControl == null)
                    return;

                edgeControl.inputColor = _color;
                edgeControl.outputColor = _color;
                edgeControl.edgeWidth = _highlighted ? 3 : 2;
                edgeControl.MarkDirtyRepaint();
            }

            private void PlaceLabel()
            {
                if (edgeControl == null)
                    return;

                var from = edgeControl.from;
                var to = edgeControl.to;
                var mid = (from + to) * 0.5f;
                if (mid == _lastMid)
                    return;

                _lastMid = mid;
                var size = _label.layout.size;
                if (float.IsNaN(size.x))
                    size = Vector2.zero;
                _label.style.left = mid.x - size.x * 0.5f;
                _label.style.top = mid.y - size.y * 0.5f - 10f;
                ApplyColors();
            }
        }
    }
}
