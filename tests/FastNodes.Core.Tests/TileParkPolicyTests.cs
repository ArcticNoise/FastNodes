using System.Collections.Generic;
using FastNodes.Core;
using Xunit;

public class TileParkPolicyTests
{
    [Fact]
    public void OverviewLevelsAreAlwaysKept()
    {
        Assert.True(TileParkPolicy.ShouldPark(0.1, 0.16, 0, 2000));
        Assert.True(TileParkPolicy.ShouldPark(0.16, 0.16, 0, 2000));
    }

    [Fact]
    public void CheapDetailLevelsAreNotKept()
    {
        Assert.False(TileParkPolicy.ShouldPark(4, 0.16, 300, 2000));
        Assert.True(TileParkPolicy.ShouldPark(4, 0.16, 2000, 2000));
    }

    [Fact]
    public void SettledPickNeedsSameScale()
    {
        var s = new List<double> { 0.1, 4 };
        Assert.Equal(0, TileParkPolicy.Pick(s, 0.1005, settled: true));
        Assert.Equal(-1, TileParkPolicy.Pick(s, 0.12, settled: true));
    }

    [Fact]
    public void GesturePickReachesFourTimesNearestFirst()
    {
        var s = new List<double> { 0.1, 0.3 };
        Assert.Equal(1, TileParkPolicy.Pick(s, 0.25, settled: false));
        Assert.Equal(0, TileParkPolicy.Pick(s, 0.03, settled: false));
        Assert.Equal(-1, TileParkPolicy.Pick(s, 2, settled: false));
    }

    [Fact]
    public void InvalidatedSlotsAreSkipped()
    {
        Assert.Equal(-1, TileParkPolicy.Pick(new List<double> { 0 }, 1, settled: true));
    }

    [Fact]
    public void EvictsOldestByCountThenBudget()
    {
        long mb = 1024 * 1024;
        Assert.Equal(1, TileParkPolicy.EvictCount(new List<long> { mb, mb, mb }, 2, 100 * mb));
        Assert.Equal(1, TileParkPolicy.EvictCount(new List<long> { 200 * mb, 100 * mb, 50 * mb }, 5, 160 * mb));
        Assert.Equal(2, TileParkPolicy.EvictCount(new List<long> { 200 * mb, 100 * mb, 50 * mb }, 5, 100 * mb));
        Assert.Equal(3, TileParkPolicy.EvictCount(new List<long> { mb, mb, mb }, 0, 100 * mb));
        Assert.Equal(0, TileParkPolicy.EvictCount(new List<long>(), 2, 0));
    }

    [Fact]
    public void LevelBytesIsOneMegabytePerTile()
    {
        Assert.Equal(3L * 1024 * 1024, TileParkPolicy.LevelBytes(3));
    }
}
