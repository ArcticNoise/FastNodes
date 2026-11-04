using Xunit;

namespace FastNodes.Core.Tests;

public class GridLinesTests
{
    [Theory]
    [InlineData(16, 8, 1, 16)]      // 16 px on screen: base
    [InlineData(16, 8, 4, 16)]      // zoomed in: never subdivides
    [InlineData(16, 8, 0.25, 128)]  // 4 px would be too fine: the majors become minors
    [InlineData(16, 8, 0.01, 1024)] // 0.16 px -> 1.28 -> 10.24 px
    [InlineData(16, 1, 0.25, 32)]   // majorEvery < 2 still folds by 2
    public void Minor_spacing_folds_by_major_every_to_stay_readable(double b, int every, double zoom, double expected)
    {
        Assert.Equal(expected, GridLines.MinorSpacing(b, every, zoom));
    }

    [Fact]
    public void No_grid_for_zero_or_bad_input()
    {
        Assert.Equal(0, GridLines.MinorSpacing(0, 8, 1));
        Assert.Equal(0, GridLines.MinorSpacing(16, 8, 0));
        Assert.Equal(0, GridLines.MinorSpacing(double.NaN, 8, 1));
    }
}
