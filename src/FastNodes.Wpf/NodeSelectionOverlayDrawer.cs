using System;
using System.Windows.Media;
using FastNodes.Core;

namespace FastNodes
{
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
            if (shape == null)
            {
                throw new ArgumentNullException(nameof(shape));
            }
            var d = new GeometryDrawing(fill, pen, shape);
            d.Freeze();
            return d;
        }

        private static Func<object, Drawing?> Frozen(Drawing selection)
        {
            if (selection == null)
            {
                throw new ArgumentNullException(nameof(selection));
            }
            var d = selection.IsFrozen || !selection.CanFreeze ? selection : (Drawing)selection.GetCurrentValueAsFrozen();
            return _ => d;
        }
    }
}
