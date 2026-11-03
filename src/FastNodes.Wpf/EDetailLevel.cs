namespace FastNodes
{
    /// <summary>How much of a drawn node the editor asks for at the current zoom; see <see cref="NodeDrawContext.DetailLevel"/>.</summary>
    public enum EDetailLevel
    {
        /// <summary>Everything, including text.</summary>
        Full,

        /// <summary>
        /// Below <see cref="NodeGraphView.LabelZoom"/>: the full shape (body, header, sockets) without text. Asked only of an
        /// <see cref="INodeDetailDrawer"/> that supports it.
        /// </summary>
        NoText,

        /// <summary>Below <see cref="NodeGraphView.OverviewZoom"/>: drawn with <see cref="INodeOverviewDrawer.DrawOverview"/>.</summary>
        Overview,
    }
}
