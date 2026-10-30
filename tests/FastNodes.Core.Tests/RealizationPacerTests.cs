using FastNodes.Core;
using Xunit;

namespace FastNodes.Core.Tests;

public class RealizationPacerTests
{
    [Fact]
    public void Fast_frames_grow_the_batch_a_quarter_up_to_the_max()
    {
        var p = new RealizationPacer();
        Assert.Equal(20, p.Next(16.7));
        Assert.Equal(25, p.Next(16.7));
        for (int i = 0; i < 50; i++) p.Next(16.7);
        Assert.Equal(RealizationPacer.MaxBatch, p.Batch);
    }

    [Fact]
    public void A_slow_frame_halves_the_batch_down_to_the_min()
    {
        var p = new RealizationPacer();
        for (int i = 0; i < 10; i++) p.Next(16.7);
        int grown = p.Batch;
        Assert.Equal(grown / 2, p.Next(RealizationPacer.TargetFrameMs + 1));
        for (int i = 0; i < 20; i++) p.Next(500);
        Assert.Equal(RealizationPacer.MinBatch, p.Batch);
    }

    [Fact]
    public void An_unknown_interval_keeps_the_batch_and_reset_restarts_it()
    {
        var p = new RealizationPacer();
        int start = p.Batch;
        Assert.Equal(start, p.Next(0));
        p.Next(10); p.Next(10);
        p.Reset();
        Assert.Equal(start, p.Batch);
    }
}
