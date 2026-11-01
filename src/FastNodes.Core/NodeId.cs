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
}
