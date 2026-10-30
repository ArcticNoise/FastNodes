using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace FastNodes.Core
{
    /// <summary>
    /// One visual in a tree dump, in depth-first pre-order. Plain data so the summary and the text format are testable
    /// without WPF. Fields left at their default are not printed.
    /// </summary>
    public sealed class VisualRecord
    {
        public VisualRecord(int depth, string type)
        {
            if (depth < 0) throw new ArgumentOutOfRangeException(nameof(depth));
            Depth = depth;
            Type = type ?? throw new ArgumentNullException(nameof(type));
        }

        public int Depth { get; }
        public string Type { get; }
        public string? Name { get; set; }
        public int Children { get; set; }
        /// <summary>Offset from the parent in its coordinates (DIP).</summary>
        public double X { get; set; }
        public double Y { get; set; }
        /// <summary>RenderSize for elements; 0 for plain visuals.</summary>
        public double Width { get; set; }
        public double Height { get; set; }
        /// <summary>Visible, Hidden or Collapsed for elements; null for plain visuals.</summary>
        public string? Visibility { get; set; }
        public double Opacity { get; set; } = 1;
        /// <summary>CacheMode type name, or null when there is none.</summary>
        public string? Cache { get; set; }
        /// <summary>BitmapCache.RenderAtScale when <see cref="Cache"/> is a bitmap cache.</summary>
        public double CacheScale { get; set; }
        /// <summary>Render transform (elements) or visual transform (plain visuals), from <see cref="VisualTreeReport.Matrix"/>; null when identity.</summary>
        public string? Transform { get; set; }
        public bool Clip { get; set; }
        /// <summary>True for a visual whose own drawing was read (DrawingVisual layers).</summary>
        public bool HasDrawing { get; set; }
        public Box DrawingBounds { get; set; }
        /// <summary>GeometryDrawing count in the drawing.</summary>
        public int GeometryDrawings { get; set; }
        /// <summary>Leaf geometries in the drawing, counting each child of a GeometryGroup.</summary>
        public int Geometries { get; set; }
    }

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

    /// <summary>Summary and plain-text format for a visual tree dump. All numbers are culture-invariant.</summary>
    public static class VisualTreeReport
    {
        public static VisualTreeSummary Summarize(IReadOnlyList<VisualRecord> records)
        {
            if (records == null) throw new ArgumentNullException(nameof(records));
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            var stack = new List<string>();
            string[] deepest = Array.Empty<string>();
            int maxDepth = -1, notVisible = 0, cached = 0, clipped = 0, drawings = 0;
            long geometries = 0;
            double cachedPixels = 0;
            for (int i = 0; i < records.Count; i++)
            {
                var r = records[i];
                if (r.Depth > stack.Count) throw new ArgumentException(FormattableString.Invariant($"Record {i} skips from depth {stack.Count - 1} to {r.Depth}."), nameof(records));
                stack.RemoveRange(r.Depth, stack.Count - r.Depth);
                stack.Add(r.Name is { Length: > 0 } ? r.Type + "#" + r.Name : r.Type);
                if (r.Depth > maxDepth) { maxDepth = r.Depth; deepest = stack.ToArray(); }
                counts.TryGetValue(r.Type, out int n);
                counts[r.Type] = n + 1;
                bool visible = r.Visibility == null || string.Equals(r.Visibility, "Visible", StringComparison.Ordinal);
                if (!visible) notVisible++;
                if (r.Clip) clipped++;
                if (r.HasDrawing) { drawings++; geometries += r.Geometries; }
                if (r.Cache != null)
                {
                    cached++;
                    if (visible && r.CacheScale > 0)
                    {
                        double w = r.Width, h = r.Height;
                        if (w * h == 0 && r.HasDrawing) { w = r.DrawingBounds.Width; h = r.DrawingBounds.Height; }
                        cachedPixels += w * h * r.CacheScale * r.CacheScale;
                    }
                }
            }
            var byType = new List<KeyValuePair<string, int>>(counts);
            byType.Sort((a, b) => a.Value != b.Value ? b.Value.CompareTo(a.Value) : string.CompareOrdinal(a.Key, b.Key));
            return new VisualTreeSummary(records.Count, byType, Math.Max(0, maxDepth), deepest, notVisible, cached, clipped, drawings, geometries, cachedPixels);
        }

        /// <summary>
        /// Header with the summary, then one line per visual indented by depth. Only non-default fields are printed:
        /// c children, at offset, size, vis, op, cache@scale, tf transform, clip, drawing bounds with drawings/geometries.
        /// </summary>
        public static string Format(string title, IReadOnlyList<VisualRecord> records)
        {
            var s = Summarize(records);
            var sb = new StringBuilder(records.Count * 64 + 1024);
            sb.Append("# visual tree: ").Append(title).Append('\n');
            sb.Append(FormattableString.Invariant($"# total={s.Total} max_depth={s.MaxDepth} not_visible={s.NotVisible} cached={s.Cached} cached_mpx={s.CachedPixels / 1e6:0.##} clipped={s.Clipped} drawings={s.Drawings} geometries={s.Geometries}\n"));
            sb.Append("# by type:");
            foreach (var kv in s.ByType) sb.Append(' ').Append(kv.Key).Append('=').Append(I(kv.Value));
            sb.Append('\n');
            sb.Append("# deepest: ").Append(string.Join(" > ", s.DeepestPath)).Append('\n');
            sb.Append("# columns: type[#name] c=children at=x,y size=WxH vis op cache=Type@RenderAtScale tf=transform clip drawing=[x, y, w x h] geo=drawings/geometries\n");
            foreach (var r in records) AppendLine(sb, r);
            return sb.ToString();
        }

        private static void AppendLine(StringBuilder sb, VisualRecord r)
        {
            sb.Append(' ', r.Depth);
            sb.Append(r.Type);
            if (r.Name is { Length: > 0 }) sb.Append('#').Append(r.Name);
            if (r.Children > 0) sb.Append(" c=").Append(I(r.Children));
            if (r.X != 0 || r.Y != 0) sb.Append(" at=").Append(N(r.X)).Append(',').Append(N(r.Y));
            if (r.Width != 0 || r.Height != 0) sb.Append(" size=").Append(N(r.Width)).Append('x').Append(N(r.Height));
            if (r.Visibility != null && !string.Equals(r.Visibility, "Visible", StringComparison.Ordinal)) sb.Append(" vis=").Append(r.Visibility);
            if (r.Opacity != 1) sb.Append(" op=").Append(N(r.Opacity));
            if (r.Cache != null)
            {
                sb.Append(" cache=").Append(r.Cache);
                if (r.CacheScale > 0) sb.Append('@').Append(N(r.CacheScale));
            }
            if (r.Transform != null) sb.Append(" tf=").Append(r.Transform);
            if (r.Clip) sb.Append(" clip");
            if (r.HasDrawing) sb.Append(" drawing=").Append(r.DrawingBounds.ToString()).Append(" geo=").Append(I(r.GeometryDrawings)).Append('/').Append(I(r.Geometries));
            sb.Append('\n');
        }

        /// <summary>Short text for an affine matrix, or null for identity: T(x,y), S(s) T(x,y), or M(m11,m12,m21,m22,ox,oy).</summary>
        public static string? Matrix(double m11, double m12, double m21, double m22, double ox, double oy)
        {
            if (m12 == 0 && m21 == 0 && m11 == m22)
            {
                if (m11 == 1) return ox == 0 && oy == 0 ? null : "T(" + N(ox) + "," + N(oy) + ")";
                return "S(" + N(m11) + ") T(" + N(ox) + "," + N(oy) + ")";
            }
            return "M(" + N(m11) + "," + N(m12) + "," + N(m21) + "," + N(m22) + "," + N(ox) + "," + N(oy) + ")";
        }

        private static string N(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);
        private static string I(long v) => v.ToString(CultureInfo.InvariantCulture);
    }
}
