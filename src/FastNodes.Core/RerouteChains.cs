using System;
using System.Collections.Generic;

namespace FastNodes.Core
{
    /// <summary>
    /// <see cref="AutoLayoutPlanner"/> on a graph that already has reroute pins: chains of pins collapse to the logical
    /// edges they carry, the rest is laid out without them, and the pins are put back on the slots the planner picks.
    /// </summary>
    internal static class RerouteChains
    {
        private sealed class Logical
        {
            public int Source;
            public int Target;
            public int Edge;
            public List<int> Pins = new List<int>();
        }

        public static LayoutPlan Plan(IReadOnlyList<Vec> sizes, IReadOnlyList<LayoutEdge> edges, LayoutOptions o,
            IReadOnlyList<bool> reroute, IReadOnlyList<Vec>? current)
        {
            int n = sizes.Count;
            bool IsPin(int i) => i < reroute.Count && reroute[i];
            var compact = new int[n];
            var full = new List<int>();
            var compactSizes = new List<Vec>();
            for (int i = 0; i < n; i++)
            {
                compact[i] = -1;
                if (!IsPin(i))
                {
                    compact[i] = full.Count;
                    full.Add(i);
                    compactSizes.Add(sizes[i]);
                }
            }
            var outs = new List<int>[n];
            for (int e = 0; e < edges.Count; e++)
            {
                int s = edges[e].Source;
                if ((uint)s < (uint)n && (uint)edges[e].Target < (uint)n)
                {
                    (outs[s] ??= new List<int>()).Add(e);
                }
            }
            var logical = new List<Logical>();
            var path = new List<int>();
            var onPath = new HashSet<int>();
            for (int e = 0; e < edges.Count; e++)
            {
                int s = edges[e].Source, t = edges[e].Target;
                if ((uint)s >= (uint)n || (uint)t >= (uint)n || IsPin(s))
                {
                    continue;
                }
                Walk(edges, outs, IsPin, compact[s], e, t, path, onPath, logical, compact);
            }
            // Same order rule as the view's edges: by (source, target), then as found.
            var order = new List<int>(logical.Count);
            for (int i = 0; i < logical.Count; i++)
            {
                order.Add(i);
            }
            order.Sort((a, b) => logical[a].Source != logical[b].Source ? logical[a].Source.CompareTo(logical[b].Source)
                : logical[a].Target != logical[b].Target ? logical[a].Target.CompareTo(logical[b].Target) : a.CompareTo(b));
            var sorted = new List<Logical>(order.Count);
            var ledges = new List<LayoutEdge>(order.Count);
            var chained = new HashSet<int>();
            foreach (int i in order)
            {
                if (logical[i].Pins.Count > 0)
                {
                    chained.Add(sorted.Count);
                }
                sorted.Add(logical[i]);
                ledges.Add(new LayoutEdge(logical[i].Source, logical[i].Target));
            }
            var core = AutoLayoutPlanner.PlanCore(compactSizes, ledges, o, chained);
            var at = new Vec[n];
            var placed = new bool[n];
            for (int c = 0; c < full.Count; c++)
            {
                at[full[c]] = core.Positions[c];
                placed[full[c]] = true;
            }
            var plan = new LayoutPlan(at);
            // Chains between the same two nodes share slots: each slot (in planner order) takes the nearest unused chain.
            var slots = new Dictionary<int, IReadOnlyList<Vec>>();
            foreach (var r in core.Reroutes)
            {
                if (sorted[r.Edge].Pins.Count == 0)
                {
                    plan.Reroutes.Add(new LayoutReroute(sorted[r.Edge].Edge, r.Points));
                }
                else
                {
                    slots[r.Edge] = r.Points;
                }
            }
            var used = new HashSet<int>();
            for (int i = 0; i < sorted.Count; i++)
            {
                if (sorted[i].Pins.Count == 0 || used.Contains(i))
                {
                    continue;
                }
                // The group of chains with this (source, target), all unplaced here, in order.
                var group = new List<int>();
                for (int j = i; j < sorted.Count && sorted[j].Source == sorted[i].Source && sorted[j].Target == sorted[i].Target; j++)
                {
                    if (sorted[j].Pins.Count > 0)
                    {
                        group.Add(j);
                    }
                }
                var free = new List<int>(group);
                foreach (int slot in group)
                {
                    slots.TryGetValue(slot, out var pts);
                    int best = free[0];
                    if (current != null && pts != null && free.Count > 1)
                    {
                        double bestCost = double.MaxValue;
                        foreach (int c in free)
                        {
                            double cost = Cost(sorted[c], pts, sizes, current, full, core.Positions);
                            if (cost < bestCost)
                            {
                                bestCost = cost;
                                best = c;
                            }
                        }
                    }
                    free.Remove(best);
                    used.Add(best);
                    Place(sorted[best], pts, sizes, full, core.Positions, o, at, placed);
                }
            }
            // Pins that carry no edge from a node stay where they were relative to the nodes' top-left corner.
            Vec origin = TopLeft(current, full);
            for (int i = 0; i < n; i++)
            {
                if (!placed[i])
                {
                    at[i] = current != null && i < current.Count ? current[i] - origin : default;
                }
            }
            foreach (var tie in core.Ties)
            {
                var mapped = new List<int>(tie.Edges.Count);
                foreach (int e in tie.Edges)
                {
                    mapped.Add(sorted[e].Edge);
                }
                plan.Ties.Add(new LayoutTie(mapped, tie.Position, tie.Angle));
            }
            return plan;
        }

        // Every path source → pins → node becomes one logical edge (a pin that fans out is on several).
        private static void Walk(IReadOnlyList<LayoutEdge> edges, List<int>[] outs, Func<int, bool> isPin, int source, int first,
            int node, List<int> path, HashSet<int> onPath, List<Logical> into, int[] compact)
        {
            if (!isPin(node))
            {
                var l = new Logical { Source = source, Target = compact[node], Edge = first };
                l.Pins.AddRange(path);
                into.Add(l);
                return;
            }
            if (!onPath.Add(node))
            {
                return;
            }
            path.Add(node);
            if (outs[node] != null)
            {
                foreach (int e in outs[node])
                {
                    Walk(edges, outs, isPin, source, first, edges[e].Target, path, onPath, into, compact);
                }
            }
            path.RemoveAt(path.Count - 1);
            onPath.Remove(node);
        }

        private static Vec TopLeft(IReadOnlyList<Vec>? current, List<int> full)
        {
            if (current == null)
            {
                return default;
            }
            double x = double.MaxValue, y = double.MaxValue;
            foreach (int i in full)
            {
                if (i < current.Count)
                {
                    x = Math.Min(x, current[i].X);
                    y = Math.Min(y, current[i].Y);
                }
            }
            return x == double.MaxValue ? default : new Vec(x, y);
        }

        private static Vec PinCenter(IReadOnlyList<Vec> sizes, IReadOnlyList<Vec> current, int pin) => current[pin] + sizes[pin] * 0.5;

        // Distance between the chain's pins (relative to its source node now) and the slot (relative to its planned source).
        private static double Cost(Logical l, IReadOnlyList<Vec> pts, IReadOnlyList<Vec> sizes, IReadOnlyList<Vec> current,
            List<int> full, Vec[] planned)
        {
            int src = full[l.Source];
            if (src >= current.Count)
            {
                return 0;
            }
            double cost = 0;
            for (int k = 0; k < l.Pins.Count && k < pts.Count; k++)
            {
                if (l.Pins[k] < current.Count)
                {
                    var now = PinCenter(sizes, current, l.Pins[k]) - current[src];
                    var then = pts[k] - planned[l.Source];
                    cost += Math.Abs(now.X - then.X) + Math.Abs(now.Y - then.Y);
                }
            }
            return cost;
        }

        // Pins take the slot's points in order; pins beyond them go evenly on the straight run from the last point (or the
        // source's right edge) to the target's left edge, which lies in the free gap before the target's layer.
        private static void Place(Logical l, IReadOnlyList<Vec>? pts, IReadOnlyList<Vec> sizes, List<int> full, Vec[] planned,
            LayoutOptions o, Vec[] at, bool[] placed)
        {
            int m = l.Pins.Count, p = pts?.Count ?? 0;
            Vec sz(int c) => sizes[full[c]];
            var from = p > 0 ? pts![Math.Min(p, m) - 1]
                : new Vec(planned[l.Source].X + sz(l.Source).X, planned[l.Source].Y + sz(l.Source).Y / 2);
            var to = new Vec(planned[l.Target].X, planned[l.Target].Y + sz(l.Target).Y / 2);
            int extra = Math.Max(0, m - p);
            for (int k = 0; k < m; k++)
            {
                int pin = l.Pins[k];
                if (placed[pin])
                {
                    continue;
                }
                Vec center = k < p ? pts![k] : from + (to - from) * ((k - p + 1) / (double)(extra + 1));
                at[pin] = center - sizes[pin] * 0.5;
                placed[pin] = true;
            }
        }
    }
}
