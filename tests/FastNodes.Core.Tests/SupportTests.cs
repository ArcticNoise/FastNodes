using FastNodes.Core;
using Xunit;

namespace FastNodes.Core.Tests;

public class SyntheticGraphTests
{
    [Theory]
    [InlineData(100, 1000)]
    [InlineData(500, 5000)]
    public void Generates_exact_counts_of_distinct_forward_links(int nodes, int links)
    {
        var s = SyntheticGraph.Generate(nodes, links);
        Assert.Equal(nodes, s.Nodes.Count);
        Assert.Equal(links, s.Links.Count);
        var keys = new HashSet<(int, int, int, int)>();
        foreach (var l in s.Links)
        {
            Assert.True(keys.Add((l.SourceNode, l.SourceSocket, l.TargetNode, l.TargetSocket)));
            Assert.True(l.TargetNode % s.Columns > l.SourceNode % s.Columns, "links go left to right");
        }
    }

    [Fact]
    public void Same_seed_gives_same_graph_and_different_seed_differs()
    {
        var a = SyntheticGraph.Generate(50, 200, seed: 7);
        var b = SyntheticGraph.Generate(50, 200, seed: 7);
        var c = SyntheticGraph.Generate(50, 200, seed: 8);
        Assert.Equal(a.Links, b.Links);
        Assert.NotEqual(a.Links, c.Links);
    }

    [Fact]
    public void Nodes_do_not_overlap()
    {
        var s = SyntheticGraph.Generate(200, 0);
        for (int i = 0; i < s.Nodes.Count; i++)
            for (int j = i + 1; j < s.Nodes.Count; j++)
                Assert.False(s.Nodes[i].Bounds.Intersects(s.Nodes[j].Bounds));
    }

    [Fact]
    public void Loaded_graph_is_acyclic_so_every_link_passes_the_strict_rule()
    {
        var s = SyntheticGraph.Generate(100, 1000);
        var g = new Graph();
        s.LoadInto(g, out var inputs, out var outputs);
        Assert.Equal(100, g.NodeCount);
        Assert.Equal(800, g.SocketCount);
        Assert.Equal(1000, g.ConnectionCount);
        // Any reverse link would close a cycle because all links point to later columns.
        var l = s.Links[0];
        var back = g.CanConnect(outputs[l.TargetNode * 4], inputs[l.SourceNode * 4], allowCycles: false, out _, out _);
        Assert.Equal(ConnectVerdict.WouldCreateCycle, back);
        Assert.Equal(new Vec(0, SyntheticGraph.HeaderHeight + 12), SyntheticGraph.InputOffset(0));
        Assert.Equal(SyntheticGraph.NodeWidth, SyntheticGraph.OutputOffset(3).X);
    }

    [Fact]
    public void Rejects_impossible_requests()
    {
        Assert.Throws<ArgumentException>(() => SyntheticGraph.Generate(1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => SyntheticGraph.Generate(2, 10_000));
    }
}

public class MemberPathTests
{
    private sealed record Socket(string Name);
    private sealed record Link(Socket Source, Socket? Target);
    private sealed record Wrapper(Link Inner);
    private sealed class OtherLink { public string Source => "other"; }

    [Fact]
    public void Reads_simple_and_nested_paths()
    {
        var link = new Link(new Socket("a"), new Socket("b"));
        Assert.Same(link.Source, new MemberPath("Source").GetValue(link));
        Assert.Equal("b", new MemberPath("Inner.Target.Name").GetValue(new Wrapper(link)));
    }

    [Fact]
    public void Null_anywhere_on_the_path_yields_null()
    {
        Assert.Null(new MemberPath("Target.Name").GetValue(new Link(new Socket("a"), null)));
        Assert.Null(new MemberPath("Source").GetValue(null));
    }

    [Fact]
    public void Same_path_works_across_unrelated_types()
    {
        var path = new MemberPath("Source");
        var s = new Socket("x");
        Assert.Same(s, path.GetValue(new Link(s, null)));
        Assert.Equal("other", path.GetValue(new OtherLink()));
        Assert.Same(s, path.GetValue(new Link(s, null)));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("A..B")]
    public void Rejects_malformed_paths(string path)
        => Assert.Throws<ArgumentException>(() => new MemberPath(path));

    [Fact]
    public void Missing_property_names_the_type_and_member()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => new MemberPath("Nope").GetValue(new Socket("a")));
        Assert.Contains("Nope", ex.Message, StringComparison.Ordinal);
        Assert.Contains("Socket", ex.Message, StringComparison.Ordinal);
    }
}

public class FrameTimeStatsTests
{
    [Fact]
    public void Summaries_match_hand_computed_values()
    {
        var s = new FrameTimeStats(100);
        for (int i = 1; i <= 100; i++) s.Add(i);
        Assert.Equal(50.5, s.Mean, 9);
        Assert.Equal(50, s.Percentile(50));
        Assert.Equal(95, s.Percentile(95));
        Assert.Equal(100, s.Percentile(100));
        Assert.Equal(1, s.Percentile(0));
        Assert.Equal(100, s.Max);
        Assert.Equal(1000 / 50.5, s.Fps, 9);
        Assert.Contains("p95=95.00", s.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Ring_keeps_only_the_latest_samples()
    {
        var s = new FrameTimeStats(3);
        foreach (var v in new double[] { 100, 1, 2, 3 }) s.Add(v);
        Assert.Equal(3, s.Count);
        Assert.Equal(4, s.TotalAdded);
        Assert.Equal(3, s.Max);
        Assert.Equal(2, s.Mean, 9);
    }

    [Fact]
    public void Empty_and_reset_report_zero()
    {
        var s = new FrameTimeStats(4);
        Assert.Equal(0, s.Mean);
        Assert.Equal(0, s.Fps);
        Assert.Equal(0, s.Percentile(99));
        s.Add(5);
        s.Reset();
        Assert.Equal(0, s.Count);
        Assert.Equal(0, s.TotalAdded);
    }

    [Fact]
    public void Rejects_bad_input()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new FrameTimeStats(0));
        var s = new FrameTimeStats();
        Assert.Throws<ArgumentOutOfRangeException>(() => s.Add(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => s.Add(double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => s.Percentile(101));
    }
}
