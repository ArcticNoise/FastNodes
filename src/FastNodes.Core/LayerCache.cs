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

    public static class LayerCache
    {
        /// <summary>Largest bitmap edge in device pixels. Every Direct3D 9 tier-2 GPU supports 4096; many support more.</summary>
        public const int DefaultMaxPixels = 4096;

        /// <summary>Cached margin per side as a fraction of the larger view edge, before the texture limit trims it.</summary>
        public const double CachedMargin = 0.25;

        /// <summary>
        /// Cached margin for a redraw in the middle of a zoom gesture. A zoom-in only shrinks the view, so 5% covers it; the
        /// bitmap is 2816 x 1593 on a 2560 x 1337 view, 45% of the 3840 x 2617 full-margin one. The settle redraws it with the full margin.
        /// </summary>
        public const double GestureMargin = 0.05;

        /// <summary>
        /// Mid-zoom stretch of a cached layer at which it is redrawn at the current scale. Run 5's 100/1000 mid-zoom grab was a
        /// bitmap stretched about 4.4 times with a sharpness ratio of 3.99 against the settled one; at 2 a six-notch zoom-in
        /// redraws about twice.
        /// </summary>
        public const double SharpenStretch = 2.0;

        /// <summary>Uncached (vector) margin per side, as the editor used before caching: redraws are cheap to skip, geometry is not cached.</summary>
        public const double VectorMargin = 0.5;

        /// <summary>Relative scale change that makes a settled layer redraw at the new zoom.</summary>
        public const double ScaleTolerance = 0.01;

        /// <summary>
        /// Plans the region for <paramref name="view"/> (world units) at <paramref name="scale"/> device pixels per world unit.
        /// Cached plans keep the region within <paramref name="maxPixels"/> on both edges: on a 2560 x 1337 view the margin is
        /// 640 px per side, a 3840 x 2617 bitmap. If the view itself is wider than the limit the plan falls back to vector.
        /// <paramref name="margin"/> is the cached margin per side as a fraction of the larger view edge.
        /// </summary>
        public static LayerCachePlan Plan(Box view, double scale, bool cache, int maxPixels = DefaultMaxPixels, double margin = CachedMargin)
        {
            if (!(margin >= 0) || double.IsInfinity(margin)) throw new ArgumentOutOfRangeException(nameof(margin), margin, "Margin must be zero or positive and finite.");
            if (!(scale > 0) || double.IsInfinity(scale)) throw new ArgumentOutOfRangeException(nameof(scale), scale, "Scale must be positive and finite.");
            double w = view.Width * scale, h = view.Height * scale;
            if (!cache || w > maxPixels || h > maxPixels)
                return new LayerCachePlan(view.Inflate(Math.Max(view.Width, view.Height) * VectorMargin), scale, false);
            double px = Math.Min(margin * Math.Max(w, h), Math.Min(maxPixels - w, maxPixels - h) / 2);
            return new LayerCachePlan(view.Inflate(px / scale), scale, true);
        }

        /// <summary>
        /// Whether a layer drawn for <paramref name="drawn"/> must be redrawn to show <paramref name="view"/> at <paramref name="scale"/>.
        /// Mid-gesture an uncovered view forces a redraw, and so does a cached bitmap stretched to <see cref="SharpenStretch"/>;
        /// below that it stretches. Once settled, any scale change does too.
        /// </summary>
        public static bool NeedsRedraw(in LayerCachePlan drawn, Box view, double scale, bool settled)
        {
            if (!drawn.Region.ContainsBox(view)) return true;
            if (settled) return ScaleDiffers(drawn.Scale, scale);
            return drawn.Cached && scale >= drawn.Scale * SharpenStretch;
        }

        public static bool ScaleDiffers(double drawn, double wanted) => Math.Abs(drawn - wanted) > ScaleTolerance * wanted;

        /// <summary>
        /// Grid line spacing in world units: <paramref name="baseSpacing"/> doubled or halved until the screen spacing is at least
        /// <paramref name="minPixels"/> and below four times that. Doubling keeps every coarse grid point on the fine grid.
        /// </summary>
        public static double GridSpacing(double baseSpacing, double zoom, double minPixels = 16)
        {
            if (!(baseSpacing > 0) || !(zoom > 0) || !(minPixels > 0)) return 0;
            double s = baseSpacing;
            while (s * zoom < minPixels) s *= 2;
            while (s * zoom >= 4 * minPixels) s /= 2;
            return s;
        }
    }
}
