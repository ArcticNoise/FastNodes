using System;

namespace FastNodes.Core
{
    /// <summary>Topmost thing under a world point. Exactly one id is meaningful, chosen by <see cref="Kind"/>.</summary>
    public readonly struct HitResult
    {
        public readonly EHitKind Kind;
        private readonly int _id;

        private HitResult(EHitKind kind, int id)
        {
            Kind = kind;
            _id = id;
        }

        public static readonly HitResult None = new HitResult(EHitKind.None, -1);
        public static HitResult OfNode(NodeId id) => new HitResult(EHitKind.Node, id.Value);
        public static HitResult OfSocket(SocketId id) => new HitResult(EHitKind.Socket, id.Value);
        public static HitResult OfConnection(ConnectionId id) => new HitResult(EHitKind.Connection, id.Value);

        public NodeId Node => Kind == EHitKind.Node ? new NodeId(_id) : throw new InvalidOperationException("Hit is " + Kind);
        public SocketId Socket => Kind == EHitKind.Socket ? new SocketId(_id) : throw new InvalidOperationException("Hit is " + Kind);
        public ConnectionId Connection => Kind == EHitKind.Connection ? new ConnectionId(_id) : throw new InvalidOperationException("Hit is " + Kind);
    }
}
