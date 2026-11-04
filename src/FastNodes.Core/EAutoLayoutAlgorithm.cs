namespace FastNodes.Core
{
    /// <summary>Which arrangement <see cref="AutoLayoutPlanner"/> makes.</summary>
    public enum EAutoLayoutAlgorithm
    {
        /// <summary><see cref="LayeredLayout"/>: data flows left to right.</summary>
        Layered,

        /// <summary>Layered, plus one reroute pin per forward edge that skips a layer, placed in a free channel.</summary>
        LayeredWithReroutes,

        /// <summary>Layered, plus a zip tie on each bundle of <see cref="LayoutOptions.ZipTieMinWires"/> or more edges between the same two layers.</summary>
        LayeredWithZipTies,

        /// <summary>Layered with both; edges that get a reroute pin are left out of ties.</summary>
        LayeredWithReroutesAndZipTies,

        /// <summary>Nodes in index order on a square-ish grid of equal cells; edges are ignored.</summary>
        Grid,
    }
}
