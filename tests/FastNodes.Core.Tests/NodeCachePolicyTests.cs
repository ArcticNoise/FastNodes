using FastNodes.Core;
using Xunit;

namespace FastNodes.Core.Tests;

public class NodeCachePolicyTests
{
    [Theory]
    [InlineData(false, 100, false)]
    [InlineData(false, 149, false)]
    [InlineData(false, 150, true)]
    [InlineData(true, 150, true)]
    [InlineData(true, 113, true)]
    [InlineData(true, 112, false)]
    public void Caches_from_the_minimum_with_hysteresis_down_to_three_quarters(bool cachedNow, int visible, bool expected)
        => Assert.Equal(expected, NodeCachePolicy.WantCache(true, cachedNow, visible, 1, 2, 150));

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(100)]
    public void Default_caches_any_visible_count(int visible)
        => Assert.True(NodeCachePolicy.WantCache(true, false, visible, 1, 2, NodeCachePolicy.DefaultMinVisible));

    [Fact]
    public void Disabled_or_above_the_max_scale_renders_live_and_zero_min_always_caches()
    {
        Assert.False(NodeCachePolicy.WantCache(false, true, 5000, 1, 2, 150));
        Assert.False(NodeCachePolicy.WantCache(true, true, 5000, 2.01, 2, 150));
        Assert.True(NodeCachePolicy.WantCache(true, false, 1, 1, 2, 0));
    }

    [Theory]
    [InlineData(1.0, 1.0, false)]
    [InlineData(1.0, 1.005, false)]
    [InlineData(1.0, 1.02, true)]   // any real zoom-in: an upscaled bitmap is soft
    [InlineData(1.0, 0.8, false)]   // zoom-out keeps the larger bitmaps
    [InlineData(1.0, 0.61, false)]
    [InlineData(1.0, 0.59, true)]   // far enough out to alias and waste texture
    public void Node_bitmaps_rescale_on_zoom_in_and_only_far_zoom_out(double cached, double target, bool expected)
        => Assert.Equal(expected, NodeCachePolicy.NeedsRescale(cached, target));
}
