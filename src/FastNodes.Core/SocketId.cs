using System;

namespace FastNodes.Core
{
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
}
