using System;

namespace FastNodes.Core
{
    /// <summary>A 2D point or vector in either world or screen space.</summary>
    public readonly struct Vec : IEquatable<Vec>
    {
        public readonly double X;
        public readonly double Y;

        public Vec(double x, double y)
        {
            X = x;
            Y = y;
        }

        public static readonly Vec Zero = new Vec(0, 0);

        public double LengthSquared => X * X + Y * Y;
        public double Length => Math.Sqrt(LengthSquared);

        public static Vec operator +(Vec a, Vec b) => new Vec(a.X + b.X, a.Y + b.Y);
        public static Vec operator -(Vec a, Vec b) => new Vec(a.X - b.X, a.Y - b.Y);
        public static Vec operator *(Vec a, double s) => new Vec(a.X * s, a.Y * s);
        public static Vec operator /(Vec a, double s) => new Vec(a.X / s, a.Y / s);
        public static bool operator ==(Vec a, Vec b) => a.Equals(b);
        public static bool operator !=(Vec a, Vec b) => !a.Equals(b);

        public bool Equals(Vec other) => X == other.X && Y == other.Y;
        public override bool Equals(object? obj) => obj is Vec v && Equals(v);
        public override int GetHashCode() => unchecked((X.GetHashCode() * 397) ^ Y.GetHashCode());
        public override string ToString() => FormattableString.Invariant($"({X:0.###}, {Y:0.###})");
    }
}
