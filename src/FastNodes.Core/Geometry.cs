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

    /// <summary>Axis-aligned rectangle. Width and height are never negative.</summary>
    public readonly struct Box : IEquatable<Box>
    {
        public readonly double X;
        public readonly double Y;
        public readonly double Width;
        public readonly double Height;

        public Box(double x, double y, double width, double height)
        {
            X = x;
            Y = y;
            Width = width < 0 ? 0 : width;
            Height = height < 0 ? 0 : height;
        }

        public static Box FromCorners(Vec a, Vec b) =>
            new Box(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));

        public double Right => X + Width;
        public double Bottom => Y + Height;
        public Vec Location => new Vec(X, Y);
        public Vec Center => new Vec(X + Width / 2, Y + Height / 2);

        public bool Contains(Vec p) => p.X >= X && p.X <= Right && p.Y >= Y && p.Y <= Bottom;

        public bool Intersects(in Box o) => o.X <= Right && o.Right >= X && o.Y <= Bottom && o.Bottom >= Y;

        public bool ContainsBox(in Box o) => o.X >= X && o.Right <= Right && o.Y >= Y && o.Bottom <= Bottom;

        public Box Inflate(double d) => new Box(X - d, Y - d, Width + 2 * d, Height + 2 * d);

        public Box WithLocation(Vec p) => new Box(p.X, p.Y, Width, Height);

        public Box Union(in Box o)
        {
            double x = Math.Min(X, o.X), y = Math.Min(Y, o.Y);
            return new Box(x, y, Math.Max(Right, o.Right) - x, Math.Max(Bottom, o.Bottom) - y);
        }

        public static bool operator ==(Box a, Box b) => a.Equals(b);
        public static bool operator !=(Box a, Box b) => !a.Equals(b);
        public bool Equals(Box o) => X == o.X && Y == o.Y && Width == o.Width && Height == o.Height;
        public override bool Equals(object? obj) => obj is Box b && Equals(b);
        public override int GetHashCode() => unchecked((((X.GetHashCode() * 397) ^ Y.GetHashCode()) * 397 ^ Width.GetHashCode()) * 397 ^ Height.GetHashCode());
        public override string ToString() => FormattableString.Invariant($"[{X:0.###}, {Y:0.###}, {Width:0.###} x {Height:0.###}]");
    }
}
