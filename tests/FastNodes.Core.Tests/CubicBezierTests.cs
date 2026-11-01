using FastNodes.Core;
using Xunit;

namespace FastNodes.Core.Tests;

public class CubicBezierTests
{
    [Fact]
    public void Connection_curve_starts_and_ends_on_the_sockets()
    {
        var c = CubicBezier.Connection(new Vec(0, 0), new Vec(200, 100));
        Assert.Equal(new Vec(0, 0), c.PointAt(0));
        Assert.Equal(new Vec(200, 100), c.PointAt(1));
    }

    [Fact]
    public void Connection_curve_leaves_horizontally_rightward_and_enters_from_left()
    {
        var c = CubicBezier.Connection(new Vec(0, 0), new Vec(200, 100));
        Assert.Equal(0, c.P1.Y);
        Assert.True(c.P1.X > c.P0.X);
        Assert.Equal(100, c.P2.Y);
        Assert.True(c.P2.X < c.P3.X);
    }

    [Fact]
    public void Backward_link_keeps_a_minimum_tangent_so_it_loops()
    {
        var c = CubicBezier.Connection(new Vec(100, 0), new Vec(100, 50), curvature: 0.5, minTangent: 40);
        Assert.Equal(140, c.P1.X);
        Assert.Equal(60, c.P2.X);
    }

    [Fact]
    public void Bounds_contain_every_sampled_point()
    {
        var c = CubicBezier.Connection(new Vec(300, 40), new Vec(-50, 260));
        var b = c.Bounds;
        for (int i = 0; i <= 100; i++)
        {
            Assert.True(b.Contains(c.PointAt(i / 100.0)), FormattableString.Invariant($"t={i / 100.0}"));
        }
    }

    [Fact]
    public void Hit_test_accepts_points_on_the_curve_and_rejects_far_points()
    {
        var c = CubicBezier.Connection(new Vec(0, 0), new Vec(400, 200));
        Assert.True(c.HitTest(c.PointAt(0.37), 1));
        Assert.True(c.HitTest(c.PointAt(0.5) + new Vec(0, 3), 4));
        Assert.False(c.HitTest(c.PointAt(0.5) + new Vec(0, 30), 4));
        Assert.False(c.HitTest(new Vec(-500, -500), 4));
    }

    [Fact]
    public void Straight_horizontal_distance_is_exact()
    {
        var c = new CubicBezier(new Vec(0, 0), new Vec(10, 0), new Vec(20, 0), new Vec(30, 0));
        Assert.Equal(25, c.DistanceSquaredTo(new Vec(15, 5)), 6);
        Assert.Equal(16, c.DistanceSquaredTo(new Vec(-4, 0)), 6);
    }

    [Fact]
    public void Degenerate_segment_distance_is_point_distance()
    {
        Assert.Equal(25, CubicBezier.SegmentDistanceSquared(new Vec(3, 4), Vec.Zero, Vec.Zero));
    }
}
