using System.Windows;
using System.Windows.Media;
using FastNodes.Core;

namespace FastNodes.Wpf.Tests
{
    public sealed class TNodeDrawer : INodeDrawer
    {
        public const double W = 100, H = 60, B = 1.5;
        public static Vec InCenter => new Vec(0, B + 30);
        public static Vec OutCenter => new Vec(B + W + 0.5, B + 30);
        private static readonly Brush Fill = F(new SolidColorBrush(Color.FromRgb(0x2B, 0x2F, 0x38)));
        private static readonly Pen Edge = F(new Pen(new SolidColorBrush(Color.FromRgb(0x3D, 0x43, 0x50)), B));
        private static readonly Pen SelectedEdge = F(new Pen(new SolidColorBrush(Color.FromRgb(0xFF, 0xB0, 0x3B)), B));
        private static readonly Pen Dot = F(new Pen(new SolidColorBrush(Color.FromRgb(0x9A, 0xA4, 0xB5)), 2));
        private static readonly Brush DotFill = F(new SolidColorBrush(Color.FromRgb(0x1B, 0x1D, 0x22)));
        private static T F<T>(T f) where T : Freezable { f.Freeze(); return f; }
        public int Draws;
        public object? LastTheme;

        public NodeLayout? Describe(object item)
        {
            var n = (TNode)item;
            // Extra inputs stack below the first one, 20 apart.
            var specs = new List<SocketSpec>();
            for (int i = 0; i < n.Inputs.Count; i++)
            {
                specs.Add(new SocketSpec(n.Inputs[i], ESocketDirection.Input, InCenter + new Vec(0, i * 20), 6));
            }
            specs.Add(new SocketSpec(n.Outputs[0], ESocketDirection.Output, OutCenter, 6));
            return new NodeLayout(new Vec(W + 2 * B, H + 2 * B), specs);
        }

        public void Draw(DrawingContext dc, object item, NodeDrawContext context)
        {
            LastTheme = context.Theme;
            Draws++;
            var n = (TNode)item;
            dc.DrawRoundedRectangle(Fill, null, new Rect(B, B, W, H), 6 - B / 2, 6 - B / 2);
            dc.DrawRoundedRectangle(null, context.IsSelected ? SelectedEdge : Edge, new Rect(B / 2, B / 2, W + B, H + B), 6 - B / 2, 6 - B / 2);
            dc.DrawEllipse(context.IsConnected(n.Inputs[0]) ? Dot.Brush : DotFill, Dot, new Point(InCenter.X, InCenter.Y), 5, 5);
            dc.DrawEllipse(context.IsConnected(n.Outputs[0]) ? Dot.Brush : DotFill, Dot, new Point(OutCenter.X, OutCenter.Y), 5, 5);
        }
    }
}
