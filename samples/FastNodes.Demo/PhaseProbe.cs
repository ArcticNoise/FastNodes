using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace FastNodes.Demo
{
    /// <summary>
    /// Measures where one scenario phase spent its time: UI thread CPU versus the rest of the process (mostly the render thread),
    /// dispatcher operations by priority, layout passes, GC, and the editor's own counters.
    /// Start it, run the phase, then call <see cref="Stop"/>.
    /// </summary>
    internal sealed class PhaseProbe
    {
        private readonly NodeGraphView _ed;
        private readonly Dispatcher _dispatcher;
        private readonly Stack<long> _opStarts = new Stack<long>();
        private readonly List<double> _renderOps = new List<double>();
        private readonly List<(DispatcherPriority Priority, double Ms)> _allOps = new List<(DispatcherPriority, double)>();
        private EditorDiagnostics _d0 = new EditorDiagnostics();
        private long _t0, _ui0, _layoutPasses;
        private TimeSpan _proc0, _gcPause0;
        private int _gc0, _gc1, _gc2;
        private long _alloc0, _blocking0, _background0;
        private double _inputMs;

        public PhaseProbe(NodeGraphView editor)
        {
            _ed = editor;
            _dispatcher = editor.Dispatcher;
        }

        public void Start()
        {
            _renderOps.Clear();
            _allOps.Clear();
            _opStarts.Clear();
            _inputMs = 0;
            _layoutPasses = 0;
            _dispatcher.Hooks.OperationStarted += OnStarted;
            _dispatcher.Hooks.OperationCompleted += OnCompleted;
            _dispatcher.Hooks.OperationAborted += OnCompleted;
            _ed.LayoutUpdated += OnLayout;
            _ed.Diagnostics.ResetNodeSharpMax();
            _d0 = _ed.Diagnostics.Snapshot();
            _gc0 = GC.CollectionCount(0); _gc1 = GC.CollectionCount(1); _gc2 = GC.CollectionCount(2);
            _gcPause0 = GC.GetTotalPauseDuration();
            _alloc0 = GC.GetTotalAllocatedBytes(false);
            _blocking0 = GC.GetGCMemoryInfo(GCKind.FullBlocking).Index;
            _background0 = GC.GetGCMemoryInfo(GCKind.Background).Index;
            _proc0 = Process.GetCurrentProcess().TotalProcessorTime;
            _ui0 = UiCpuTicks();
            _t0 = Stopwatch.GetTimestamp();
        }

        public PhaseCounters Stop()
        {
            double wall = (Stopwatch.GetTimestamp() - _t0) * 1000.0 / Stopwatch.Frequency;
            double ui = (UiCpuTicks() - _ui0) / 10000.0;
            double proc = (Process.GetCurrentProcess().TotalProcessorTime - _proc0).TotalMilliseconds;
            _dispatcher.Hooks.OperationStarted -= OnStarted;
            _dispatcher.Hooks.OperationCompleted -= OnCompleted;
            _dispatcher.Hooks.OperationAborted -= OnCompleted;
            _ed.LayoutUpdated -= OnLayout;
            var d = _ed.Diagnostics;
            var sorted = _renderOps.OrderBy(x => x).ToList();
            return new PhaseCounters
            {
                WallMs = wall,
                UiCpuMs = ui,
                OtherCpuMs = Math.Max(0, proc - ui),
                Gc0 = GC.CollectionCount(0) - _gc0,
                Gc1 = GC.CollectionCount(1) - _gc1,
                Gc2 = GC.CollectionCount(2) - _gc2,
                GcPauseMs = (GC.GetTotalPauseDuration() - _gcPause0).TotalMilliseconds,
                AllocMb = (GC.GetTotalAllocatedBytes(false) - _alloc0) / 1048576.0,
                Gen2Blocking = GC.GetGCMemoryInfo(GCKind.FullBlocking).Index > _blocking0 ? 1 : 0,
                Gen2Background = GC.GetGCMemoryInfo(GCKind.Background).Index > _background0 ? 1 : 0,
                RenderOps = sorted.Count,
                RenderOpMs = sorted.Sum(),
                RenderOpP95Ms = sorted.Count == 0 ? 0 : sorted[Math.Min(sorted.Count - 1, (int)Math.Ceiling(sorted.Count * 0.95) - 1)],
                RenderOpMaxMs = sorted.Count == 0 ? 0 : sorted[sorted.Count - 1],
                InputOpMs = _inputMs,
                LayoutPasses = _layoutPasses,
                CanvasMeasures = d.CanvasMeasures - _d0.CanvasMeasures,
                CanvasArranges = d.CanvasArranges - _d0.CanvasArranges,
                CanvasLayoutMs = d.CanvasMeasureMs - _d0.CanvasMeasureMs + d.CanvasArrangeMs - _d0.CanvasArrangeMs,
                DirectArranges = d.DirectArranges - _d0.DirectArranges,
                ContainerArranges = d.ContainerArranges - _d0.ContainerArranges,
                SocketAnchorUpdates = d.SocketAnchorUpdates - _d0.SocketAnchorUpdates,
                EditorFrameMs = d.EditorFrameMs - _d0.EditorFrameMs,
                CullMs = d.CullMs - _d0.CullMs,
                StaticRenders = d.StaticRenders - _d0.StaticRenders,
                LiveRenders = d.LiveRenders - _d0.LiveRenders,
                VisibilityChanges = d.VisibilityChanges - _d0.VisibilityChanges,
                CacheModeChanges = d.CacheModeChanges - _d0.CacheModeChanges,
                VisibleCacheModeChanges = d.VisibleCacheModeChanges - _d0.VisibleCacheModeChanges,
                CacheScaleRefreshes = d.CacheScaleRefreshes - _d0.CacheScaleRefreshes,
                GestureCacheRescales = d.GestureCacheRescales - _d0.GestureCacheRescales,
                NodeSharpEvents = d.NodeSharpEvents - _d0.NodeSharpEvents,
                NodeSharpMaxMs = d.NodeSharpMaxMs,
                NodesSoftAtEndMs = _ed.NodesSoftForMs,
                ZIndexChanges = d.ZIndexChanges - _d0.ZIndexChanges,
                ContainersPrepared = d.ContainersPrepared - _d0.ContainersPrepared,
                ContainerPrepareMs = d.ContainerPrepareMs - _d0.ContainerPrepareMs,
                SocketRegistrationMs = d.SocketRegistrationMs - _d0.SocketRegistrationMs,
                StaticRenderMs = d.StaticRenderMs - _d0.StaticRenderMs,
                LiveRenderMs = d.LiveRenderMs - _d0.LiveRenderMs,
                RigidRenders = d.RigidRenders - _d0.RigidRenders,
                RigidRenderMs = d.RigidRenderMs - _d0.RigidRenderMs,
                RigidMoves = d.RigidMoves - _d0.RigidMoves,
                StaticGeometries = d.LastStaticGeometries,
                StaticCacheWidth = d.LastStaticCacheWidth,
                StaticCacheHeight = d.LastStaticCacheHeight,
            };
        }

        /// <summary>The longest dispatcher operations of the phase, for the log: priority and milliseconds.</summary>
        public string TopOps(int count)
            => string.Join(" ", _allOps.OrderByDescending(o => o.Ms).Take(count)
                .Select(o => ScenarioReport.Line($"{o.Priority}:{o.Ms:F1}ms")));

        public string OpsByPriority()
            => string.Join(" ", _allOps.GroupBy(o => o.Priority).OrderByDescending(g => g.Sum(o => o.Ms))
                .Select(g => ScenarioReport.Line($"{g.Key}={g.Sum(o => o.Ms):F1}ms/{g.Count()}")));

        private void OnLayout(object? sender, EventArgs e) => _layoutPasses++;

        private void OnStarted(object? sender, DispatcherHookEventArgs e) => _opStarts.Push(Stopwatch.GetTimestamp());

        private void OnCompleted(object? sender, DispatcherHookEventArgs e)
        {
            if (_opStarts.Count == 0)
            {
                return;
            }
            double ms = (Stopwatch.GetTimestamp() - _opStarts.Pop()) * 1000.0 / Stopwatch.Frequency;
            var p = e.Operation.Priority;
            _allOps.Add((p, ms));
            if (p == DispatcherPriority.Render)
            {
                _renderOps.Add(ms);
            }
            else if (p == DispatcherPriority.Input)
            {
                _inputMs += ms;
            }
        }

        private static long UiCpuTicks()
            => GetThreadTimes(GetCurrentThread(), out _, out _, out long kernel, out long user) ? kernel + user : 0;

        [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentThread();

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetThreadTimes(IntPtr thread, out long creation, out long exit, out long kernel, out long user);
    }
}
