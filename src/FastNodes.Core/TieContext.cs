using System;
using System.Collections.Generic;

namespace FastNodes.Core
{
    /// <summary>What <see cref="AutoLayoutPlanner"/> needs to place a zip tie and check that its wires clear every node.</summary>
    internal sealed class TieContext
    {
        private readonly IReadOnlyList<Vec> _sizes;
        private readonly IReadOnlyList<LayoutEdge> _edges;
        private readonly LayoutOptions _o;
        private readonly Vec[] _at;
        private readonly int[] _layer;
        private readonly List<List<int>> _columns;
        private readonly double[] _left;
        private readonly List<double> _right;
        private readonly double[][] _tops;

        public TieContext(IReadOnlyList<Vec> sizes, IReadOnlyList<LayoutEdge> edges, LayoutOptions o, Vec[] at, int[] layer,
            List<List<int>> columns, double[] left, List<double> right)
        {
            _sizes = sizes;
            _edges = edges;
            _o = o;
            _at = at;
            _layer = layer;
            _columns = columns;
            _left = left;
            _right = right;
            // columns are sorted by Y and their nodes do not overlap, so a binary search over tops finds the candidate
            _tops = new double[columns.Count][];
            for (int k = 0; k < columns.Count; k++)
            {
                var c = columns[k];
                var t = new double[c.Count];
                for (int i = 0; i < c.Count; i++)
                {
                    t[i] = at[c[i]].Y;
                }
                _tops[k] = t;
            }
        }

        public Vec Out(int e)
        {
            int s = _edges[e].Source;
            return new Vec(_at[s].X + _sizes[s].X, _at[s].Y + _sizes[s].Y / 2);
        }

        public Vec In(int e)
        {
            int t = _edges[e].Target;
            return new Vec(_at[t].X, _at[t].Y + _sizes[t].Y / 2);
        }

        public double Mid(int e) => (Out(e).Y + In(e).Y) / 2;

        /// <summary>The tie for list[from..to) in the gap after layer sl, or null when a tied wire would cross a node.</summary>
        public LayoutTie? TryTie(List<int> list, int from, int to, int sl)
        {
            int n = to - from;
            var ends = new (Vec Source, Vec Target)[n];
            double y = 0;
            for (int i = 0; i < n; i++)
            {
                ends[i] = (Out(list[from + i]), In(list[from + i]));
                y += (ends[i].Source.Y + ends[i].Target.Y) / 2;
            }
            double gapEnd = sl + 1 < _left.Length ? _left[sl + 1] : _right[sl] + _o.LayerSpacing;
            var center = new Vec((_right[sl] + gapEnd) / 2, y / n);
            double angle = ZipTieLayout.AngleFor(ends, 15);
            var via = ZipTieLayout.Plan(center, angle, ends, _o.ZipTieSpacing);
            var one = new ZipWaypoint[1];
            for (int i = 0; i < n; i++)
            {
                one[0] = via[i];
                var path = WaypointPath.Build(ends[i].Source, ends[i].Target, one, _o.Curvature);
                int e = list[from + i];
                if (Crosses(path, _layer[_edges[e].Source], _layer[_edges[e].Target]))
                {
                    return null;
                }
            }
            var edges = new int[n];
            list.CopyTo(from, edges, 0, n);
            return new LayoutTie(edges, center, angle);
        }

        // Does any sample fall strictly inside a node of columns lo..hi (the wire's own ends sit on their edges)?
        private bool Crosses(Vec[] path, int lo, int hi)
        {
            foreach (var q in path)
            {
                for (int k = Math.Max(lo, 0); k <= hi && k < _columns.Count; k++)
                {
                    if (q.X <= _left[k] || q.X >= _right[k])
                    {
                        continue;
                    }
                    int i = Array.BinarySearch(_tops[k], q.Y);
                    if (i < 0)
                    {
                        i = ~i - 1;
                    }
                    if (i < 0)
                    {
                        continue;
                    }
                    int v = _columns[k][i];
                    if (q.X > _at[v].X && q.X < _at[v].X + _sizes[v].X && q.Y > _at[v].Y && q.Y < _at[v].Y + _sizes[v].Y)
                    {
                        return true;
                    }
                }
            }
            return false;
        }
    }
}
