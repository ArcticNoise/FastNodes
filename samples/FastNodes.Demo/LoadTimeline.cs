using System;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls.Primitives;
using FastNodes;

namespace FastNodes.Demo
{
    /// <summary>
    /// Splits a load into wall-clock windows so the time outside canvas layout can be attributed:
    /// container generation, the layout pass up to LayoutUpdated, and the Loaded event broadcast.
    /// Times are milliseconds since <see cref="Start"/>; allocations are on the UI thread.
    /// </summary>
    internal sealed class LoadTimeline
    {
        private static LoadTimeline? _active;
        private static bool _registered;
        private readonly NodeEditor _ed;
        private long _t0, _a0;
        private double _genStart = double.NaN, _genEnd = double.NaN, _layout = double.NaN, _loadedFirst = double.NaN, _loadedLast = double.NaN;
        private long _genAlloc0, _genAlloc, _loadedAlloc0, _loadedAlloc;
        private int _loaded;

        public LoadTimeline(NodeEditor editor)
        {
            _ed = editor;
            if (_registered) return;
            _registered = true;
            EventManager.RegisterClassHandler(typeof(FrameworkElement), FrameworkElement.LoadedEvent, new RoutedEventHandler((s, e) => _active?.OnLoaded()), true);
        }

        public void Start()
        {
            _genStart = _genEnd = _layout = _loadedFirst = _loadedLast = double.NaN;
            _loaded = 0;
            _genAlloc = _loadedAlloc = 0;
            _a0 = GC.GetAllocatedBytesForCurrentThread();
            _t0 = Stopwatch.GetTimestamp();
            _active = this;
            _ed.ItemContainerGenerator.StatusChanged += OnStatus;
            _ed.LayoutUpdated += OnLayout;
        }

        /// <summary>Stops recording and returns one log line.</summary>
        public string Stop()
        {
            double end = Ms();
            long alloc = GC.GetAllocatedBytesForCurrentThread() - _a0;
            _active = null;
            _ed.ItemContainerGenerator.StatusChanged -= OnStatus;
            _ed.LayoutUpdated -= OnLayout;
            return string.Create(CultureInfo.InvariantCulture,
                $"generate={_genStart:F0}..{_genEnd:F0}ms ({_genAlloc / 1048576.0:F1}MB) first_layout_updated={_layout:F0}ms loaded_broadcast={_loadedFirst:F0}..{_loadedLast:F0}ms ({_loaded} events, {_loadedAlloc / 1048576.0:F1}MB) end={end:F0}ms ui_alloc={alloc / 1048576.0:F1}MB");
        }

        private double Ms() => (Stopwatch.GetTimestamp() - _t0) * 1000.0 / Stopwatch.Frequency;

        private void OnStatus(object? sender, EventArgs e)
        {
            var status = _ed.ItemContainerGenerator.Status;
            if (status == GeneratorStatus.GeneratingContainers && double.IsNaN(_genStart)) { _genStart = Ms(); _genAlloc0 = GC.GetAllocatedBytesForCurrentThread(); }
            else if (status == GeneratorStatus.ContainersGenerated && !double.IsNaN(_genStart)) { _genEnd = Ms(); _genAlloc = GC.GetAllocatedBytesForCurrentThread() - _genAlloc0; }
        }

        private void OnLayout(object? sender, EventArgs e)
        {
            if (double.IsNaN(_layout)) _layout = Ms();
        }

        private void OnLoaded()
        {
            if (_loaded++ == 0) { _loadedFirst = Ms(); _loadedAlloc0 = GC.GetAllocatedBytesForCurrentThread(); }
            _loadedLast = Ms();
            _loadedAlloc = GC.GetAllocatedBytesForCurrentThread() - _loadedAlloc0;
        }
    }
}
