using System.Collections.Generic;

namespace FastNodes.Core
{
    /// <summary>
    /// What dissolving a subgraph changes: the meganode and its <see cref="Removed"/> links leave the parent graph, the
    /// inner nodes and the <see cref="Outside"/> links move out as they are, the boundary nodes go away, and
    /// <see cref="Added"/> links rewire what went through the boundary sockets.
    /// </summary>
    public sealed class ExpandPlan
    {
        public ExpandPlan(IReadOnlyList<GraphLink> removed, IReadOnlyList<GraphLink> outside, IReadOnlyList<GraphLink> added)
        {
            Removed = removed;
            Outside = outside;
            Added = added;
        }

        /// <summary>Parent-graph links that touch a meganode socket.</summary>
        public IReadOnlyList<GraphLink> Removed { get; }

        /// <summary>Inner links that touch no boundary node; they move to the parent graph.</summary>
        public IReadOnlyList<GraphLink> Outside { get; }

        /// <summary>New parent-graph links that bridge each boundary socket.</summary>
        public IReadOnlyList<GraphLink> Added { get; }
    }
}
