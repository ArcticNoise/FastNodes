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
    /// <summary>Draws a TNode the way the test template renders it in the default container chrome.</summary>
    /// <summary>The test drawer with its selected edge as an overlay.</summary>
    public sealed class TSelDrawer : INodeSelectionDrawer
    {
        private static readonly Pen SelectedEdge = F(new Pen(new SolidColorBrush(Color.FromRgb(0xFF, 0xB0, 0x3B)), TNodeDrawer.B));
        private static T F<T>(T f) where T : Freezable { f.Freeze(); return f; }
        public readonly TNodeDrawer Inner = new TNodeDrawer();
        public NodeLayout? Describe(object item) => Inner.Describe(item);
        public void Draw(DrawingContext dc, object item, NodeDrawContext context) => Inner.Draw(dc, item, context);
        private static readonly Drawing Selection = F(new GeometryDrawing(null, SelectedEdge, new RectangleGeometry(
            new Rect(TNodeDrawer.B / 2, TNodeDrawer.B / 2, TNodeDrawer.W + TNodeDrawer.B, TNodeDrawer.H + TNodeDrawer.B), 6 - TNodeDrawer.B / 2, 6 - TNodeDrawer.B / 2)));
        public Drawing? GetSelectionDrawing(object item) => Selection;
    }
}
