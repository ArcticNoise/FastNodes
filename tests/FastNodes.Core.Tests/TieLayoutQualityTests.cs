using System.Collections.Generic;
using Xunit;

namespace FastNodes.Core.Tests
{
    /// <summary>V's LayeredWithReroutesAndZipTies fan-in: four sources (A5, B5, R5, G5) tied on their way into Math and Color.</summary>
    public class TieLayoutQualityTests
    {
        private static readonly LayoutOptions Options = new LayoutOptions { Algorithm = EAutoLayoutAlgorithm.LayeredWithZipTies, ZipTieMinWires = 3 };

        // 0..3: A5, B5, R5, G5 (column 0); 4: Math (A, B); 5: Color (R, G, B).
        private static (Vec[] Sizes, LayoutEdge[] Edges) FanIn() =>
            (new[] { new Vec(110, 60), new Vec(110, 60), new Vec(110, 60), new Vec(110, 60), new Vec(110, 60), new Vec(110, 90) },
             new[] { new LayoutEdge(0, 4), new LayoutEdge(0, 5), new LayoutEdge(1, 4), new LayoutEdge(1, 5), new LayoutEdge(2, 5), new LayoutEdge(3, 5) });

        private static Vec Out(Vec[] s, Vec[] at, int i) => new Vec(at[i].X + s[i].X, at[i].Y + s[i].Y / 2);

        private static Vec In(Vec[] s, Vec[] at, int i) => new Vec(at[i].X, at[i].Y + s[i].Y / 2);

        // Pairs of tied wires whose drawn paths cross between their sources and the tie (sourceSide) or the tie and their targets.
        internal static int Crossings(Vec[] sizes, LayoutEdge[] edges, LayoutPlan plan, bool sourceSide)
        {
            int count = 0;
            foreach (var tie in plan.Ties)
            {
                var ends = new List<(Vec Source, Vec Target)>();
                foreach (int e in tie.Edges)
                {
                    ends.Add((Out(sizes, plan.Positions, edges[e].Source), In(sizes, plan.Positions, edges[e].Target)));
                }
                var via = ZipTieLayout.Plan(tie.Position, tie.Angle, ends, Options.ZipTieSpacing);
                var paths = new List<Vec[]>();
                for (int i = 0; i < ends.Count; i++)
                {
                    var full = WaypointPath.Build(ends[i].Source, ends[i].Target, new[] { via[i] }, Options.Curvature);
                    var part = new List<Vec>();
                    foreach (var p in full)
                    {
                        if (sourceSide ? p.X <= tie.Position.X : p.X >= tie.Position.X)
                        {
                            part.Add(p);
                        }
                    }
                    paths.Add(part.ToArray());
                }
                for (int i = 0; i < paths.Count; i++)
                {
                    for (int j = i + 1; j < paths.Count; j++)
                    {
                        // Wires from one socket (or into one) share an end; that is not a crossing.
                        bool shared = sourceSide ? edges[tie.Edges[i]].Source == edges[tie.Edges[j]].Source : edges[tie.Edges[i]].Target == edges[tie.Edges[j]].Target;
                        if (!shared && Cross(paths[i], paths[j]))
                        {
                            count++;
                        }
                    }
                }
            }
            return count;
        }

        private static bool Cross(Vec[] a, Vec[] b)
        {
            for (int i = 1; i < a.Length; i++)
            {
                for (int j = 1; j < b.Length; j++)
                {
                    if (Segments(a[i - 1], a[i], b[j - 1], b[j]))
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        private static bool Segments(Vec p, Vec p2, Vec q, Vec q2)
        {
            static double C(Vec o, Vec a, Vec b) => (a.X - o.X) * (b.Y - o.Y) - (a.Y - o.Y) * (b.X - o.X);
            double d1 = C(q, q2, p), d2 = C(q, q2, p2), d3 = C(p, p2, q), d4 = C(p, p2, q2);
            return ((d1 > 1e-9 && d2 < -1e-9) || (d1 < -1e-9 && d2 > 1e-9)) && ((d3 > 1e-9 && d4 < -1e-9) || (d3 < -1e-9 && d4 > 1e-9));
        }

        // Before this change (tie order by chord midpoint, 80-unit gap): 2 crossings on the source side, 0 on the target side.
        // After (order by source, widened gap): 0 on the source side; the target side has 1, where a Math wire and a Color
        // wire from one source swap past each other in the tie's fixed order.
        [Fact]
        public void Wires_do_not_cross_between_the_sources_and_the_tie()
        {
            var (sizes, edges) = FanIn();
            var plan = AutoLayoutPlanner.Plan(sizes, edges, Options, null, null);
            Assert.Single(plan.Ties);
            Assert.Equal(0, Crossings(sizes, edges, plan, sourceSide: true));
            Assert.True(Crossings(sizes, edges, plan, sourceSide: false) <= 1);
        }

        [Fact]
        public void The_tie_sits_mid_gap_with_a_full_run_on_each_side()
        {
            var (sizes, edges) = FanIn();
            var plan = AutoLayoutPlanner.Plan(sizes, edges, Options, null, null);
            var tie = Assert.Single(plan.Ties);
            var at = plan.Positions;
            double gapStart = at[0].X + sizes[0].X, gapEnd = at[4].X;
            var ends = new List<(Vec Source, Vec Target)>();
            foreach (int e in tie.Edges)
            {
                ends.Add((Out(sizes, at, edges[e].Source), In(sizes, at, edges[e].Target)));
            }
            double run = AutoLayoutPlanner.TieRun(ends, tie.Position.Y, Options);
            Assert.True(run > Options.LayerSpacing / 2);
            Assert.Equal((gapStart + gapEnd) / 2, tie.Position.X, 6);
            Assert.True(tie.Position.X - gapStart >= run - 1e-6);
            Assert.True(gapEnd - tie.Position.X >= run - 1e-6);
        }

        [Fact]
        public void Planning_again_from_the_result_changes_nothing()
        {
            var (sizes, edges) = FanIn();
            var first = AutoLayoutPlanner.Plan(sizes, edges, Options, null, null);
            var second = AutoLayoutPlanner.Plan(sizes, edges, Options, null, first.Positions);
            Assert.Equal(first.Positions, second.Positions);
            Assert.Equal(first.Ties[0].Position, second.Ties[0].Position);
        }
    }
}
