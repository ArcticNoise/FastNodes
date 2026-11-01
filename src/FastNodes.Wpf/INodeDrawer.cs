using System.Windows.Media;
using FastNodes.Core;

namespace FastNodes
{
    /// <summary>
    /// Describes and draws nodes that have no control yet. <see cref="NodeEditor"/> creates a node's control only when it is
    /// needed: hovered, near the cursor's socket, selected, dragged, focused, or past <see cref="NodeEditor.RealizeZoomThreshold"/>.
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

    /// <summary>
    /// A drawer whose selected look is its unselected drawing with something painted on top. The editor then draws each
    /// node unselected once and shows <see cref="GetSelectionDrawing"/> over it while selected, so a selection change redraws
    /// no node (a 500-node select-all would otherwise redraw, and re-image, every drawn node).
    /// </summary>
    public interface INodeSelectionDrawer : INodeDrawer
    {
        /// <summary>
        /// What a selected node shows over its unselected <see cref="INodeDrawer.Draw"/>, at the same origin, frozen. Return
        /// the same instance for items that look alike: the editor rasterizes each distinct drawing once per zoom scale and
        /// shares the image (500 vector overlays doubled the 500-node drag p95, 17 to 33 ms).
        /// </summary>
        Drawing? GetSelectionDrawing(object item);
    }

    /// <summary>State a drawn node renders with. One instance is reused for every call.</summary>
    public sealed class NodeDrawContext
    {
        private readonly NodeEditor _editor;

        internal NodeDrawContext(NodeEditor editor) { _editor = editor; }

        public bool IsSelected { get; internal set; }

        /// <summary>Device pixels per DIP of the editor, for FormattedText.</summary>
        public double PixelsPerDip { get; internal set; } = 1;

        /// <summary>Whether a connection ends at the socket with this identity (what <see cref="Socket.IsConnected"/> would be).</summary>
        public bool IsConnected(object socketIdentity) => _editor.IsSocketConnected(socketIdentity);
    }
}
