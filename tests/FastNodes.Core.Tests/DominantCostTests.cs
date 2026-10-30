using FastNodes.Demo;
using Xunit;

namespace FastNodes.Core.Tests;

public class DominantCostTests
{
    private static PhaseCost Phase(string name, int frames, double p95, double ui, double other, double canvasMs = 0, double staticMs = 0, double editorMs = 0)
        => new PhaseCost(name, frames, p95, new PhaseCounters { UiCpuMs = ui, OtherCpuMs = other, CanvasLayoutMs = canvasMs, StaticRenderMs = staticMs, EditorFrameMs = editorMs });

    [Theory]
    [InlineData("ablate_nocache_overview_pan", "nocache", "overview_pan")]
    [InlineData("ablate_norigid_closeup_drag_all_nodes", "norigid", "closeup_drag_all_nodes")]
    public void Ablation_names_split_into_removed_part_and_base_phase(string phase, string removed, string basePhase)
    {
        var parsed = DominantCost.ParseAblation(phase);
        Assert.NotNull(parsed);
        Assert.Equal(removed, parsed!.Value.Removed);
        Assert.Equal(basePhase, parsed.Value.Base);
    }

    [Theory]
    [InlineData("overview_pan")]
    [InlineData("ablate_")]
    [InlineData("ablate_nobase")]
    [InlineData("ablate_x_")]
    public void Non_ablations_do_not_parse(string phase) => Assert.Null(DominantCost.ParseAblation(phase));

    [Fact]
    public void Names_the_slowest_phase_its_thread_and_the_biggest_ablation_saving()
    {
        var phases = new[]
        {
            Phase("overview_pan", 100, 20, ui: 200, other: 800),
            Phase("closeup_drag_one_node", 100, 135.5, ui: 300, other: 9000, canvasMs: 10, staticMs: 50, editorMs: 120),
            Phase("ablate_nonodes_overview_pan", 100, 18, ui: 150, other: 700),
            Phase("ablate_noconnections_overview_pan", 100, 9, ui: 150, other: 100),
            Phase("ablate_nolive_closeup_drag_one_node", 100, 300, ui: 900, other: 20000),
        };
        string line = DominantCost.Line("100/1000", phases);
        Assert.StartsWith("DOMINANT 100/1000: slowest closeup_drag_one_node p95=135.5ms, mostly render thread", line, System.StringComparison.Ordinal);
        Assert.Contains("other 90.00ms/frame, ui 3.00ms/frame", line, System.StringComparison.Ordinal);
        Assert.Contains("biggest UI part editor frame other 0.70ms/frame", line, System.StringComparison.Ordinal);
        Assert.Contains("removing noconnections from overview_pan saves 7.50ms cpu/frame (10.00 to 2.50), p95 20.0 to 9.0ms", line, System.StringComparison.Ordinal);
    }

    [Fact]
    public void Without_phases_says_so()
        => Assert.Equal("DOMINANT 500/5000: no measured phases", DominantCost.Line("500/5000", new PhaseCost[0]));

    [Fact]
    public void Csv_row_has_one_value_per_header_column()
    {
        int header = ScenarioReport.CsvHeader.Split(',').Length;
        var row = ScenarioReport.TimingRow("100/1000", true, "load_first_frame", 1, 12.5, 100, new PhaseCounters { StaticCacheWidth = 3840, StaticCacheHeight = 2617, AllocMb = 1.5, Gen2Blocking = 1, NodeSharpMaxMs = 250, GestureCacheRescales = 2 });
        Assert.Equal(header, row.Split(',').Length);
        Assert.EndsWith(",3840,2617,1.500,1,0,250.000,0.000,2", row, System.StringComparison.Ordinal);
    }
}
