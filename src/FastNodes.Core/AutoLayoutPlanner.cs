using System;
using System.Collections.Generic;

namespace FastNodes.Core
{
    /// <summary>
    /// Runs the <see cref="LayoutOptions.Algorithm"/> and, for the variants that ask for them, suggests reroute pins and zip
    /// ties. Pure: the caller inserts what it wants. O(n log n + e) beyond the layout itself.
    /// </summary>
    public static class AutoLayoutPlanner
    {
        public static LayoutPlan Plan(IReadOnlyList<Vec> sizes, IReadOnlyList<LayoutEdge> edges, LayoutOptions? options = null) =>
            Plan(sizes, edges, options, null, null);

        /// <summary>
        /// As <see cref="Plan(IReadOnlyList{Vec}, IReadOnlyList{LayoutEdge}, LayoutOptions?)"/>, with the reroute pins already in
        /// the graph marked in <paramref name="reroutes"/>. Each chain of pins counts as the one logical edge it carries, so the
        /// layering ignores the pins and running the plan again on its own result gives the same positions. The pins are then
        /// placed again (in <see cref="LayoutPlan.Positions"/>) at the heights the planner picks for that edge, reserving those
        /// heights so other pins and wires keep clear of them; no new pins are suggested for an edge that already has some.
        /// <paramref name="current"/> (top-left per node, any origin) matches chains between the same two nodes to their
        /// nearest slots and keeps pins that carry no edge where they are, relative to the other nodes.
        /// </summary>
        public static LayoutPlan Plan(IReadOnlyList<Vec> sizes, IReadOnlyList<LayoutEdge> edges, LayoutOptions? options,
            IReadOnlyList<bool>? reroutes, IReadOnlyList<Vec>? current)
        {
            if (sizes == null)
            {
                throw new ArgumentNullException(nameof(sizes));
            }
            if (edges == null)
            {
                throw new ArgumentNullException(nameof(edges));
            }
            options ??= new LayoutOptions();
            if (reroutes == null || options.Algorithm == EAutoLayoutAlgorithm.Grid || !Any(reroutes, sizes.Count))
            {
                return PlanCore(sizes, edges, options, null);
            }
            return RerouteChains.Plan(sizes, edges, options, reroutes, current);
        }

        private static bool Any(IReadOnlyList<bool> flags, int n)
        {
            for (int i = 0; i < n && i < flags.Count; i++)
            {
                if (flags[i])
                {
                    return true;
                }
            }
            return false;
        }

        // chained: edges that already carry pins; they get reroute points (to re-place those pins) but no tie.
        internal static LayoutPlan PlanCore(IReadOnlyList<Vec> sizes, IReadOnlyList<LayoutEdge> edges, LayoutOptions options, HashSet<int>? chained)
        {
            if (sizes == null)
            {
                throw new ArgumentNullException(nameof(sizes));
            }
            if (edges == null)
            {
                throw new ArgumentNullException(nameof(edges));
            }
            if (options.Algorithm == EAutoLayoutAlgorithm.Grid)
            {
                return new LayoutPlan(Grid(sizes, options));
            }
            var plan = new LayoutPlan(LayeredLayout.Arrange(sizes, edges, options));
            bool reroutes = options.Algorithm == EAutoLayoutAlgorithm.LayeredWithReroutes || options.Algorithm == EAutoLayoutAlgorithm.LayeredWithReroutesAndZipTies;
            bool ties = options.Algorithm == EAutoLayoutAlgorithm.LayeredWithZipTies || options.Algorithm == EAutoLayoutAlgorithm.LayeredWithReroutesAndZipTies;
            if (!reroutes && !ties)
            {
                return plan;
            }
            var layers = Layers(sizes, plan.Positions, out var columns, out var right);
            if (reroutes || chained != null)
            {
                AddReroutes(sizes, edges, options, plan, layers, columns, right, reroutes ? null : chained);
            }
            if (ties)
            {
                AddTies(sizes, edges, options, plan, layers, columns, right, chained);
            }
            return plan;
        }

        // Equal cells, as many columns as rows (rounded up), row-major in index order.
        private static Vec[] Grid(IReadOnlyList<Vec> sizes, LayoutOptions o)
        {
            int n = sizes.Count;
            var result = new Vec[n];
            if (n == 0)
            {
                return result;
            }
            double w = 0, h = 0;
            foreach (var s in sizes)
            {
                w = Math.Max(w, s.X);
                h = Math.Max(h, s.Y);
            }
            int cols = (int)Math.Ceiling(Math.Sqrt(n));
            for (int i = 0; i < n; i++)
            {
                result[i] = new Vec((i % cols) * (w + o.LayerSpacing), (i / cols) * (h + o.NodeSpacing));
            }
            return result;
        }

        // LayeredLayout gives every node of a layer the same x, so the distinct x values are the layers.
        private static int[] Layers(IReadOnlyList<Vec> sizes, Vec[] at, out List<List<int>> columns, out List<double> right)
        {
            int n = at.Length;
            var xs = new List<double>(n);
            foreach (var p in at)
            {
                xs.Add(p.X);
            }
            xs.Sort();
            var distinct = new List<double>();
            foreach (var x in xs)
            {
                if (distinct.Count == 0 || x > distinct[distinct.Count - 1])
                {
                    distinct.Add(x);
                }
            }
            var layer = new int[n];
            columns = new List<List<int>>(distinct.Count);
            right = new List<double>(distinct.Count);
            for (int k = 0; k < distinct.Count; k++)
            {
                columns.Add(new List<int>());
                right.Add(distinct[k]);
            }
            for (int i = 0; i < n; i++)
            {
                int k = distinct.BinarySearch(at[i].X);
                layer[i] = k;
                columns[k].Add(i);
                right[k] = Math.Max(right[k], at[i].X + sizes[i].X);
            }
            foreach (var c in columns)
            {
                c.Sort((a, b) => at[a].Y.CompareTo(at[b].Y));
            }
            return layer;
        }

        private static Vec Center(IReadOnlyList<Vec> sizes, Vec[] at, int i) => at[i] + sizes[i] * 0.5;

        private static void AddReroutes(IReadOnlyList<Vec> sizes, IReadOnlyList<LayoutEdge> edges, LayoutOptions o, LayoutPlan plan,
            int[] layer, List<List<int>> columns, List<double> right, HashSet<int>? only)
        {
            var at = plan.Positions;
            double half = o.NodeSpacing / 2;
            // Pin heights already taken in each column, so pins of different wires stack instead of overlapping.
            var used = new List<double>[columns.Count];
            for (int e = 0; e < edges.Count; e++)
            {
                int s = edges[e].Source, t = edges[e].Target;
                if ((uint)s >= (uint)at.Length || (uint)t >= (uint)at.Length || layer[t] - layer[s] < 2 || (only != null && !only.Contains(e)))
                {
                    continue;
                }
                // Two pins per skipped layer, at the column's left and right edges and at one free height, so the wire
                // crosses each column on a straight horizontal run between nodes and bends only in the gaps.
                double ys = Center(sizes, at, s).Y, yt = Center(sizes, at, t).Y;
                var points = new List<Vec>(2 * (layer[t] - layer[s] - 1));
                for (int k = layer[s] + 1; k < layer[t]; k++)
                {
                    double want = ys + (yt - ys) * (k - layer[s]) / (layer[t] - layer[s]);
                    var taken = used[k] ??= new List<double>();
                    double y = FreeHeight(columns[k], at, sizes, want, half, taken, o.RerouteSpacing);
                    taken.Add(y);
                    double left = at[columns[k][0]].X;
                    points.Add(new Vec(left, y));
                    points.Add(new Vec(right[k], y));
                }
                plan.Reroutes.Add(new LayoutReroute(e, points));
            }
        }

        // The height nearest to want that sits in a gap of the column, at least half the node spacing from every node and
        // at least spacing from every pin already placed there.
        private static double FreeHeight(List<int> column, Vec[] at, IReadOnlyList<Vec> sizes, double want, double half,
            List<double> taken, double spacing)
        {
            if (Clear(column, at, sizes, want, half, taken, spacing))
            {
                return want;
            }
            double best = want, bestDist = double.MaxValue;
            void Try(double c)
            {
                double d = Math.Abs(c - want);
                if (d < bestDist && Clear(column, at, sizes, c, half, taken, spacing))
                {
                    best = c;
                    bestDist = d;
                }
            }
            // Candidates: just above and below every node and every taken pin. Below the lowest one is always clear.
            foreach (int v in column)
            {
                Try(at[v].Y - half);
                Try(at[v].Y + sizes[v].Y + half);
            }
            foreach (double p in taken)
            {
                Try(p - spacing);
                Try(p + spacing);
            }
            return best;
        }

        private static bool Clear(List<int> column, Vec[] at, IReadOnlyList<Vec> sizes, double y, double half, List<double> taken, double spacing)
        {
            foreach (int v in column)
            {
                if (y > at[v].Y - half + 1e-9 && y < at[v].Y + sizes[v].Y + half - 1e-9)
                {
                    return false;
                }
            }
            foreach (double p in taken)
            {
                if (Math.Abs(p - y) < spacing - 1e-9)
                {
                    return false;
                }
            }
            return true;
        }

        private static void AddTies(IReadOnlyList<Vec> sizes, IReadOnlyList<LayoutEdge> edges, LayoutOptions o, LayoutPlan plan,
            int[] layer, List<List<int>> columns, List<double> right, HashSet<int>? chained)
        {
            var at = plan.Positions;
            // A rerouted edge is replaced by two wires once the pin goes in, so it cannot be tied as one.
            var rerouted = chained != null ? new HashSet<int>(chained) : new HashSet<int>();
            foreach (var r in plan.Reroutes)
            {
                rerouted.Add(r.Edge);
            }
            var bundles = new Dictionary<long, List<int>>();
            var order = new List<long>();
            for (int e = 0; e < edges.Count; e++)
            {
                int s = edges[e].Source, t = edges[e].Target;
                if ((uint)s >= (uint)at.Length || (uint)t >= (uint)at.Length || layer[t] <= layer[s] || rerouted.Contains(e))
                {
                    continue;
                }
                long key = ((long)layer[s] << 32) | (uint)layer[t];
                if (!bundles.TryGetValue(key, out var list))
                {
                    bundles[key] = list = new List<int>();
                    order.Add(key);
                }
                list.Add(e);
            }
            int min = Math.Max(2, o.ZipTieMinWires);
            var left = new double[columns.Count];
            for (int k = 0; k < columns.Count; k++)
            {
                left[k] = columns[k].Count > 0 ? at[columns[k][0]].X : 0;
            }
            var ctx = new TieContext(sizes, edges, o, at, layer, columns, left, right);
            foreach (var key in order)
            {
                var list = bundles[key];
                if (list.Count < min)
                {
                    continue;
                }
                // Neighbours first: sort by where the wire crosses the gap, then split until every part routes clear.
                list.Sort((x, y) => ctx.Mid(x).CompareTo(ctx.Mid(y)));
                Split(ctx, list, 0, list.Count, min, (int)(key >> 32), plan);
            }
        }

        // A tie over list[from..to) is kept if its wires, drawn through it, cross no node. Otherwise split the run at its
        // widest vertical gap and try both halves; a part with fewer than min wires gets no tie.
        private static void Split(TieContext c, List<int> list, int from, int to, int min, int sl, LayoutPlan plan)
        {
            if (to - from < min)
            {
                return;
            }
            var tie = c.TryTie(list, from, to, sl);
            if (tie != null)
            {
                plan.Ties.Add(tie);
                return;
            }
            int cut = from + 1;
            double widest = double.MinValue;
            for (int i = from + 1; i < to; i++)
            {
                double g = c.Mid(list[i]) - c.Mid(list[i - 1]);
                if (g > widest)
                {
                    widest = g;
                    cut = i;
                }
            }
            Split(c, list, from, cut, min, sl, plan);
            Split(c, list, cut, to, min, sl, plan);
        }
    }
}
