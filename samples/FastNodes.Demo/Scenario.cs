using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using FastNodes.Core;

namespace FastNodes.Demo
{
    /// <summary>
    /// Scripted end-to-end run driven by real OS input (SetCursorPos, mouse_event, keybd_event).
    /// WPF synthesizes positions from the real mouse device, so this goes through the same path as a user.
    /// Every step asserts an observable outcome and logs PASS or FAIL. Exit code 0 means every check passed.
    /// </summary>
    public sealed partial class Scenario
    {
        private readonly MainWindow _w;
        private readonly MainViewModel _vm;
        private readonly string _dir;
        private readonly NodeGraphView _ed;
        private readonly StringBuilder _log = new StringBuilder();
        private readonly List<string> _perfRows = new List<string>();
        private readonly List<PhaseCost> _costs = new List<PhaseCost>();
        private readonly PhaseProbe _probe;
        private LoadTimeline? _timeline;
        private readonly bool _video;
        private int _failures;
        private int _budgetFailures;
        private int _shot;

        /// <param name="video">Short run for the screen recording: no ablations, no cull-off runs, no load breakdown.</param>
        public Scenario(MainWindow window, MainViewModel vm, string outDir, bool video = false)
        {
            _video = video;
            _probe = new PhaseProbe(window.Editor);
            _w = window;
            _vm = vm;
            _dir = Path.GetFullPath(outDir);
            _ed = window.Editor;
            Directory.CreateDirectory(_dir);
            _perfRows.Add(ScenarioReport.CsvHeader);
        }

        /// <summary>Takes FormattableString, not string, so every number in the log is formatted with the invariant culture.</summary>
        public void Log(FormattableString line)
        {
            string text = ScenarioReport.Line(line);
            string stamped = DateTime.Now.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture) + " " + text;
            _log.AppendLine(stamped);
            Console.WriteLine(stamped);
        }

        public void Flush()
        {
            File.WriteAllText(Path.Combine(_dir, "scenario.log"), _log.ToString());
            File.WriteAllLines(Path.Combine(_dir, "perf.csv"), _perfRows);
            if (_frameRows.Count > 1)
            {
                File.WriteAllLines(Path.Combine(_dir, "frames.csv"), _frameRows);
            }
        }

        public async Task<int> RunAsync()
        {
            Log($"FastNodes scenario. OS {Environment.OSVersion}. .NET {Environment.Version}. Render tier {RenderCapability.Tier >> 16}.");
            Log($"WINDOW {_w.ActualWidth:F0}x{_w.ActualHeight:F0} dip state={_w.WindowState} cache_nodes={ScenarioReport.OnOff(_ed.CacheNodes)} cache_min_visible={_ed.NodeCacheMinVisible}");
            Native.SetForegroundWindow(new WindowInteropHelper(_w).Handle);
            await Frames(30);
            Log($"Editor size {_ed.ActualWidth:F0}x{_ed.ActualHeight:F0} DIP. DPI scale {Dpi():F2}. Mode {(_video ? "video" : "measure")}.");
            bool rdpHw = AppContext.TryGetSwitch("Switch.System.Windows.Media.EnableHardwareAccelerationInRdp", out bool v) && v;
            Log($"RENDER remote session={SystemParameters.IsRemoteSession} rdp-hw-switch={rdpHw} tier={RenderCapability.Tier >> 16} process-render-mode={RenderOptions.ProcessRenderMode} cpus={Environment.ProcessorCount}");
            if (SystemParameters.IsRemoteSession && !rdpHw)
            {
                Log($"WARN remote desktop session without the hardware switch: WPF renders in software, so frame times measure the CPU rasterizer.");
            }

            LogMonitors("start");
            // Quick loops go straight to 500/5000 with culling on.
            bool quick = Environment.GetEnvironmentVariable("FASTNODES_ZOOMFX_ONLY") == "1" || Environment.GetEnvironmentVariable("FASTNODES_DRAGSTART_ONLY") == "1" || Environment.GetEnvironmentVariable("FASTNODES_GHOST_ONLY") == "1";
            if (Environment.GetEnvironmentVariable("FASTNODES_GHOST_ONLY") == "1")
            {
                _vm.LoadShowcase();
                await Frames(20);
                _ed.FitToContent(120);
                await Frames(30);
                await GhostCheck("showcase");
                return 0; // ghost runs skip the 500/5000 load benchmark (nodes-only load, clear, reload)
            }
            if (quick)
            {
                await StressRun(500, 5000, true);
                return 0;
            }
            await InteractionChecks();

            foreach (var (n, l) in new[] { (100, 1000), (500, 5000) })
            {
                foreach (bool cull in _video ? new[] { true } : new[] { true, false })
                {
                    await StressRun(n, l, cull);
                }
            }

            int checks = _failures - _budgetFailures;
            if (_video)
            {
                Log($"BUDGETS not evaluated in the video pass; see the measure pass");
            }
            else
            {
                Log($"BUDGETS {(_budgetFailures == 0 ? "PASS" : "FAIL")} ({_budgetFailures} over budget)");
            }
            LogMonitors("end");
            if (_failures == 0)
            {
                Log($"RESULT PASS");
            }
            else
            {
                Log($"RESULT FAIL ({checks} failed checks, {_budgetFailures} failed budgets)");
            }
            return _failures == 0 ? 0 : 1;
        }

        // ---------------- interaction checks on the showcase graph ----------------

        private async Task InteractionChecks()
        {
            _vm.LoadShowcase();
            await Frames(20);
            _ed.FitToContent(120);
            await Frames(20);
            await Shot("showcase");

            var a = _vm.NumberA!; var math = _vm.Math!; var color = _vm.Color!; var note = _vm.Note!;

            // Connect by dragging NumberA.Value to Color.G.
            int before = _vm.Connections.Count;
            await DragLeft(SocketScreen(a.Output), SocketScreen(color.G), 25, midShot: "connecting");
            Check($"connect by dragging output to input", _vm.Connections.Count == before + 1 && _vm.Connections.Any(c => c.Source == a.Output && c.Target == color.G));
            await Shot("connected");

            // Type rule: Color output into a Number input is rejected through ConnectCommand.CanExecute.
            before = _vm.Connections.Count;
            await DragLeft(SocketScreen(color.Output), SocketScreen(math.A), 20, midShot: "rejected-drop");
            Check($"type rule rejects color to number", _vm.Connections.Count == before);

            // Disconnect with Alt+click on the input socket.
            before = _vm.Connections.Count;
            await AltClick(SocketScreen(color.G));
            Check($"alt+click socket disconnects", _vm.Connections.Count == before - 1 && !_vm.Connections.Any(c => c.Target == color.G));
            await Shot("disconnected");

            // Move a node by dragging its header.
            var p0 = note.Position;
            var header = WorldToDevice(new Point(note.Position.X + 30, note.Position.Y + 12));
            await DragLeft(header, new Point(header.X + 160, header.Y + 90), 20);
            double z = _ed.Zoom * Dpi();
            var moved = note.Position - p0;
            Check($"drag node header moves node (moved {moved.X:F0},{moved.Y:F0} world)", Math.Abs(moved.X - 160 / z) < 3 && Math.Abs(moved.Y - 90 / z) < 3);
            await Shot("node-moved");

            // Rubber band around the two number nodes. The band is built from their on-screen rectangles, and must start on empty canvas.
            var b = _vm.NumberB!;
            var band = BandAround(a, b, out var bandFrom, out var bandTo, out var expected);
            if (band == null)
            {
                Check($"rubber band precondition: no empty-canvas corner around the number nodes", false);
            }
            else
            {
                Log($"BAND from {bandFrom.X:F0},{bandFrom.Y:F0} to {bandTo.X:F0},{bandTo.Y:F0} device px; nodes the band touches: {expected.Count}");
                await DragLeft(bandFrom, bandTo, 15, midShot: "rubber-band");
                var selected = _vm.Nodes.Where(n => n.IsSelected).ToList();
                Check($"rubber band selects number nodes ({selected.Count} selected)",
                    selected.Contains(a) && selected.Contains(b) && selected.All(expected.Contains));
            }

            // Group drag moves both selected nodes. Select them explicitly so this check does not depend on the rubber band.
            Select(a, b);
            await Frames(3);
            var a0 = a.Position; var b0 = b.Position;
            var aHeader = WorldToDevice(new Point(a.Position.X + 30, a.Position.Y + 12));
            await DragLeft(aHeader, new Point(aHeader.X + 40, aHeader.Y + 60), 15);
            Check($"group drag moves the whole selection", a.Position != a0 && ((_vm.NumberB!.Position - b0) - (a.Position - a0)).Length < 1e-6);

            // Pan with the right button.
            var off0 = _ed.ViewportOffset;
            var c = EditorCenterDevice();
            await DragButton(c, new Point(c.X + 200, c.Y + 120), 20, Native.RightDown, Native.RightUp);
            var dOff = _ed.ViewportOffset - off0;
            Check($"right drag pans (offset moved {dOff.X:F0},{dOff.Y:F0} DIP)", Math.Abs(dOff.X * Dpi() - 200) < 3 && Math.Abs(dOff.Y * Dpi() - 120) < 3);

            // Wheel zoom keeps the world point under the cursor fixed.
            var cursorDip = DeviceToEditor(c);
            var anchor = _ed.ScreenToWorld(cursorDip);
            double z0 = _ed.Zoom;
            Native.SetCursorPos((int)c.X, (int)c.Y);
            await Frames(2);
            for (int i = 0; i < 3; i++)
            {
                Native.mouse_event(Native.Wheel, 0, 0, 120, UIntPtr.Zero);
                await Frames(3);
            }
            var after = _ed.WorldToScreen(anchor);
            Check($"wheel zooms around the cursor (zoom {z0:F2} to {_ed.Zoom:F2}, drift {(after - cursorDip).Length:F2} DIP)", _ed.Zoom > z0 * 1.2 && (after - cursorDip).Length < 1.5);
            await Shot("pan-zoom");

            // Delete key removes the selection and its connections. Explicit selection again, so this check stands alone.
            Select(a, b);
            _ed.Focus();
            await Frames(3);
            int nodesBefore = _vm.Nodes.Count;
            Native.Key(Native.VkDelete);
            await Frames(5);
            Check($"delete removes selected nodes ({nodesBefore - _vm.Nodes.Count} removed)",
                _vm.Nodes.Count == nodesBefore - 2 && !_vm.Nodes.Contains(a) && !_vm.Nodes.Contains(b) && !_vm.Connections.Any(x => x.Source.Node == a || x.Source.Node == b));
            await Shot("deleted");
        }

        // ---------------- stress presets ----------------

        private async Task StressRun(int nodes, int links, bool cull)
        {
            string preset = ScenarioReport.Preset(nodes, links);
            _ed.CullNodes = cull;
            if (!_video)
            {
                // Load breakdown: tear down the previous graph, load nodes without connections, then clear again,
                // so the budgeted load below starts from an empty editor and each stage has its own number.
                await TimedLoad(preset, cull, "unload_previous", () => _vm.Clear());
                await TimedLoad(preset, cull, "load_nodes_only", () => _vm.LoadStress(nodes, 0));
                _vm.Clear();
                await Frames(10);
            }
            double loadMs = await TimedLoad(preset, cull, "load_first_frame", () => _vm.LoadStress(nodes, links));
            var realize = Stopwatch.StartNew();
            int realizeFrames = 0;
            while (_ed.PendingNodeCount > 0 && realizeFrames < 3000)
            {
                await Frames(1);
                realizeFrames++;
            }
            double allMs = loadMs + realize.Elapsed.TotalMilliseconds;
            Log($"LOAD {preset} cull={cull} every node realized after {allMs:F0} ms in {realizeFrames} more frames ({_ed.Diagnostics.NodesRealizedLate} late), {_ed.PendingNodeCount} pending.");
            foreach (var r in PerfBudget.ForRealizeAll(preset, cull, allMs, _ed.PendingNodeCount))
            {
                Budget(r);
            }
            await Frames(20);
            Log($"LOAD {preset} cull={cull} first frame after {loadMs:F0} ms. Editor nodes={_ed.NodeCount} connections={_ed.ConnectionCount}.");
            Check($"{preset} all connections resolved", _ed.NodeCount == nodes && _ed.ConnectionCount == links);
            foreach (var r in PerfBudget.ForLoad(preset, cull, loadMs))
            {
                Budget(r);
            }
            if (Diagnose(cull))
            {
                DumpTree(ScenarioReport.Line($"{preset}-after-load"));
            }

            _ed.FitToContent(20);
            await Frames(20);
            // Quick loop for the zoom flash and zoom-out gaps: FASTNODES_ZOOMFX_ONLY=1.
            if (Environment.GetEnvironmentVariable("FASTNODES_ZOOMFX_ONLY") == "1" && nodes >= 500)
            {
                await SettleZoom();
                if (Environment.GetEnvironmentVariable("FASTNODES_ZOOMOUT_ONLY") == "1")
                {
                    await ZoomOutFull();
                } else
                {
                    await ZoomFx();
                }
                Environment.Exit(0);
            }
            // Quick loop for ghost wires after drags: FASTNODES_GHOST_ONLY=1.
            if (Environment.GetEnvironmentVariable("FASTNODES_GHOST_ONLY") == "1" && nodes >= 500)
            {
                await SettleZoom();
                await GhostCheck(preset);
                Environment.Exit(0);
            }
            // Quick loop for the drag-start latency alone: FASTNODES_DRAGSTART_ONLY=1.
            if (Environment.GetEnvironmentVariable("FASTNODES_DRAGSTART_ONLY") == "1" && nodes >= 500)
            {
                await SettleZoom();
                for (int i = 0; i < 3; i++)
                {
                    await DragStartLatency(preset, "overview");
                }
                Log($"DRAGSTART-ONLY done");
                Environment.Exit(0);
            }
            if (cull)
            {
                await Shot(ScenarioReport.Line($"stress-{nodes}-overview"));
            }
            await Measure(preset, cull, "overview_idle", Idle(120));
            await MeasureInstrumentation(preset, cull);
            await Measure(preset, cull, "overview_pan", PanCircle(90, 120));
            await Measure(preset, cull, "overview_zoom", ZoomInOut(EditorCenterDevice(), 6));
            await SettleZoom();
            await Measure(preset, cull, "overview_zoom_pause", ZoomWithPauses(EditorCenterDevice()));
            await SettleZoom();
            if (cull)
            {
                await DragStartLatency(preset, "overview");
            }
            // Not measured: the same zoom-in, with a dump and a screen grab mid-gesture and after the settle.
            if (Diagnose(cull))
            {
                await DiagnoseZoom(preset, 6, grab: nodes == 100);
            }

            // Close-up at zoom 1 on the middle of the graph: culling matters here.
            await CloseUp();
            if (cull)
            {
                await Shot(ScenarioReport.Line($"stress-{nodes}-closeup"));
            }
            await Measure(preset, cull, "closeup_pan", PanCircle(250, 120));
            await DragOne(preset, cull, "closeup_drag_one_node");
            // The drag's connections merge back into the static layer once the editor idles; this shows what that costs.
            await Measure(preset, cull, "closeup_after_drag_idle", Idle(40));
            // Worst case: select every node and drag them all, so every connection is attached to a moving node.
            await DragAll(preset, cull, "closeup_drag_all_nodes");
            if (Diagnose(cull))
            {
                // Not measured: the same drags again, dumping the tree halfway.
                await DragOne(preset, cull, null, () => { DumpTree(ScenarioReport.Line($"{preset}-mid-drag-one")); return Task.CompletedTask; });
                await DragAll(preset, cull, null, () => { DumpTree(ScenarioReport.Line($"{preset}-mid-drag-all")); return Task.CompletedTask; });
            }

            if (cull && !_video)
            {
                await Ablations(preset);
                Log($"{DominantCost.Line(preset, _costs)}");
            }
            _costs.Clear();
        }

        private async Task CloseUp()
        {
            _ed.FitToContent(20);
            await Frames(5);
            var mid = _ed.ScreenToWorld(new Point(_ed.ActualWidth / 2, _ed.ActualHeight / 2));
            _ed.Zoom = 1;
            _ed.ViewportOffset = new Point(_ed.ActualWidth / 2 - mid.X, _ed.ActualHeight / 2 - mid.Y);
            await Frames(20);
        }

        /// <summary>Measured when <paramref name="phase"/> is set; otherwise a plain drag that calls <paramref name="mid"/> halfway.</summary>
        private async Task DragOne(string preset, bool cull, string? phase, Func<Task>? mid = null)
        {
            var target = NodeNearCenter();
            if (target == null)
            {
                return;
            }
            var h = WorldToDevice(new Point(target.Position.X + 40, target.Position.Y + 12));
            if (phase != null)
            {
                await Measure(preset, cull, phase, DragCircle(h, 150, 120));
            }
            else
            {
                await DragCircle(h, 150, 120, mid)();
            }
        }

        /// <summary>
        /// Mouse-down on a node, one 14 px move, then the time from the move to the second frame after the node's position
        /// changed: the frame that moved it was handed to the render thread and presented. Mouse-up, then one more frame
        /// so the merge redraw does not spill into the next phase.
        /// </summary>
        private async Task DragStartLatency(string preset, string where)
        {
            var target = NodeNearCenter();
            if (target == null)
            {
                return;
            }
            var h = WorldToDevice(new Point(target.Position.X + 40, target.Position.Y + 12));
            Native.SetCursorPos((int)h.X, (int)h.Y);
            await Frames(5);
            Native.mouse_event(Native.LeftDown, 0, 0, 0, UIntPtr.Zero);
            await Frames(3);
            var p0 = target.Position;
            var d = _ed.Diagnostics;
            double e0 = d.EditorFrameMs, s0 = d.StaticRenderMs, c0 = d.CullMs, l0 = d.LiveRenderMs, r0 = d.RigidRenderMs;
            long t0s = d.StaticTiles, tc0 = d.StaticTileContentRenders, tl0 = d.StaticTileLevels, cm0 = d.CacheModeChanges, v0 = d.VisibilityChanges, z0 = d.ZIndexChanges, m0 = d.CanvasMeasures, a0 = d.CanvasArranges;
            var src0 = new Dictionary<string, long>(d.StaticDirtySources);
            var gaps = new List<string>();
            long t0 = Stopwatch.GetTimestamp(), last = t0;
            Native.SetCursorPos((int)h.X + 10, (int)h.Y + 10);
            int after = -1;
            double ms = double.NaN;
            while (Stopwatch.GetTimestamp() - t0 < 5 * Stopwatch.Frequency)
            {
                await Frames(1);
                long now = Stopwatch.GetTimestamp();
                gaps.Add(((now - last) * 1000.0 / Stopwatch.Frequency).ToString("F0", CultureInfo.InvariantCulture));
                last = now;
                if (after < 0 && target.Position != p0)
                {
                    after = 0;
                }
                if (after >= 0 && ++after >= 2)
                {
                    ms = (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency;
                    break;
                }
            }
            Log($"{ScenarioReport.Line($"DRAGSTART-COST {preset} {where} frames=[{string.Join(" ", gaps)}]ms editor={d.EditorFrameMs - e0:F1}ms static={d.StaticRenderMs - s0:F1}ms tiles={d.StaticTiles - t0s} content={d.StaticTileContentRenders - tc0} levels={d.StaticTileLevels - tl0} sharp={d.NodeSharpEvents} cull={d.CullMs - c0:F1}ms live={d.LiveRenderMs - l0:F1}ms rigid={d.RigidRenderMs - r0:F1}ms cachemode={d.CacheModeChanges - cm0} visibility={d.VisibilityChanges - v0} z={d.ZIndexChanges - z0} canvas measure={d.CanvasMeasures - m0} arrange={d.CanvasArranges - a0} dirty-by=[{string.Join(" ", d.StaticDirtySources.Where(kv => kv.Value != (src0.TryGetValue(kv.Key, out var o) ? o : 0)).Select(kv => kv.Key))}]")}");
            Native.mouse_event(Native.LeftUp, 0, 0, 0, UIntPtr.Zero);
            await Frames(3);
            await Task.Delay(NodeGraphView.DragMergeDelay + TimeSpan.FromMilliseconds(200));
            await Frames(10);
            Log($"{ScenarioReport.Line($"DRAGSTART {preset} {where} {ms:F1}ms")}");
            Budget(PerfBudget.ForDragStart(preset, where, ms));
        }

        private async Task DragAll(string preset, bool cull, string? phase, Func<Task>? mid = null)
        {
            _ed.SelectAll();
            await Frames(5);
            var target = NodeNearCenter();
            if (target != null)
            {
                var h = WorldToDevice(new Point(target.Position.X + 40, target.Position.Y + 12));
                if (phase != null)
                {
                    await Measure(preset, cull, phase, DragCircle(h, 150, 120));
                }
                else
                {
                    await DragCircle(h, 150, 120, mid)();
                }
            }
            _ed.ClearSelection();
            await Frames(5);
        }

        /// <summary>
        /// The same phases with one mechanism removed at a time, named ablate_&lt;removed&gt;_&lt;base phase&gt;. The difference from
        /// the base phase is what that mechanism saves or costs. Information only; no budgets.
        /// </summary>
        private async Task Ablations(string preset)
        {
            _ed.FitToContent(20);
            await Frames(20);

            bool cacheNodes = _ed.CacheNodes; // off with --no-node-cache
            _ed.CacheNodes = false;
            await Measure(preset, true, "ablate_nocache_overview_pan", PanCircle(90, 120));
            await Measure(preset, true, "ablate_nocache_overview_zoom", ZoomInOut(EditorCenterDevice(), 6));
            _ed.CacheNodes = cacheNodes;

            _w.SetLayerVisible("nodes", false);
            await Measure(preset, true, "ablate_nonodes_overview_pan", PanCircle(90, 120));
            _w.SetLayerVisible("nodes", true);

            // Connection bitmap cache off: every pan and zoom frame re-rasterizes the vector connections and grid.
            await WithRendering(EConnectionRenderFeatures.All & ~EConnectionRenderFeatures.Cache, async () =>
            {
                await Measure(preset, true, "ablate_noconncache_overview_pan", PanCircle(90, 120));
                await Measure(preset, true, "ablate_noconncache_overview_zoom", ZoomInOut(EditorCenterDevice(), 6));
            });
            // Batching only shows without the cache, because a cached pan draws no geometry. Compare with ablate_noconncache_overview_pan.
            await WithRendering(EConnectionRenderFeatures.All & ~(EConnectionRenderFeatures.Cache | EConnectionRenderFeatures.Batch), async () =>
                await Measure(preset, true, "ablate_noconncachenobatch_overview_pan", PanCircle(90, 120)));
            // Cached layers batched as in 0.1.4: what one geometry per pen costs each re-raster. Compare with overview_zoom_pause.
            await WithRendering(EConnectionRenderFeatures.All & ~EConnectionRenderFeatures.SplitCached, async () =>
            {
                await Measure(preset, true, "ablate_nosplit_overview_zoom_pause", ZoomWithPauses(EditorCenterDevice()));
                await SettleZoom();
            });

            // One static bitmap re-rastered whole, as in 0.1.5. Compare with overview_zoom and overview_zoom_pause.
            await WithRendering(EConnectionRenderFeatures.All & ~EConnectionRenderFeatures.Tiles, async () =>
            {
                await Measure(preset, true, "ablate_notiles_overview_zoom", ZoomInOut(EditorCenterDevice(), 6));
                await Measure(preset, true, "ablate_notiles_overview_zoom_pause", ZoomWithPauses(EditorCenterDevice()));
                await SettleZoom();
            });

            _w.SetGridVisible(false);
            await Measure(preset, true, "ablate_nogrid_overview_pan", PanCircle(90, 120));
            _w.SetGridVisible(true);

            // Hides the grid too: it is drawn in the connection layer.
            _w.SetLayerVisible("connections", false);
            await Measure(preset, true, "ablate_noconnections_overview_pan", PanCircle(90, 120));
            _w.SetLayerVisible("connections", true);

            await CloseUp();
            // Static layer drawn as vectors: the drag's dirty regions re-rasterize whatever static connections they cross.
            await WithRendering(EConnectionRenderFeatures.All & ~EConnectionRenderFeatures.Cache, () =>
                DragOne(preset, true, "ablate_noconncache_closeup_drag_one_node"));
            // No live layer: every connection redraws on every drag step.
            await WithRendering(EConnectionRenderFeatures.All & ~EConnectionRenderFeatures.LiveDragLayer, () =>
                DragOne(preset, true, "ablate_nolive_closeup_drag_one_node"));
            // Batched static bitmap as in 0.1.4: the drag start and the merge re-raster it. Compare with closeup_drag_one_node.
            await WithRendering(EConnectionRenderFeatures.All & ~EConnectionRenderFeatures.SplitCached, async () =>
            {
                await DragOne(preset, true, "ablate_nosplit_closeup_drag_one_node");
                await Measure(preset, true, "ablate_nosplit_closeup_after_drag_idle", Idle(40));
            });
            await WithRendering(EConnectionRenderFeatures.All & ~EConnectionRenderFeatures.SplitCached, () =>
                DragAll(preset, true, "ablate_nosplit_closeup_drag_all_nodes"));
            // No rigid translation: all connections between selected nodes redraw on every step.
            await WithRendering(EConnectionRenderFeatures.All & ~EConnectionRenderFeatures.RigidDrag, () =>
                DragAll(preset, true, "ablate_norigid_closeup_drag_all_nodes"));
            await WithRendering(EConnectionRenderFeatures.All & ~EConnectionRenderFeatures.LiveDragLayer, () =>
                DragAll(preset, true, "ablate_nolive_closeup_drag_all_nodes"));
            // Grid drawn into the static bitmap, as in 0.1.2: drag start and end re-rasterize the grid with the connections.
            // Compare the first and last frames with the base drag phases.
            await WithRendering(EConnectionRenderFeatures.All & ~EConnectionRenderFeatures.GridLayer, () =>
                DragOne(preset, true, "ablate_nogridlayer_closeup_drag_one_node"));
            await WithRendering(EConnectionRenderFeatures.All & ~EConnectionRenderFeatures.GridLayer, () =>
                DragAll(preset, true, "ablate_nogridlayer_closeup_drag_all_nodes"));
            await Frames(10);
        }

        private async Task WithRendering(EConnectionRenderFeatures features, Func<Task> body)
        {
            _ed.ConnectionRendering = features;
            try { await body(); }
            finally { _ed.ConnectionRendering = EConnectionRenderFeatures.All; }
        }

        /// <summary>Runs a synchronous graph change and waits for the first frame after it, with a probe around both.</summary>
        private async Task<double> TimedLoad(string preset, bool cull, string phase, Action change)
        {
            await Frames(5);
            _probe.Start();
            _timeline ??= new LoadTimeline(_ed);
            _timeline.Start();
            double measure0 = _ed.Diagnostics.CanvasMeasureMs, arrange0 = _ed.Diagnostics.CanvasArrangeMs;
            var sw = Stopwatch.StartNew();
            change();
            double syncMs = sw.Elapsed.TotalMilliseconds;
            // Stop at the frame callback itself. Frames(1) continues at ContextIdle, and a paced load keeps Render-priority
            // batches queued, so the wait ran on until the batches paused: home runs C and E at 500/5000 read 1301 and 1001 ms
            // where the first frame came about 290 ms in.
            var first = new TaskCompletionSource<bool>();
            void OnFirst() { sw.Stop(); _w.FrameRendered -= OnFirst; first.TrySetResult(true); }
            _w.FrameRendered += OnFirst;
            await first.Task;
            await Frames(1);
            var c = _probe.Stop();
            var marks = _timeline.Stop();
            double ms = sw.Elapsed.TotalMilliseconds;
            _perfRows.Add(ScenarioReport.TimingRow(preset, cull, phase, 1, ms, Environment.WorkingSet / 1048576, c));
            Log($"LOADSTAGE {preset} cull={ScenarioReport.OnOff(cull)} {phase}: total={ms:F0}ms sync={syncMs:F0}ms prepare={c.ContainerPrepareMs:F0}ms/{c.ContainersPrepared} sockets={c.SocketRegistrationMs:F0}ms canvas-layout={c.CanvasLayoutMs:F0}ms editor-frame={c.EditorFrameMs:F0}ms alloc/container={(c.ContainersPrepared > 0 ? c.AllocMb * 1024 / c.ContainersPrepared : 0):F0}KB");
            Log($"LOADSTAGE {preset} {phase} {c.Summary(1)}");
            Log($"LOADSTAGE {preset} {phase} ops by priority: {_probe.OpsByPriority()} | top: {_probe.TopOps(6)}");
            Log($"LOADSTAGE {preset} {phase} canvas measure={_ed.Diagnostics.CanvasMeasureMs - measure0:F0}ms arrange={_ed.Diagnostics.CanvasArrangeMs - arrange0:F0}ms");
            foreach (var m in marks)
            {
                Log($"LOADMARK {preset} cull={ScenarioReport.OnOff(cull)} {phase} {m}");
            }
            return ms;
        }
        /// <summary>
        /// Runs <paramref name="action"/> as a measured phase. <paramref name="inst"/> picks what runs alongside it: the HUD timer, the
        /// dispatcher probe (cost counters and budgets), and the per-frame cycle and DWM reads. The default is probe plus cycles with the
        /// HUD off; run 5 showed instrumented idle at 50-53 fps against 59 fps with none of it.
        /// </summary>
        private async Task Measure(string preset, bool cull, string phase, Func<Task> action, EInstrumentation inst = EInstrumentation.Measured)
        {
            bool hud = _w.HudEnabled;
            _w.HudEnabled = (inst & EInstrumentation.Hud) != 0;
            try
            {
                await Frames(10);
                _w.Frames.Reset();
                _w.ConnectionRender.Reset();
                bool probe = (inst & EInstrumentation.Dispatcher) != 0;
                if (probe)
                {
                    _probe.Start();
                }
                using (FrameTimeline(preset, cull, phase, inst))
                {
                    await action();
                }
                var c = probe ? _probe.Stop() : null;
                var f = _w.Frames;
                var r = _w.ConnectionRender;
                if (c == null)
                {
                    _perfRows.Add(ScenarioReport.PerfRow(preset, cull, phase, f, r, _ed.DrawnConnectionCount, _ed.VisibleNodeCount, Environment.WorkingSet / 1048576));
                    Log($"{ScenarioReport.PerfLine(preset, cull, phase, f, r, _ed.DrawnConnectionCount, _ed.VisibleNodeCount)}");
                    _idle[(preset, cull, phase)] = (f.Percentile(95), f.Mean);
                    return;
                }
                c.NodeCount = _ed.NodeCount;
                c.MovedNodes = phase.Contains("drag_all", StringComparison.Ordinal) ? _ed.NodeCount : phase.Contains("drag_one", StringComparison.Ordinal) ? 1 : 0;
                _perfRows.Add(ScenarioReport.PerfRow(preset, cull, phase, f, r, _ed.DrawnConnectionCount, _ed.VisibleNodeCount, Environment.WorkingSet / 1048576, c));
                Log($"{ScenarioReport.PerfLine(preset, cull, phase, f, r, _ed.DrawnConnectionCount, _ed.VisibleNodeCount)}");
                Log($"COST {preset} cull={ScenarioReport.OnOff(cull)} {phase}: {c.Summary(f.Count)}");
                if (cull)
                {
                    _costs.Add(new PhaseCost(phase, f.Count, f.Percentile(95), c));
                }
                _idle[(preset, cull, phase)] = (f.Percentile(95), f.Mean);
                foreach (var res in PerfBudget.ForPhase(preset, cull, phase, f, c))
                {
                    Budget(res);
                }
            }
            finally { _w.HudEnabled = hud; }
        }

        private readonly Dictionary<(string, bool, string), (double P95, double Mean)> _idle = new Dictionary<(string, bool, string), (double P95, double Mean)>();

        /// <summary>
        /// Idle under each instrumentation piece alone, then the budget that the measured setup adds little mean frame time over none.
        /// </summary>
        private async Task MeasureInstrumentation(string preset, bool cull)
        {
            await Measure(preset, cull, "overview_idle_lowinst", Idle(120), EInstrumentation.None);
            await Measure(preset, cull, "overview_idle_hud", Idle(120), EInstrumentation.Hud);
            await Measure(preset, cull, "overview_idle_probe", Idle(120), EInstrumentation.Dispatcher);
            await Measure(preset, cull, "overview_idle_cycles", Idle(120), EInstrumentation.Cycles);
            await Measure(preset, cull, "overview_idle_dwm", Idle(120), EInstrumentation.Dwm);
            var measured = _idle[(preset, cull, "overview_idle")];
            var none = _idle[(preset, cull, "overview_idle_lowinst")];
            Budget(PerfBudget.ForInstrumentation(preset, cull, measured.Mean, none.Mean, measured.P95, none.P95));
        }

        private void LogMonitors(string when)
        {
            foreach (string line in DisplayTiming.Monitors(new WindowInteropHelper(_w).Handle))
            {
                Log($"{line} at={when}");
            }
        }

        private void Budget(BudgetResult r)
        {
            // The video pass runs with ffmpeg recording, so its timings are not budgets. They are logged under another tag so
            // no summary or grep for BUDGET picks them up.
            if (_video)
            {
                Log($"VIDEO-TIMING (recorder running, not a budget) {r}");
                return;
            }
            if (!r.Ok)
            {
                _failures++;
                _budgetFailures++;
            }
            Log($"BUDGET {r}");
        }

        private Func<Task> Idle(int frames) => () => Frames(frames);

        private Func<Task> PanCircle(double radius, int steps) => async () =>
        {
            var c = EditorCenterDevice();
            Native.SetCursorPos((int)c.X, (int)c.Y);
            await Frames(2);
            Native.mouse_event(Native.RightDown, 0, 0, 0, UIntPtr.Zero);
            await Frames(1);
            for (int i = 0; i <= steps; i++)
            {
                double t = 2 * Math.PI * i / steps;
                Native.SetCursorPos((int)(c.X + radius * Math.Sin(t)), (int)(c.Y + radius * (1 - Math.Cos(t)) * 0.5));
                await Frames(1);
            }
            Native.mouse_event(Native.RightUp, 0, 0, 0, UIntPtr.Zero);
            await Frames(2);
        };

        private Func<Task> ZoomInOut(Point at, int notches) => async () =>
        {
            Native.SetCursorPos((int)at.X, (int)at.Y);
            await Frames(2);
            for (int i = 0; i < notches; i++)
            {
                Native.mouse_event(Native.Wheel, 0, 0, 120, UIntPtr.Zero);
                await Frames(4);
            }
            for (int i = 0; i < notches; i++)
            {
                Native.mouse_event(Native.Wheel, 0, 0, -120, UIntPtr.Zero);
                await Frames(4);
            }
        };

        /// <summary>
        /// Zoom in 3 notches, pause past the settle delay, 3 more, pause, then 6 out. Each pause settles mid-gesture, the case
        /// that turned run 5's 500/5000 overview_zoom into a run of 250 ms frames. Pauses count frames, so the window keeps rendering.
        /// </summary>
        private Func<Task> ZoomWithPauses(Point at) => async () =>
        {
            Native.SetCursorPos((int)at.X, (int)at.Y);
            await Frames(2);
            int pause = (int)Math.Ceiling((NodeGraphView.ZoomSettleDelay.TotalMilliseconds + 150) / 16.7);
            for (int i = 0; i < 3; i++)
            {
                Native.mouse_event(Native.Wheel, 0, 0, 120, UIntPtr.Zero);
                await Frames(4);
            }
            await Frames(pause);
            for (int i = 0; i < 3; i++)
            {
                Native.mouse_event(Native.Wheel, 0, 0, 120, UIntPtr.Zero);
                await Frames(4);
            }
            await Frames(pause);
            for (int i = 0; i < 6; i++)
            {
                Native.mouse_event(Native.Wheel, 0, 0, -120, UIntPtr.Zero);
                await Frames(4);
            }
            await Frames(pause);
        };

        /// <summary>Waits past the zoom settle and the node bitmap rollout, so the next phase starts quiet.</summary>
        private async Task SettleZoom()
        {
            await Task.Delay(NodeGraphView.ZoomSettleDelay + TimeSpan.FromMilliseconds(100));
            await Frames(10 + _ed.NodeCount / Math.Max(1, NodeGraphView.NodeCacheChangesPerFrame));
        }

        private Func<Task> DragCircle(Point start, double radius, int steps, Func<Task>? mid = null) => async () =>
        {
            Native.SetCursorPos((int)start.X, (int)start.Y);
            await Frames(2);
            Native.mouse_event(Native.LeftDown, 0, 0, 0, UIntPtr.Zero);
            await Frames(1);
            for (int i = 0; i <= steps; i++)
            {
                double t = 2 * Math.PI * i / steps;
                Native.SetCursorPos((int)(start.X + radius * Math.Sin(t)), (int)(start.Y + radius * (1 - Math.Cos(t)) * 0.5));
                await Frames(1);
                if (mid != null && i == steps / 2)
                {
                    await mid();
                }
            }
            Native.mouse_event(Native.LeftUp, 0, 0, 0, UIntPtr.Zero);
            await Frames(3);
        };

        // ---------------- input helpers ----------------

        private async Task DragLeft(Point from, Point to, int steps, string? midShot = null)
            => await DragButton(from, to, steps, Native.LeftDown, Native.LeftUp, midShot);

        private async Task DragButton(Point from, Point to, int steps, uint down, uint up, string? midShot = null)
        {
            Native.SetCursorPos((int)from.X, (int)from.Y);
            await Frames(3);
            Native.mouse_event(down, 0, 0, 0, UIntPtr.Zero);
            await Frames(2);
            for (int i = 1; i <= steps; i++)
            {
                double t = (double)i / steps;
                Native.SetCursorPos((int)Math.Round(from.X + (to.X - from.X) * t), (int)Math.Round(from.Y + (to.Y - from.Y) * t));
                await Frames(1);
            }
            await Frames(3);
            if (midShot != null)
            {
                await Shot(midShot);
            }
            Native.mouse_event(up, 0, 0, 0, UIntPtr.Zero);
            await Frames(4);
        }

        private async Task AltClick(Point at)
        {
            Native.SetCursorPos((int)at.X, (int)at.Y);
            await Frames(3);
            Native.keybd_event(Native.VkMenu, 0, 0, UIntPtr.Zero);
            await Frames(2);
            Native.mouse_event(Native.LeftDown, 0, 0, 0, UIntPtr.Zero);
            await Frames(2);
            Native.mouse_event(Native.LeftUp, 0, 0, 0, UIntPtr.Zero);
            await Frames(2);
            Native.keybd_event(Native.VkMenu, 0, Native.KeyUp, UIntPtr.Zero);
            await Frames(4);
        }

        // ---------------- coordinates ----------------

        private double Dpi() => VisualTreeHelper.GetDpi(_ed).DpiScaleX;

        private Point WorldToDevice(Point world) => _ed.PointToScreen(_ed.WorldToScreen(world));

        private Point DeviceToEditor(Point device) => _ed.PointFromScreen(device);

        private Point SocketScreen(SocketViewModel socket)
        {
            var p = _ed.GetSocketPosition(socket) ?? throw new InvalidOperationException("Socket not realized: " + socket.Name);
            return WorldToDevice(p);
        }

        private Point EditorCenterDevice() => _ed.PointToScreen(new Point(_ed.ActualWidth / 2, _ed.ActualHeight / 2));

        private void Select(params NodeViewModel[] nodes)
        {
            _ed.ClearSelection();
            foreach (var n in nodes)
            {
                n.IsSelected = true;
            }
        }

        /// <summary>Editor-space rectangle of a node's container as drawn now.</summary>
        private Rect EditorRectOf(NodeViewModel n)
        {
            var c = (FrameworkElement)_ed.ItemContainerGenerator.ContainerFromItem(n);
            return c.TransformToAncestor(_ed).TransformBounds(new Rect(c.RenderSize));
        }

        /// <summary>
        /// A band 24 DIP outside two nodes, started from the first corner that is inside the editor and on empty canvas.
        /// Returns the band in editor DIP and the device points to drag between; <paramref name="touched"/> lists every node the band overlaps.
        /// </summary>
        private Rect? BandAround(NodeViewModel a, NodeViewModel b, out Point from, out Point to, out List<NodeViewModel> touched)
        {
            var band = Rect.Union(EditorRectOf(a), EditorRectOf(b));
            band.Inflate(24, 24);
            var bounds = new Rect(2, 2, _ed.ActualWidth - 4, _ed.ActualHeight - 4);
            touched = _vm.Nodes.Where(n => EditorRectOf(n).IntersectsWith(band)).ToList();
            var corners = new[] { band.TopLeft, band.TopRight, band.BottomLeft, band.BottomRight };
            for (int i = 0; i < 4; i++)
            {
                Point start = corners[i], end = corners[3 - i];
                if (!bounds.Contains(start) || !bounds.Contains(end) || !OnEmptyCanvas(start))
                {
                    continue;
                }
                from = _ed.PointToScreen(start);
                to = _ed.PointToScreen(end);
                return band;
            }
            from = to = default;
            return null;
        }

        private bool OnEmptyCanvas(Point editorPoint)
        {
            for (DependencyObject? d = _ed.InputHitTest(editorPoint) as DependencyObject; d != null && d != _ed; d = VisualTreeHelper.GetParent(d))
            {
                if (d is NodeContainer)
                {
                    return false;
                }
            }
            return _ed.InputHitTest(editorPoint) != null;
        }

        private NodeViewModel? NodeNearCenter()
        {
            var c = _ed.ScreenToWorld(new Point(_ed.ActualWidth / 2, _ed.ActualHeight / 2));
            return _vm.Nodes.OrderBy(n => (n.Position - c).LengthSquared).FirstOrDefault();
        }

        // ---------------- frames, checks, screenshots ----------------

        private Task Frames(int count)
        {
            var tcs = new TaskCompletionSource<bool>();
            int left = count;
            void Handler()
            {
                if (--left > 0)
                {
                    return;
                }
                _w.FrameRendered -= Handler;
                // Continue after the frame has been presented and input has been processed.
                _w.Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(() => tcs.TrySetResult(true)));
            }
            _w.FrameRendered += Handler;
            return tcs.Task;
        }

        private void Check(FormattableString what, bool ok)
        {
            if (!ok)
            {
                _failures++;
            }
            Log($"{(ok ? "PASS" : "FAIL")} {ScenarioReport.Line(what)}");
        }

        /// <summary>
        /// Drags nodes three ways (two back to back inside the merge delay, one right after a wheel zoom, one slow), grabs the
        /// screen at moments after the release, and compares each grab with a from-scratch redraw of the same graph. A wire
        /// left at an old position shows as differing pixels.
        /// </summary>
        private async Task GhostCheck(string preset)
        {
            // "left"/"leftneg": the two leftmost nodes, dragged right / further left (user repro: Showcase, leftmost nodes).
            // "deep*": user repro: strong zoom-in (12 notches) on the leftmost column, settle, then drag the leftmost nodes.
            var variants = Environment.GetEnvironmentVariable("FASTNODES_GHOST_DEEP") == "1"
                ? new[] { "deep", "deeplong", "deepneg", "deeplongneg" }
                : new[] { "left", "leftneg", "double", "zoom", "slow", "deep", "deeplong", "deepneg" };
            foreach (var variant in variants)
            {
                bool deep = variant.StartsWith("deep", StringComparison.Ordinal);
                bool left = deep || variant.StartsWith("left", StringComparison.Ordinal);
                var first = left ? _vm.Nodes.OrderBy(n => n.Position.X).FirstOrDefault() : NodeNearCenter();
                if (first == null)
                {
                    return;
                }
                if (deep)
                {
                    _ed.FitToContent(120);
                    await Frames(30);
                    var c = WorldToDevice(new Point(first.Position.X + 40, first.Position.Y + 12));
                    Native.SetCursorPos((int)c.X, (int)c.Y);
                    for (int n = 0; n < 12; n++)
                    {
                        Native.mouse_event(Native.Wheel, 0, 0, 120, UIntPtr.Zero);
                        await Frames(2);
                    }
                    await Task.Delay(1500);
                    await Frames(60);
                    Log($"{ScenarioReport.Line($"GHOST-ZOOM {preset} {variant} zoom={_ed.Zoom}")}");
                }
                if (variant == "zoom")
                {
                    var c = WorldToDevice(new Point(first.Position.X + 40, first.Position.Y + 12));
                    Native.SetCursorPos((int)c.X, (int)c.Y);
                    for (int n = 0; n < 2; n++)
                    {
                        Native.mouse_event(Native.Wheel, 0, 0, 120, UIntPtr.Zero);
                        await Frames(2);
                    }
                }
                var targets = left ? _vm.Nodes.OrderBy(n => n.Position.X).Take(2).ToArray()
                    : variant == "double"
                    ? new[] { first, _vm.Nodes.Where(n => n != first).OrderBy(n => (n.Position - first.Position).Length).First() }
                    : new[] { first };
                int steps = variant == "slow" ? 60 : 12, sx = variant.EndsWith("neg", StringComparison.Ordinal) ? -1 : 1;
                int dist = variant.Contains("long", StringComparison.Ordinal) ? 4 : 1;
                foreach (var target in targets)
                {
                    var h = WorldToDevice(new Point(target.Position.X + 40, target.Position.Y + 12));
                    Native.SetCursorPos((int)h.X, (int)h.Y);
                    await Frames(2);
                    Native.mouse_event(Native.LeftDown, 0, 0, 0, UIntPtr.Zero);
                    await Frames(2);
                    var p0 = target.Position;
                    for (int i = 1; i <= steps; i++)
                    {
                        Native.SetCursorPos((int)h.X + sx * i * 96 * dist / steps, (int)h.Y + i * 60 * dist / steps);
                        await Frames(1);
                    }
                    Native.mouse_event(Native.LeftUp, 0, 0, 0, UIntPtr.Zero);
                    Log($"{ScenarioReport.Line($"GHOST-DRAG {preset} {variant} moved={target.Position - p0}")}");
                }
                var grabs = new List<(string, byte[])>();
                grabs.Add(("release", await ScreenShot(ScenarioReport.Line($"ghost-{preset}-{variant}-release"))));
                await Task.Delay(250);
                grabs.Add(("250ms", await ScreenShot(ScenarioReport.Line($"ghost-{preset}-{variant}-250ms"))));
                await Task.Delay(NodeGraphView.DragMergeDelay + TimeSpan.FromMilliseconds(1200));
                await Frames(60);
                grabs.Add(("settled", await ScreenShot(ScenarioReport.Line($"ghost-{preset}-{variant}-settled"))));
                var f = _ed.ConnectionRendering;
                _ed.ConnectionRendering = f & ~EConnectionRenderFeatures.Tiles;
                await Frames(10);
                _ed.ConnectionRendering = f;
                await Frames(90);
                var fresh = await ScreenShot(ScenarioReport.Line($"ghost-{preset}-{variant}-fresh"));
                foreach (var (when, px) in grabs)
                {
                    int diff = 0;
                    for (int i = 0; i < px.Length; i += 4)
                    {
                        if (Math.Abs(px[i] - fresh[i]) + Math.Abs(px[i + 1] - fresh[i + 1]) + Math.Abs(px[i + 2] - fresh[i + 2]) > 48)
                        {
                            diff++;
                        }
                    }
                    Log($"{ScenarioReport.Line($"GHOST {preset} {variant} {when} differing-pixels={diff} of {px.Length / 4}")}");
                }
            }
        }

        /// <summary>The editor as it is on screen, so a stale compositor bitmap shows; saved as a PNG too.</summary>
        private async Task<byte[]> ScreenShot(string name)
        {
            await Frames(2);
            var origin = _ed.PointToScreen(new Point(0, 0));
            double dpi = Dpi();
            int w = (int)Math.Round(_ed.ActualWidth * dpi), h = (int)Math.Round(_ed.ActualHeight * dpi);
            BitmapSource src;
            IntPtr screen = Gdi.GetDC(IntPtr.Zero), mem = Gdi.CreateCompatibleDC(screen), bmp = Gdi.CreateCompatibleBitmap(screen, w, h);
            try
            {
                IntPtr old = Gdi.SelectObject(mem, bmp);
                Gdi.BitBlt(mem, 0, 0, w, h, screen, (int)Math.Round(origin.X), (int)Math.Round(origin.Y), Gdi.SrcCopy | Gdi.CaptureBlt);
                Gdi.SelectObject(mem, old);
                src = Imaging.CreateBitmapSourceFromHBitmap(bmp, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            }
            finally { Gdi.DeleteObject(bmp); Gdi.DeleteDC(mem); Gdi.ReleaseDC(IntPtr.Zero, screen); }
            var bgra = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
            var px = new byte[w * h * 4];
            bgra.CopyPixels(px, w * 4, 0);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bgra));
            string file = ArtifactPath.For(_dir, ++_shot, name, ".png");
            using (var fs = File.Create(file))
            {
                enc.Save(fs);
            }
            Log($"SCREEN {file}");
            return px;
        }

        private async Task Shot(string name)
        {
            await Frames(2);
            var root = (FrameworkElement)_w.Content;
            var dpi = VisualTreeHelper.GetDpi(root);
            var bmp = new RenderTargetBitmap(
                (int)Math.Ceiling(root.ActualWidth * dpi.DpiScaleX), (int)Math.Ceiling(root.ActualHeight * dpi.DpiScaleY),
                dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
            bmp.Render(root);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            string file = ArtifactPath.For(_dir, ++_shot, name, ".png");
            using (var fs = File.Create(file))
            {
                enc.Save(fs);
            }
            Log($"SHOT {file}");
        }

        private static class Native
        {
            public const uint LeftDown = 0x0002, LeftUp = 0x0004, RightDown = 0x0008, RightUp = 0x0010, Wheel = 0x0800;
            public const byte VkMenu = 0x12, VkDelete = 0x2E;
            public const uint KeyUp = 0x0002;

            [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
            [DllImport("user32.dll")] public static extern void mouse_event(uint flags, int dx, int dy, int data, UIntPtr extra);
            [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
            [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hwnd);

            public static void Key(byte vk)
            {
                keybd_event(vk, 0, 0, UIntPtr.Zero);
                keybd_event(vk, 0, KeyUp, UIntPtr.Zero);
            }
        }
    }
}
