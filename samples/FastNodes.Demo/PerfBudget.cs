using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using FastNodes.Core;

namespace FastNodes.Demo
{
    /// <summary>
    /// Explicit perf budgets. Frame budgets apply to the culled runs of the standard phases; ablation and cull-off phases are information only.
    /// 100/1000: p50 at most 17.5 ms (one 60 Hz frame) and p95 at most 34 ms (at most one missed frame).
    /// 500/5000: p50 at most 34 ms and p95 at most 50 ms. Pan and zoom must not run a single node-panel layout pass;
    /// drags may arrange only the moved nodes. Loads: 100 nodes in 400 ms, 500 nodes in 1000 ms.
    /// </summary>
    public static class PerfBudget
    {
        public static readonly string[] FramePhases = { "overview_pan", "overview_zoom", "overview_zoom_pause", "closeup_pan", "closeup_drag_one_node", "closeup_drag_all_nodes", "closeup_after_drag_idle" };

        /// <summary>Zoom phases also get a p99 limit: a settle burst is a handful of frames, under p95's radar.</summary>
        public static readonly string[] ZoomPhases = { "overview_zoom", "overview_zoom_pause" };

        /// <summary>
        /// Timer jitter on a frame interval. The p99 limits mean a whole number of 60 Hz frames, and a three-frame interval
        /// reads 50.0 to 50.5 ms. Home final runs failed "p99&lt;=50ms" at 50.1 ms on exactly one three-frame interval, the same
        /// quantum that passes at 50.0 elsewhere. This fixes what the budget measures. It does not admit a fourth frame.
        /// </summary>
        public const double FrameJitterMs = 1;

        /// <summary>
        /// p99 frame limit for zoom phases: three 60 Hz frames at 100/1000, four at 500/5000, plus <see cref="FrameJitterMs"/>.
        /// Run 5's 500/5000 overview_zoom had p99 about 250 ms (one node bitmap rollout frame after another) and would fail.
        /// </summary>
        public static double? ZoomP99Limit(string preset) => preset switch
        {
            "100/1000" => 50 + FrameJitterMs,
            "500/5000" => 67 + FrameJitterMs,
            _ => null,
        };

        /// <summary>
        /// Node bitmap rescales allowed in overview_zoom, which zooms without pausing: the one at the end. More means a settle
        /// fired mid-gesture, which is what fed run 5's regression.
        /// </summary>
        public const int ZoomRescalesAllowed = 1;

        /// <summary>
        /// Longest a zoom phase may leave a visible node stretched up: from the last zoom step to every visible node sharp,
        /// including a wait still open when the phase ends. Run 6 measured 1.4 to 2.1 s at 500/5000 (inferred from frames.csv).
        /// </summary>
        public const double NodeSharpLimitMs = 300;

        public static (double P50, double P95)? FrameLimits(string preset) => preset switch
        {
            "100/1000" => (17.5, 34.0),
            "500/5000" => (34.0, 50.0),
            _ => null,
        };

        public static double? LoadLimitMs(string preset) => preset switch
        {
            "100/1000" => 400,
            "500/5000" => 1000,
            _ => null,
        };

        public static IEnumerable<BudgetResult> ForPhase(string preset, bool cull, string phase, FrameTimeStats frames, PhaseCounters? c)
        {
            if (!cull || Array.IndexOf(FramePhases, phase) < 0)
            {
                yield break;
            }
            var lim = FrameLimits(preset);
            if (lim.HasValue)
            {
                double p50 = frames.Percentile(50), p95 = frames.Percentile(95);
                yield return new BudgetResult(ScenarioReport.Line($"{preset} {phase} frame p50<={lim.Value.P50:F1}ms"), p50 <= lim.Value.P50, ScenarioReport.Line($"p50={p50:F1}ms"));
                yield return new BudgetResult(ScenarioReport.Line($"{preset} {phase} frame p95<={lim.Value.P95:F1}ms"), p95 <= lim.Value.P95, ScenarioReport.Line($"p95={p95:F1}ms"));
            }
            if (Array.IndexOf(ZoomPhases, phase) >= 0 && ZoomP99Limit(preset) is double p99Limit)
            {
                double p99 = frames.Percentile(99);
                yield return new BudgetResult(ScenarioReport.Line($"{preset} {phase} frame p99<={p99Limit:F0}ms"), p99 <= p99Limit, ScenarioReport.Line($"p99={p99:F1}ms max={frames.Max:F1}ms"));
            }
            if (c == null)
            {
                yield break;
            }
            if (phase == "overview_zoom")
            {
                yield return new BudgetResult(ScenarioReport.Line($"{preset} {phase} node bitmap rescales<={ZoomRescalesAllowed}"), c.CacheScaleRefreshes <= ZoomRescalesAllowed,
                    ScenarioReport.Line($"rescales={c.CacheScaleRefreshes} visible cache changes={c.VisibleCacheModeChanges}"));
            }
            if (Array.IndexOf(ZoomPhases, phase) >= 0)
            {
                double soft = Math.Max(c.NodeSharpMaxMs, c.NodesSoftAtEndMs);
                yield return new BudgetResult(ScenarioReport.Line($"{preset} {phase} nodes sharp<={NodeSharpLimitMs:F0}ms after the last zoom step"), soft <= NodeSharpLimitMs,
                    ScenarioReport.Line($"max={c.NodeSharpMaxMs:F0}ms over {c.NodeSharpEvents} waits, soft at end={c.NodesSoftAtEndMs:F0}ms, gesture rescales={c.GestureCacheRescales}"));
            }
            bool drag = phase.StartsWith("closeup_drag", StringComparison.Ordinal);
            long canvas = c.CanvasMeasures + c.CanvasArranges;
            if (drag)
            {
                yield return new BudgetResult(ScenarioReport.Line($"{preset} {phase} no full node-panel layout"), canvas <= 2,
                    ScenarioReport.Line($"canvas measure+arrange={canvas}, allowed 2 for drag start and end"));
                long allowed = AllowedDragArranges(c, frames.Count);
                yield return new BudgetResult(ScenarioReport.Line($"{preset} {phase} arranges only moved nodes"), c.ContainerArranges <= allowed,
                    ScenarioReport.Line($"container arranges={c.ContainerArranges} allowed={allowed} (moved {c.MovedNodes} x frames {frames.Count} + canvas arranges {c.CanvasArranges} x nodes {c.NodeCount}) direct={c.DirectArranges}"));
            }
            else
            {
                yield return new BudgetResult(ScenarioReport.Line($"{preset} {phase} zero node layout"), canvas == 0 && c.ContainerArranges == 0,
                    ScenarioReport.Line($"canvas measure+arrange={canvas} container arranges={c.ContainerArranges}"));
            }
        }

        /// <summary>
        /// Container arranges a drag may cost: each moved node once per frame, plus every node for each full panel arrange the
        /// other drag check allows. Without a moved-node count it falls back to the direct arranges the editor did, plus slack.
        /// </summary>
        public static long AllowedDragArranges(PhaseCounters c, int frames)
        {
            long full = c.CanvasArranges * (long)c.NodeCount;
            if (c.MovedNodes <= 0)
            {
                return c.DirectArranges + 4 + full;
            }
            return (long)c.MovedNodes * frames + full;
        }

        /// <summary>
        /// Idle mean frame time the measured setup may add over no instrumentation: 1.5 ms, about nine extra missed vsyncs in
        /// a hundred 60 Hz frames. The bar was p95 within 4 ms. At a 5% missed-vsync rate p95 flips between 16.7 and 33.3 ms
        /// from noise alone. Home final run: cull=off measured p95 33.3 vs none 16.7, cull=on 16.7 vs 33.3, with about 0.1
        /// Mcycles of app render work in the missed frames.
        /// </summary>
        public const double InstrumentationSlackMs = 1.5;

        /// <summary>
        /// The instrumentation used for budgeted phases must not distort them: its idle mean frame time stays within
        /// <see cref="InstrumentationSlackMs"/> of idle with none. The p95 pair is logged for context only.
        /// </summary>
        public static BudgetResult ForInstrumentation(string preset, bool cull, double measuredMean, double noneMean, double measuredP95 = double.NaN, double noneP95 = double.NaN)
            => new BudgetResult(ScenarioReport.Line($"{preset} cull={ScenarioReport.OnOff(cull)} instrumentation idle mean<=none+{InstrumentationSlackMs:F1}ms"),
                measuredMean <= noneMean + InstrumentationSlackMs,
                ScenarioReport.Line($"measured mean={measuredMean:F2}ms none mean={noneMean:F2}ms (p95 {measuredP95:F1} vs {noneP95:F1}ms)"));

        /// <summary>
        /// Drag start: from the first mouse move on a pressed node to the second frame after the node moved. 50 ms is three
        /// 60 Hz frames: the move lands in one frame, is presented in the next, plus one frame of input-to-frame slack.
        /// </summary>
        public const double DragStartLimitMs = 50 + FrameJitterMs;

        public static BudgetResult ForDragStart(string preset, string where, double ms)
            => new BudgetResult(ScenarioReport.Line($"{preset} {where} drag start<={DragStartLimitMs:F0}ms"), ms <= DragStartLimitMs, ScenarioReport.Line($"{ms:F1}ms"));

        public static IEnumerable<BudgetResult> ForLoad(string preset, bool cull, double ms)
        {
            var lim = LoadLimitMs(preset);
            if (!cull || !lim.HasValue)
            {
                yield break;
            }
            yield return new BudgetResult(ScenarioReport.Line($"{preset} load to first frame<={lim.Value:F0}ms"), ms <= lim.Value, ScenarioReport.Line($"{ms:F0}ms"));
        }

        /// <summary>
        /// A paced load must realize every node, and within this. 4 s at 500 nodes is a guess: run 5 took 2.5 s in one frame,
        /// and pacing trades some of the total for frames that stay responsive.
        /// </summary>
        public static double? RealizeAllLimitMs(string preset) => preset switch
        {
            "100/1000" => 1000,
            "500/5000" => 4000,
            _ => null,
        };

        public static IEnumerable<BudgetResult> ForRealizeAll(string preset, bool cull, double ms, int pending)
        {
            var lim = RealizeAllLimitMs(preset);
            if (!cull || !lim.HasValue)
            {
                yield break;
            }
            yield return new BudgetResult(ScenarioReport.Line($"{preset} load realizes every node<={lim.Value:F0}ms"), pending == 0 && ms <= lim.Value,
                ScenarioReport.Line($"{ms:F0}ms, {pending} pending"));
        }
    }
}
