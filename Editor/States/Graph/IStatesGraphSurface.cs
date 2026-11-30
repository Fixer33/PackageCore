using System;
using UnityEngine.UIElements;

namespace Core.Editor.States.Graph
{
    /// <summary>
    /// What the window needs from a graph renderer. The model (<see cref="GameStatesGraphModel"/>) is independent of
    /// it: <see cref="GraphViewSurface"/> draws it with <c>UnityEditor.Experimental.GraphView</c> (Unity 6.3), and a
    /// Graph Toolkit surface can replace it on 6.6+ without touching the model, the monitor or the window logic.
    /// </summary>
    internal interface IStatesGraphSurface
    {
        VisualElement Element { get; }

        /// <summary>A node was clicked (1) or double-clicked (2).</summary>
        event Action<GraphNode, int> NodeClicked;

        /// <summary>Replaces the drawn graph; null clears it.</summary>
        void SetModel(GameStatesGraphModel model, bool frame);

        /// <summary>Shows the machine's state in Play Mode; null clears it.</summary>
        void SetPlayMode(PlayModeSnapshot snapshot);

        /// <summary>Lays the nodes out again from their measured sizes.</summary>
        void Relayout();

        void FrameAll();
    }
}
