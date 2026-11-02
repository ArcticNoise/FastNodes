using System.Windows;
using System.Windows.Media;
using FastNodes.Core;

namespace FastNodes.Wpf.Tests
{
    /// <summary><see cref="TNodeDrawer"/> with a one-rect overview look, counting each look's draws.</summary>
    public sealed class TOverviewDrawer : INodeOverviewDrawer
    {
        public readonly TNodeDrawer Inner = new TNodeDrawer();
        public int Overviews;

        public NodeLayout? Describe(object item) => Inner.Describe(item);

        public void Draw(DrawingContext dc, object item, NodeDrawContext context) => Inner.Draw(dc, item, context);

        public void DrawOverview(DrawingContext dc, object item, NodeDrawContext context)
        {
            Overviews++;
            dc.DrawRectangle(Brushes.Gray, null, new Rect(0, 0, TNodeDrawer.W + 2 * TNodeDrawer.B, TNodeDrawer.H + 2 * TNodeDrawer.B));
        }
    }
}
