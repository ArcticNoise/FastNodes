using System.Collections.Generic;

namespace FastNodes.Core
{
    /// <summary>
    /// What moving <see cref="Nodes"/> into an existing subgraph changes. <see cref="Inside"/> links move in as they are;
    /// <see cref="Removed"/> links leave the parent graph; <see cref="Added"/> links are created inside (bridges where a
    /// merged node fed the meganode or was fed by it, and fan-out from an input that an outside source already feeds);
    /// <see cref="Dropped"/> boundary sockets lose every outside link and go away with their boundary nodes and inner
    /// links; <see cref="Ports"/> are new boundary sockets as in <see cref="CollapsePlan.Ports"/>.
    /// </summary>
    public sealed class MergePlan
    {
        public MergePlan(
            IReadOnlyList<object> nodes,
            IReadOnlyList<GraphLink> inside,
            IReadOnlyList<GraphLink> removed,
            IReadOnlyList<GraphLink> added,
            IReadOnlyList<PortBinding> dropped,
            IReadOnlyList<SubgraphPort> ports)
        {
            Nodes = nodes;
            Inside = inside;
            Removed = removed;
            Added = added;
            Dropped = dropped;
            Ports = ports;
        }

        /// <summary>The node items that move into the subgraph.</summary>
        public IReadOnlyList<object> Nodes { get; }

        /// <summary>Parent-graph links with both ends among <see cref="Nodes"/>.</summary>
        public IReadOnlyList<GraphLink> Inside { get; }

        /// <summary>Parent-graph links that the merge replaces.</summary>
        public IReadOnlyList<GraphLink> Removed { get; }

        /// <summary>Links to create inside the subgraph.</summary>
        public IReadOnlyList<GraphLink> Added { get; }

        /// <summary>Boundary sockets to delete, with their boundary nodes and the inner links that touch them.</summary>
        public IReadOnlyList<PortBinding> Dropped { get; }

        /// <summary>Boundary sockets to create.</summary>
        public IReadOnlyList<SubgraphPort> Ports { get; }
    }
}
