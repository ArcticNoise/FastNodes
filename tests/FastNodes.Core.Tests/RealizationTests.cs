using System.Collections.Generic;
using FastNodes.Core;
using Xunit;

namespace FastNodes.Core.Tests;

public class RealizationTests
{
    private static readonly NodeId A = new NodeId(1), B = new NodeId(2);

    private static List<NodeId> Wanted(RealizationTracker t, double now, out double? next)
    {
        var l = new List<NodeId>();
        next = t.Collect(now, l);
        return l;
    }

    [Fact]
    public void Reasons_combine_and_node_stays_wanted_until_the_last_goes()
    {
        var t = new RealizationTracker { LingerMs = 100 };
        t.Set(A, ERealizeReason.Hovered, true, 0);
        t.Set(A, ERealizeReason.Selected, true, 0);
        t.Set(A, ERealizeReason.Hovered, false, 10);
        Assert.Equal(ERealizeReason.Selected, t.ReasonsOf(A));
        Assert.True(t.Wants(A, 1000));
    }

    [Fact]
    public void Released_node_lingers_then_is_dropped()
    {
        var t = new RealizationTracker { LingerMs = 100 };
        t.Set(A, ERealizeReason.Hovered, true, 0);
        t.Set(A, ERealizeReason.Hovered, false, 50);
        Assert.Equal(new[] { A }, Wanted(t, 120, out var next));
        Assert.Equal(150, next);
        Assert.Empty(Wanted(t, 150, out next));
        Assert.Null(next);
        Assert.Equal(0, t.Count);
    }

    [Fact]
    public void Coming_back_during_linger_cancels_the_drop()
    {
        var t = new RealizationTracker { LingerMs = 100 };
        t.Set(A, ERealizeReason.Hovered, true, 0);
        t.Set(A, ERealizeReason.Hovered, false, 10);
        t.Set(A, ERealizeReason.NearSocket, true, 50);
        Assert.Equal(new[] { A }, Wanted(t, 500, out var next));
        Assert.Null(next);
    }

    [Fact]
    public void Clearing_a_reason_never_set_does_nothing()
    {
        var t = new RealizationTracker();
        t.Set(A, ERealizeReason.Hovered, false, 0);
        Assert.Equal(0, t.Count);
        Assert.False(t.Wants(A, 0));
    }

    [Fact]
    public void ClearReason_releases_only_that_reason_everywhere()
    {
        var t = new RealizationTracker { LingerMs = 0 };
        t.Set(A, ERealizeReason.Zoom, true, 0);
        t.Set(B, ERealizeReason.Zoom | ERealizeReason.Pinned, true, 0);
        t.ClearReason(ERealizeReason.Zoom, 1);
        Assert.Equal(new[] { B }, Wanted(t, 1, out _));
        Assert.Equal(ERealizeReason.Pinned, t.ReasonsOf(B));
    }

    [Fact]
    public void Forget_removes_even_pinned()
    {
        var t = new RealizationTracker();
        t.Set(A, ERealizeReason.Pinned, true, 0);
        t.Forget(A);
        Assert.False(t.Wants(A, 0));
    }

    private static (Graph g, NodeId n, SocketId s) OneNode()
    {
        var g = new Graph();
        var n = g.AddNode(new Box(0, 0, 100, 60));
        var s = g.AddSocket(n, ESocketDirection.Output, new Vec(100, 30), 6);
        return (g, n, s);
    }

    [Fact]
    public void Hover_over_body_is_Hovered()
    {
        var (g, n, _) = OneNode();
        Assert.Equal(n, NodeHover.Target(g, new Vec(40, 20), 20, out var r));
        Assert.Equal(ERealizeReason.Hovered, r);
    }

    [Fact]
    public void Hover_near_a_socket_outside_the_node_is_NearSocket()
    {
        var (g, n, _) = OneNode();
        Assert.Equal(n, NodeHover.Target(g, new Vec(115, 30), 20, out var r));
        Assert.Equal(ERealizeReason.NearSocket, r);
    }

    [Fact]
    public void Hover_over_empty_space_is_none()
    {
        var (g, _, _) = OneNode();
        Assert.Null(NodeHover.Target(g, new Vec(300, 300), 20, out var r));
        Assert.Equal(ERealizeReason.None, r);
    }

    [Fact]
    public void Described_socket_anchors_wire_ends_without_elements()
    {
        var g = new Graph();
        var layout = new NodeLayout(new Vec(120, 80), new[]
        {
            new SocketSpec("in", ESocketDirection.Input, new Vec(0, 40), 6),
            new SocketSpec("out", ESocketDirection.Output, new Vec(120, 40), 6),
        });
        var n = g.AddNode(new Box(10, 20, layout.Size.X, layout.Size.Y));
        var ids = new List<SocketId>();
        foreach (var s in layout.Sockets)
        {
            ids.Add(g.AddSocket(n, s.Direction, s.Center, s.Radius));
        }
        Assert.Equal(new Vec(130, 60), g.GetSocketPosition(ids[1]));
        Assert.Equal(EHitKind.Socket, g.HitTest(new Vec(12, 61), 0).Kind);
    }
}
