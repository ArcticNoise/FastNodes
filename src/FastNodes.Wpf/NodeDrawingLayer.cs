using System.Windows;
using System.Windows.Media;

namespace FastNodes
{
    /// <summary>
    /// Hosts one <see cref="DrawingVisual"/> per drawn node (see <see cref="INodeDrawer"/>), under the realized node
    /// containers. Like <see cref="DrawingLayer"/>, it takes no part in hit testing.
    /// </summary>
    public sealed class NodeDrawingLayer : FrameworkElement
    {
        private readonly VisualCollection _children;

        public NodeDrawingLayer()
        {
            _children = new VisualCollection(this);
            IsHitTestVisible = false;
            SnapsToDevicePixels = false;
        }

        internal void Add(DrawingVisual v) => _children.Add(v);
        internal void Remove(DrawingVisual v) => _children.Remove(v);
        internal void Clear() => _children.Clear();
        internal int Count => _children.Count;

        protected override int VisualChildrenCount => _children.Count;
        protected override Visual GetVisualChild(int index) => _children[index];
    }
}
