using System;
using System.Windows.Media;
using FastNodes.Core;

namespace FastNodes
{
    /// <summary>State a drawn node renders with. One instance is reused for every call.</summary>
    public sealed class NodeDrawContext
    {
        private readonly NodeGraphView _editor;

        internal NodeDrawContext(NodeGraphView editor) { _editor = editor; }

        public bool IsSelected { get; internal set; }

        /// <summary>Device pixels per DIP of the editor, for FormattedText.</summary>
        public double PixelsPerDip { get; internal set; } = 1;

        /// <summary>Whether a connection ends at the socket with this identity (what <see cref="Socket.IsConnected"/> would be).</summary>
        public bool IsConnected(object socketIdentity) => _editor.IsSocketConnected(socketIdentity);
    }
}
