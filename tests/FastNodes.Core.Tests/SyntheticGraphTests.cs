using System;
using System.Collections.Generic;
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
        {
            for (int j = i + 1; j < s.Nodes.Count; j++)
            {
                Assert.False(s.Nodes[i].Bounds.Intersects(s.Nodes[j].Bounds));
            }
        }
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
        Assert.Equal(EConnectVerdict.WouldCreateCycle, back);
        Assert.Equal(new Vec(0, SyntheticGraph.HeaderHeight + 12), SyntheticGraph.InputOffset(0));
        Assert.Equal(SyntheticGraph.NodeWidth, SyntheticGraph.OutputOffset(3).X);
    }

    [Fact]
    public void Ten_thousand_node_preset_is_deterministic_forward_and_spans_the_graph()
    {
        var a = SyntheticGraph.Generate(10_000, 100_000, longLinkFraction: 0.05);
        var b = SyntheticGraph.Generate(10_000, 100_000, longLinkFraction: 0.05);
        Assert.Equal(100_000, a.Links.Count);
        Assert.Equal(a.Links, b.Links);
        int longLinks = 0;
        foreach (var l in a.Links)
        {
            int span = l.TargetNode % a.Columns - l.SourceNode % a.Columns;
            Assert.True(span > 0, "links go left to right");
            if (span > 3 || Math.Abs(l.TargetNode / a.Columns - l.SourceNode / a.Columns) > 3)
            {
                longLinks++;
            }
        }
        Assert.InRange(longLinks, 2_000, 10_000);
    }

    [Fact]
    public void Rejects_impossible_requests()
    {
        Assert.Throws<ArgumentException>(() => SyntheticGraph.Generate(1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => SyntheticGraph.Generate(2, 10_000));
    }
}
