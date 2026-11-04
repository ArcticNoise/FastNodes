using System.Collections.Generic;

namespace FastNodes.Core
{
    /// <summary>A suggested zip tie over the edges <see cref="Edges"/> (indices into the layout's edges).</summary>
    public sealed class LayoutTie
    {
        public LayoutTie(IReadOnlyList<int> edges, Vec position, double angle)
        {
            Edges = edges;
            Position = position;
            Angle = angle;
        }

        public IReadOnlyList<int> Edges { get; }

        /// <summary>Center of the tie, in the layout's coordinates.</summary>
        public Vec Position { get; }

        /// <summary>Degrees; 0 is a vertical tie.</summary>
        public double Angle { get; }
    }
}
