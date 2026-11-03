namespace FastNodes.Core
{
    /// <summary>Spacing and effort for <see cref="LayeredLayout"/>.</summary>
    public sealed class LayoutOptions
    {
        /// <summary>Horizontal gap between the widest node of one layer and the next layer.</summary>
        public double LayerSpacing { get; set; } = 80;

        /// <summary>Vertical gap between two nodes of the same layer.</summary>
        public double NodeSpacing { get; set; } = 30;

        /// <summary>Barycenter sweep pairs (down then up) for crossing reduction. The best ordering seen is kept.</summary>
        public int Sweeps { get; set; } = 4;
    }
}
