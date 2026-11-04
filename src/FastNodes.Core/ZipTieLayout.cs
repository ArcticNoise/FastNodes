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
        /// where their sources sit across the tie (then their targets), so wires leave their sockets and reach the tie
        /// without crossing; wires from one socket fan out in target order. A wire whose source→target runs against the tie's
        /// direction passes the tie the other way, so it is not forced to loop back.
        /// </summary>
        public static ZipWaypoint[] Plan(Vec center, double angleDegrees, IReadOnlyList<(Vec Source, Vec Target)> ends, double spacing)
        {
            Vec dir = Direction(angleDegrees);
            Vec normal = new Vec(-dir.Y, dir.X);
            int n = ends.Count;
            var order = new int[n];
            var key = new double[n];
            var second = new double[n];
            for (int i = 0; i < n; i++)
            {
                order[i] = i;
                Vec source = ends[i].Source - center, target = ends[i].Target - center;
                key[i] = source.X * normal.X + source.Y * normal.Y;
                second[i] = target.X * normal.X + target.Y * normal.Y;
            }
            Array.Sort(order, (a, b) => key[a] != key[b] ? key[a].CompareTo(key[b]) : second[a] != second[b] ? second[a].CompareTo(second[b]) : a.CompareTo(b));
            var result = new ZipWaypoint[n];
            for (int slot = 0; slot < n; slot++)
            {
                double off = (slot - (n - 1) / 2.0) * spacing;
                (Vec s, Vec t) = ends[order[slot]];
                Vec d = t - s;
                bool against = d.X * dir.X + d.Y * dir.Y < 0;
                result[order[slot]] = new ZipWaypoint(center + normal * off, against ? dir * -1 : dir);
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
        /// Angle for a new tie: the mean axis of its wires' source→target headings, snapped to <paramref name="snapDegrees"/>
        /// (0 for none). A wire running the other way (right to left) counts by its axis, not its sign: three wires into one
        /// node from left, left and lower right averaged to a steep tie across nothing.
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
                    d /= len;
                    // Against the running mean (or leftward for the first): the same axis, flipped.
                    double side = sum.LengthSquared < 1e-12 ? d.X : d.X * sum.X + d.Y * sum.Y;
                    sum += side < 0 ? d * -1 : d;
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

        /// <summary>
        /// Where a new tie sits: the mean of the points where the stroke first crosses each wire. Null when none cross; the
        /// stroke's own start and end are not used, so a long or one-sided stroke does not move the tie off the wires.
        /// </summary>
        public static Vec? CenterFor(IReadOnlyList<Vec> stroke, IReadOnlyList<IReadOnlyList<Vec>> wires)
        {
            Vec sum = Vec.Zero;
            int n = 0;
            foreach (var wire in wires)
            {
                if (FirstCrossing(stroke, wire) is Vec p)
                {
                    sum += p;
                    n++;
                }
            }
            return n == 0 ? (Vec?)null : sum / n;
        }

        /// <summary>The first point, along <paramref name="stroke"/>, where it crosses the polyline <paramref name="wire"/>.</summary>
        public static Vec? FirstCrossing(IReadOnlyList<Vec> stroke, IReadOnlyList<Vec> wire)
        {
            for (int i = 1; i < stroke.Count; i++)
            {
                Vec a = stroke[i - 1], b = stroke[i];
                double best = double.MaxValue;
                Vec? hit = null;
                for (int j = 1; j < wire.Count; j++)
                {
                    Vec c = wire[j - 1], d = wire[j];
                    Vec r = b - a, q = d - c;
                    double den = r.X * q.Y - r.Y * q.X;
                    if (Math.Abs(den) < 1e-12)
                    {
                        continue;
                    }
                    Vec w = c - a;
                    double t = (w.X * q.Y - w.Y * q.X) / den;
                    double u = (w.X * r.Y - w.Y * r.X) / den;
                    if (t >= 0 && t <= 1 && u >= 0 && u <= 1 && t < best)
                    {
                        best = t;
                        hit = a + r * t;
                    }
                }
                if (hit != null)
                {
                    return hit;
                }
            }
            return null;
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
