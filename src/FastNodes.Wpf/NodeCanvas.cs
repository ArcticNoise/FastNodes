using System.Windows;
using System.Windows.Controls;

namespace FastNodes
{
    /// <summary>
    /// Items panel of <see cref="NodeEditor"/>. Places each <see cref="NodeContainer"/> at its <see cref="NodeContainer.Location"/>
    /// in world coordinates. Children are measured with unbounded size, like a Canvas.
    /// </summary>
    public class NodeCanvas : Panel
    {
        private static readonly Size Infinite = new Size(double.PositiveInfinity, double.PositiveInfinity);

        protected override Size MeasureOverride(Size availableSize)
        {
            foreach (UIElement child in InternalChildren)
                child?.Measure(Infinite);
            return default;
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            foreach (UIElement child in InternalChildren)
            {
                if (child == null) continue;
                Point at = child is NodeContainer c ? c.Location : default;
                child.Arrange(new Rect(at, child.DesiredSize));
            }
            return finalSize;
        }
    }
}
