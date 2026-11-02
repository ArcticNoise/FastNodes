using System.Windows;
using FastNodes.Core;

namespace FastNodes
{
    /// <summary>What lies under a point of the editor, as view-model items.</summary>
    public sealed class EditorHit
    {
        public EditorHit(EHitKind kind, object? node, object? socket, object? connection, Point world)
        {
            Kind = kind;
            Node = node;
            Socket = socket;
            Connection = connection;
            World = world;
        }

        /// <summary>What was hit: nothing (the canvas), a node, a socket or a connection.</summary>
        public EHitKind Kind { get; }

        /// <summary>The node item hit, or the node that owns the socket hit; null otherwise.</summary>
        public object? Node { get; }

        /// <summary>The socket item hit, or null.</summary>
        public object? Socket { get; }

        /// <summary>The connection item hit, or null.</summary>
        public object? Connection { get; }

        /// <summary>The world point that was tested.</summary>
        public Point World { get; }
    }
}
