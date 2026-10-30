using FastNodes.Core;
using Xunit;

namespace FastNodes.Core.Tests;

public class ViewportTests
{
    [Fact]
    public void World_and_screen_round_trip()
    {
        var v = new Viewport(2.5, new Vec(30, -12));
        var w = new Vec(17, 41);
        Assert.Equal(new Vec(17 * 2.5 + 30, 41 * 2.5 - 12), v.WorldToScreen(w));
        var back = v.ScreenToWorld(v.WorldToScreen(w));
        Assert.Equal(w.X, back.X, 9);
        Assert.Equal(w.Y, back.Y, 9);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void Rejects_non_positive_or_non_finite_zoom(double zoom)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new Viewport(zoom, Vec.Zero));
    }

    [Fact]
    public void Zoom_keeps_the_world_point_under_the_cursor_fixed()
    {
        var v = new Viewport(1, new Vec(100, 50));
        var cursor = new Vec(320, 240);
        var worldBefore = v.ScreenToWorld(cursor);
        var z = v.ZoomAt(cursor, 1.8, 0.1, 4);
        Assert.Equal(1.8, z.Zoom, 9);
        var worldAfter = z.ScreenToWorld(cursor);
        Assert.Equal(worldBefore.X, worldAfter.X, 9);
        Assert.Equal(worldBefore.Y, worldAfter.Y, 9);
    }

    [Fact]
    public void Zoom_is_clamped_and_anchor_still_holds()
    {
        var v = new Viewport(3, Vec.Zero);
        var cursor = new Vec(10, 10);
        var z = v.ZoomAt(cursor, 10, 0.1, 4);
        Assert.Equal(4, z.Zoom);
        Assert.Equal(v.ScreenToWorld(cursor).X, z.ScreenToWorld(cursor).X, 9);
        Assert.Equal(0.1, v.ZoomAt(cursor, 1e-9, 0.1, 4).Zoom);
    }

    [Fact]
    public void Wheel_in_then_out_returns_to_the_start()
    {
        var v = new Viewport(1, new Vec(5, 5));
        var c = new Vec(200, 100);
        var back = v.ZoomAt(c, Viewport.WheelFactor(120), 0.1, 4).ZoomAt(c, Viewport.WheelFactor(-120), 0.1, 4);
        Assert.Equal(v.Zoom, back.Zoom, 9);
        Assert.Equal(v.Offset.X, back.Offset.X, 9);
        Assert.Equal(v.Offset.Y, back.Offset.Y, 9);
        Assert.True(Viewport.WheelFactor(120) > 1);
    }

    [Fact]
    public void Pan_moves_offset_by_screen_delta()
    {
        Assert.Equal(new Vec(15, -5), new Viewport(2, new Vec(5, 5)).PanBy(new Vec(10, -10)).Offset);
    }

    [Fact]
    public void Visible_world_matches_the_screen_corners()
    {
        var v = new Viewport(2, new Vec(100, 40));
        var vis = v.VisibleWorld(800, 600);
        Assert.Equal(v.ScreenToWorld(Vec.Zero), vis.Location);
        Assert.Equal(400, vis.Width);
        Assert.Equal(300, vis.Height);
    }

    [Fact]
    public void Fit_to_centers_content_inside_padding()
    {
        var content = new Box(1000, 1000, 400, 200);
        var v = Viewport.FitTo(content, 800, 600, 50, 0.1, 4);
        Assert.Equal(1.75, v.Zoom, 9);
        var center = v.WorldToScreen(content.Center);
        Assert.Equal(400, center.X, 9);
        Assert.Equal(300, center.Y, 9);
        Assert.Equal(1, Viewport.FitTo(new Box(0, 0, 0, 0), 800, 600, 50, 0.1, 4).Zoom);
        Assert.Equal(4, Viewport.FitTo(new Box(0, 0, 1, 1), 800, 600, 50, 0.1, 4).Zoom);
    }
}
