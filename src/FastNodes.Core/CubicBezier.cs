using System;

namespace FastNodes.Core
{
    /// <summary>The cubic curve drawn for one connection, in world space.</summary>
    public readonly struct CubicBezier
    {
        private const int HitSegments = 24;

        public readonly Vec P0;
        public readonly Vec P1;
        public readonly Vec P2;
        public readonly Vec P3;

        public CubicBezier(Vec p0, Vec p1, Vec p2, Vec p3)
        {
            P0 = p0;
            P1 = p1;
            P2 = p2;
            P3 = p3;
        }

        /// <summary>
        /// Curve leaving <paramref name="source"/> to the right and entering <paramref name="target"/> from the left.
        /// The tangent length grows with horizontal distance so backward links loop instead of folding.
        /// </summary>
        public static CubicBezier Connection(Vec source, Vec target, double curvature = 0.5, double minTangent = 40)
        {
            double d = Math.Max(Math.Abs(target.X - source.X) * curvature, minTangent);
            return new CubicBezier(source, new Vec(source.X + d, source.Y), new Vec(target.X - d, target.Y), target);
        }

        /// <summary>
        /// Curve leaving <paramref name="source"/> along <paramref name="sourceHeading"/> and entering <paramref name="target"/>
        /// against <paramref name="targetHeading"/> (the direction pointing away from the target's node). A zero heading is the
        /// default (right for the source, left for the target); with both zero this is <see cref="Connection(Vec, Vec, double, double)"/>.
        /// </summary>
        public static CubicBezier Connection(Vec source, Vec sourceHeading, Vec target, Vec targetHeading, double curvature = 0.5, double minTangent = 40)
        {
            if (sourceHeading == Vec.Zero && targetHeading == Vec.Zero)
            {
                return Connection(source, target, curvature, minTangent);
            }
            Vec sh = sourceHeading == Vec.Zero ? new Vec(1, 0) : sourceHeading;
            Vec th = targetHeading == Vec.Zero ? new Vec(-1, 0) : targetHeading;
            double dx = target.X - source.X, dy = target.Y - source.Y;
            double d = Math.Max(Math.Sqrt(dx * dx + dy * dy) * curvature, minTangent);
            return new CubicBezier(source, new Vec(source.X + sh.X * d, source.Y + sh.Y * d), new Vec(target.X + th.X * d, target.Y + th.Y * d), target);
        }

        public Vec PointAt(double t)
        {
            double u = 1 - t;
            double a = u * u * u, b = 3 * u * u * t, c = 3 * u * t * t, d = t * t * t;
            return new Vec(a * P0.X + b * P1.X + c * P2.X + d * P3.X, a * P0.Y + b * P1.Y + c * P2.Y + d * P3.Y);
        }

        /// <summary>Bounds of the control polygon. Conservative: always contains the curve.</summary>
        public Box Bounds
        {
            get
            {
                double minX = Math.Min(Math.Min(P0.X, P1.X), Math.Min(P2.X, P3.X));
                double minY = Math.Min(Math.Min(P0.Y, P1.Y), Math.Min(P2.Y, P3.Y));
                double maxX = Math.Max(Math.Max(P0.X, P1.X), Math.Max(P2.X, P3.X));
                double maxY = Math.Max(Math.Max(P0.Y, P1.Y), Math.Max(P2.Y, P3.Y));
                return new Box(minX, minY, maxX - minX, maxY - minY);
            }
        }

        /// <summary>Squared distance from <paramref name="p"/> to a 24-segment flattening of the curve.</summary>
        public double DistanceSquaredTo(Vec p)
        {
            double best = double.MaxValue;
            Vec prev = P0;
            for (int i = 1; i <= HitSegments; i++)
            {
                Vec next = PointAt((double)i / HitSegments);
                double d = SegmentDistanceSquared(p, prev, next);
                if (d < best)
                {
                    best = d;
                }
                prev = next;
            }
            return best;
        }

        public bool HitTest(Vec p, double tolerance)
        {
            if (!Bounds.Inflate(tolerance).Contains(p))
            {
                return false;
            }
            return DistanceSquaredTo(p) <= tolerance * tolerance;
        }

        internal static double SegmentDistanceSquared(Vec p, Vec a, Vec b)
        {
            Vec ab = b - a;
            double len2 = ab.LengthSquared;
            double t = len2 == 0 ? 0 : ((p.X - a.X) * ab.X + (p.Y - a.Y) * ab.Y) / len2;
            if (t < 0)
            {
                t = 0;
            }
            else if (t > 1)
            {
                t = 1;
            }
            Vec closest = new Vec(a.X + ab.X * t, a.Y + ab.Y * t);
            return (p - closest).LengthSquared;
        }
    }
}
