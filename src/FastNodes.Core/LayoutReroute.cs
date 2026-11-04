using System.Collections.Generic;

namespace FastNodes.Core
{
    /// <summary>
    /// A suggested chain of reroute pins on edge <see cref="Edge"/> (an index into the layout's edges), in order from
    /// source to target.
    /// </summary>
    public sealed class LayoutReroute
    {
        public LayoutReroute(int edge, IReadOnlyList<Vec> points)
        {
            Edge = edge;
            Points = points;
        }

        public int Edge { get; }

        /// <summary>Pin centers, in the layout's coordinates, from source to target.</summary>
        public IReadOnlyList<Vec> Points { get; }
    }
}
