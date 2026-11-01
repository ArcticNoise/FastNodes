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
        /// shares the image (500 vector overlays doubled the 500-node drag p95, 17 to 33 ms). The editor leaves the described
        /// sockets' discs (<see cref="SocketSpec.Radius"/> around each anchor) out of it, so sockets stay above the frame as
        /// on a realized node.
        /// </summary>
        Drawing? GetSelectionDrawing(object item);
    }

    /// <summary>
    /// Adds a selection overlay to any <see cref="INodeDrawer"/> without changing it: the inner drawer draws every node
    /// unselected, and a selected node shows <c>selection(item)</c> over it. Where that returns null, the inner drawer draws
    /// the item with <see cref="NodeDrawContext.IsSelected"/> set, as without an overlay.
    /// </summary>
    public sealed class NodeSelectionOverlayDrawer : INodeSelectionDrawer
    {
        private readonly Func<object, Drawing?> _selection;

        public NodeSelectionOverlayDrawer(INodeDrawer inner, Func<object, Drawing?> selection)
        {
            Inner = inner ?? throw new ArgumentNullException(nameof(inner));
            _selection = selection ?? throw new ArgumentNullException(nameof(selection));
        }

        /// <summary>Wraps <paramref name="inner"/> with one outline for every item it describes.</summary>
        public NodeSelectionOverlayDrawer(INodeDrawer inner, Drawing selection) : this(inner, Frozen(selection)) { }

        public INodeDrawer Inner { get; }

        public NodeLayout? Describe(object item) => Inner.Describe(item);

        public void Draw(DrawingContext dc, object item, NodeDrawContext context) => Inner.Draw(dc, item, context);

        public Drawing? GetSelectionDrawing(object item) => _selection(item);

        /// <summary>
        /// A frozen outline: <paramref name="shape"/> stroked with <paramref name="pen"/> (and filled with
        /// <paramref name="fill"/>), in the node's coordinates. Make one per look and return it for every item that has it.
        /// </summary>
        public static Drawing Outline(Geometry shape, Pen pen, Brush? fill = null)
        {
            if (shape == null) throw new ArgumentNullException(nameof(shape));
            var d = new GeometryDrawing(fill, pen, shape);
            d.Freeze();
            return d;
        }

        private static Func<object, Drawing?> Frozen(Drawing selection)
        {
            if (selection == null) throw new ArgumentNullException(nameof(selection));
            var d = selection.IsFrozen || !selection.CanFreeze ? selection : (Drawing)selection.GetCurrentValueAsFrozen();
            return _ => d;
        }
    }

    /// <summary>State a drawn node renders with. One instance is reused for every call.</summary>
    public sealed class NodeDrawContext
    {
        private readonly NodeGraphView _editor;

        internal NodeDrawContext(NodeGraphView editor) { _editor = editor; }

        public bool IsSelected { get; internal set; }

        /// <summary>Device pixels per DIP of the editor, for FormattedText.</summary>
        public double PixelsPerDip { get; internal set; } = 1;

        /// <summary>Whether a connection ends at the socket with this identity (what <see cref="Socket.IsConnected"/> would be).</summary>
        public bool IsConnected(object socketIdentity) => _editor.IsSocketConnected(socketIdentity);
    }
}
