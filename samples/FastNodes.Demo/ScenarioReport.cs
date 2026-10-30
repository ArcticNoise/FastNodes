using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using FastNodes.Core;

namespace FastNodes.Demo
{
    /// <summary>
    /// Every line the scenario writes for the verification script: scenario.log lines and perf.csv rows, plus the perf budgets.
    /// The script parses these, so they are culture-invariant on every machine.
    /// No WPF types here, so the Linux test project compiles this file and checks it under comma-decimal cultures.
    /// </summary>
    public static class ScenarioReport
    {
        public const string CsvHeader =
            "preset,cull,phase,frames,mean_ms,p50_ms,p95_ms,p99_ms,max_ms,fps,conn_layer_mean_ms,conn_layer_p95_ms,drawn_connections,visible_nodes,working_set_mb,"
            + PhaseCounters.CsvColumns;

        /// <summary>Formats a log line with the invariant culture. Taking FormattableString makes that the only option.</summary>
        public static string Line(FormattableString line) => FormattableString.Invariant(line);

        public static string Preset(int nodes, int links) => Line($"{nodes}/{links}");

        public static string PerfRow(string preset, bool cull, string phase, FrameTimeStats frames, FrameTimeStats connectionLayer,
            int drawnConnections, int visibleNodes, long workingSetMb, PhaseCounters? counters = null)
            => string.Join(",", preset, OnOff(cull), phase, I(frames.Count),
                F(frames.Mean), F(frames.Percentile(50)), F(frames.Percentile(95)), F(frames.Percentile(99)), F(frames.Max), F(frames.Fps),
                F(connectionLayer.Mean), F(connectionLayer.Percentile(95)), I(drawnConnections), I(visibleNodes), I(workingSetMb),
                PhaseCounters.Csv(counters));

        /// <summary>A row with a single timing, for example the first frame after a load.</summary>
        public static string TimingRow(string preset, bool cull, string phase, int frames, double ms, long workingSetMb, PhaseCounters? counters = null)
            => string.Join(",", preset, OnOff(cull), phase, I(frames), F(ms), "", "", "", "", "", "", "", "", "", I(workingSetMb), PhaseCounters.Csv(counters));

        public static string PerfLine(string preset, bool cull, string phase, FrameTimeStats frames, FrameTimeStats connectionLayer,
            int drawnConnections, int visibleNodes)
            => Line($"PERF {preset} cull={OnOff(cull)} {phase}: {frames} connLayer mean={connectionLayer.Mean:F2}ms p95={connectionLayer.Percentile(95):F2}ms drawn={drawnConnections} visibleNodes={visibleNodes}");

        public static string OnOff(bool b) => b ? "on" : "off";

        public static string F(double v) => v.ToString("F3", CultureInfo.InvariantCulture);

        internal static string I(long v) => v.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// The one way the scenario names an artifact file. Labels carry presets like "500/5000", and a '/' in a file name is a
    /// directory separator, so every label goes through <see cref="FileName"/>. Windows rules, on every OS, because the files
    /// are written on Windows and the tests run on Linux, where only '/' is invalid.
    /// </summary>
    public static class ArtifactPath
    {
        private const string WindowsInvalid = "<>:\"/\\|?*";

        /// <summary>The label with every character Windows rejects in a file name replaced by '_'. Never empty.</summary>
        public static string FileName(string label)
        {
            var chars = (label ?? "").ToCharArray();
            for (int i = 0; i < chars.Length; i++)
                if (chars[i] < ' ' || WindowsInvalid.Contains(chars[i], StringComparison.Ordinal)) chars[i] = '_';
            // Windows drops trailing dots and spaces, which would silently rename the file.
            int end = chars.Length;
            while (end > 0 && (chars[end - 1] == '.' || chars[end - 1] == ' ')) chars[--end] = '_';
            return chars.Length == 0 ? "_" : new string(chars);
        }

        /// <summary>dir/NN-label.ext with the label sanitized. Creates dir, so a deleted or missing folder cannot fail the write.</summary>
        public static string For(string dir, int index, string label, string extension)
        {
            Directory.CreateDirectory(dir);
            string name = FileName(ScenarioReport.Line($"{index:D2}-{label}{extension}"));
            return Path.Combine(dir, name);
        }
    }

    /// <summary>
    /// What one measured phase cost, split by where the time went. Filled by the WPF scenario, formatted here.
    /// UI CPU is the UI thread; other CPU is every other thread in the process, which is mostly the WPF render thread.
    /// Render ops are Render-priority dispatcher operations: layout, CompositionTarget.Rendering handlers and the UI side of rendering.
    /// </summary>
    public sealed class PhaseCounters
    {
        public const string CsvColumns =
            "wall_ms,ui_cpu_ms,other_cpu_ms,gc0,gc1,gc2,gc_pause_ms,render_ops,render_op_ms,render_op_p95_ms,render_op_max_ms,input_op_ms,"
            + "layout_passes,canvas_measures,canvas_arranges,canvas_layout_ms,direct_arranges,container_arranges,socket_anchor_updates,"
            + "editor_frame_ms,cull_ms,static_renders,live_renders,visibility_changes,cache_mode_changes,zindex_changes,"
            + "containers_prepared,container_prepare_ms,socket_registration_ms,"
            + "static_render_ms,live_render_ms,rigid_renders,rigid_render_ms,rigid_moves,static_geometries,static_cache_w,static_cache_h,"
            + "alloc_mb,gen2_blocking,gen2_background,node_sharp_max_ms,node_soft_at_end_ms,gesture_rescales";

        public double WallMs, UiCpuMs, OtherCpuMs, GcPauseMs, RenderOpMs, RenderOpP95Ms, RenderOpMaxMs, InputOpMs, CanvasLayoutMs, EditorFrameMs, CullMs;
        public double ContainerPrepareMs, SocketRegistrationMs;
        public long ContainersPrepared;
        public long Gc0, Gc1, Gc2, RenderOps, LayoutPasses, CanvasMeasures, CanvasArranges, DirectArranges, ContainerArranges, SocketAnchorUpdates;
        public long StaticRenders, LiveRenders, VisibilityChanges, CacheModeChanges, ZIndexChanges;

        /// <summary>Cache changes on visible nodes, and node bitmap rescales after a zoom settled. Not CSV columns.</summary>
        public long VisibleCacheModeChanges, CacheScaleRefreshes;

        /// <summary>
        /// Node bitmaps re-rendered mid-gesture ahead of a zoom-in, zoom waits that ended with every visible node sharp, the
        /// longest such wait (last zoom step to sharp), and how long nodes had been soft when the phase ended (0 if sharp).
        /// </summary>
        public long GestureCacheRescales, NodeSharpEvents;
        public double NodeSharpMaxMs, NodesSoftAtEndMs;

        /// <summary>UI-thread milliseconds building connection geometry per layer. Rasterizing it happens on the render thread, in other CPU.</summary>
        public double StaticRenderMs, LiveRenderMs, RigidRenderMs;
        public long RigidRenders, RigidMoves;

        /// <summary>Geometries and bitmap size (device px, 0 = vectors) of the last static render in the phase.</summary>
        public long StaticGeometries, StaticCacheWidth, StaticCacheHeight;

        /// <summary>Managed megabytes allocated during the phase, all threads.</summary>
        public double AllocMb;

        /// <summary>1 when at least one gen2 GC of that kind ended during the phase. Blocking ones stop every thread; background ones mostly do not.</summary>
        public long Gen2Blocking, Gen2Background;

        /// <summary>Nodes the phase moves on every drag step (1 for a one-node drag, all nodes for a select-all drag). Not a CSV column.</summary>
        public int MovedNodes;

        /// <summary>Nodes in the editor during the phase, so a full panel arrange can be priced. Not a CSV column.</summary>
        public int NodeCount;

        public static string Csv(PhaseCounters? c)
        {
            if (c == null) return string.Join(",", Enumerable.Repeat("", CsvColumns.Split(',').Length));
            string F(double v) => ScenarioReport.F(v);
            string I(long v) => ScenarioReport.I(v);
            return string.Join(",", F(c.WallMs), F(c.UiCpuMs), F(c.OtherCpuMs), I(c.Gc0), I(c.Gc1), I(c.Gc2), F(c.GcPauseMs),
                I(c.RenderOps), F(c.RenderOpMs), F(c.RenderOpP95Ms), F(c.RenderOpMaxMs), F(c.InputOpMs),
                I(c.LayoutPasses), I(c.CanvasMeasures), I(c.CanvasArranges), F(c.CanvasLayoutMs), I(c.DirectArranges), I(c.ContainerArranges),
                I(c.SocketAnchorUpdates), F(c.EditorFrameMs), F(c.CullMs), I(c.StaticRenders), I(c.LiveRenders), I(c.VisibilityChanges),
                I(c.CacheModeChanges), I(c.ZIndexChanges), I(c.ContainersPrepared), F(c.ContainerPrepareMs), F(c.SocketRegistrationMs),
                F(c.StaticRenderMs), F(c.LiveRenderMs), I(c.RigidRenders), F(c.RigidRenderMs), I(c.RigidMoves),
                I(c.StaticGeometries), I(c.StaticCacheWidth), I(c.StaticCacheHeight),
                F(c.AllocMb), I(c.Gen2Blocking), I(c.Gen2Background), F(c.NodeSharpMaxMs), F(c.NodesSoftAtEndMs), I(c.GestureCacheRescales));
        }

        public string Summary(int frames)
        {
            double perFrame(double v) => frames > 0 ? v / frames : 0;
            return ScenarioReport.Line(
                $"cpu ui={UiCpuMs:F0}ms other={OtherCpuMs:F0}ms wall={WallMs:F0}ms | render ops {RenderOps} p95={RenderOpP95Ms:F2}ms max={RenderOpMaxMs:F2}ms ui-busy/frame={perFrame(RenderOpMs + InputOpMs):F2}ms | layout passes/frame={perFrame(LayoutPasses):F2} canvas measure={CanvasMeasures} arrange={CanvasArranges} ({CanvasLayoutMs:F1}ms) direct={DirectArranges} container={ContainerArranges} anchors={SocketAnchorUpdates} | editor/frame={perFrame(EditorFrameMs):F2}ms cull={CullMs:F1}ms static={StaticRenders} ({StaticRenderMs:F1}ms, {StaticGeometries} geometries, bitmap {StaticCacheWidth}x{StaticCacheHeight}) live={LiveRenders} ({LiveRenderMs:F1}ms) rigid={RigidRenders} ({RigidRenderMs:F1}ms) moved={RigidMoves} vis={VisibilityChanges} cache={CacheModeChanges} z={ZIndexChanges} | node sharp max={NodeSharpMaxMs:F0}ms soft at end={NodesSoftAtEndMs:F0}ms gesture rescales={GestureCacheRescales} | gc {Gc0}/{Gc1}/{Gc2} pause={GcPauseMs:F1}ms alloc={AllocMb:F1}MB gen2 blocking={Gen2Blocking} background={Gen2Background}");
        }
    }

    /// <summary>One measured phase as the dominant-cost summary sees it.</summary>
    public readonly struct PhaseCost
    {
        public PhaseCost(string phase, int frames, double p95Ms, PhaseCounters counters)
        { Phase = phase; Frames = frames; P95Ms = p95Ms; Counters = counters; }
        public string Phase { get; }
        public int Frames { get; }
        public double P95Ms { get; }
        public PhaseCounters Counters { get; }

        public double UiPerFrame => Frames > 0 ? Counters.UiCpuMs / Frames : 0;
        public double OtherPerFrame => Frames > 0 ? Counters.OtherCpuMs / Frames : 0;
        public double CpuPerFrame => UiPerFrame + OtherPerFrame;
    }

    /// <summary>
    /// One line per preset that names where the time goes: the slowest budgeted phase, which thread carries it, the biggest
    /// UI-side part, and the ablation whose removal saved the most CPU per frame against the phase it ablates.
    /// </summary>
    public static class DominantCost
    {
        public const string AblationPrefix = "ablate_";

        /// <summary>"ablate_nocache_overview_pan" is (nocache, overview_pan). Null when the name is not an ablation.</summary>
        public static (string Removed, string Base)? ParseAblation(string phase)
        {
            if (!phase.StartsWith(AblationPrefix, StringComparison.Ordinal)) return null;
            string rest = phase.Substring(AblationPrefix.Length);
            int cut = rest.IndexOf("_", StringComparison.Ordinal);
            if (cut <= 0 || cut == rest.Length - 1) return null;
            return (rest.Substring(0, cut), rest.Substring(cut + 1));
        }

        public static string Line(string preset, IReadOnlyList<PhaseCost> phases)
        {
            var main = phases.Where(p => Array.IndexOf(PerfBudget.FramePhases, p.Phase) >= 0 && p.Frames > 0).ToList();
            if (main.Count == 0) return ScenarioReport.Line($"DOMINANT {preset}: no measured phases");
            var worst = main.OrderByDescending(p => p.P95Ms).First();
            var c = worst.Counters;
            string thread = worst.OtherPerFrame >= worst.UiPerFrame ? "render thread" : "UI thread";
            double perFrame(double v) => v / worst.Frames;
            var uiParts = new (string Name, double Ms)[]
            {
                ("node layout", c.CanvasLayoutMs),
                ("connection geometry", c.StaticRenderMs + c.LiveRenderMs + c.RigidRenderMs),
                ("editor frame other", Math.Max(0, c.EditorFrameMs - c.StaticRenderMs - c.LiveRenderMs - c.RigidRenderMs)),
                ("gc pause", c.GcPauseMs),
            };
            var uiTop = uiParts.OrderByDescending(x => x.Ms).First();

            string ablation = "no ablations";
            double bestSaving = double.NegativeInfinity;
            foreach (var p in phases)
            {
                var parsed = ParseAblation(p.Phase);
                if (parsed == null || p.Frames == 0) continue;
                var baseName = parsed.Value.Base;
                int i = IndexOf(phases, baseName);
                if (i < 0 || phases[i].Frames == 0) continue;
                var b = phases[i];
                double saving = b.CpuPerFrame - p.CpuPerFrame;
                if (saving > bestSaving)
                {
                    bestSaving = saving;
                    ablation = ScenarioReport.Line(
                        $"removing {parsed.Value.Removed} from {baseName} saves {saving:F2}ms cpu/frame ({b.CpuPerFrame:F2} to {p.CpuPerFrame:F2}), p95 {b.P95Ms:F1} to {p.P95Ms:F1}ms");
                }
            }

            return ScenarioReport.Line(
                $"DOMINANT {preset}: slowest {worst.Phase} p95={worst.P95Ms:F1}ms, mostly {thread} (other {worst.OtherPerFrame:F2}ms/frame, ui {worst.UiPerFrame:F2}ms/frame); biggest UI part {uiTop.Name} {perFrame(uiTop.Ms):F2}ms/frame; {ablation}");
        }

        private static int IndexOf(IReadOnlyList<PhaseCost> phases, string name)
        {
            for (int i = 0; i < phases.Count; i++) if (phases[i].Phase == name) return i;
            return -1;
        }
    }

    /// <summary>One budget verdict. The scenario logs it as a BUDGET PASS or BUDGET FAIL check.</summary>
    public readonly struct BudgetResult
    {
        public BudgetResult(string name, bool ok, string detail) { Name = name; Ok = ok; Detail = detail; }
        public string Name { get; }
        public bool Ok { get; }
        public string Detail { get; }
        public override string ToString() => (Ok ? "PASS " : "FAIL ") + Name + " (" + Detail + ")";
    }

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
            if (!cull || Array.IndexOf(FramePhases, phase) < 0) yield break;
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
            if (c == null) yield break;
            if (phase == "overview_zoom")
                yield return new BudgetResult(ScenarioReport.Line($"{preset} {phase} node bitmap rescales<={ZoomRescalesAllowed}"), c.CacheScaleRefreshes <= ZoomRescalesAllowed,
                    ScenarioReport.Line($"rescales={c.CacheScaleRefreshes} visible cache changes={c.VisibleCacheModeChanges}"));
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
            if (c.MovedNodes <= 0) return c.DirectArranges + 4 + full;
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
            if (!cull || !lim.HasValue) yield break;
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
            if (!cull || !lim.HasValue) yield break;
            yield return new BudgetResult(ScenarioReport.Line($"{preset} load realizes every node<={lim.Value:F0}ms"), pending == 0 && ms <= lim.Value,
                ScenarioReport.Line($"{ms:F0}ms, {pending} pending"));
        }
    }
}
