using System.Windows;
using System.Windows.Media;

namespace FastNodes.Wpf.Tests
{
    public sealed class TGroupDrawer : INodeGroupDrawer
    {
        public Rect Bounds = new Rect(0, 0, 400, 300);
        public Rect LastDrawn;

        public Rect GetBounds(object group) => Bounds;

        public Drawing? Draw(object group, Rect bounds)
        {
            LastDrawn = bounds;
            return new GeometryDrawing(Brushes.Gray, null, new RectangleGeometry(bounds));
        }
    }
}
