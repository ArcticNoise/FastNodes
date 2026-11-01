using System;
using System.Windows.Media;
using FastNodes.Core;

namespace FastNodes
{
    /// <summary>
    /// Describes and draws nodes that have no control yet. <see cref="NodeGraphView"/> creates a node's control only when it is
    /// needed: hovered, near the cursor's socket, selected, dragged, focused, or past <see cref="NodeGraphView.RealizeZoomThreshold"/>.
    /// The rest are drawn through this, one retained drawing each, and the editor hit-tests, wires and drags them from
    /// the described layout. The drawing should match the realized control pixel for pixel, so the swap is invisible.
    /// </summary>
    public interface INodeDrawer
    {
        /// <summary>
        /// The item's size and its sockets, with anchors where the realized <see cref="Socket"/> elements' centers will be,
        /// relative to the container's top-left corner. Return null for items this drawer does not draw; they always get a control.
        /// </summary>
        NodeLayout? Describe(object item);

        /// <summary>Draws the item at the origin, the same as its realized container would render.</summary>
        void Draw(DrawingContext dc, object item, NodeDrawContext context);
    }
}
