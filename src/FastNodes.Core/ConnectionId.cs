using System;

namespace FastNodes.Core
{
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
}
