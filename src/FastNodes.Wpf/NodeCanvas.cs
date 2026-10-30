using System.Windows;
using System.Windows.Controls;

namespace FastNodes
{
    /// <summary>
    /// Items panel of <see cref="NodeEditor"/>. Places each <see cref="NodeContainer"/> at its <see cref="NodeContainer.Location"/>
    /// in world coordinates. Children are measured with unbounded size, like a Canvas.
    /// Moving a node does not invalidate this panel. The moved container is arranged on its own (see <see cref="Place"/>),
    /// so a drag costs one arrange per moved node instead of one per node in the graph.
    /// </summary>
    public class NodeCanvas : Panel
    {
        private static readonly Size Infinite = new Size(double.PositiveInfinity, double.PositiveInfinity);
        private bool _inLayout;

        private EditorDiagnostics? Diagnostics => (ItemsControl.GetItemsOwner(this) as NodeEditor)?.Diagnostics;

        protected override Size MeasureOverride(Size availableSize)
        {
            long t = EditorDiagnostics.Now();
            _inLayout = true;
            foreach (UIElement child in InternalChildren)
                child?.Measure(Infinite);
            _inLayout = false;
            var d = Diagnostics;
            if (d != null) { d.CanvasMeasures++; d.CanvasMeasureMs += EditorDiagnostics.Since(t); }
            return default;
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            long t = EditorDiagnostics.Now();
            _inLayout = true;
            foreach (UIElement child in InternalChildren)
            {
                if (child == null) continue;
                Point at = child is NodeContainer c ? c.Location : default;
                child.Arrange(new Rect(at, child.DesiredSize));
            }
            _inLayout = false;
            var d = Diagnostics;
            if (d != null) { d.CanvasArranges++; d.CanvasArrangeMs += EditorDiagnostics.Since(t); }
            return finalSize;
        }

        /// <summary>
        /// Moves one child to its new location. When layout is otherwise clean, only that child is arranged.
        /// Otherwise the panel's next arrange pass picks the location up.
        /// </summary>
        internal void Place(NodeContainer child, EditorDiagnostics? diagnostics)
        {
            if (!_inLayout && IsArrangeValid && IsMeasureValid && child.IsMeasureValid && child.IsArrangeValid)
            {
                child.Arrange(new Rect(child.Location, child.DesiredSize));
                if (diagnostics != null) diagnostics.DirectArranges++;
            }
            else InvalidateArrange();
        }
    }
}
