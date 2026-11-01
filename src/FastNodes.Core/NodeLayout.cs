using System;
using System.Collections.Generic;

namespace FastNodes.Core
{
    /// <summary>A node's size and sockets, known without creating its control.</summary>
    public sealed class NodeLayout
    {
        public NodeLayout(Vec size, IReadOnlyList<SocketSpec> sockets)
        {
            Size = size;
            Sockets = sockets ?? Array.Empty<SocketSpec>();
        }

        public Vec Size { get; }
        public IReadOnlyList<SocketSpec> Sockets { get; }
    }
}
