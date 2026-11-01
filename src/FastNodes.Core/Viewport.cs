using System;

namespace FastNodes.Core
{
    /// <summary>
    /// Zoom and pan as one affine map: <c>screen = world * Zoom + Offset</c>.
    /// Immutable so every change is an explicit, testable transition.
    /// </summary>
    public readonly struct Viewport : IEquatable<Viewport>
    {
        public readonly double Zoom;
        public readonly Vec Offset;

        public Viewport(double zoom, Vec offset)
        {
            if (!(zoom > 0) || double.IsInfinity(zoom))
            {
                throw new ArgumentOutOfRangeException(nameof(zoom), zoom, "Zoom must be a positive finite number.");
            }
            Zoom = zoom;
            Offset = offset;
        }

        public static readonly Viewport Identity = new Viewport(1, Vec.Zero);

        public Vec WorldToScreen(Vec world) => new Vec(world.X * Zoom + Offset.X, world.Y * Zoom + Offset.Y);

        public Vec ScreenToWorld(Vec screen) => new Vec((screen.X - Offset.X) / Zoom, (screen.Y - Offset.Y) / Zoom);

        public Viewport PanBy(Vec screenDelta) => new Viewport(Zoom, Offset + screenDelta);

        /// <summary>Scales by <paramref name="factor"/> while keeping the world point under <paramref name="screenAnchor"/> fixed.</summary>
        public Viewport ZoomAt(Vec screenAnchor, double factor, double minZoom, double maxZoom)
        {
            double zoom = Clamp(Zoom * factor, minZoom, maxZoom);
            Vec world = ScreenToWorld(screenAnchor);
            return new Viewport(zoom, new Vec(screenAnchor.X - world.X * zoom, screenAnchor.Y - world.Y * zoom));
        }

        /// <summary>Mouse-wheel notches map to a multiplicative factor so zooming in then out by the same delta is exact.</summary>
        public static double WheelFactor(double wheelDelta) => Math.Pow(1.0015, wheelDelta);

        public Box VisibleWorld(double viewWidth, double viewHeight)
        {
            Vec tl = ScreenToWorld(Vec.Zero);
            return new Box(tl.X, tl.Y, viewWidth / Zoom, viewHeight / Zoom);
        }

        /// <summary>Viewport that shows <paramref name="world"/> centered with <paramref name="padding"/> screen pixels around it.</summary>
        public static Viewport FitTo(Box world, double viewWidth, double viewHeight, double padding, double minZoom, double maxZoom)
        {
            double availW = Math.Max(1, viewWidth - 2 * padding), availH = Math.Max(1, viewHeight - 2 * padding);
            double zoom = world.Width <= 0 || world.Height <= 0
                ? 1
                : Math.Min(availW / world.Width, availH / world.Height);
            zoom = Clamp(zoom, minZoom, maxZoom);
            Vec c = world.Center;
            return new Viewport(zoom, new Vec(viewWidth / 2 - c.X * zoom, viewHeight / 2 - c.Y * zoom));
        }

        private static double Clamp(double v, double min, double max) => v < min ? min : v > max ? max : v;

        public static bool operator ==(Viewport a, Viewport b) => a.Equals(b);
        public static bool operator !=(Viewport a, Viewport b) => !a.Equals(b);
        public bool Equals(Viewport o) => Zoom == o.Zoom && Offset == o.Offset;
        public override bool Equals(object? obj) => obj is Viewport v && Equals(v);
        public override int GetHashCode() => unchecked(Zoom.GetHashCode() * 397 ^ Offset.GetHashCode());
        public override string ToString() => FormattableString.Invariant($"zoom {Zoom:0.###} offset {Offset}");
    }
}
