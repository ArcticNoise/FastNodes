using System;
using System.Collections.Generic;
using FastNodes.Core;
using Xunit;

public class TilePlanTests
{
    [Theory]
    [InlineData(true, false, false, true)]
    [InlineData(true, false, true, false)] // tiles shown: drawing would leave a stale bitmap under them
    [InlineData(true, true, false, false)]
    [InlineData(false, false, false, false)]
    public void Single_bitmap_never_draws_under_shown_tiles(bool dirty, bool hold, bool tilesShown, bool expected)
        => Assert.Equal(expected, TilePlan.SingleBitmapMayDraw(dirty, hold, tilesShown));

    [Theory]
    [InlineData(true, false, true, true)]   // visible stale tile: the drag split's old wires, never deferred
    [InlineData(true, true, false, true)]
    [InlineData(true, false, false, false)]
    [InlineData(false, false, true, false)] // margin tiles wait for the budget
    [InlineData(false, true, false, false)]
    public void Visible_stale_tiles_draw_now(bool visible, bool content, bool stale, bool expected)
        => Assert.Equal(expected, TilePlan.MustDrawNow(visible, content, stale));

    [Theory]
    [InlineData(true, true, true)]   // visible hole: a new level with no older level under it draws past the budget
    [InlineData(true, false, false)] // an older level still shows the wires there
    [InlineData(false, true, false)] // margin holes wait
    public void Visible_uncovered_tiles_draw_now(bool visible, bool uncovered, bool expected)
        => Assert.Equal(expected, TilePlan.MustDrawNow(visible, false, false, uncovered));

    [Theory]
    [InlineData(false, false, true)] // a hole while zooming waits for the budget
    [InlineData(true, false, true)]  // stale tiles still never wait
    [InlineData(false, true, true)]  // a content change still draws every visible tile
    public void Zoom_gesture_budgets_holes(bool stale, bool content, bool expectedWhenStaleOrContent)
        => Assert.Equal(stale || content ? expectedWhenStaleOrContent : false, TilePlan.MustDrawNow(true, content, stale, uncovered: true, zooming: true));

    [Theory]
    [InlineData(true, false, 0, true)]
    [InlineData(true, false, 599, true)]
    [InlineData(true, false, 600, false)] // past HoleBudgetFactor budgets the rest waits a frame
    [InlineData(true, true, 0, false)]    // zoom gesture
    [InlineData(false, false, 0, false)]
    public void Holes_draw_past_the_budget_up_to_a_cap_after_a_gesture(bool uncovered, bool zooming, int cost, bool expected)
        => Assert.Equal(expected, TilePlan.HoleDrawsNow(uncovered, zooming, afterGesture: true, cost, 150));

    [Fact]
    public void Holes_without_a_gesture_all_draw_at_once()
        => Assert.True(TilePlan.HoleDrawsNow(uncovered: true, zooming: false, afterGesture: false, cost: 10_000, budget: 150));

    [Fact]
    public void Enumerate_covers_the_area_with_origin_anchored_tiles()
    {
        var keys = new List<TileKey>();
        TilePlan.Enumerate(new Box(-10, 5, 120, 40), 50, keys);
        Assert.Equal(new[] { new TileKey(-1, 0), new TileKey(0, 0), new TileKey(1, 0), new TileKey(2, 0) }, keys);
    }

    [Fact]
    public void Enumerate_an_area_on_tile_edges_takes_no_extra_tile()
    {
        var keys = new List<TileKey>();
        TilePlan.Enumerate(new Box(0, 0, 100, 50), 50, keys);
        Assert.Equal(2, keys.Count);
    }

    [Fact]
    public void Prioritize_puts_visible_tiles_first_nearest_centre_first()
    {
        var keys = new List<TileKey> { new TileKey(5, 0), new TileKey(0, 0), new TileKey(1, 0), new TileKey(-1, 0) };
        TilePlan.Prioritize(keys, new Box(0, 0, 100, 10), 50);
        Assert.Equal(new[] { new TileKey(0, 0), new TileKey(1, 0), new TileKey(-1, 0), new TileKey(5, 0) }, keys);
    }

    [Theory]
    [InlineData(1.0, 1.005, true, 1.0)]
    [InlineData(1.0, 1.2, true, 1.2)]
    [InlineData(1.0, 1.9, false, 1.0)]
    [InlineData(1.0, 2.0, false, 2.0)]
    [InlineData(1.0, 0.6, false, 1.0)]
    [InlineData(1.0, 0.5, false, 0.5)]
    [InlineData(0.0, 0.7, false, 0.7)]
    public void ChooseScale_stretches_mid_gesture_and_sharpens_when_settled(double drawn, double wanted, bool settled, double expected)
        => Assert.Equal(expected, TilePlan.ChooseScale(drawn, wanted, settled));

    [Theory]
    [InlineData(1.0, 0.3, false, 1.0)] // fast zoom-out mid-gesture: the half-drawn level is kept, not restarted
    [InlineData(1.0, 3.9, false, 1.0)]
    [InlineData(1.0, 0.25, false, 1.0)] // Task I: no coarse level mid-gesture; the settle switches
    [InlineData(2.922, 0.484, false, 2.922)]
    [InlineData(1.0, 4.0, false, 1.0)]
    [InlineData(1.0, 0.25, true, 0.25)] // settled: switch to the sharp scale
    public void ChooseScale_keeps_a_building_level_mid_gesture(double drawn, double wanted, bool settled, double expected)
        => Assert.Equal(expected, TilePlan.ChooseScale(drawn, wanted, settled, building: true));

    [Theory]
    [InlineData(0.8, 0.1, true)]  // V's repro: the half-built zoom-out level shows most of the view, the zoom-in patch little
    [InlineData(0.5, 0.5, true)]
    [InlineData(0.2, 1.0, false)] // the older level still covers the view: the half-built one goes
    public void A_scale_change_keeps_the_level_showing_more_of_the_view(double building, double older, bool keep)
        => Assert.Equal(keep, TilePlan.KeepsBuildingLevel(building, older));

    [Fact]
    public void A_tile_is_TilePixels_wide_in_device_pixels()
        => Assert.Equal(TilePlan.TilePixels, TilePlan.WorldSize(1.5) * 1.5, 9);

    [Theory]
    [InlineData(238.3)]
    [InlineData(-3937.135)]
    [InlineData(1262.5)]
    [InlineData(-0.5)]
    [InlineData(7.0)]
    public void SnapOffset_lands_a_tile_edge_on_a_whole_device_pixel(double x)
    {
        double snap = TilePlan.SnapOffset(x);
        Assert.InRange(snap, -0.5, 0.5);
        Assert.Equal(Math.Round(x + snap), x + snap, 9);
    }

    [Fact]
    public void Every_tile_edge_of_a_snapped_level_is_a_whole_device_pixel()
    {
        // Seam repro (Task W, measured): zoom 0.294 at dpi 1.5, offset -3937.135; the joint fell at device x 1262.3.
        double perWorld = 0.294 * 1.5;
        double origin = -3937.135;
        double snap = TilePlan.SnapOffset(origin);
        for (int k = -3; k <= 8; k++)
        {
            double edge = origin + snap + k * TilePlan.WorldSize(perWorld) * perWorld;
            Assert.Equal(Math.Round(edge), edge, 6);
        }
    }
}
