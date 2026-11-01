using FastNodes.Core;
using Xunit;

namespace FastNodes.Core.Tests;

public class FrameTimeStatsTests
{
    [Fact]
    public void Summaries_match_hand_computed_values()
    {
        var s = new FrameTimeStats(100);
        for (int i = 1; i <= 100; i++)
        {
            s.Add(i);
        }
        Assert.Equal(50.5, s.Mean, 9);
        Assert.Equal(50, s.Percentile(50));
        Assert.Equal(95, s.Percentile(95));
        Assert.Equal(100, s.Percentile(100));
        Assert.Equal(1, s.Percentile(0));
        Assert.Equal(100, s.Max);
        Assert.Equal(1000 / 50.5, s.Fps, 9);
        Assert.Contains("p95=95.00", s.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Ring_keeps_only_the_latest_samples()
    {
        var s = new FrameTimeStats(3);
        foreach (var v in new double[] { 100, 1, 2, 3 })
        {
            s.Add(v);
        }
        Assert.Equal(3, s.Count);
        Assert.Equal(4, s.TotalAdded);
        Assert.Equal(3, s.Max);
        Assert.Equal(2, s.Mean, 9);
    }

    [Fact]
    public void Empty_and_reset_report_zero()
    {
        var s = new FrameTimeStats(4);
        Assert.Equal(0, s.Mean);
        Assert.Equal(0, s.Fps);
        Assert.Equal(0, s.Percentile(99));
        s.Add(5);
        s.Reset();
        Assert.Equal(0, s.Count);
        Assert.Equal(0, s.TotalAdded);
    }

    [Fact]
    public void Rejects_bad_input()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new FrameTimeStats(0));
        var s = new FrameTimeStats();
        Assert.Throws<ArgumentOutOfRangeException>(() => s.Add(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => s.Add(double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => s.Percentile(101));
    }
}
