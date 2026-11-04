using System;
using Xunit;

namespace FastNodes.Core.Tests;

public class GridLinesFadeTests
{
    // Visual weight of the world line at x: 0 = not drawn, 1 = full minor, 2 = major, as the editor draws it.
    private static double Weight(double x, double zoom)
    {
        double s = GridLines.MinorSpacing(16, 8, zoom);
        double p = s * zoom;
        if (x % (s * 8) == 0)
        {
            return 2;
        }
        if (x % s != 0)
        {
            return 0;
        }
        return GridLines.MinorOpacity(p) * (1 + GridLines.MinorPromotion(p, 8));
    }

    [Theory]
    [InlineData(16)]
    [InlineData(128)]
    [InlineData(1024)]
    [InlineData(48)]
    public void Every_line_changes_continuously_while_zooming_across_level_switches(double x)
    {
        double prev = Weight(x, 4);
        for (double z = 4; z > 0.005; z *= 0.999)
        {
            double w = Weight(x, z);
            Assert.True(System.Math.Abs(w - prev) < 0.02, FormattableString.Invariant($"x={x} zoom={z}: {prev} -> {w}"));
            prev = w;
        }
    }

    [Fact]
    public void Minors_are_invisible_at_the_switch_and_full_well_above_it()
    {
        Assert.Equal(0, GridLines.MinorOpacity(8));
        Assert.Equal(1, GridLines.MinorOpacity(16));
        Assert.Equal(1, GridLines.MinorPromotion(64, 8));
        Assert.Equal(0, GridLines.MinorPromotion(32, 8));
    }
}
