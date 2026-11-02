using System.Windows;
using System.Windows.Media;

namespace FastNodes
{
    /// <summary>Reads and draws the group frames of <see cref="NodeGraphView.GroupsSource"/>. Bounds and drawings are in world units.</summary>
    public interface INodeGroupDrawer
    {
        Rect GetBounds(object group);

        /// <summary>The frame at <paramref name="bounds"/>, which already includes any drag offset; null draws nothing.</summary>
        Drawing? Draw(object group, Rect bounds);
    }
}
