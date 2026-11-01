using System;
using System.Collections.Generic;

namespace FastNodes.Core
{
    /// <summary>A tile of a tiled layer: column and row in a world grid anchored at the origin.</summary>
    public readonly struct TileKey : IEquatable<TileKey>
    {
        public TileKey(int x, int y) { X = x; Y = y; }

        public int X { get; }
        public int Y { get; }

        public bool Equals(TileKey o) => X == o.X && Y == o.Y;
        public override bool Equals(object? obj) => obj is TileKey k && Equals(k);
        public override int GetHashCode() => unchecked(X * 73856093 ^ Y * 19349663);
        public override string ToString() => FormattableString.Invariant($"({X}, {Y})");
    }
}
