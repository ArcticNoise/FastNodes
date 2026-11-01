using System;
using System.Collections.Generic;

namespace FastNodes.Core
{
    /// <summary>A tile of a tiled layer: column and row in a world grid anchored at the origin.</summary>
    public readonly struct TileKey : IEquatable<TileKey>
    {
        public TileKey(int x, int y) { X = x; Y = y; }

        public int X { get; }
        public int Y { get; }

        public bool Equals(TileKey o) => X == o.X && Y == o.Y;
        public override bool Equals(object? obj) => obj is TileKey k && Equals(k);
        public override int GetHashCode() => unchecked(X * 73856093 ^ Y * 19349663);
        public override string ToString() => FormattableString.Invariant($"({X}, {Y})");
    }

    /// <summary>
    /// Planning for a layer split into square bitmap tiles of <see cref="TilePixels"/> device pixels. Each tile is rasterized
    /// on its own, so a new scale or an uncovered edge costs only the tiles it needs, and the work spreads over frames.
    /// Home runs 1 and C: the whole static layer re-rastered in one frame took 30 to 210 ms of render-thread time at 5000
    /// connections, about the same at 2088 x 1166 as at 4096 x 2275, so the cost follows the geometry drawn, not the pixels.
    /// </summary>
    public static class TilePlan
    {
        /// <summary>Tile edge in device pixels.</summary>
        public const int TilePixels = 512;

        /// <summary>Tiles are kept rendered this far around the view, as a fraction of the larger view edge per side.</summary>
        public const double Margin = 0.125;

        /// <summary>Tiles beyond this margin (fraction of the larger view edge per side) are dropped.</summary>
        public const double KeepMargin = 0.5;

        /// <summary>
        /// Connections drawn per frame before the tile loop stops. Home run G (4K, 150%) measured the frame after a tile draw
        /// of 300 to 360 connections at 100 to 160 Mcycles on the render thread at 100/1000 overview, so 150 aims at one frame.
        /// </summary>
        public const int DefaultFrameBudget = 150;

        /// <summary>
        /// Whether the single-bitmap static path may draw this frame. Never while tiles are shown: it draws into the tile
        /// layer's own drawing, under the tiles, and no tile render clears that. A static change that arrives during a tile
        /// pass waits for the next tile pass instead. Playground 500/5000: one such bitmap drawn at window show (420 nodes
        /// still loading) kept the first rows' load-time wires under the tiles; dragging a node there showed them.
        /// </summary>
        public static bool SingleBitmapMayDraw(bool staticDirty, bool hold, bool tilesShown) => staticDirty && !hold && !tilesShown;

        /// <summary>
        /// Whether a tile must draw this frame, past the per-frame budget and the node-cache wait. A visible stale tile shows
        /// wrong wires (a drag split: the dragged node's wires at their old place) until it redraws, so it never waits.
        /// Playground 500/5000: the split's stale tiles waited out the whole drag behind the node-cache wait (every drag frame
        /// changes a node cache), which showed the old wires for about 0.5 s.
        /// A visible tile that nothing covers (no bitmap at this level and no older level under it) shows a hole with no
        /// wires, so it never waits either. Home run, 500/5000: after FitToContent changed the zoom, the new level drew 300-500
        /// connections a frame over about 24 frames and the view showed empty regions meanwhile.
        /// During a zoom gesture holes stay budgeted: every step grows the view past the old level, and drawing all of it at
        /// once cost 37 tiles (5306 connections) in one frame and 200 ms frames on zoom-out (home run, 500/5000).
        /// </summary>
        /// <summary>
        /// Holes draw past the budget only up to this many budgets a frame. Unbounded, the settle after a zoom-out drew 44
        /// tiles (8447 connections) in one frame and the render thread then stalled 278 ms (home run, 500/5000).
        /// </summary>
        public const int HoleBudgetFactor = 4;

        /// <summary>
        /// Whether a hole (a visible tile nothing covers) draws this frame past the budget. Holes a zoom gesture left
        /// are capped at <see cref="HoleBudgetFactor"/> budgets a frame; other holes (fit, jump) all draw at once.
        /// </summary>
        public static bool HoleDrawsNow(bool uncovered, bool zooming, bool afterGesture, int cost, int budget)
            => uncovered && !zooming && (!afterGesture || cost < budget * HoleBudgetFactor);

        public static bool MustDrawNow(bool visible, bool content, bool stale, bool uncovered = false, bool zooming = false)
            => visible && (content || stale || (uncovered && !zooming));

        /// <summary>World edge of a tile at <paramref name="scale"/> device pixels per world unit.</summary>
        public static double WorldSize(double scale) => TilePixels / scale;

        public static Box TileBox(TileKey k, double worldSize) => new Box(k.X * worldSize, k.Y * worldSize, worldSize, worldSize);

        /// <summary>Appends every tile that intersects <paramref name="area"/>, row by row.</summary>
        public static void Enumerate(Box area, double worldSize, List<TileKey> into)
        {
            if (!(worldSize > 0)) throw new ArgumentOutOfRangeException(nameof(worldSize), worldSize, "Tile size must be positive.");
            int x0 = (int)Math.Floor(area.X / worldSize), x1 = (int)Math.Ceiling(area.Right / worldSize) - 1;
            int y0 = (int)Math.Floor(area.Y / worldSize), y1 = (int)Math.Ceiling(area.Bottom / worldSize) - 1;
            for (int y = y0; y <= Math.Max(y0, y1); y++)
                for (int x = x0; x <= Math.Max(x0, x1); x++)
                    into.Add(new TileKey(x, y));
        }

        /// <summary>Sorts tiles nearest the view centre first; tiles that intersect the view come before margin tiles.</summary>
        public static void Prioritize(List<TileKey> keys, Box view, double worldSize)
        {
            var c = view.Center;
            keys.Sort((a, b) =>
            {
                bool va = TileBox(a, worldSize).Intersects(view), vb = TileBox(b, worldSize).Intersects(view);
                if (va != vb) return va ? -1 : 1;
                return Distance2(a, c, worldSize).CompareTo(Distance2(b, c, worldSize));
            });
        }

        private static double Distance2(TileKey k, Vec c, double s) => (TileBox(k, s).Center - c).LengthSquared;

        /// <summary>
        /// On a scale change while an older level is still shown: keep the building level when it shows at least as much of the
        /// view as the older one. Always dropping it blanked what it showed (Task F: after zooming in right, out, in left and
        /// out to 0.322, only the old zoom-in level's patch kept wires).
        /// </summary>
        public static bool KeepsBuildingLevel(double buildingCovered, double olderCovered) => buildingCovered >= olderCovered;

        /// <summary>Stretch at which a building level's pinned scale gives way mid-gesture.</summary>
        public const double BuildingStretch = LayerCache.SharpenStretch * LayerCache.SharpenStretch;

        /// <summary>
        /// The scale to rasterize tiles at. Settled, the current scale unless it is within <see cref="LayerCache.ScaleTolerance"/>.
        /// Mid-gesture the tiles stretch, so the drawn scale stays until the stretch reaches <see cref="LayerCache.SharpenStretch"/>
        /// either way. A level still <paramref name="building"/> under an older one keeps its scale mid-gesture: switching would
        /// drop its half-drawn tiles, so every fast notch would blank the edges it had filled and restart the rebuild.
        /// </summary>
        public static double ChooseScale(double drawn, double wanted, bool settled, bool building = false)
        {
            if (!(drawn > 0)) return wanted;
            double r = wanted / drawn;
            // Pinned for the whole gesture. Giving way past BuildingStretch (Task F) started a coarse level mid-gesture whose
            // dense 512 px tiles rasterized on the render thread during the zoom (Task I: zoom-out p95 +10 ms, 170 ms frames).
            // The settle still keeps whichever level shows more of the view (KeepsBuildingLevel), which fixed V's wires.
            if (building && !settled) return drawn;
            if (settled) return LayerCache.ScaleDiffers(drawn, wanted) ? wanted : drawn;
            return r >= LayerCache.SharpenStretch || r <= 1 / LayerCache.SharpenStretch ? wanted : drawn;
        }
    }
}
