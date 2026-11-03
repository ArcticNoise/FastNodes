using System;
using System.Collections.Generic;
using System.Diagnostics;
using Xunit;
using Xunit.Abstractions;

namespace FastNodes.Core.Tests;

public class LayeredLayoutTests
{
    private readonly ITestOutputHelper _out;

    public LayeredLayoutTests(ITestOutputHelper output) => _out = output;

    private static (List<Vec> Sizes, List<LayoutEdge> Edges) Synthetic(int nodes, int links, int seed)
    {
        var spec = SyntheticGraph.Generate(nodes, links, seed: seed);
        var sizes = new List<Vec>();
        foreach (var n in spec.Nodes)
        {
            sizes.Add(new Vec(n.Bounds.Width, n.Bounds.Height));
        }
        var edges = new List<LayoutEdge>();
        foreach (var l in spec.Links)
        {
            edges.Add(new LayoutEdge(l.SourceNode, l.TargetNode));
        }
        return (sizes, edges);
    }

    private static void AssertNoOverlap(IReadOnlyList<Vec> sizes, Vec[] at)
    {
        var order = new int[at.Length];
        for (int i = 0; i < order.Length; i++)
        {
            order[i] = i;
        }
        Array.Sort(order, (a, b) => at[a].X.CompareTo(at[b].X));
        for (int i = 0; i < order.Length; i++)
        {
            int a = order[i];
            for (int j = i + 1; j < order.Length && at[order[j]].X < at[a].X + sizes[a].X; j++)
            {
                int b = order[j];
                bool apart = at[a].Y + sizes[a].Y <= at[b].Y || at[b].Y + sizes[b].Y <= at[a].Y;
                Assert.True(apart, FormattableString.Invariant($"nodes {a} and {b} overlap"));
            }
        }
    }

    [Fact]
    public void Empty_graph_gives_no_positions()
    {
        Assert.Empty(LayeredLayout.Arrange(new List<Vec>(), new List<LayoutEdge>()));
    }

    [Fact]
    public void Chain_flows_left_to_right()
    {
        var sizes = new List<Vec> { new Vec(100, 50), new Vec(120, 80), new Vec(90, 40) };
        // given out of order: 2 <- 1 <- 0
        var at = LayeredLayout.Arrange(sizes, new List<LayoutEdge> { new LayoutEdge(1, 2), new LayoutEdge(0, 1) });
        Assert.Equal(0, at[0].X);
        Assert.Equal(100 + 80, at[1].X);
        Assert.Equal(100 + 80 + 120 + 80, at[2].X);
    }

    [Fact]
    public void Layout_starts_at_origin()
    {
        var (sizes, edges) = Synthetic(60, 120, 3);
        var at = LayeredLayout.Arrange(sizes, edges);
        double minX = double.MaxValue, minY = double.MaxValue;
        foreach (var p in at)
        {
            minX = Math.Min(minX, p.X);
            minY = Math.Min(minY, p.Y);
        }
        Assert.Equal(0, minX);
        Assert.Equal(0, minY, 6);
    }

    [Fact]
    public void Edges_point_right_in_an_acyclic_graph()
    {
        var rng = new Random(7);
        var sizes = new List<Vec>();
        var edges = new List<LayoutEdge>();
        for (int i = 0; i < 300; i++)
        {
            sizes.Add(new Vec(80 + rng.Next(120), 40 + rng.Next(160)));
        }
        for (int i = 0; i < 900; i++)
        {
            int a = rng.Next(300), b = rng.Next(300);
            if (a != b)
            {
                edges.Add(new LayoutEdge(Math.Min(a, b), Math.Max(a, b)));
            }
        }
        var at = LayeredLayout.Arrange(sizes, edges);
        foreach (var e in edges)
        {
            if (e.Source == e.Target)
            {
                continue;
            }
            Assert.True(at[e.Source].X + sizes[e.Source].X < at[e.Target].X, FormattableString.Invariant($"edge {e.Source}->{e.Target} does not flow right"));
        }
    }

    [Fact]
    public void Cycles_still_layer_every_other_edge_rightward()
    {
        var sizes = new List<Vec> { new Vec(50, 50), new Vec(50, 50), new Vec(50, 50), new Vec(50, 50) };
        var edges = new List<LayoutEdge>
        {
            new LayoutEdge(0, 1), new LayoutEdge(1, 2), new LayoutEdge(2, 0), new LayoutEdge(2, 3), new LayoutEdge(3, 3),
        };
        var at = LayeredLayout.Arrange(sizes, edges);
        Assert.True(at[0].X < at[1].X);
        Assert.True(at[1].X < at[2].X);
        Assert.True(at[2].X < at[3].X);
        AssertNoOverlap(sizes, at);
    }

    [Fact]
    public void Nodes_never_overlap_and_keep_spacing()
    {
        var (sizes, edges) = Synthetic(500, 5000, 11);
        var options = new LayoutOptions { NodeSpacing = 12, LayerSpacing = 40 };
        var at = LayeredLayout.Arrange(sizes, edges, options);
        AssertNoOverlap(sizes, at);
        var byColumn = new Dictionary<double, List<int>>();
        for (int i = 0; i < at.Length; i++)
        {
            if (!byColumn.TryGetValue(at[i].X, out var list))
            {
                byColumn[at[i].X] = list = new List<int>();
            }
            list.Add(i);
        }
        foreach (var list in byColumn.Values)
        {
            list.Sort((a, b) => at[a].Y.CompareTo(at[b].Y));
            for (int k = 1; k < list.Count; k++)
            {
                Assert.True(at[list[k]].Y - at[list[k - 1]].Y - sizes[list[k - 1]].Y >= 12 - 1e-6);
            }
        }
    }

    [Fact]
    public void Same_input_gives_same_output()
    {
        var (sizes, edges) = Synthetic(400, 2000, 5);
        var a = LayeredLayout.Arrange(sizes, edges);
        var b = LayeredLayout.Arrange(sizes, edges);
        Assert.Equal(a, b);
    }

    [Fact]
    public void Sweeps_do_not_add_crossings()
    {
        // two layers wired as a cross: 0->3, 1->2 crosses unless the order flips.
        var sizes = new List<Vec> { new Vec(50, 50), new Vec(50, 50), new Vec(50, 50), new Vec(50, 50) };
        var edges = new List<LayoutEdge> { new LayoutEdge(0, 3), new LayoutEdge(1, 2) };
        var at = LayeredLayout.Arrange(sizes, edges);
        bool crossed = (at[0].Y < at[1].Y) != (at[3].Y < at[2].Y);
        Assert.False(crossed);
    }

    [Fact]
    public void Single_neighbor_lines_up_with_its_source()
    {
        var sizes = new List<Vec> { new Vec(100, 60), new Vec(100, 60) };
        var at = LayeredLayout.Arrange(sizes, new List<LayoutEdge> { new LayoutEdge(0, 1) });
        Assert.Equal(at[0].Y, at[1].Y, 6);
    }

    [Theory]
    [InlineData(500, 5000)]
    [InlineData(10_000, 100_000)]
    public void Times_synthetic_graphs(int nodes, int links)
    {
        var (sizes, edges) = Synthetic(nodes, links, 1);
        LayeredLayout.Arrange(sizes, edges); // warm up
        var times = new List<double>();
        for (int i = 0; i < 5; i++)
        {
            var sw = Stopwatch.StartNew();
            var at = LayeredLayout.Arrange(sizes, edges);
            sw.Stop();
            times.Add(sw.Elapsed.TotalMilliseconds);
            Assert.Equal(nodes, at.Length);
        }
        times.Sort();
        _out.WriteLine(FormattableString.Invariant($"LAYOUT {nodes}/{links}: median {times[2]:F1} ms, min {times[0]:F1} ms, max {times[4]:F1} ms"));
    }
}
