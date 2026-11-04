namespace FastNodes.Core
{
    /// <summary>A suggested reroute pin: insert it on edge <see cref="Edge"/> (an index into the layout's edges) at <see cref="Position"/>.</summary>
    public readonly struct LayoutReroute
    {
        public LayoutReroute(int edge, Vec position)
        {
            Edge = edge;
            Position = position;
        }

        public int Edge { get; }

        /// <summary>Center of the pin, in the layout's coordinates.</summary>
        public Vec Position { get; }
    }
}
