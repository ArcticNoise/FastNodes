using Xunit;

namespace FastNodes.Core.Tests;

public class RerouteRotationTests
{
    [Theory]
    [InlineData(0, 1, 15)]
    [InlineData(0, -1, 345)]
    [InlineData(345, 1, 0)]
    [InlineData(90, -6, 0)]
    [InlineData(14, 0, 15)]
    [InlineData(0, 24, 0)]
    public void Rotate_steps_by_15_degrees_both_ways_and_wraps(double from, int steps, double want) =>
        Assert.Equal(want, RerouteRotation.Rotate(from, steps), 9);

    [Fact]
    public void Output_heading_is_exact_at_quarter_turns()
    {
        Assert.Equal(new Vec(1, 0), RerouteRotation.OutputHeading(0));
        Assert.Equal(new Vec(0, 1), RerouteRotation.OutputHeading(90));
        Assert.Equal(new Vec(-1, 0), RerouteRotation.OutputHeading(180));
    }

    [Fact]
    public void Zero_headings_give_the_default_curve()
    {
        var s = new Vec(0, 0);
        var t = new Vec(300, 80);
        var a = CubicBezier.Connection(s, t, 0.5);
        var b = CubicBezier.Connection(s, Vec.Zero, t, Vec.Zero, 0.5);
        Assert.Equal(a.P1, b.P1);
        Assert.Equal(a.P2, b.P2);
    }

    [Fact]
    public void A_rotated_socket_heading_bends_its_wire_out_along_that_direction()
    {
        var g = new Graph();
        var pin = g.AddNode(new Box(0, 0, 28, 16));
        var far = g.AddNode(new Box(300, 200, 100, 60));
        var pinOut = g.AddSocket(pin, ESocketDirection.Output, new Vec(28, 8), 5);
        var farIn = g.AddSocket(far, ESocketDirection.Input, new Vec(0, 30), 6);
        var c = g.Connect(pinOut, farIn);
        var flat = g.GetCurve(c);
        Assert.Equal(flat.P0.Y, flat.P1.Y);
        Assert.True(flat.P1.X > flat.P0.X);

        g.SetSocketHeading(pinOut, RerouteRotation.OutputHeading(90));
        var down = g.GetCurve(c);
        Assert.Equal(down.P0.X, down.P1.X, 9);
        Assert.True(down.P1.Y > down.P0.Y);
        Assert.Equal(new Vec(0, 1), g.GetSocketHeading(pinOut));
    }
}
