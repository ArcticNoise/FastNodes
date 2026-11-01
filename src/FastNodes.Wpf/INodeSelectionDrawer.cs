using System;
using System.Windows.Media;
using FastNodes.Core;

namespace FastNodes
{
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
}
