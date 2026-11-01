using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;
using FastNodes.Core;

namespace FastNodes
{
    /// <summary>
    /// Opt-in diagnostics: walks a visual tree and writes one line per visual with its type, name, size, visibility,
    /// opacity, cache, transform and clip, plus drawing bounds and geometry counts for DrawingVisual layers. Nothing runs
    /// unless you call it. It walks the whole tree on the UI thread, so call it outside measured frames.
    /// </summary>
    public static class VisualTreeDump
    {
        /// <summary>Records for <paramref name="root"/> and every descendant, depth-first.</summary>
        public static IReadOnlyList<VisualRecord> Capture(Visual root)
        {
            if (root == null)
            {
                throw new ArgumentNullException(nameof(root));
            }
            var list = new List<VisualRecord>();
            var stack = new Stack<(Visual v, int depth)>();
            stack.Push((root, 0));
            while (stack.Count > 0)
            {
                var (v, depth) = stack.Pop();
                int n = VisualTreeHelper.GetChildrenCount(v);
                list.Add(Describe(v, depth, n));
                for (int i = n - 1; i >= 0; i--)
                {
                    if (VisualTreeHelper.GetChild(v, i) is Visual child)
                    {
                        stack.Push((child, depth + 1));
                    }
                }
            }
            return list;
        }

        /// <summary>The dump as text: a summary header, then the tree.</summary>
        public static string Format(Visual root, string title) => VisualTreeReport.Format(title, Capture(root));

        /// <summary>Writes <see cref="Format"/> to <paramref name="path"/> as UTF-8.</summary>
        public static VisualTreeSummary Write(Visual root, string path, string title)
        {
            var records = Capture(root);
            File.WriteAllText(path, VisualTreeReport.Format(title, records), new UTF8Encoding(false));
            return VisualTreeReport.Summarize(records);
        }

        private static VisualRecord Describe(Visual v, int depth, int children)
        {
            var r = new VisualRecord(depth, v.GetType().Name) { Children = children };
            var offset = VisualTreeHelper.GetOffset(v);
            r.X = offset.X;
            r.Y = offset.Y;
            r.Opacity = VisualTreeHelper.GetOpacity(v);
            r.Clip = VisualTreeHelper.GetClip(v) != null;
            CacheMode? cache = null;
            Transform? transform;
            if (v is UIElement e)
            {
                r.Width = e.RenderSize.Width;
                r.Height = e.RenderSize.Height;
                r.Visibility = e.Visibility.ToString();
                cache = e.CacheMode;
                transform = e.RenderTransform;
                if (e is FrameworkElement fe && fe.Name.Length > 0)
                {
                    r.Name = fe.Name;
                }
            }
            else
            {
                cache = v is DrawingVisual dvc ? dvc.CacheMode : null;
                transform = VisualTreeHelper.GetTransform(v);
            }
            if (cache != null)
            {
                r.Cache = cache.GetType().Name;
                if (cache is BitmapCache bc)
                {
                    r.CacheScale = bc.RenderAtScale;
                }
            }
            if (transform != null)
            {
                var m = transform.Value;
                r.Transform = VisualTreeReport.Matrix(m.M11, m.M12, m.M21, m.M22, m.OffsetX, m.OffsetY);
            }
            if (v is DrawingVisual dv)
            {
                var drawing = VisualTreeHelper.GetDrawing(dv);
                r.HasDrawing = true;
                if (drawing != null)
                {
                    var b = drawing.Bounds;
                    if (!b.IsEmpty)
                    {
                        r.DrawingBounds = new Box(b.X, b.Y, b.Width, b.Height);
                    }
                    int drawings = 0, geometries = 0;
                    CountGeometry(drawing, ref drawings, ref geometries);
                    r.GeometryDrawings = drawings;
                    r.Geometries = geometries;
                }
            }
            return r;
        }

        private static void CountGeometry(Drawing d, ref int drawings, ref int geometries)
        {
            if (d is DrawingGroup g)
            {
                foreach (var child in g.Children)
                {
                    CountGeometry(child, ref drawings, ref geometries);
                }
            }
            else if (d is GeometryDrawing gd)
            {
                drawings++;
                geometries += Leaves(gd.Geometry);
            }
        }

        private static int Leaves(Geometry? g)
        {
            if (g == null)
            {
                return 0;
            }
            if (g is not GeometryGroup group)
            {
                return 1;
            }
            int n = 0;
            foreach (var child in group.Children)
            {
                n += Leaves(child);
            }
            return n;
        }
    }
}
