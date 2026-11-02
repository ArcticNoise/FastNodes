using System;
using System.Collections.Generic;
using System.Linq;
using FastNodes.Demo;
using Xunit;

namespace FastNodes.Core.Tests;

public class PerfBudgetTests
{
    private static FrameTimeStats Frames(double each, int count = 100, double spike = 0, int spikes = 0)
    {
        var s = new FrameTimeStats(count);
        for (int i = 0; i < count; i++)
        {
            s.Add(i < spikes ? spike : each);
        }
        return s;
    }

    [Fact]
    public void Smooth_pan_without_layout_passes_every_budget()
    {
        var results = PerfBudget.ForPhase("100/1000", true, "overview_pan", Frames(16.7), new PhaseCounters()).ToList();
        Assert.Equal(3, results.Count);
        Assert.All(results, r => Assert.True(r.Ok, r.ToString()));
    }

    [Fact]
    public void One_missed_frame_in_twenty_is_allowed_but_more_is_not()
    {
        Assert.All(PerfBudget.ForPhase("100/1000", true, "closeup_pan", Frames(16.7, 100, 33.4, 5), null), r => Assert.True(r.Ok, r.ToString()));
        var p95 = PerfBudget.ForPhase("100/1000", true, "closeup_pan", Frames(16.7, 100, 50, 6), null).Single(r => r.Name.Contains("p95", StringComparison.Ordinal));
        Assert.False(p95.Ok);
    }

    [Fact]
    public void A_node_panel_layout_pass_during_pan_or_zoom_fails()
    {
        var c = new PhaseCounters { CanvasArranges = 1 };
        Assert.Contains(PerfBudget.ForPhase("100/1000", true, "overview_zoom", Frames(10), c), r => !r.Ok && r.Name.Contains("zero node layout", StringComparison.Ordinal));
    }

    [Fact]
    public void Drag_may_arrange_moved_nodes_but_not_the_whole_panel_each_frame()
    {
        var ok = new PhaseCounters { CanvasArranges = 1, DirectArranges = 120, ContainerArranges = 121 };
        Assert.All(PerfBudget.ForPhase("100/1000", true, "closeup_drag_one_node", Frames(10), ok), r => Assert.True(r.Ok, r.ToString()));
        var bad = new PhaseCounters { CanvasArranges = 120, DirectArranges = 0, ContainerArranges = 12000 };
        Assert.Equal(2, PerfBudget.ForPhase("100/1000", true, "closeup_drag_one_node", Frames(10), bad).Count(r => !r.Ok));
    }

    [Fact]
    public void Drag_all_is_priced_per_moved_node_per_frame()
    {
        // Windows run 2, 100/1000: 100 nodes moved for 136 frames, 11799 arranges. The old check compared against direct arranges + 4 and failed.
        var small = new PhaseCounters { MovedNodes = 100, NodeCount = 100, DirectArranges = 11700, ContainerArranges = 11799 };
        Assert.True(Arranges(PerfBudget.ForPhase("100/1000", true, "closeup_drag_all_nodes", Frames(16, 136), small)).Ok);
        // 500/5000: one allowed panel arrange at drag start adds every node once.
        var large = new PhaseCounters { MovedNodes = 500, NodeCount = 500, CanvasArranges = 1, DirectArranges = 59500, ContainerArranges = 59999 };
        Assert.True(Arranges(PerfBudget.ForPhase("500/5000", true, "closeup_drag_all_nodes", Frames(16, 131), large)).Ok);
        Assert.Equal(500L * 131 + 500, PerfBudget.AllowedDragArranges(large, 131));
    }

    [Fact]
    public void Drag_one_that_arranges_every_node_each_frame_fails()
    {
        var bad = new PhaseCounters { MovedNodes = 1, NodeCount = 100, DirectArranges = 120, ContainerArranges = 12000 };
        Assert.False(Arranges(PerfBudget.ForPhase("100/1000", true, "closeup_drag_one_node", Frames(16, 120), bad)).Ok);
    }

    private static BudgetResult Arranges(IEnumerable<BudgetResult> results)
        => results.Single(r => r.Name.Contains("arranges only moved nodes", StringComparison.Ordinal));

    [Fact]
    public void Cull_off_ablation_and_idle_phases_carry_no_budget()
    {
        Assert.Empty(PerfBudget.ForPhase("100/1000", false, "overview_pan", Frames(200), null));
        Assert.Empty(PerfBudget.ForPhase("100/1000", true, "ablate_nogrid_overview_pan", Frames(200), null));
        Assert.Empty(PerfBudget.ForPhase("100/1000", true, "overview_idle", Frames(200), null));
    }

    [Fact]
    public void Large_graph_has_looser_frame_limits_and_a_one_second_load()
    {
        Assert.All(PerfBudget.ForPhase("500/5000", true, "overview_zoom", Frames(30), null), r => Assert.True(r.Ok, r.ToString()));
        Assert.True(PerfBudget.ForLoad("500/5000", true, 950).Single().Ok);
        Assert.False(PerfBudget.ForLoad("500/5000", true, 19542).Single().Ok);
        Assert.False(PerfBudget.ForLoad("100/1000", true, 1686).Single().Ok);
        Assert.Empty(PerfBudget.ForLoad("500/5000", false, 19542));
    }

    [Fact]
    public void Counter_columns_match_the_header_with_and_without_counters()
    {
        int columns = ScenarioReport.CsvHeader.Split(',').Length;
        var withCounters = ScenarioReport.PerfRow("100/1000", true, "overview_pan", Frames(16), Frames(1), 1, 2, 3, new PhaseCounters { CanvasMeasures = 7, UiCpuMs = 1.5 });
        Assert.Equal(columns, withCounters.Split(',').Length);
        var f = withCounters.Split(',');
        Assert.Equal("7", f[Array.IndexOf(ScenarioReport.CsvHeader.Split(','), "canvas_measures")]);
        Assert.Equal("1.500", f[Array.IndexOf(ScenarioReport.CsvHeader.Split(','), "ui_cpu_ms")]);
        Assert.Equal(columns, ScenarioReport.TimingRow("100/1000", true, "load_first_frame", 1, 5, 3, new PhaseCounters()).Split(',').Length);
    }

    [Fact]
    public void Instrumentation_that_halves_idle_fps_fails()
    {
        // Windows run 5, 100/1000: instrumented idle p95 33.9 ms against 16.9 ms with none.
        Assert.False(PerfBudget.ForInstrumentation("100/1000", true, 19.0, 17.0).Ok);
        Assert.True(PerfBudget.ForInstrumentation("100/1000", true, 18.0, 17.4, 33.3, 16.7).Ok); // home final run cull=off: missed-vsync noise
    }

    [Fact]
    public void Run_5_zoom_at_500_fails_on_p99_and_mid_gesture_rescales()
    {
        // Windows run 5, 500/5000 overview_zoom: 72 frames, 40 of about 250 ms after a mid-gesture settle, 11 rescales.
        var frames = Frames(16.7, 72, 250, 40);
        var c = new PhaseCounters { CacheScaleRefreshes = 11, VisibleCacheModeChanges = 3000 };
        var failed = PerfBudget.ForPhase("500/5000", true, "overview_zoom", frames, c).Where(r => !r.Ok).Select(r => r.Name).ToList();
        Assert.Contains(failed, n => n.Contains("p99", StringComparison.Ordinal));
        Assert.Contains(failed, n => n.Contains("rescales", StringComparison.Ordinal));
    }

    [Fact]
    public void A_short_settle_burst_passes_p95_but_not_p99()
    {
        // 100 frames, 3 of 120 ms: invisible to p95, caught by p99.
        var results = PerfBudget.ForPhase("100/1000", true, "overview_zoom_pause", Frames(16.7, 100, 120, 3), new PhaseCounters()).ToList();
        Assert.True(results.Single(r => r.Name.Contains("p95", StringComparison.Ordinal)).Ok);
        Assert.False(results.Single(r => r.Name.Contains("p99", StringComparison.Ordinal)).Ok);
    }

    [Fact]
    public void A_zoom_with_one_final_rescale_and_smooth_frames_passes()
        => Assert.All(PerfBudget.ForPhase("500/5000", true, "overview_zoom", Frames(16.7, 72), new PhaseCounters { CacheScaleRefreshes = 1 }), r => Assert.True(r.Ok, r.ToString()));

    [Theory]
    [InlineData("500/5000", "overview_zoom_pause")]
    [InlineData("100/1000", "overview_zoom")]
    public void Run_6_node_blur_fails_the_sharp_budget(string preset, string phase)
    {
        // Windows run 6, 500/5000 overview_zoom: nodes stayed stretched 1381 to 2119 ms after the settle refresh.
        var c = new PhaseCounters { CacheScaleRefreshes = 1, NodeSharpEvents = 3, NodeSharpMaxMs = 2119 };
        var r = PerfBudget.ForPhase(preset, true, phase, Frames(16.7, 72), c).Single(x => x.Name.Contains("sharp", StringComparison.Ordinal));
        Assert.False(r.Ok);
    }

    [Fact]
    public void A_wait_still_open_at_phase_end_counts()
    {
        var c = new PhaseCounters { NodeSharpEvents = 2, NodeSharpMaxMs = 120, NodesSoftAtEndMs = 450 };
        Assert.False(PerfBudget.ForPhase("500/5000", true, "overview_zoom", Frames(16.7, 72), c).Single(x => x.Name.Contains("sharp", StringComparison.Ordinal)).Ok);
    }

    [Fact]
    public void Sharp_within_the_budget_passes_and_other_phases_are_not_checked()
    {
        var c = new PhaseCounters { NodeSharpEvents = 4, NodeSharpMaxMs = PerfBudget.NodeSharpLimitMs };
        Assert.True(PerfBudget.ForPhase("500/5000", true, "overview_zoom_pause", Frames(16.7, 72), c).Single(x => x.Name.Contains("sharp", StringComparison.Ordinal)).Ok);
        var slow = new PhaseCounters { NodeSharpMaxMs = 5000 };
        Assert.DoesNotContain(PerfBudget.ForPhase("500/5000", true, "overview_pan", Frames(16.7, 72), slow), x => x.Name.Contains("sharp", StringComparison.Ordinal));
    }

    [Fact]
    public void Zoom_p99_allows_three_frames_with_jitter_but_not_four()
    {
        double lim = PerfBudget.ZoomP99Limit("100/1000")!.Value;
        Assert.True(50.1 <= lim); // home final run: one three-frame interval read 50.1 ms
        Assert.False(66.7 <= lim);
    }
}
