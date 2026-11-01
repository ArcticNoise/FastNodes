using System;

namespace FastNodes.Core
{
    /// <summary>
    /// What a cached drawing layer holds: a world region that covers the view plus a margin, rasterized at one device scale.
    /// Pan and zoom move that bitmap; the layer is redrawn only when the view leaves the region, or after a gesture settles
    /// at a scale the bitmap was not drawn at.
    /// </summary>
    public readonly struct LayerCachePlan : IEquatable<LayerCachePlan>
    {
        public LayerCachePlan(Box region, double scale, bool cached)
        {
            Region = region;
            Scale = scale;
            Cached = cached;
        }

        /// <summary>World region the layer draws. Content outside it is clipped away.</summary>
        public Box Region { get; }

        /// <summary>Device pixels per world unit the region is rasterized at (zoom times DPI scale).</summary>
        public double Scale { get; }

        /// <summary>False when the layer must stay vector: caching was off, or the view alone exceeds the texture limit.</summary>
        public bool Cached { get; }

        /// <summary>Region size in device pixels at <see cref="Scale"/>.</summary>
        public double PixelWidth => Region.Width * Scale;

        public double PixelHeight => Region.Height * Scale;

        public bool Equals(LayerCachePlan o) => Region == o.Region && Scale == o.Scale && Cached == o.Cached;
        public override bool Equals(object? obj) => obj is LayerCachePlan p && Equals(p);
        public override int GetHashCode() => unchecked((Region.GetHashCode() * 397) ^ Scale.GetHashCode() ^ (Cached ? 1 : 0));
        public override string ToString() => FormattableString.Invariant($"{Region} at {Scale:0.###} cached={Cached}");
    }
}
