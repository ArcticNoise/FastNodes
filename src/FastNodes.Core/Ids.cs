using System;

namespace FastNodes.Core
{
    public readonly struct NodeId : IEquatable<NodeId>
    {
        public readonly int Value;
        public NodeId(int value) { Value = value; }
        public bool Equals(NodeId o) => Value == o.Value;
        public override bool Equals(object? obj) => obj is NodeId o && Equals(o);
        public override int GetHashCode() => Value;
        public static bool operator ==(NodeId a, NodeId b) => a.Value == b.Value;
        public static bool operator !=(NodeId a, NodeId b) => a.Value != b.Value;
        public override string ToString() => "node#" + Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    public readonly struct SocketId : IEquatable<SocketId>
    {
        public readonly int Value;
        public SocketId(int value) { Value = value; }
        public bool Equals(SocketId o) => Value == o.Value;
        public override bool Equals(object? obj) => obj is SocketId o && Equals(o);
        public override int GetHashCode() => Value;
        public static bool operator ==(SocketId a, SocketId b) => a.Value == b.Value;
        public static bool operator !=(SocketId a, SocketId b) => a.Value != b.Value;
        public override string ToString() => "socket#" + Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    public readonly struct ConnectionId : IEquatable<ConnectionId>
    {
        public readonly int Value;
        public ConnectionId(int value) { Value = value; }
        public bool Equals(ConnectionId o) => Value == o.Value;
        public override bool Equals(object? obj) => obj is ConnectionId o && Equals(o);
        public override int GetHashCode() => Value;
        public static bool operator ==(ConnectionId a, ConnectionId b) => a.Value == b.Value;
        public static bool operator !=(ConnectionId a, ConnectionId b) => a.Value != b.Value;
        public override string ToString() => "connection#" + Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>Which way data flows through a socket. Connections always run Output → Input.</summary>
    public enum SocketDirection
    {
        Input,
        Output,
        /// <summary>Acts as whichever side the other end needs.</summary>
        Both,
    }

    /// <summary>Why a connection between two sockets is or is not allowed.</summary>
    public enum ConnectVerdict
    {
        Allowed,
        SameSocket,
        SameNode,
        DirectionMismatch,
        Duplicate,
        WouldCreateCycle,
        RejectedByHost,
    }

    public enum HitKind
    {
        None,
        Node,
        Socket,
        Connection,
    }

    /// <summary>Topmost thing under a world point. Exactly one id is meaningful, chosen by <see cref="Kind"/>.</summary>
    public readonly struct HitResult
    {
        public readonly HitKind Kind;
        private readonly int _id;

        private HitResult(HitKind kind, int id)
        {
            Kind = kind;
            _id = id;
        }

        public static readonly HitResult None = new HitResult(HitKind.None, -1);
        public static HitResult OfNode(NodeId id) => new HitResult(HitKind.Node, id.Value);
        public static HitResult OfSocket(SocketId id) => new HitResult(HitKind.Socket, id.Value);
        public static HitResult OfConnection(ConnectionId id) => new HitResult(HitKind.Connection, id.Value);

        public NodeId Node => Kind == HitKind.Node ? new NodeId(_id) : throw new InvalidOperationException("Hit is " + Kind);
        public SocketId Socket => Kind == HitKind.Socket ? new SocketId(_id) : throw new InvalidOperationException("Hit is " + Kind);
        public ConnectionId Connection => Kind == HitKind.Connection ? new ConnectionId(_id) : throw new InvalidOperationException("Hit is " + Kind);
    }
}
