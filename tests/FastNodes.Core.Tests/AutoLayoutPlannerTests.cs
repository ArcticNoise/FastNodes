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

        [Fact]
        public void An_edge_skipping_a_layer_gets_a_reroute_in_the_gap_after_its_source_clear_of_the_skipped_nodes()
        {
            var o = new LayoutOptions { Algorithm = EAutoLayoutAlgorithm.LayeredWithReroutes };
            var sizes = Sizes(3);
            var edges = new[] { new LayoutEdge(0, 1), new LayoutEdge(1, 2), new LayoutEdge(0, 2) };
            var plan = AutoLayoutPlanner.Plan(sizes, edges, o);
            var r = Assert.Single(plan.Reroutes);
            Assert.Equal(2, r.Edge);
            var at = plan.Positions;
            Assert.True(r.Position.X > at[0].X + 100 && r.Position.X < at[1].X);
            Assert.False(r.Position.Y > at[1].Y && r.Position.Y < at[1].Y + 60, "pin sits inside the skipped node's rows");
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
    }
}
