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

public class NodeSharpenTests
{
    [Theory]
    [InlineData(1.0, 1.005, 2.0, null)]  // within RescaleUp: keep
    [InlineData(1.0, 0.7, 2.0, null)]    // zoom-out waits for the settle
    [InlineData(1.0, 1.2, 2.0, 1.8)]     // leads the zoom by 1.5x
    [InlineData(1.0, 1.5, 2.0, 2.0)]     // capped at the max cache scale
    [InlineData(2.0, 2.0, 2.0, null)]
    public void A_zoom_in_mid_gesture_re_renders_ahead_of_the_zoom(double cached, double target, double max, double? expected)
        => Assert.Equal(expected, NodeCachePolicy.GestureRescale(cached, target, max));

    [Theory]
    [InlineData(1.2)]  // one wheel notch
    [InlineData(1.1)]
    [InlineData(1.44)] // two notches between frames
    public void A_steady_zoom_in_stays_sharp_after_each_rollout_and_leaves_the_settle_nothing_to_re_render(double perStep)
    {
        double cached = 1.0, target = 1.0;
        int rescales = 0;
        while (target * perStep <= 2.0)
        {
            target = Math.Round(target * perStep, 2);
            // The step shows the old bitmap stretched by at most one step until the rollout lands.
            Assert.True(target / cached <= perStep * NodeCachePolicy.RescaleUp);
            if (NodeCachePolicy.GestureRescale(cached, target, 2.0) is double s) { cached = s; rescales++; }
            Assert.True(NodeCachePolicy.IsSharp(cached, target));
        }
        Assert.False(NodeCachePolicy.NeedsRescale(cached, target));
        Assert.InRange(rescales, 1, 2); // 1.0 to 2.0 is under two 1.5x leads
    }

    [Fact]
    public void Live_nodes_and_shrunk_bitmaps_are_sharp_stretched_ones_are_not()
    {
        Assert.True(NodeCachePolicy.IsSharp(null, 3));
        Assert.True(NodeCachePolicy.IsSharp(1.5, 1.0));
        Assert.True(NodeCachePolicy.IsSharp(1.0, 1.01));
        Assert.False(NodeCachePolicy.IsSharp(1.0, 1.2));
    }

    [Fact]
    public void Sharp_clock_times_from_the_last_step_to_the_first_all_sharp_pass()
    {
        var c = new NodeSharpClock();
        Assert.Null(c.Frame(0, true)); // no step yet
        c.Step(100);
        Assert.Null(c.Frame(117, false));
        c.Step(167); // a later step restarts it
        Assert.Null(c.Frame(184, false));
        Assert.Equal(250, c.Frame(417, true));
        Assert.False(c.Waiting);
        Assert.Null(c.Frame(434, true)); // reported once
    }

    [Fact]
    public void At_16_a_frame_150_stale_visible_nodes_are_sharp_within_the_300_ms_budget_at_60_hz()
    {
        // The settle-to-sharp arithmetic the budget rests on: frames to roll out, times one 60 Hz frame.
        int frames = (150 + NodeCachePolicy.DefaultChangesPerFrame - 1) / NodeCachePolicy.DefaultChangesPerFrame;
        Assert.Equal(10, frames);
        Assert.True(frames * 16.7 <= 300 / 1.5, "rollout leaves half the budget for the frame that shows the step");
    }

}

public class RolloutBudgetTests
{
    [Theory]
    [InlineData(16, 0, 16)]
    [InlineData(16, 150, 16)]
    [InlineData(16, 360, 30)]
    [InlineData(4, 500, 42)]
    public void Changes_this_frame(int perFrame, int visible, int expected)
        => Assert.Equal(expected, NodeCachePolicy.ChangesThisFrame(perFrame, visible));

    [Theory]
    [InlineData(150)]
    [InlineData(360)]
    [InlineData(500)]
    public void Any_rollout_fits_the_sharp_budget_at_60_hz(int visible)
    {
        int per = NodeCachePolicy.ChangesThisFrame(NodeCachePolicy.DefaultChangesPerFrame, visible);
        int frames = (visible + per - 1) / per;
        Assert.True(frames <= NodeCachePolicy.RolloutFrames);
        Assert.True(frames * 16.7 <= 300 * 0.7, "rollout leaves time for the frame that shows the step");
    }
}
