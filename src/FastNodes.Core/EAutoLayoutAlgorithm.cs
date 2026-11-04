namespace FastNodes.Core
{
    /// <summary>Which arrangement <see cref="AutoLayoutPlanner"/> makes.</summary>
    public enum EAutoLayoutAlgorithm
    {
        /// <summary><see cref="LayeredLayout"/>: data flows left to right.</summary>
        Layered,

        /// <summary>Layered, plus a chain of reroute pins on every forward edge that skips layers: two per skipped layer (that column's left and right edge) at a height clear of its nodes, so the wire runs straight between nodes inside a column and bends only in the gaps between columns.</summary>
        LayeredWithReroutes,

        /// <summary>Layered, plus a zip tie on each bundle of <see cref="LayoutOptions.ZipTieMinWires"/> or more edges between the same two layers.</summary>
        LayeredWithZipTies,

        /// <summary>Layered with both; edges that get a reroute pin are left out of ties.</summary>
        LayeredWithReroutesAndZipTies,

        /// <summary>Nodes in index order on a square-ish grid of equal cells; edges are ignored.</summary>
        Grid,
    }
}
