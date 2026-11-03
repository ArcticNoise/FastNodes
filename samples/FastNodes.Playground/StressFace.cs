using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using FastNodes.Demo;

namespace FastNodes.Playground
{
    /// <summary>
    /// Draws a stress node's header, title and the eight socket labels in one OnRender,
    /// in place of a header Border, a title TextBlock and eight label TextBlocks.
    /// </summary>
    public sealed class StressFace : FrameworkElement
    {
        internal const double Width0 = 180, HeaderH = 28, RowH = 24, Pad = 12, Height0 = HeaderH + 4 * RowH + 8;
        private static readonly Brush[] Headers = { Frozen(0x2F, 0x6F, 0xB0), Frozen(0xB0, 0x4F, 0x8A), Frozen(0x3C, 0x8A, 0x4F), Frozen(0x6B, 0x6F, 0x78) };
        private static readonly Brush Muted = Frozen(0x9A, 0xA4, 0xB5);
        private static readonly Geometry HeaderShape = MakeHeader();
        private static readonly Dictionary<(string, double), FormattedText> Labels = new Dictionary<(string, double), FormattedText>();
        private StressNode? _node;
        private FormattedText? _title;

        public StressFace()
        {
            DataContextChanged += (s, e) => { _node = e.NewValue as StressNode; _title = null; InvalidateVisual(); };
        }

        protected override Size MeasureOverride(Size availableSize) => new Size(Width0, Height0);

        protected override void OnRender(DrawingContext dc)
        {
            if (_node == null)
            {
                return;
            }
            double dip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            _title ??= Title(_node, dip);
            Draw(dc, _node, _title, dip);
        }

        internal static FormattedText Title(StressNode node, double dip) => Text(node.Title, Brushes.White, FontWeights.SemiBold, dip);

        /// <summary>The face at the origin. <see cref="StressNodeDrawer"/> draws the same, so a drawn node matches its control.</summary>
        internal static void Draw(DrawingContext dc, StressNode node, FormattedText title, double dip)
        {
            dc.DrawGeometry(HeaderBrush(node), null, HeaderShape);
            dc.DrawText(title, new Point(10, (HeaderH - title.Height) / 2));
            for (int i = 0; i < 4; i++)
            {
                double y = HeaderH + i * RowH;
                var l = Label(node.Inputs[i].Name, dip);
                dc.DrawText(l, new Point(Pad, y + (RowH - l.Height) / 2));
                var r = Label(node.Outputs[i].Name, dip);
                dc.DrawText(r, new Point(Width0 - Pad - r.Width, y + (RowH - r.Height) / 2));
            }
        }

        /// <summary>The header band alone, for <see cref="EDetailLevel.NoText"/>.</summary>
        internal static void DrawHeader(DrawingContext dc, StressNode node) => dc.DrawGeometry(HeaderBrush(node), null, HeaderShape);

        /// <summary>The header band's brush for the node's kind.</summary>
        internal static Brush HeaderBrush(StressNode node) => Headers[(uint)node.Kind % Headers.Length];

        private static FormattedText Label(string s, double dip)
        {
            if (!Labels.TryGetValue((s, dip), out var t))
            {
                Labels[(s, dip)] = t = Text(s, Muted, FontWeights.Normal, dip);
            }
            return t;
        }

        private static FormattedText Text(string s, Brush b, FontWeight w, double dip) =>
            new FormattedText(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                new Typeface(SystemFonts.MessageFontFamily, FontStyles.Normal, w, FontStretches.Normal), SystemFonts.MessageFontSize, b, dip);

        private static Brush Frozen(byte r, byte g, byte b) { var x = new SolidColorBrush(Color.FromRgb(r, g, b)); x.Freeze(); return x; }

        private static Geometry MakeHeader()
        {
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                const double R = 5;
                c.BeginFigure(new Point(0, HeaderH), true, true);
                c.LineTo(new Point(0, R), false, false);
                c.ArcTo(new Point(R, 0), new Size(R, R), 0, false, SweepDirection.Clockwise, false, false);
                c.LineTo(new Point(Width0 - R, 0), false, false);
                c.ArcTo(new Point(Width0, R), new Size(R, R), 0, false, SweepDirection.Clockwise, false, false);
                c.LineTo(new Point(Width0, HeaderH), false, false);
            }
            g.Freeze();
            return g;
        }
    }
}
