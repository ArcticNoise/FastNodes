using System.Collections.Generic;
using Xunit;

namespace FastNodes.Core.Tests;

public class RotatedPinShapeTests
{
    // A 28 x 16 pin at the origin: centre (14, 8).
    private static readonly Box Pin = new Box(0, 0, 28, 16);

    private static void AssertBox(Box want, Box got)
    {
        Assert.Equal(want.X, got.X, 9);
        Assert.Equal(want.Y, got.Y, 9);
        Assert.Equal(want.Width, got.Width, 9);
        Assert.Equal(want.Height, got.Height, 9);
    }

    [Fact]
    public void Level_bounds_are_the_box()
    {
        Assert.Equal(Pin, RerouteRotation.RotatedBounds(Pin, 0));
        Assert.Equal(Pin, RerouteRotation.RotatedBounds(Pin, 360));
    }

    [Fact]
    public void Quarter_turn_swaps_width_and_height_about_the_centre()
    {
        AssertBox(new Box(6, -6, 16, 28), RerouteRotation.RotatedBounds(Pin, 90));
        AssertBox(new Box(6, -6, 16, 28), RerouteRotation.RotatedBounds(Pin, 270));
        AssertBox(Pin, RerouteRotation.RotatedBounds(Pin, 180));
    }

    [Fact]
    public void Bounds_at_45_hold_every_turned_corner_tightly()
    {
        var b = RerouteRotation.RotatedBounds(Pin, 45);
        double side = (28 + 16) / System.Math.Sqrt(2);
        AssertBox(new Box(14 - side / 2, 8 - side / 2, side, side), b);
        foreach (var k in RerouteRotation.Corners(Pin, 45))
        {
            Assert.True(b.Inflate(1e-9).Contains(k));
        }
    }

    [Fact]
    public void Contains_follows_the_turned_shape()
    {
        // Above the level pin but inside the upright one, and the reverse.
        var top = new Vec(14, -4);
        var end = new Vec(2, 8);
        Assert.False(RerouteRotation.Contains(Pin, 0, top));
        Assert.True(RerouteRotation.Contains(Pin, 90, top));
        Assert.True(RerouteRotation.Contains(Pin, 0, end));
        Assert.False(RerouteRotation.Contains(Pin, 90, end));
    }

    [Fact]
    public void Intersects_rejects_an_area_in_the_empty_corner_of_the_bounds()
    {
        var bounds = RerouteRotation.RotatedBounds(Pin, 45);
        var corner = new Box(bounds.X, bounds.Y, 3, 3);
        Assert.True(bounds.Intersects(corner));
        Assert.False(RerouteRotation.Intersects(Pin, 45, corner));
        Assert.True(RerouteRotation.Intersects(Pin, 45, new Box(12, 6, 4, 4)));
        Assert.True(RerouteRotation.Intersects(Pin, 90, new Box(13, -5, 2, 2)));
        Assert.False(RerouteRotation.Intersects(Pin, 90, new Box(0, 7, 2, 2)));
    }

    [Fact]
    public void Graph_hit_test_and_marquee_use_the_turned_pin()
    {
        var g = new Graph();
        var n = g.AddNode(Pin);
        g.SetNodeAngle(n, 90);
        Assert.Equal(90, g.GetNodeAngle(n));
        Assert.Equal(EHitKind.Node, g.HitTest(new Vec(14, -4), 0).Kind);
        Assert.NotEqual(EHitKind.Node, g.HitTest(new Vec(2, 8), 0).Kind);

        var hits = new List<NodeId>();
        g.QueryNodes(new Box(13, -5, 2, 2), hits);
        Assert.Equal(new[] { n }, hits);
        hits.Clear();
        g.QueryNodes(new Box(0, 7, 2, 2), hits);
        Assert.Empty(hits);

        g.SetNodeAngle(n, 0);
        g.QueryNodes(new Box(0, 7, 2, 2), hits);
        Assert.Equal(new[] { n }, hits);
    }

    [Fact]
    public void Moving_a_turned_pin_keeps_its_turned_index_bounds()
    {
        var g = new Graph();
        var n = g.AddNode(Pin);
        g.SetNodeAngle(n, 90);
        g.MoveNode(n, new Vec(100, 100));
        var hits = new List<NodeId>();
        g.QueryNodes(new Box(113, 95, 2, 2), hits);
        Assert.Equal(new[] { n }, hits);
        Assert.Equal(EHitKind.Node, g.HitTest(new Vec(114, 96), 0).Kind);
    }
}
