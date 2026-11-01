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
