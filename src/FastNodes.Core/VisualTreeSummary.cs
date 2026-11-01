using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace FastNodes.Core
{
    /// <summary>Totals over a tree dump.</summary>
    public sealed class VisualTreeSummary
    {
        internal VisualTreeSummary(int total, IReadOnlyList<KeyValuePair<string, int>> byType, int maxDepth, IReadOnlyList<string> deepest,
            int notVisible, int cached, int clipped, int drawings, long geometries, double cachedPixels)
        {
            Total = total; ByType = byType; MaxDepth = maxDepth; DeepestPath = deepest; NotVisible = notVisible;
            Cached = cached; Clipped = clipped; Drawings = drawings; Geometries = geometries; CachedPixels = cachedPixels;
        }

        public int Total { get; }
        /// <summary>Visual count per type, most common first, ties by ordinal name.</summary>
        public IReadOnlyList<KeyValuePair<string, int>> ByType { get; }
        public int MaxDepth { get; }
        /// <summary>Type (and #Name) of each visual from the root to the first deepest one.</summary>
        public IReadOnlyList<string> DeepestPath { get; }
        /// <summary>Elements whose own Visibility is Hidden or Collapsed (their descendants are not counted again).</summary>
        public int NotVisible { get; }
        public int Cached { get; }
        public int Clipped { get; }
        public int Drawings { get; }
        public long Geometries { get; }
        /// <summary>
        /// Approximate bitmap-cache pixels on visible elements: size times RenderAtScale squared, using drawing bounds for
        /// plain visuals. Ignores ancestor visibility and transforms.
        /// </summary>
        public double CachedPixels { get; }
    }
}
