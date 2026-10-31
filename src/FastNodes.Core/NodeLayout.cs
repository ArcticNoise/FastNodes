using System;
using System.Collections.Generic;

namespace FastNodes.Core
{
    /// <summary>One socket of a node described without elements.</summary>
    public readonly struct SocketSpec
    {
        public SocketSpec(object identity, SocketDirection direction, Vec center, double radius)
        {
            Identity = identity ?? throw new ArgumentNullException(nameof(identity));
            Direction = direction;
            Center = center;
            Radius = radius;
        }

        /// <summary>The object connection items point to, as <c>Socket.Item</c> would be.</summary>
        public object Identity { get; }
        public SocketDirection Direction { get; }
        /// <summary>Anchor relative to the node's top-left corner, where the realized Socket's center is.</summary>
        public Vec Center { get; }
        public double Radius { get; }
    }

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
