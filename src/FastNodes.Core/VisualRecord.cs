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
            if (depth < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(depth));
            }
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
}
