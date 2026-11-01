using FastNodes.Core;
using Xunit;

namespace FastNodes.Core.Tests;

public class DragSplitTests
{
    // a -> b -> c, with b's output also feeding c. Dragging a and b: a->b is rigid, b->c is boundary.
    private static (Graph g, NodeId a, NodeId b, NodeId c, ConnectionId ab, ConnectionId bc) Chain()
    {
        var g = new Graph();
        var a = g.AddNode(new Box(0, 0, 100, 60));
        var b = g.AddNode(new Box(200, 0, 100, 60));
        var c = g.AddNode(new Box(400, 0, 100, 60));
        var aOut = g.AddSocket(a, ESocketDirection.Output, new Vec(100, 30), 6);
        var bIn = g.AddSocket(b, ESocketDirection.Input, new Vec(0, 30), 6);
        var bOut = g.AddSocket(b, ESocketDirection.Output, new Vec(100, 30), 6);
        var cIn = g.AddSocket(c, ESocketDirection.Input, new Vec(0, 30), 6);
        return (g, a, b, c, g.Connect(aOut, bIn), g.Connect(bOut, cIn));
    }

    [Fact]
    public void Connections_with_both_ends_moving_are_rigid()
    {
        var (g, a, b, _, ab, bc) = Chain();
        var split = new DragSplit();
        split.Begin(g, new[] { a, b }, rigid: true);
        Assert.Equal(new[] { ab }, split.Rigid);
        Assert.Equal(new[] { bc }, split.Boundary);
        Assert.Equal(2, split.All.Count);
    }

    [Fact]
    public void Without_rigid_translation_everything_attached_is_boundary()
    {
        var (g, a, b, _, _, _) = Chain();
        var split = new DragSplit();
        split.Begin(g, new[] { a, b }, rigid: false);
        Assert.Empty(split.Rigid);
        Assert.Equal(2, split.Boundary.Count);
    }

    [Fact]
    public void Common_offset_holds_for_a_group_move_and_fails_when_nodes_diverge()
    {
        var (g, a, b, _, _, _) = Chain();
        var split = new DragSplit();
        split.Begin(g, new[] { a, b }, rigid: true);
        g.MoveNode(a, new Vec(10, 5));
        g.MoveNode(b, new Vec(210, 5));
        Assert.True(split.TryCommonOffset(g, out var d));
        Assert.Equal(new Vec(10, 5), d);
        g.MoveNode(b, new Vec(220, 5));
        Assert.False(split.TryCommonOffset(g, out _));
        split.Demote();
        Assert.Empty(split.Rigid);
        Assert.Equal(2, split.Boundary.Count);
    }

    [Fact]
    public void Rebase_measures_offsets_from_the_new_positions()
    {
        var (g, a, b, _, _, _) = Chain();
        var split = new DragSplit();
        split.Begin(g, new[] { a, b }, rigid: true);
        g.MoveNode(a, new Vec(10, 0));
        g.MoveNode(b, new Vec(210, 0));
        split.Rebase(g);
        g.MoveNode(a, new Vec(15, 0));
        g.MoveNode(b, new Vec(215, 0));
        Assert.True(split.TryCommonOffset(g, out var d));
        Assert.Equal(new Vec(5, 0), d);
    }

    [Fact]
    public void Mid_zoom_a_cached_layer_redraws_once_stretched_twice_and_never_on_zoom_out()
    {
        var view = new Box(0, 0, 1000, 500);
        var drawn = LayerCache.Plan(view, 1, cache: true);
        var inner = new Box(300, 150, 400, 200);
        Assert.False(LayerCache.NeedsRedraw(drawn, inner, 1.99, settled: false));
        Assert.True(LayerCache.NeedsRedraw(drawn, inner, 2.0, settled: false));
        Assert.False(LayerCache.NeedsRedraw(drawn, view, 0.9, settled: false));
        var vector = LayerCache.Plan(view, 1, cache: false);
        Assert.False(LayerCache.NeedsRedraw(vector, inner, 3, settled: false)); // vectors do not blur
        Assert.True(LayerCache.NeedsRedraw(drawn, inner, 1.5, settled: true));
    }
}
