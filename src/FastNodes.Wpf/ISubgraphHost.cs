using System.Collections.Generic;
using System.Windows;
using FastNodes.Core;

namespace FastNodes
{
    /// <summary>
    /// The view model side of subgraphs (meganodes). A subgraph is a node whose inside is a graph of its own; each of its
    /// sockets is bound to a boundary node inside (<see cref="PortBinding"/>). The editor shows one level at a time: the
    /// view model switches <see cref="System.Windows.Controls.ItemsControl.ItemsSource"/> and <see cref="NodeGraphView.ConnectionsSource"/> on
    /// <see cref="EnterSubgraph"/> and <see cref="ExitSubgraph"/>. The editor plans each change with
    /// <see cref="SubgraphPlanner"/> and the view model applies the plan, recording it for undo inside the batch the
    /// editor opens on <see cref="NodeGraphView.UndoSink"/>. Storing subgraphs is the view model's business.
    /// </summary>
    public interface ISubgraphHost
    {
        /// <summary>The node item a socket item belongs to, or null.</summary>
        object? GetSocketNode(object socket);

        /// <summary>Whether a node item of the shown level is a subgraph.</summary>
        bool IsSubgraph(object node);

        /// <summary>A subgraph's boundary sockets.</summary>
        IReadOnlyList<PortBinding> GetPorts(object subgraph);

        /// <summary>The links inside a subgraph, boundary nodes included.</summary>
        IReadOnlyList<GraphLink> GetInnerLinks(object subgraph);

        /// <summary>Creates a subgraph from <see cref="CollapsePlan.Nodes"/>; <paramref name="bounds"/> is their world area. Returns the meganode item.</summary>
        object? CreateSubgraph(CollapsePlan plan, Rect bounds);

        /// <summary>Dissolves <paramref name="subgraph"/> into the shown level.</summary>
        void ExpandSubgraph(object subgraph, ExpandPlan plan);

        /// <summary>Moves <see cref="MergePlan.Nodes"/> into <paramref name="subgraph"/>.</summary>
        void MergeIntoSubgraph(object subgraph, MergePlan plan);

        /// <summary>Adds an unconnected boundary socket to the subgraph being shown. Returns false at the top level.</summary>
        bool AddPort(ESocketDirection direction);

        /// <summary>Shows the inside of <paramref name="subgraph"/>. Returns false when it cannot.</summary>
        bool EnterSubgraph(object subgraph);

        /// <summary>Shows the parent of the level being shown. Returns false at the top level.</summary>
        bool ExitSubgraph();
    }
}
