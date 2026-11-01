using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Collections.ObjectModel;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using FastNodes.Core;
using Xunit;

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

        public NodeLayout? Describe(object item)
        {
            var n = (TNode)item;
            return new NodeLayout(new Vec(W + 2 * B, H + 2 * B), new[]
            {
                new SocketSpec(n.Inputs[0], ESocketDirection.Input, InCenter, 6),
                new SocketSpec(n.Outputs[0], ESocketDirection.Output, OutCenter, 6),
            });
        }

        public void Draw(DrawingContext dc, object item, NodeDrawContext context)
        {
            Draws++;
            var n = (TNode)item;
            dc.DrawRoundedRectangle(Fill, null, new Rect(B, B, W, H), 6 - B / 2, 6 - B / 2);
            dc.DrawRoundedRectangle(null, context.IsSelected ? SelectedEdge : Edge, new Rect(B / 2, B / 2, W + B, H + B), 6 - B / 2, 6 - B / 2);
            dc.DrawEllipse(context.IsConnected(n.Inputs[0]) ? Dot.Brush : DotFill, Dot, new Point(InCenter.X, InCenter.Y), 5, 5);
            dc.DrawEllipse(context.IsConnected(n.Outputs[0]) ? Dot.Brush : DotFill, Dot, new Point(OutCenter.X, OutCenter.Y), 5, 5);
        }
    }
}
