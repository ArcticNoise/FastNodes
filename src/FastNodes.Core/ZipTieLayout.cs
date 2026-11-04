using System;
using System.Collections.Generic;

namespace FastNodes.Core
{
    /// <summary>Where each wire of a zip tie passes: side by side across the tie, in the order that keeps them from crossing.</summary>
    public static class ZipTieLayout
    {
        /// <summary>Unit vector of a tie angle in degrees (0 is +X, the way wires flow; positive turns clockwise on screen).</summary>
        public static Vec Direction(double angleDegrees)
        {
            double r = angleDegrees * Math.PI / 180;
            return new Vec(Math.Cos(r), Math.Sin(r));
        }

        /// <summary>
        /// One waypoint per wire, in the order of <paramref name="ends"/> (source and target socket positions). Wires are
        /// spaced <paramref name="spacing"/> apart along the tie's normal, centered on <paramref name="center"/>, sorted by
        /// where their ends sit across the tie so they do not swap sides.
        /// </summary>
        public static ZipWaypoint[] Plan(Vec center, double angleDegrees, IReadOnlyList<(Vec Source, Vec Target)> ends, double spacing)
        {
            Vec dir = Direction(angleDegrees);
            Vec normal = new Vec(-dir.Y, dir.X);
            int n = ends.Count;
            var order = new int[n];
            var key = new double[n];
            for (int i = 0; i < n; i++)
            {
                order[i] = i;
                Vec mid = (ends[i].Source + ends[i].Target) * 0.5 - center;
                key[i] = mid.X * normal.X + mid.Y * normal.Y;
            }
            Array.Sort(order, (a, b) => key[a] != key[b] ? key[a].CompareTo(key[b]) : a.CompareTo(b));
            var result = new ZipWaypoint[n];
            for (int slot = 0; slot < n; slot++)
            {
                double off = (slot - (n - 1) / 2.0) * spacing;
                result[order[slot]] = new ZipWaypoint(center + normal * off, dir);
            }
            return result;
        }

        /// <summary>Half the drawn length of a tie holding <paramref name="count"/> wires.</summary>
        public static double HalfLength(int count, double spacing) => (Math.Max(count, 1) - 1) * spacing / 2 + spacing;

        /// <summary>The tie's drawn segment, across the wires.</summary>
        public static (Vec A, Vec B) Segment(Vec center, double angleDegrees, int count, double spacing)
        {
            Vec dir = Direction(angleDegrees);
            Vec half = new Vec(-dir.Y, dir.X) * HalfLength(count, spacing);
            return (center - half, center + half);
        }

        /// <summary>
        /// Angle for a new tie: the mean heading of its wires at the stroke, from source toward target, snapped to
        /// <paramref name="snapDegrees"/> (0 for none).
        /// </summary>
        public static double AngleFor(IReadOnlyList<(Vec Source, Vec Target)> ends, double snapDegrees)
        {
            Vec sum = Vec.Zero;
            foreach (var (s, t) in ends)
            {
                Vec d = t - s;
                double len = d.Length;
                if (len > 1e-9)
                {
                    sum += d / len;
                }
            }
            double deg = sum.LengthSquared < 1e-12 ? 0 : Math.Atan2(sum.Y, sum.X) * 180 / Math.PI;
            return Snap(deg, snapDegrees);
        }

        public static double Snap(double degrees, double step) => step > 0 ? Math.Round(degrees / step) * step : degrees;

        /// <summary>
        /// Orders the waypoints of a wire held by several ties: by how far along source→target each sits, so the wire
        /// visits them in turn.
        /// </summary>
        public static void SortAlong(Vec source, Vec target, List<ZipWaypoint> via)
        {
            Vec d = target - source;
            via.Sort((a, b) =>
            {
                double ka = (a.Point.X - source.X) * d.X + (a.Point.Y - source.Y) * d.Y;
                double kb = (b.Point.X - source.X) * d.X + (b.Point.Y - source.Y) * d.Y;
                return ka.CompareTo(kb);
            });
        }

        /// <summary>True when the polyline <paramref name="path"/> crosses the segment <paramref name="a"/>–<paramref name="b"/>.</summary>
        public static bool Crosses(Vec a, Vec b, IReadOnlyList<Vec> path)
        {
            for (int i = 1; i < path.Count; i++)
            {
                Vec p1 = path[i - 1], p2 = path[i];
                double d1 = Cross(a, b, p1), d2 = Cross(a, b, p2), d3 = Cross(p1, p2, a), d4 = Cross(p1, p2, b);
                if ((d1 >= 0) != (d2 >= 0) && (d3 >= 0) != (d4 >= 0))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>Squared distance from <paramref name="p"/> to the segment <paramref name="a"/>–<paramref name="b"/>, for hit-testing ties.</summary>
        public static double SegmentDistanceSquared(Vec p, Vec a, Vec b) => CubicBezier.SegmentDistanceSquared(p, a, b);

        private static double Cross(Vec o, Vec a, Vec b) => (a.X - o.X) * (b.Y - o.Y) - (a.Y - o.Y) * (b.X - o.X);
    }
}
