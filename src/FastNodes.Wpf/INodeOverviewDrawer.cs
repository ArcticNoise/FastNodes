using System.Windows.Media;

namespace FastNodes
{
    /// <summary>
    /// A <see cref="INodeDrawer"/> with a cheap look for nodes too small to read. Below
    /// <see cref="NodeGraphView.OverviewZoom"/> the editor draws idle nodes with <see cref="DrawOverview"/> and does not image
    /// them. The full drawing's text and sockets are a pixel or two at that zoom, yet the render thread re-rasterizes them
    /// every frame: a pan over the 10 000-node stress preset fitted at zoom 0.1 took about 700 ms a frame with 8 800 nodes
    /// in view, 19 ms with the node layer hidden.
    /// </summary>
    public interface INodeOverviewDrawer : INodeDrawer
    {
        /// <summary>Draws the item at the origin in a few shapes (body and header, no text), within its full drawing's bounds.</summary>
        void DrawOverview(DrawingContext dc, object item, NodeDrawContext context);
    }
}
