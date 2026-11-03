using System.Collections.Generic;

namespace FastNodes.Core
{
    /// <summary>
    /// What creating a subgraph from <see cref="Nodes"/> changes: <see cref="Inside"/> links move into the subgraph as they
    /// are, <see cref="Removed"/> links (they cross the selection boundary) leave the parent graph, and each of
    /// <see cref="Ports"/> becomes a meganode socket wired as the removed links were.
    /// </summary>
    public sealed class CollapsePlan
    {
        public CollapsePlan(IReadOnlyList<object> nodes, IReadOnlyList<GraphLink> inside, IReadOnlyList<GraphLink> removed, IReadOnlyList<SubgraphPort> ports)
        {
            Nodes = nodes;
            Inside = inside;
            Removed = removed;
            Ports = ports;
        }

        /// <summary>The node items that move into the subgraph, in the given order.</summary>
        public IReadOnlyList<object> Nodes { get; }

        /// <summary>Links with both ends among <see cref="Nodes"/>; they move into the subgraph.</summary>
        public IReadOnlyList<GraphLink> Inside { get; }

        /// <summary>Links with one end among <see cref="Nodes"/>; the ports replace them.</summary>
        public IReadOnlyList<GraphLink> Removed { get; }

        /// <summary>The boundary sockets to create: inputs first, then outputs, each in first-link order.</summary>
        public IReadOnlyList<SubgraphPort> Ports { get; }
    }
}
