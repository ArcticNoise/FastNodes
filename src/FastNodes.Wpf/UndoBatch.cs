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

        /// <summary>A cut line (Ctrl+Alt+left drag) or <see cref="NodeGraphView.CutConnections"/>: every connection it crossed.</summary>
        public const string CutWires = "CutWires";

        /// <summary>A wire double-click or <see cref="NodeGraphView.InsertReroute"/>: the pin and its two wires.</summary>
        public const string InsertReroute = "InsertReroute";

        /// <summary><see cref="NodeGraphView.RotateReroutes"/>: the pins' new angles.</summary>
        public const string RotateReroute = "RotateReroute";

        /// <summary>A Z-drag across wires.</summary>
        public const string AddZipTie = "AddZipTie";

        /// <summary>A Z-drag across ties, or a tie double-click.</summary>
        public const string RemoveZipTie = "RemoveZipTie";

        /// <summary>Dragging (or Shift-drag rotating) a tie.</summary>
        public const string MoveZipTie = "MoveZipTie";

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

        /// <summary>A <see cref="NodeGraphView.CreateSubgraph"/> call.</summary>
        public const string CreateSubgraph = "CreateSubgraph";

        /// <summary>One subgraph that <see cref="NodeGraphView.ExpandSubgraph"/> dissolves.</summary>
        public const string ExpandSubgraph = "ExpandSubgraph";

        /// <summary>A <see cref="NodeGraphView.MergeIntoSubgraph"/> call.</summary>
        public const string MergeSubgraph = "MergeSubgraph";

        /// <summary>A <see cref="NodeGraphView.AddSubgraphPort"/> call.</summary>
        public const string AddPort = "AddPort";
    }
}
