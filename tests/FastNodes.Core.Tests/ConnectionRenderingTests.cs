using FastNodes.Core;
using Xunit;

namespace FastNodes.Core.Tests;

public class LayerCacheTests
{
    [Fact]
    public void Cached_region_on_a_2560_view_keeps_both_edges_within_4096_pixels()
    {
        // V's editor: 2560 x 1337 device pixels at DPI scale 1. Overview zoom 0.25 makes the world view four times larger.
        var view = new Box(100, 50, 2560 / 0.25, 1337 / 0.25);
        var plan = LayerCache.Plan(view, 0.25, cache: true);
        Assert.True(plan.Cached);
        Assert.Equal(3840, plan.PixelWidth, 6);
        Assert.Equal(2617, plan.PixelHeight, 6);
        Assert.True(plan.Region.ContainsBox(view));
    }

    [Fact]
    public void Gesture_margin_plans_a_bitmap_45_percent_of_the_full_one_that_still_covers_the_view()
    {
        var view = new Box(100, 50, 2560, 1337);
        var full = LayerCache.Plan(view, 1, cache: true);
        var drag = LayerCache.Plan(view, 1, cache: true, margin: LayerCache.GestureMargin);
        Assert.Equal(2816, drag.PixelWidth, 6);
        Assert.Equal(1593, drag.PixelHeight, 6);
        Assert.True(drag.Region.ContainsBox(view));
        Assert.InRange(drag.PixelWidth * drag.PixelHeight / (full.PixelWidth * full.PixelHeight), 0.44, 0.46);
        Assert.Throws<System.ArgumentOutOfRangeException>(() => LayerCache.Plan(view, 1, cache: true, margin: -0.1));
    }

    [Fact]
    public void Margin_shrinks_to_fit_the_texture_limit_and_a_wider_view_falls_back_to_vector()
    {
        var wide = LayerCache.Plan(new Box(0, 0, 3840, 2000), 1, cache: true);
        Assert.True(wide.Cached);
        Assert.Equal(4096, wide.PixelWidth, 6);
        var tooWide = LayerCache.Plan(new Box(0, 0, 5120, 1440), 1, cache: true);
        Assert.False(tooWide.Cached);
        Assert.True(tooWide.Region.ContainsBox(new Box(0, 0, 5120, 1440)));
    }

    [Fact]
    public void Uncached_plan_keeps_the_old_half_view_overscan()
    {
        var plan = LayerCache.Plan(new Box(0, 0, 100, 50), 1, cache: false);
        Assert.False(plan.Cached);
        Assert.Equal(new Box(-50, -50, 200, 150), plan.Region);
    }

    [Fact]
    public void Pan_inside_the_margin_needs_no_redraw_but_leaving_it_does()
    {
        var view = new Box(0, 0, 2560, 1337);
        var plan = LayerCache.Plan(view, 1, cache: true);
        Assert.False(LayerCache.NeedsRedraw(plan, new Box(250, 125, 2560, 1337), 1, settled: false));
        Assert.False(LayerCache.NeedsRedraw(plan, new Box(-640, -640, 2560, 1337), 1, settled: true));
        Assert.True(LayerCache.NeedsRedraw(plan, new Box(-641, 0, 2560, 1337), 1, settled: false));
    }

    [Fact]
    public void Zoom_redraws_only_after_it_settles_unless_the_view_escapes()
    {
        var view = new Box(0, 0, 1000, 500);
        var plan = LayerCache.Plan(view, 1, cache: true);
        var zoomedIn = new Box(100, 50, 1000 / 1.2, 500 / 1.2);
        Assert.False(LayerCache.NeedsRedraw(plan, zoomedIn, 1.2, settled: false));
        Assert.True(LayerCache.NeedsRedraw(plan, zoomedIn, 1.2, settled: true));
        Assert.False(LayerCache.NeedsRedraw(plan, view, 1.005, settled: true));
        var zoomedOut = new Box(-1000, -500, 3000, 1500);
        Assert.True(LayerCache.NeedsRedraw(plan, zoomedOut, 1 / 3.0, settled: false));
    }

    [Theory]
    [InlineData(32, 1, 32)]
    [InlineData(32, 0.25, 64)]
    [InlineData(32, 0.05, 512)]
    [InlineData(32, 4, 8)]
    public void Grid_spacing_stays_between_16_and_64_screen_pixels(double baseSpacing, double zoom, double expected)
    {
        double s = LayerCache.GridSpacing(baseSpacing, zoom);
        Assert.Equal(expected, s, 9);
        Assert.InRange(s * zoom, 16, 64);
        Assert.Equal(0, LayerCache.GridSpacing(0, 1));
    }
}

public class StrokeGroupsTests
{
    [Fact]
    public void Batching_groups_items_by_key_in_first_seen_order()
    {
        string red = "red", blue = "blue";
        var g = new StrokeGroups<string>();
        Assert.Equal(0, g.Add(red, out bool c1));
        Assert.Equal(1, g.Add(blue, out bool c2));
        Assert.Equal(0, g.Add(red, out bool c3));
        Assert.True(c1 && c2 && !c3);
        Assert.Equal(2, g.Count);
        Assert.Same(blue, g.KeyAt(1));
    }

    [Fact]
    public void Without_batching_every_item_is_its_own_group()
    {
        var g = new StrokeGroups<string> { Batch = false };
        for (int i = 0; i < 5; i++) Assert.Equal(i, g.Add("red", out _));
        Assert.Equal(5, g.Count);
        g.Clear();
        Assert.Equal(0, g.Count);
    }
}

public class DragSplitTests
{
    // a -> b -> c, with b's output also feeding c. Dragging a and b: a->b is rigid, b->c is boundary.
    private static (Graph g, NodeId a, NodeId b, NodeId c, ConnectionId ab, ConnectionId bc) Chain()
    {
        var g = new Graph();
        var a = g.AddNode(new Box(0, 0, 100, 60));
        var b = g.AddNode(new Box(200, 0, 100, 60));
        var c = g.AddNode(new Box(400, 0, 100, 60));
        var aOut = g.AddSocket(a, SocketDirection.Output, new Vec(100, 30), 6);
        var bIn = g.AddSocket(b, SocketDirection.Input, new Vec(0, 30), 6);
        var bOut = g.AddSocket(b, SocketDirection.Output, new Vec(100, 30), 6);
        var cIn = g.AddSocket(c, SocketDirection.Input, new Vec(0, 30), 6);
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
