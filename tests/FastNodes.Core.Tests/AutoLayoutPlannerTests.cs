using System;
using System.Collections.Generic;
using Xunit;

namespace FastNodes.Core.Tests
{
    public class AutoLayoutPlannerTests
    {
        private static Vec[] Sizes(int n)
        {
            var s = new Vec[n];
            for (int i = 0; i < n; i++)
            {
                s[i] = new Vec(100, 60);
            }
            return s;
        }

        [Fact]
        public void Layered_matches_LayeredLayout_and_suggests_nothing()
        {
            var edges = new[] { new LayoutEdge(0, 1), new LayoutEdge(1, 2), new LayoutEdge(0, 2) };
            var plan = AutoLayoutPlanner.Plan(Sizes(3), edges);
            Assert.Equal(LayeredLayout.Arrange(Sizes(3), edges), plan.Positions);
            Assert.Empty(plan.Reroutes);
            Assert.Empty(plan.Ties);
        }

        [Fact]
        public void Grid_places_nodes_row_major_on_equal_cells()
        {
            var o = new LayoutOptions { Algorithm = EAutoLayoutAlgorithm.Grid, LayerSpacing = 10, NodeSpacing = 20 };
            var at = AutoLayoutPlanner.Plan(Sizes(5), System.Array.Empty<LayoutEdge>(), o).Positions;
            Assert.Equal(new Vec(0, 0), at[0]);
            Assert.Equal(new Vec(220, 0), at[2]);
            Assert.Equal(new Vec(0, 80), at[3]);
        }

        [Theory]
        [InlineData(EAutoLayoutAlgorithm.LayeredWithZipTies, 7)]
        [InlineData(EAutoLayoutAlgorithm.LayeredWithReroutesAndZipTies, 11)]
        [InlineData(EAutoLayoutAlgorithm.LayeredWithReroutesAndZipTies, 5)]
        [InlineData(EAutoLayoutAlgorithm.LayeredWithZipTies, 13)]
        public void Tied_wires_drawn_through_their_tie_cross_no_node(EAutoLayoutAlgorithm algorithm, int seed)
        {
            var rng = new System.Random(seed);
            int n = 40;
            var sizes = new Vec[n];
            for (int i = 0; i < n; i++)
            {
                sizes[i] = new Vec(90 + rng.Next(50), 40 + rng.Next(50));
            }
            var edges = new System.Collections.Generic.List<LayoutEdge>();
            for (int i = 0; i < 90; i++)
            {
                int a = rng.Next(n), b = rng.Next(n);
                if (a < b)
                {
                    edges.Add(new LayoutEdge(a, b));
                }
            }
            var o = new LayoutOptions { Algorithm = algorithm };
            var plan = AutoLayoutPlanner.Plan(sizes, edges, o);
            var at = plan.Positions;
            Assert.NotEmpty(plan.Ties);
            foreach (var tie in plan.Ties)
            {
                var ends = new System.Collections.Generic.List<(Vec, Vec)>();
                foreach (int e in tie.Edges)
                {
                    int s = edges[e].Source, t = edges[e].Target;
                    ends.Add((new Vec(at[s].X + sizes[s].X, at[s].Y + sizes[s].Y / 2), new Vec(at[t].X, at[t].Y + sizes[t].Y / 2)));
                }
                var via = ZipTieLayout.Plan(tie.Position, tie.Angle, ends, o.ZipTieSpacing);
                for (int i = 0; i < ends.Count; i++)
                {
                    var path = WaypointPath.Build(ends[i].Item1, ends[i].Item2, new[] { via[i] }, o.Curvature);
                    foreach (var q in path)
                    {
                        for (int v = 0; v < n; v++)
                        {
                            bool inside = q.X > at[v].X + 0.5 && q.X < at[v].X + sizes[v].X - 0.5 && q.Y > at[v].Y + 0.5 && q.Y < at[v].Y + sizes[v].Y - 0.5;
                            Assert.False(inside, System.FormattableString.Invariant($"tied edge {tie.Edges[i]} crosses node {v}"));
                        }
                    }
                }
            }
        }

        [Fact]
        public void An_uneven_bundle_gets_a_tie_across_its_mean_heading()
        {
            // Sources 1-3 feed target 6 and source 1 also feeds tall target 4; source 0 feeds tall targets 4 and 5.
            // The tall targets pull the layers out of line, so the layer-0 → layer-1 bundle is not level.
            var sizes = new[] { new Vec(100, 40), new Vec(100, 40), new Vec(100, 40), new Vec(100, 40), new Vec(100, 300), new Vec(100, 300), new Vec(100, 40) };
            var edges = new[] { new LayoutEdge(1, 6), new LayoutEdge(2, 6), new LayoutEdge(3, 6), new LayoutEdge(0, 4), new LayoutEdge(0, 5), new LayoutEdge(1, 4) };
            var plan = AutoLayoutPlanner.Plan(sizes, edges, new LayoutOptions { Algorithm = EAutoLayoutAlgorithm.LayeredWithZipTies });
            var tie = Assert.Single(plan.Ties);
            var at = plan.Positions;
            var ends = new System.Collections.Generic.List<(Vec, Vec)>();
            foreach (int e in tie.Edges)
            {
                int s = edges[e].Source, t = edges[e].Target;
                ends.Add((new Vec(at[s].X + sizes[s].X, at[s].Y + sizes[s].Y / 2), new Vec(at[t].X, at[t].Y + sizes[t].Y / 2)));
            }
            // The tie gap is widened for the bundle's spread (AutoLayoutPlanner.TieRun), which levels this bundle's mean
            // heading enough to snap to 0; the tie still takes that mean, not a fixed vertical.
            Assert.Equal(ZipTieLayout.AngleFor(ends, 15), tie.Angle);
        }

        [Fact]
        public void A_level_bundle_gets_a_vertical_tie()
        {
            var edges = new[] { new LayoutEdge(0, 3), new LayoutEdge(1, 4), new LayoutEdge(2, 5) };
            var plan = AutoLayoutPlanner.Plan(Sizes(6), edges, new LayoutOptions { Algorithm = EAutoLayoutAlgorithm.LayeredWithZipTies });
            Assert.Equal(0, Assert.Single(plan.Ties).Angle);
        }

        [Fact]
        public void An_edge_skipping_a_layer_gets_two_pins_at_that_columns_edges_clear_of_its_nodes()
        {
            var o = new LayoutOptions { Algorithm = EAutoLayoutAlgorithm.LayeredWithReroutes };
            var edges = new[] { new LayoutEdge(0, 1), new LayoutEdge(1, 2), new LayoutEdge(0, 2) };
            var plan = AutoLayoutPlanner.Plan(Sizes(3), edges, o);
            var r = Assert.Single(plan.Reroutes);
            Assert.Equal(2, r.Edge);
            var at = plan.Positions;
            Assert.Equal(2, r.Points.Count);
            Assert.Equal(at[1].X, r.Points[0].X);
            Assert.Equal(at[1].X + 100, r.Points[1].X);
            Assert.Equal(r.Points[0].Y, r.Points[1].Y);
            Assert.True(r.Points[0].Y <= at[1].Y - 15 || r.Points[0].Y >= at[1].Y + 60 + 15);
        }

        [Fact]
        public void An_edge_skipping_three_layers_gets_six_pins_left_to_right()
        {
            var o = new LayoutOptions { Algorithm = EAutoLayoutAlgorithm.LayeredWithReroutes };
            var edges = new[] { new LayoutEdge(0, 1), new LayoutEdge(1, 2), new LayoutEdge(2, 3), new LayoutEdge(3, 4), new LayoutEdge(0, 4) };
            var plan = AutoLayoutPlanner.Plan(Sizes(5), edges, o);
            var r = Assert.Single(plan.Reroutes);
            Assert.Equal(6, r.Points.Count);
            for (int i = 1; i < r.Points.Count; i++)
            {
                Assert.True(r.Points[i].X > r.Points[i - 1].X);
            }
        }

        [Theory]
        [InlineData(2)]
        [InlineData(11)]
        [InlineData(5)]
        public void Pins_of_different_wires_in_one_column_are_stacked_at_least_RerouteSpacing_apart(int seed)
        {
            var rng = new System.Random(seed);
            int n = 40;
            var sizes = new Vec[n];
            for (int i = 0; i < n; i++)
            {
                sizes[i] = new Vec(90 + rng.Next(50), 40 + rng.Next(50));
            }
            var edges = new System.Collections.Generic.List<LayoutEdge>();
            for (int i = 0; i < 90; i++)
            {
                int a = rng.Next(n), b = rng.Next(n);
                if (a < b)
                {
                    edges.Add(new LayoutEdge(a, b));
                }
            }
            var o = new LayoutOptions { Algorithm = EAutoLayoutAlgorithm.LayeredWithReroutes };
            var plan = AutoLayoutPlanner.Plan(sizes, edges, o);
            var pins = new System.Collections.Generic.List<(int Edge, Vec P)>();
            foreach (var r in plan.Reroutes)
            {
                foreach (var p in r.Points)
                {
                    pins.Add((r.Edge, p));
                }
            }
            Assert.True(pins.Count > 10);
            for (int i = 0; i < pins.Count; i++)
            {
                for (int j = i + 1; j < pins.Count; j++)
                {
                    if (pins[i].Edge != pins[j].Edge && pins[i].P.X == pins[j].P.X)
                    {
                        Assert.True(System.Math.Abs(pins[i].P.Y - pins[j].P.Y) >= o.RerouteSpacing - 1e-6,
                            System.FormattableString.Invariant($"edges {pins[i].Edge} and {pins[j].Edge} share pins at x {pins[i].P.X}"));
                    }
                }
            }
        }

        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        public void Rerouted_wires_cross_no_node_between_their_end_layers(int seed)
        {
            var rng = new System.Random(seed);
            int n = 60;
            var sizes = new Vec[n];
            for (int i = 0; i < n; i++)
            {
                sizes[i] = new Vec(80 + rng.Next(80), 40 + rng.Next(60));
            }
            var edges = new System.Collections.Generic.List<LayoutEdge>();
            for (int i = 0; i < 120; i++)
            {
                int a = rng.Next(n), b = rng.Next(n);
                if (a < b)
                {
                    edges.Add(new LayoutEdge(a, b));
                }
            }
            var plan = AutoLayoutPlanner.Plan(sizes, edges, new LayoutOptions { Algorithm = EAutoLayoutAlgorithm.LayeredWithReroutes });
            var at = plan.Positions;
            Assert.NotEmpty(plan.Reroutes);
            foreach (var r in plan.Reroutes)
            {
                int s = edges[r.Edge].Source, t = edges[r.Edge].Target;
                var from = new Vec(at[s].X + sizes[s].X, at[s].Y + sizes[s].Y / 2);
                var to = new Vec(at[t].X, at[t].Y + sizes[t].Y / 2);
                var via = new System.Collections.Generic.List<ZipWaypoint>();
                foreach (var p in r.Points)
                {
                    via.Add(new ZipWaypoint(p, new Vec(1, 0)));
                }
                var path = WaypointPath.Build(from, to, via, 0.5);
                // between the first and last pin the wire must stay out of every node
                double x0 = r.Points[0].X, x1 = r.Points[r.Points.Count - 1].X;
                foreach (var q in path)
                {
                    if (q.X < x0 || q.X > x1)
                    {
                        continue;
                    }
                    for (int v = 0; v < n; v++)
                    {
                        bool inside = q.X > at[v].X + 0.5 && q.X < at[v].X + sizes[v].X - 0.5 && q.Y > at[v].Y + 0.5 && q.Y < at[v].Y + sizes[v].Y - 0.5;
                        Assert.False(inside, System.FormattableString.Invariant($"edge {r.Edge} crosses node {v} at {q.X:F1},{q.Y:F1}"));
                    }
                }
            }
        }

        [Fact]
        public void A_bundle_of_three_edges_between_two_layers_gets_one_tie_and_a_bundle_of_two_none()
        {
            var o = new LayoutOptions { Algorithm = EAutoLayoutAlgorithm.LayeredWithZipTies };
            // 0,1,2 -> 3 (three edges layer 0 -> 1); 3 -> 4 and 3 -> 5 (two edges layer 1 -> 2)
            var edges = new[] { new LayoutEdge(0, 3), new LayoutEdge(1, 3), new LayoutEdge(2, 3), new LayoutEdge(3, 4), new LayoutEdge(3, 5) };
            var plan = AutoLayoutPlanner.Plan(Sizes(6), edges, o);
            var tie = Assert.Single(plan.Ties);
            Assert.Equal(new[] { 0, 1, 2 }, tie.Edges);
            Assert.True(tie.Position.X > plan.Positions[0].X + 100 && tie.Position.X < plan.Positions[3].X);
            Assert.Empty(plan.Reroutes);
        }

        [Fact]
        public void With_both_rerouted_edges_are_not_tied()
        {
            var o = new LayoutOptions { Algorithm = EAutoLayoutAlgorithm.LayeredWithReroutesAndZipTies, ZipTieMinWires = 2 };
            // chain 0 -> 1 -> 2, plus 0 -> 2 twice via 3 (0 -> 3 -> 2 keeps 3 in layer 1)
            var edges = new[] { new LayoutEdge(0, 1), new LayoutEdge(1, 2), new LayoutEdge(0, 2), new LayoutEdge(0, 2) };
            var plan = AutoLayoutPlanner.Plan(Sizes(3), edges, o);
            Assert.Equal(2, plan.Reroutes.Count);
            foreach (var t in plan.Ties)
            {
                Assert.DoesNotContain(2, t.Edges);
                Assert.DoesNotContain(3, t.Edges);
            }
        }

        // What NodeGraphView.AutoLayout does with a plan: move the nodes, then put the suggested pins on their edges
        // (source → pin 1 → … → pin n → target), new pins and wires getting the next ids. Edges come back sorted by
        // (source, target, connection id), as the view lists them.
        private static (List<Vec> Sizes, List<Vec> At, List<bool> Pins, List<LayoutEdge> Edges) Apply(
            List<Vec> sizes, List<bool> pins, List<(LayoutEdge Edge, int Id)> conns, LayoutPlan plan, ref int nextId)
        {
            var at = new List<Vec>(plan.Positions);
            var removed = new HashSet<int>();
            var added = new List<(LayoutEdge, int)>();
            foreach (var r in plan.Reroutes)
            {
                removed.Add(r.Edge);
                int prev = conns[r.Edge].Edge.Source;
                foreach (var p in r.Points)
                {
                    sizes.Add(new Vec(28, 16));
                    pins.Add(true);
                    at.Add(p - new Vec(14, 8));
                    added.Add((new LayoutEdge(prev, sizes.Count - 1), nextId++));
                    prev = sizes.Count - 1;
                }
                added.Add((new LayoutEdge(prev, conns[r.Edge].Edge.Target), nextId++));
            }
            var keep = new List<(LayoutEdge Edge, int Id)>();
            for (int e = 0; e < conns.Count; e++)
            {
                if (!removed.Contains(e))
                {
                    keep.Add(conns[e]);
                }
            }
            keep.AddRange(added);
            keep.Sort((a, b) => a.Edge.Source != b.Edge.Source ? a.Edge.Source.CompareTo(b.Edge.Source)
                : a.Edge.Target != b.Edge.Target ? a.Edge.Target.CompareTo(b.Edge.Target) : a.Id.CompareTo(b.Id));
            conns.Clear();
            conns.AddRange(keep);
            return (sizes, at, pins, keep.ConvertAll(c => c.Edge));
        }

        [Theory]
        [InlineData(EAutoLayoutAlgorithm.LayeredWithReroutes, 1)]
        [InlineData(EAutoLayoutAlgorithm.LayeredWithReroutes, 7)]
        [InlineData(EAutoLayoutAlgorithm.LayeredWithReroutesAndZipTies, 3)]
        [InlineData(EAutoLayoutAlgorithm.LayeredWithReroutesAndZipTies, 11)]
        public void Planning_again_after_inserting_the_pins_changes_nothing_and_no_node_covers_a_pin(EAutoLayoutAlgorithm algorithm, int seed)
        {
            var rng = new System.Random(seed);
            int n = 30;
            var sizes = new List<Vec>();
            var pins = new List<bool>();
            for (int i = 0; i < n; i++)
            {
                sizes.Add(new Vec(90 + rng.Next(50), 40 + rng.Next(50)));
                pins.Add(false);
            }
            var conns = new List<(LayoutEdge Edge, int Id)>();
            int nextId = 0;
            for (int i = 0; i < 60; i++)
            {
                int a = rng.Next(n - 1), b = rng.Next(n - 1);
                if (a < b)
                {
                    conns.Add((new LayoutEdge(a, b), nextId++));
                }
            }
            // Node n - 1 is a note: no wires.
            conns.Sort((x, y) => x.Edge.Source != y.Edge.Source ? x.Edge.Source.CompareTo(y.Edge.Source)
                : x.Edge.Target != y.Edge.Target ? x.Edge.Target.CompareTo(y.Edge.Target) : x.Id.CompareTo(y.Id));
            var o = new LayoutOptions { Algorithm = algorithm };
            var first = AutoLayoutPlanner.Plan(sizes, conns.ConvertAll(c => c.Edge), o, pins, null);
            Assert.NotEmpty(first.Reroutes);
            var (s1, at1, p1, e1) = Apply(sizes, pins, conns, first, ref nextId);
            int pinCount = p1.FindAll(p => p).Count;

            var second = AutoLayoutPlanner.Plan(s1, e1, o, p1, at1);
            Assert.Empty(second.Reroutes);
            Assert.Equal(at1, second.Positions);
            var third = AutoLayoutPlanner.Plan(s1, e1, o, p1, second.Positions);
            Assert.Equal(at1, third.Positions);
            Assert.Equal(pinCount, s1.Count - n);
            for (int i = 0; i < s1.Count; i++)
            {
                if (p1[i])
                {
                    continue;
                }
                var node = new Box(at1[i].X, at1[i].Y, s1[i].X, s1[i].Y);
                for (int j = 0; j < s1.Count; j++)
                {
                    if (p1[j])
                    {
                        var pin = new Box(at1[j].X + 1e-6, at1[j].Y + 1e-6, s1[j].X - 2e-6, s1[j].Y - 2e-6);
                        Assert.False(node.Intersects(pin), FormattableString.Invariant($"node {i} covers pin {j}"));
                    }
                }
            }
        }

        [Fact]
        public void A_chain_on_an_edge_that_no_longer_skips_a_layer_sits_in_the_gap_before_the_target()
        {
            // 0 → pin 2 → 1: one logical edge between adjacent layers.
            var sizes = new[] { new Vec(100, 60), new Vec(100, 60), new Vec(28, 16) };
            var edges = new[] { new LayoutEdge(0, 2), new LayoutEdge(2, 1) };
            var o = new LayoutOptions { Algorithm = EAutoLayoutAlgorithm.LayeredWithReroutes };
            var plan = AutoLayoutPlanner.Plan(sizes, edges, o, new[] { false, false, true }, null);
            Assert.Empty(plan.Reroutes);
            Assert.Equal(new Vec(0, 0), plan.Positions[0]);
            Assert.Equal(new Vec(180, 0), plan.Positions[1]);
            // Halfway between 0's right edge and 1's left edge, at their centre height.
            Assert.Equal(new Vec(140 - 14, 30 - 8), plan.Positions[2]);
        }
    }
}
