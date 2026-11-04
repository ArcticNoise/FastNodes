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
    }
}
