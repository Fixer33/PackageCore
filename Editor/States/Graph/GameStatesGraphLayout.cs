using System;
using System.Collections.Generic;
using UnityEngine;

namespace Core.Editor.States.Graph
{
    /// <summary>
    /// Layered left-to-right layout: the initial state (and "Any state") in the first column, every state one column
    /// to the right of the earliest state that leads to it, unreachable states and missing targets in the last column,
    /// the Global node above everything. Positions are the top-left corners.
    /// </summary>
    public static class GameStatesGraphLayout
    {
        public const float NodeWidth = 270f;
        public const float ColumnGap = 150f;
        public const float RowGap = 36f;

        /// <summary>Layout with node sizes guessed from their content (before a UI has measured them).</summary>
        public static void Apply(GameStatesGraphModel model) => Apply(model, EstimateSize);

        public static void Apply(GameStatesGraphModel model, Func<GraphNode, Vector2> sizeOf)
        {
            AssignLayers(model);

            var columns = new SortedDictionary<int, List<GraphNode>>();
            GraphNode global = null;
            foreach (var node in model.Nodes)
            {
                if (node.Kind == GraphNodeKind.Global)
                {
                    global = node;
                    continue;
                }

                if (columns.TryGetValue(node.Layer, out var column) == false)
                    columns[node.Layer] = column = new List<GraphNode>();
                column.Add(node);
            }

            // Global sits above the first column
            var top = 0f;
            if (global != null)
            {
                global.Position = Vector2.zero;
                top = sizeOf(global).y + RowGap * 2f;
            }

            foreach (var pair in columns)
            {
                var y = top;
                foreach (var node in pair.Value)
                {
                    node.Position = new Vector2(pair.Key * (NodeWidth + ColumnGap), y);
                    y += sizeOf(node).y + RowGap;
                }
            }
        }

        private static void AssignLayers(GameStatesGraphModel model)
        {
            foreach (var node in model.Nodes)
                node.Layer = -1;

            var queue = new Queue<GraphNode>();
            void Seed(GraphNode node)
            {
                if (node == null || node.Layer >= 0)
                    return;

                node.Layer = 0;
                queue.Enqueue(node);
            }

            Seed(model.Initial);
            Seed(model.AnyState);
            if (model.Initial == null)
            {
                // Nothing to start from: everything in one column
                foreach (var node in model.Nodes)
                {
                    if (node.Kind == GraphNodeKind.State)
                        Seed(node);
                }
            }

            while (queue.Count > 0)
            {
                var node = queue.Dequeue();
                foreach (var edge in model.Edges)
                {
                    if (edge.From != node || edge.To.Layer >= 0 || edge.To.Kind != GraphNodeKind.State)
                        continue;

                    edge.To.Layer = node.Layer + 1;
                    queue.Enqueue(edge.To);
                }
            }

            var last = 0;
            foreach (var node in model.Nodes)
                last = Math.Max(last, node.Layer);

            // Not reached (unreachable states, targets outside the list, missing target, Global)
            foreach (var node in model.Nodes)
            {
                if (node.Layer < 0)
                    node.Layer = node.Kind == GraphNodeKind.Global ? 0 : last + 1;
            }
        }

        /// <summary>Rough size from the number of lines the node shows.</summary>
        public static Vector2 EstimateSize(GraphNode node)
        {
            var lines = 1 + node.Scenes.Count + node.Installers.Count + node.Modules.Count + node.Problems.Count;
            if (node.Views != null)
                lines++;
            if (node.EntryView != null)
                lines++;
            lines += Math.Min(node.GlobalViews.Count, 12);
            return new Vector2(NodeWidth, 64f + lines * 20f);
        }
    }
}
