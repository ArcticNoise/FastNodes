using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using FastNodes.Core;
using FastNodes.Demo;

namespace FastNodes.Playground
{
    /// <summary>
    /// Draws an idle stress node as its container would render: the NodeContainer chrome (Generic.xaml: 1.5 border,
    /// corner radius 6), the <see cref="StressFace"/>, and the eight Socket dots (12 x 12, border 2, at margin -7 off each side).
    /// </summary>
    public sealed class StressNodeDrawer : INodeSelectionDrawer, INodeOverviewDrawer, INodeDetailDrawer
    {
        private const double Border = 1.5, Corner = 6, SocketSize = 12, SocketBorder = 2, SocketOut = 7;
        private static readonly Brush Fill = Frozen(0x2B, 0x2F, 0x38);
        private static readonly Brush SocketFill = Frozen(0x1B, 0x1D, 0x22);
        private static readonly Pen Edge = FrozenPen(Frozen(0x3D, 0x43, 0x50), Border);
        private static readonly Pen SelectedEdge = FrozenPen(Frozen(0xFF, 0xB0, 0x3B), Border);
        private static readonly Dictionary<Brush, Pen> SocketPens = new Dictionary<Brush, Pen>();
        private static readonly Size Outer = new Size(StressFace.Width0 + 2 * Border, StressFace.Height0 + 2 * Border);
        private static readonly Geometry Inner = MakeInner();

        public NodeLayout? Describe(object item)
        {
            if (item is RerouteNode pin)
            {
                return new NodeLayout(new Vec(RerouteNode.Width, RerouteNode.Height), new[]
                {
                    new SocketSpec(pin.Input, ESocketDirection.Input, new Vec(0, RerouteNode.Height / 2), SocketSize / 2),
                    new SocketSpec(pin.Output, ESocketDirection.Output, new Vec(RerouteNode.Width, RerouteNode.Height / 2), SocketSize / 2),
                });
            }
            if (!(item is StressNode n))
            {
                return null;
            }
            var specs = new SocketSpec[8];
            for (int i = 0; i < 4; i++)
            {
                double y = SocketY(i);
                specs[i] = new SocketSpec(n.Inputs[i], ESocketDirection.Input, new Vec(InX, y), SocketSize / 2);
                specs[4 + i] = new SocketSpec(n.Outputs[i], ESocketDirection.Output, new Vec(OutX, y), SocketSize / 2);
            }
            return new NodeLayout(new Vec(Outer.Width, Outer.Height), specs);
        }

        public void Draw(DrawingContext dc, object item, NodeDrawContext context)
        {
            if (item is RerouteNode pin)
            {
                // Level, like the template: the editor turns the whole drawn pin about its centre.
                DrawPinBody(dc, context);
                DrawSocket(dc, pin.Input, new Point(0, RerouteNode.Height / 2), context);
                DrawSocket(dc, pin.Output, new Point(RerouteNode.Width, RerouteNode.Height / 2), context);
                return;
            }
            var n = (StressNode)item;
            // Border.OnRender: the background fills the inner rect with radius minus half the border; the stroke runs on
            // the rect inset by half the border.
            dc.DrawGeometry(context.Theme as Brush ?? Fill, null, Inner);
            double h = Border / 2;
            dc.DrawRoundedRectangle(null, context.IsSelected ? SelectedEdge : Edge, new Rect(h, h, Outer.Width - Border, Outer.Height - Border), Corner - h, Corner - h);
            dc.PushTransform(new TranslateTransform(Border, Border));
            if (context.DetailLevel == EDetailLevel.NoText)
            {
                StressFace.DrawHeader(dc, n);
            }
            else
            {
                StressFace.Draw(dc, n, StressFace.Title(n, context.PixelsPerDip), context.PixelsPerDip);
            }
            dc.Pop();
            for (int i = 0; i < 4; i++)
            {
                DrawSocket(dc, n.Inputs[i], new Point(InX, SocketY(i)), context);
                DrawSocket(dc, n.Outputs[i], new Point(OutX, SocketY(i)), context);
            }
        }

        /// <summary>
        /// Body and header as two plain rects: at overview zoom the node is about 18 px wide, so its text, sockets, rounded
        /// corners and edge are a pixel or less, and every extra primitive costs render-thread time on each of thousands of
        /// nodes (10 000-node pan: rounded body, edge and header path ran 122 ms a frame, one rect 33 ms).
        /// </summary>
        public void DrawOverview(DrawingContext dc, object item, NodeDrawContext context)
        {
            if (item is RerouteNode)
            {
                dc.DrawRectangle(context.Theme as Brush ?? Fill, null, new Rect(0, 0, RerouteNode.Width, RerouteNode.Height));
                return;
            }
            var n = (StressNode)item;
            dc.DrawRectangle(context.Theme as Brush ?? Fill, null, new Rect(Outer));
            dc.DrawRectangle(StressFace.HeaderBrush(n), null, new Rect(Border, Border, StressFace.Width0, StressFace.HeaderH));
        }

        /// <summary>Text-free drawing below <see cref="NodeGraphView.LabelZoom"/>: labels are unreadable there.</summary>
        public bool SupportsDetail(EDetailLevel level) => level == EDetailLevel.NoText;

        /// <summary>The selected edge over the unselected one: the same rounded rect in the selected color, one drawing for all.</summary>
        public Drawing? GetSelectionDrawing(object item) => item is RerouteNode ? null : SelectionDrawing;

        private static void DrawPinBody(DrawingContext dc, NodeDrawContext context)
        {
            double h = Border / 2;
            var rect = new Rect(h, h, RerouteNode.Width - Border, RerouteNode.Height - Border);
            dc.DrawRoundedRectangle(context.Theme as Brush ?? Fill, context.IsSelected ? SelectedEdge : Edge, rect, Corner - h, Corner - h);
        }

        private static readonly Drawing SelectionDrawing = MakeSelection();

        private static Drawing MakeSelection()
        {
            double h = Border / 2;
            var g = new GeometryDrawing(null, SelectedEdge, new RectangleGeometry(new Rect(h, h, Outer.Width - Border, Outer.Height - Border), Corner - h, Corner - h));
            g.Freeze();
            return g;
        }

        private static double InX => Border - SocketOut + SocketSize / 2;
        private static double OutX => Border + StressFace.Width0 + SocketOut - SocketSize / 2;
        private static double SocketY(int row) => Border + StressFace.HeaderH + row * StressFace.RowH + StressFace.RowH / 2;

        private static void DrawSocket(DrawingContext dc, SocketViewModel s, Point center, NodeDrawContext context)
        {
            var brush = s.Brush;
            if (!SocketPens.TryGetValue(brush, out var pen))
            {
                SocketPens[brush] = pen = FrozenPen(brush, SocketBorder);
            }
            double r = (SocketSize - SocketBorder) / 2;
            dc.DrawEllipse(context.IsConnected(s) ? brush : SocketFill, pen, center, r, r);
        }

        private static Geometry MakeInner()
        {
            var g = new RectangleGeometry(new Rect(Border, Border, StressFace.Width0, StressFace.Height0), Corner - Border / 2, Corner - Border / 2);
            g.Freeze();
            return g;
        }

        private static Brush Frozen(byte r, byte g, byte b) { var x = new SolidColorBrush(Color.FromRgb(r, g, b)); x.Freeze(); return x; }
        private static Pen FrozenPen(Brush b, double t) { var p = new Pen(b, t); p.Freeze(); return p; }
    }
}
