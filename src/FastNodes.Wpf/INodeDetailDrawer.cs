namespace FastNodes
{
    /// <summary>
    /// A <see cref="INodeDrawer"/> that can draw with less detail when the zoom makes it unreadable. The editor sets
    /// <see cref="NodeDrawContext.DetailLevel"/> to a level only when <see cref="SupportsDetail"/> returns true for it; a drawer
    /// that does not implement this interface always gets <see cref="EDetailLevel.Full"/> above the overview zoom.
    /// </summary>
    public interface INodeDetailDrawer : INodeDrawer
    {
        /// <summary>Whether <see cref="INodeDrawer.Draw"/> honors <paramref name="level"/>.</summary>
        bool SupportsDetail(EDetailLevel level);
    }
}
