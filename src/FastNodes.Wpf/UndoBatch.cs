namespace FastNodes
{
    /// <summary>The batch names <see cref="IEditorUndoSink.BeginBatch"/> receives.</summary>
    public static class UndoBatch
    {
        /// <summary>A node drag; the location writes from its first step to its drop (or cancel).</summary>
        public const string Move = "Move";

        /// <summary>A delete: the selected connections' disconnects and the node delete command.</summary>
        public const string Delete = "Delete";

        /// <summary>An Alt-click that disconnects a connection or every connection of a socket.</summary>
        public const string Disconnect = "Disconnect";

        /// <summary>The cut command.</summary>
        public const string Cut = "Cut";

        /// <summary>The paste command.</summary>
        public const string Paste = "Paste";

        /// <summary>The duplicate command.</summary>
        public const string Duplicate = "Duplicate";

        /// <summary>A drop that connects two sockets.</summary>
        public const string Connect = "Connect";

        /// <summary>An <see cref="NodeGraphView.AutoLayout"/> call: every node location it writes.</summary>
        public const string Layout = "Layout";
    }
}
