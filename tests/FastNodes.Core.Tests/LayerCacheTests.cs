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
