using System;
using System.Collections.Generic;

namespace FastNodes.Core
{
    /// <summary>Builds the polyline of a connection forced through waypoints: one Hermite curve per span, sampled.</summary>
    public static class WaypointPath
    {
        /// <summary>Samples per span between two consecutive points.</summary>
        public const int Steps = 16;

        /// <summary>
        /// Polyline from <paramref name="source"/> to <paramref name="target"/> through every waypoint in order. The wire
        /// leaves the source and enters the target heading +X, like the default curve; <paramref name="curvature"/> scales
        /// the tangent handles the same way.
        /// </summary>
        public static Vec[] Build(Vec source, Vec target, IReadOnlyList<ZipWaypoint> via, double curvature)
        {
            var pts = new List<Vec>((via.Count + 1) * Steps + 1) { source };
            Vec p = source, dp = new Vec(1, 0);
            for (int i = 0; i <= via.Count; i++)
            {
                Vec q = i < via.Count ? via[i].Point : target;
                Vec dq = i < via.Count ? via[i].Direction : new Vec(1, 0);
                double h = Math.Max((q - p).Length * Math.Max(curvature, 0.05), 10);
                Vec c1 = p + dp * h, c2 = q - dq * h;
                for (int s = 1; s <= Steps; s++)
                {
                    double t = s / (double)Steps, u = 1 - t;
                    pts.Add(p * (u * u * u) + c1 * (3 * u * u * t) + c2 * (3 * u * t * t) + q * (t * t * t));
                }
                p = q;
                dp = dq;
            }
            return pts.ToArray();
        }
    }
}
