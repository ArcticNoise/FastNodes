using System;
using System.Collections.Generic;

namespace FastNodes
{
    /// <summary>
    /// Copy or Cut is running. The view model serializes <see cref="Nodes"/> and <see cref="Connections"/> into <see cref="Data"/>;
    /// the editor puts it on the clipboard when <see cref="NodeGraphView.ClipboardFormat"/> is set.
    /// </summary>
    public sealed class ClipboardCopyEventArgs : EventArgs
    {
        public ClipboardCopyEventArgs(IReadOnlyList<object> nodes, IReadOnlyList<object> connections, bool isCut)
        {
            Nodes = nodes;
            Connections = connections;
            IsCut = isCut;
        }

        /// <summary>The selected node items.</summary>
        public IReadOnlyList<object> Nodes { get; }

        /// <summary>Connection items whose both ends are selected nodes.</summary>
        public IReadOnlyList<object> Connections { get; }

        public bool IsCut { get; }

        /// <summary>Serialized selection, set by the handler.</summary>
        public object? Data { get; set; }

        /// <summary>Set to skip <see cref="NodeGraphView.CopyCommand"/> or <see cref="NodeGraphView.CutCommand"/>. A handled Cut then deletes the selection.</summary>
        public bool Handled { get; set; }
    }
}
