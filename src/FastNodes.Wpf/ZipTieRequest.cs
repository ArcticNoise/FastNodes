using System.Collections.Generic;
using System.Windows;

namespace FastNodes
{
    /// <summary>Parameter of <see cref="NodeGraphView.CreateZipTieCommand"/>: add an <see cref="IZipTie"/> with these values.</summary>
    public sealed class ZipTieRequest
    {
        public ZipTieRequest(IReadOnlyList<object> connections, Point position, double angle)
        {
            Connections = connections;
            Position = position;
            Angle = angle;
        }

        /// <summary>Connection items the stroke crossed.</summary>
        public IReadOnlyList<object> Connections { get; }

        /// <summary>Center for the tie, in world coordinates.</summary>
        public Point Position { get; }

        /// <summary>Suggested heading in degrees (the mean wire direction, snapped to 15°).</summary>
        public double Angle { get; }
    }
}
