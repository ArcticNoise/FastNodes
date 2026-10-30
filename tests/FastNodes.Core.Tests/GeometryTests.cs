using FastNodes.Core;
using Xunit;

namespace FastNodes.Core.Tests;

public class GeometryTests
{
    [Fact]
    public void Box_normalizes_negative_size_to_zero()
    {
        var b = new Box(10, 10, -5, -1);
        Assert.Equal(0, b.Width);
        Assert.Equal(0, b.Height);
    }

    [Fact]
    public void Box_from_corners_is_order_independent()
    {
        Assert.Equal(new Box(1, 2, 3, 4), Box.FromCorners(new Vec(4, 6), new Vec(1, 2)));
    }

    [Theory]
    [InlineData(0, 0, true)]
    [InlineData(10, 10, true)]
    [InlineData(10.01, 5, false)]
    [InlineData(-0.01, 5, false)]
    public void Box_contains_is_edge_inclusive(double x, double y, bool expected)
    {
        Assert.Equal(expected, new Box(0, 0, 10, 10).Contains(new Vec(x, y)));
    }

    [Fact]
    public void Box_intersection_touching_edges_counts()
    {
        var a = new Box(0, 0, 10, 10);
        Assert.True(a.Intersects(new Box(10, 10, 5, 5)));
        Assert.False(a.Intersects(new Box(10.5, 0, 5, 5)));
        Assert.True(a.ContainsBox(new Box(1, 1, 2, 2)));
        Assert.False(a.ContainsBox(new Box(9, 9, 2, 2)));
    }

    [Fact]
    public void Box_union_and_inflate()
    {
        Assert.Equal(new Box(-1, 0, 11, 20), new Box(0, 0, 10, 10).Union(new Box(-1, 5, 2, 15)));
        Assert.Equal(new Box(-2, -2, 14, 14), new Box(0, 0, 10, 10).Inflate(2));
        Assert.Equal(new Vec(5, 5), new Box(0, 0, 10, 10).Center);
    }

    [Fact]
    public void Vec_arithmetic()
    {
        var v = new Vec(3, 4);
        Assert.Equal(5, v.Length);
        Assert.Equal(new Vec(6, 8), v * 2);
        Assert.Equal(new Vec(1.5, 2), v / 2);
        Assert.Equal(new Vec(2, 2), v - new Vec(1, 2));
        Assert.True(v != Vec.Zero);
    }

    [Fact]
    public void Value_equality_and_hash_agree()
    {
        Assert.Equal(new Vec(1, 2).GetHashCode(), new Vec(1, 2).GetHashCode());
        Assert.Equal(new Box(1, 2, 3, 4).GetHashCode(), new Box(1, 2, 3, 4).GetHashCode());
        Assert.True(new Box(1, 2, 3, 4).Equals((object)new Box(1, 2, 3, 4)));
        Assert.False(new Vec(1, 2).Equals("x"));
    }
}
