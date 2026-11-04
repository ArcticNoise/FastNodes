using System;
using System.Collections.Generic;

namespace FastNodes.Core
{
    /// <summary>
    /// Decides which finished wire tile levels are worth keeping after the zoom leaves them, which kept level stands in
    /// for a wanted scale, and which kept levels go when the cache is over its level count or memory budget.
    /// </summary>
    /// <remarks>
    /// A level is kept only when rebuilding it is expensive: an overview level (zoom at or below the overview zoom, where
    /// tiles span most of the graph), or a level whose tiles drew at least <c>minConnections</c> connections. Cheap
    /// levels (few wires in view) redraw in a frame or two and are not worth their bitmap memory. Mid-gesture levels
    /// never settle, so they are never kept. Eviction is least recently used first.
    /// </remarks>
    public static class TileParkPolicy
    {
        /// <summary>Bytes one cached tile bitmap holds (32 bpp, <see cref="TilePlan.TilePixels"/> square).</summary>
        public const long TileBytes = (long)TilePlan.TilePixels * TilePlan.TilePixels * 4;

        /// <summary>Default memory budget for kept levels, in megabytes.</summary>
        public const int DefaultBudgetMegabytes = 256;

        /// <summary>Default connections a level must have drawn to count as expensive.</summary>
        public const int DefaultMinConnections = 2000;

        /// <summary>
        /// Mid-gesture reach of a kept level: a kept level within this stretch of the wanted scale is shown instead of
        /// building an intermediate level. Same limit a building level's pinned scale gets (<see cref="TilePlan.BuildingStretch"/>).
        /// </summary>
        public const double GestureReach = TilePlan.BuildingStretch;

        /// <summary>Bytes a level of <paramref name="tiles"/> tiles holds.</summary>
        public static long LevelBytes(int tiles) => Math.Max(0, tiles) * TileBytes;

        /// <summary>Whether a settled level is worth keeping.</summary>
        /// <param name="zoom">The view zoom the level was drawn for.</param>
        /// <param name="overviewZoom">The overview threshold; at or below it the level is always kept.</param>
        /// <param name="drawnConnections">Connections its tiles drew in total.</param>
        /// <param name="minConnections">Connections at which a level counts as expensive.</param>
        public static bool ShouldPark(double zoom, double overviewZoom, long drawnConnections, int minConnections)
            => zoom <= overviewZoom * (1 + LayerCache.ScaleTolerance) || drawnConnections >= minConnections;

        /// <summary>
        /// Index into <paramref name="parkedScales"/> of the level that can stand in for <paramref name="wanted"/>, or -1.
        /// Settled: within <see cref="LayerCache.ScaleTolerance"/>. Mid-gesture: within <see cref="GestureReach"/> either way,
        /// nearest in log scale; the settle replaces it with a sharp level if the zoom stops elsewhere.
        /// </summary>
        public static int Pick(IReadOnlyList<double> parkedScales, double wanted, bool settled)
        {
            int best = -1;
            double bestGap = double.MaxValue;
            for (int i = 0; i < parkedScales.Count; i++)
            {
                double s = parkedScales[i];
                if (!(s > 0))
                {
                    continue;
                }
                double r = wanted / s;
                bool fits = settled ? !LayerCache.ScaleDiffers(s, wanted) : r < GestureReach && r > 1 / GestureReach;
                double gap = Math.Abs(Math.Log(r));
                if (fits && gap < bestGap)
                {
                    best = i;
                    bestGap = gap;
                }
            }
            return best;
        }

        /// <summary>
        /// How many of the oldest levels to drop. <paramref name="bytesOldestFirst"/> lists kept levels least recently used
        /// first. Drops until at most <paramref name="maxLevels"/> remain and the total fits <paramref name="budgetBytes"/>.
        /// </summary>
        public static int EvictCount(IReadOnlyList<long> bytesOldestFirst, int maxLevels, long budgetBytes)
        {
            long total = 0;
            for (int i = 0; i < bytesOldestFirst.Count; i++)
            {
                total += bytesOldestFirst[i];
            }
            int drop = 0;
            while (drop < bytesOldestFirst.Count && (bytesOldestFirst.Count - drop > maxLevels || total > budgetBytes))
            {
                total -= bytesOldestFirst[drop];
                drop++;
            }
            return drop;
        }
    }
}
