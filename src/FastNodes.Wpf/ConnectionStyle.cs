using System;
using System.Windows.Media;

namespace FastNodes
{
    /// <summary>
    /// How one connection is stroked. Connections with equal styles share one pen and one batched geometry, so return
    /// shared, frozen brushes and dash styles rather than new ones per call.
    /// </summary>
    public readonly struct ConnectionStyle : IEquatable<ConnectionStyle>
    {
        /// <param name="stroke">The brush, or null for the editor's stroke.</param>
        /// <param name="thickness">The width, or 0 or less for <see cref="NodeGraphView.ConnectionThickness"/>.</param>
        /// <param name="dash">The dash style, or null for a solid line.</param>
        public ConnectionStyle(Brush? stroke, double thickness = 0, DashStyle? dash = null)
        {
            Stroke = stroke;
            Thickness = thickness;
            Dash = dash;
        }

        public Brush? Stroke { get; }

        public double Thickness { get; }

        public DashStyle? Dash { get; }

        public bool Equals(ConnectionStyle other) =>
            ReferenceEquals(Stroke, other.Stroke) && Thickness.Equals(other.Thickness) && ReferenceEquals(Dash, other.Dash);

        public override bool Equals(object? obj) => obj is ConnectionStyle s && Equals(s);

        public override int GetHashCode()
        {
            unchecked
            {
                int h = Stroke == null ? 0 : System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(Stroke);
                h = (h * 397) ^ Thickness.GetHashCode();
                return (h * 397) ^ (Dash == null ? 0 : System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(Dash));
            }
        }

        public static bool operator ==(ConnectionStyle a, ConnectionStyle b) => a.Equals(b);

        public static bool operator !=(ConnectionStyle a, ConnectionStyle b) => !a.Equals(b);
    }
}
