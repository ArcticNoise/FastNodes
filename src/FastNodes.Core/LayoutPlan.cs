using System.Collections.Generic;

namespace FastNodes.Core
{
    /// <summary>What <see cref="AutoLayoutPlanner.Plan"/> returns: node positions plus optional reroute pins and zip ties.</summary>
    public sealed class LayoutPlan
    {
        public LayoutPlan(Vec[] positions)
        {
            Positions = positions;
        }

        /// <summary>Top-left position per node, with the layout's top-left corner at (0, 0).</summary>
        public Vec[] Positions { get; }

        public List<LayoutReroute> Reroutes { get; } = new List<LayoutReroute>();

        public List<LayoutTie> Ties { get; } = new List<LayoutTie>();
    }
}
