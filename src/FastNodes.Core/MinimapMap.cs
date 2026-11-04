using System;

namespace FastNodes.Core
{
    /// <summary>
    /// World-to-minimap mapping. The extent is the graph bounds joined with the visible viewport, so the viewport frame
    /// fits however far out the view is zoomed or panned. Uniform scale, centred, with <c>inset</c> pixels kept free on
    /// every side so the frame's stroke is not clipped at the edge.
    /// </summary>
    public readonly struct MinimapMap
    {
        public readonly Box Extent;
        public readonly double Scale;
        public readonly Vec Offset;

        private MinimapMap(Box extent, double scale, Vec offset)
        {
            Extent = extent;
            Scale = scale;
            Offset = offset;
        }

        /// <summary>Null when the minimap has no area or there is nothing to show.</summary>
        public static MinimapMap? Fit(Box? nodes, Box? viewport, double width, double height, double inset)
        {
            Box? extent = nodes;
            if (viewport.HasValue && viewport.Value.Width > 0 && viewport.Value.Height > 0)
            {
                extent = extent.HasValue ? extent.Value.Union(viewport.Value) : viewport;
            }
            double aw = width - 2 * inset, ah = height - 2 * inset;
            if (!extent.HasValue || aw <= 0 || ah <= 0)
            {
                return null;
            }
            var e = extent.Value;
            double w = Math.Max(e.Width, 1), h = Math.Max(e.Height, 1);
            double scale = Math.Min(aw / w, ah / h);
            return new MinimapMap(e, scale, new Vec((width - w * scale) / 2, (height - h * scale) / 2));
        }

        public Vec ToMinimap(Vec world) => new Vec(Offset.X + (world.X - Extent.X) * Scale, Offset.Y + (world.Y - Extent.Y) * Scale);

        public Vec ToWorld(Vec minimap) => new Vec((minimap.X - Offset.X) / Scale + Extent.X, (minimap.Y - Offset.Y) / Scale + Extent.Y);
    }
}
