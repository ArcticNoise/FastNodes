using FastNodes.Core;
using Xunit;

namespace FastNodes.Core.Tests;

public class SettleClockTests
{
    [Fact]
    public void Settles_once_the_delay_has_passed_after_the_step_was_shown()
    {
        var c = new SettleClock(250);
        c.Step(0);
        Assert.True(c.Settling);
        Assert.False(c.TrySettle(1000)); // frames still pending: nothing has been shown yet
        c.Frame(10);
        c.Frame(27);
        Assert.False(c.WaitingForFrames);
        Assert.Equal(150, c.Remaining(127), 6);
        Assert.False(c.TrySettle(276));
        Assert.True(c.TrySettle(277));
        Assert.False(c.Settling);
        Assert.False(c.TrySettle(500));
    }

    [Fact]
    public void A_slow_frame_mid_gesture_does_not_settle_before_the_next_notch()
    {
        // Run 3: notches 4 frames apart. One 200 ms frame plus three 17 ms frames is 251 ms between notch inputs, which is
        // over a 250 ms delay counted from the input. Counted from the shown frame, the next notch arrives well inside it.
        var c = new SettleClock(250);
        double t = 0;
        c.Step(t);
        c.Frame(t += 17);
        c.Frame(t += 200); // the slow frame ends at 217 and restarts the countdown
        t += 17 * 3;
        Assert.False(c.TrySettle(t));
        c.Step(t);
        Assert.True(c.Settling);
    }

    [Fact]
    public void Frames_without_a_recent_step_do_not_extend_the_wait()
    {
        var c = new SettleClock(250);
        c.Step(0);
        c.Frame(16);
        c.Frame(32);
        c.Frame(200);
        Assert.True(c.TrySettle(282));
        c.Reset();
        Assert.False(c.Settling);
        Assert.Equal(0, c.Remaining(0));
    }
}

public class NodeCachePolicyTests
{
    [Theory]
    [InlineData(false, 100, false)]
    [InlineData(false, 149, false)]
    [InlineData(false, 150, true)]
    [InlineData(true, 150, true)]
    [InlineData(true, 113, true)]
    [InlineData(true, 112, false)]
    public void Caches_from_150_visible_nodes_with_hysteresis_down_to_three_quarters(bool cachedNow, int visible, bool expected)
        => Assert.Equal(expected, NodeCachePolicy.WantCache(true, cachedNow, visible, 1, 2, NodeCachePolicy.DefaultMinVisible));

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
