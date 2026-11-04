namespace FastNodes.Core
{
    /// <summary>Spacing, effort and algorithm for <see cref="LayeredLayout"/> and <see cref="AutoLayoutPlanner"/>.</summary>
    public sealed class LayoutOptions
    {
        /// <summary>Horizontal gap between the widest node of one layer and the next layer.</summary>
        public double LayerSpacing { get; set; } = 80;

        /// <summary>Vertical gap between two nodes of the same layer.</summary>
        public double NodeSpacing { get; set; } = 30;

        /// <summary>Barycenter sweep pairs (down then up) for crossing reduction. The best ordering seen is kept.</summary>
        public int Sweeps { get; set; } = 4;

        /// <summary>The arrangement <see cref="AutoLayoutPlanner"/> makes. <see cref="LayeredLayout"/> itself ignores it.</summary>
        public EAutoLayoutAlgorithm Algorithm { get; set; } = EAutoLayoutAlgorithm.Layered;

        /// <summary>The fewest edges between the same two layers that get a zip tie.</summary>
        public int ZipTieMinWires { get; set; } = 3;

        /// <summary>
        /// Wire curvature used to check that suggested ties route their wires clear of nodes. Match the view's
        /// <c>Curvature</c>; <c>NodeGraphView.AutoLayout</c> fills it in from the view.
        /// </summary>
        public double Curvature { get; set; } = 0.5;

        /// <summary>Distance between tied wires, as the view's <c>ZipTieSpacing</c>; filled in by <c>NodeGraphView.AutoLayout</c>.</summary>
        public double ZipTieSpacing { get; set; } = 8;

        /// <summary>Least vertical distance between reroute pins of different wires in the same column (pins are about 16 across).</summary>
        public double RerouteSpacing { get; set; } = 20;

        /// <summary>Copy of these options.</summary>
        public LayoutOptions Clone() => (LayoutOptions)MemberwiseClone();
    }
}
