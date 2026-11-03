namespace FastNodes
{
    /// <summary>State a drawn node renders with. One instance is reused for every call.</summary>
    public sealed class NodeDrawContext
    {
        private readonly NodeGraphView _editor;

        internal NodeDrawContext(NodeGraphView editor) { _editor = editor; }

        public bool IsSelected { get; internal set; }

        /// <summary>
        /// How much to draw. <see cref="EDetailLevel.NoText"/> reaches only an <see cref="INodeDetailDrawer"/> that supports it;
        /// <see cref="EDetailLevel.Overview"/> is set while <see cref="INodeOverviewDrawer.DrawOverview"/> runs.
        /// </summary>
        public EDetailLevel DetailLevel { get; internal set; }

        /// <summary>Device pixels per DIP of the editor, for FormattedText.</summary>
        public double PixelsPerDip { get; internal set; } = 1;

        /// <summary>
        /// <see cref="NodeGraphView.NodeTheme"/>: shared brushes, pens and fonts for drawers. Setting it redraws every node.
        /// </summary>
        public object? Theme { get; internal set; }

        /// <summary>Whether a connection ends at the socket with this identity (what <see cref="Socket.IsConnected"/> would be).</summary>
        public bool IsConnected(object socketIdentity) => _editor.IsSocketConnected(socketIdentity);
    }
}
