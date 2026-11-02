using System.Windows.Media;

namespace FastNodes
{
    /// <summary>
    /// Paints validation state (error, warning, a count) over drawn nodes in its own layer, so a badge change redraws no
    /// node. Realized nodes show their template instead: bind the same state there.
    /// </summary>
    public interface INodeBadgeDrawer
    {
        /// <summary>
        /// What the node shows on top, in node coordinates (the node's top-left is 0,0), or null for no badge. Return
        /// shared, frozen drawings for items that look alike. After the answer changes call
        /// <see cref="NodeGraphView.InvalidateNodeBadge"/>.
        /// </summary>
        Drawing? GetBadge(object item);
    }
}
