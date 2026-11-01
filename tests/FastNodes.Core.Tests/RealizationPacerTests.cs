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
        for (int i = 0; i < 50; i++)
        {
            p.Next(16.7);
        }
        Assert.Equal(RealizationPacer.MaxBatch, p.Batch);
    }

    [Fact]
    public void A_slow_frame_halves_the_batch_down_to_the_min()
    {
        var p = new RealizationPacer();
        for (int i = 0; i < 10; i++)
        {
            p.Next(16.7);
        }
        int grown = p.Batch;
        Assert.Equal(grown / 2, p.Next(RealizationPacer.TargetFrameMs + 1));
        for (int i = 0; i < 20; i++)
        {
            p.Next(500);
        }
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

    [Fact]
    public void A_paced_load_draws_wires_once_for_the_view_and_once_at_the_end()
    {
        // Frames of a 500-node load: (pending, waiting in view). Wires must draw exactly at the marked frames.
        var frames = new (int pending, int inView)[] { (436, 40), (420, 24), (404, 8), (390, 0), (300, 0), (150, 0), (0, 0) };
        bool drawn = false;
        var drawsAt = new System.Collections.Generic.List<int>();
        for (int f = 0; f < frames.Length; f++)
        {
            if (RealizationPacer.HoldWires(frames[f].pending, frames[f].inView, drawn))
            {
                continue;
            }
            drawsAt.Add(f);
            if (frames[f].pending > 0)
            {
                drawn = true;
            }
        }
        Assert.Equal(new[] { 3, 6 }, drawsAt);
    }

    [Fact]
    public void Wires_never_wait_without_a_load() => Assert.False(RealizationPacer.HoldWires(0, 0, true));
}
