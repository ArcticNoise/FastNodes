using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using FastNodes;

namespace FastNodes.Demo
{
    /// <summary>
    /// Splits a load into timed markers so the time outside canvas layout can be attributed. Markers are container
    /// generation, every LayoutUpdated, long dispatcher operations, the Loaded broadcast and the first rendered frames.
    /// Each marker carries the time since <see cref="Start"/>, the UI-thread allocation, GC counts and the editor's
    /// layout counters at that moment, so the deltas between two markers show what ran in between.
    /// </summary>
    internal sealed class LoadTimeline
    {
        private const int MaxLayoutMarks = 24;
        private const int MaxRenderMarks = 6;
        private const double LongOpMs = 20;

        private static LoadTimeline? _active;
        private static bool _registered;
        private readonly NodeGraphView _ed;
        private readonly List<string> _marks = new List<string>();
        private readonly Dictionary<DispatcherOperation, (double T, long Alloc)> _ops = new Dictionary<DispatcherOperation, (double, long)>();
        private long _t0, _a0;
        private int _gc0, _gc1, _gc2;
        private int _layouts, _renders, _loaded, _priorityChanges;
        private double _lastMark;
        private long _lastAlloc;
        private TimeSpan _lastRenderingTime = TimeSpan.MinValue;
        private bool _genStarted;
        private double _loadedLastT;
        private int _loadedReported;

        public LoadTimeline(NodeGraphView editor)
        {
            _ed = editor;
            if (_registered)
            {
                return;
            }
            _registered = true;
            EventManager.RegisterClassHandler(typeof(FrameworkElement), FrameworkElement.LoadedEvent, new RoutedEventHandler((s, e) => _active?.OnLoaded()), true);
        }

        public void Start()
        {
            _marks.Clear();
            _ops.Clear();
            _layouts = _renders = _loaded = _loadedReported = _priorityChanges = 0;
            _genStarted = false;
            _lastRenderingTime = TimeSpan.MinValue;
            _gc0 = GC.CollectionCount(0);
            _gc1 = GC.CollectionCount(1);
            _gc2 = GC.CollectionCount(2);
            _a0 = _lastAlloc = GC.GetAllocatedBytesForCurrentThread();
            _t0 = Stopwatch.GetTimestamp();
            _lastMark = 0;
            _active = this;
            Mark("start");
            _ed.ItemContainerGenerator.StatusChanged += OnStatus;
            _ed.LayoutUpdated += OnLayout;
            CompositionTarget.Rendering += OnRendering;
            var hooks = _ed.Dispatcher.Hooks;
            hooks.OperationStarted += OnOpStarted;
            hooks.OperationCompleted += OnOpEnded;
            hooks.OperationAborted += OnOpEnded;
            hooks.OperationPriorityChanged += OnPriorityChanged;
        }

        /// <summary>Stops recording. Returns the markers in order, then one summary line with automation state.</summary>
        public IReadOnlyList<string> Stop()
        {
            ReportLoaded();
            Mark("end");
            _active = null;
            _ed.ItemContainerGenerator.StatusChanged -= OnStatus;
            _ed.LayoutUpdated -= OnLayout;
            CompositionTarget.Rendering -= OnRendering;
            var hooks = _ed.Dispatcher.Hooks;
            hooks.OperationStarted -= OnOpStarted;
            hooks.OperationCompleted -= OnOpEnded;
            hooks.OperationAborted -= OnOpEnded;
            hooks.OperationPriorityChanged -= OnPriorityChanged;
            var lines = new List<string>(_marks)
            {
                string.Create(CultureInfo.InvariantCulture,
                    $"summary layout_updated={_layouts} rendering={_renders} loaded={_loaded} priority_changes={_priorityChanges} {Automation()}"),
            };
            return lines;
        }

        /// <summary>
        /// Whether a UI Automation client listens. With one attached, every layout pass also raises automation events and
        /// builds peers, which costs UI time that our counters do not see.
        /// </summary>
        private string Automation()
        {
            bool structure = AutomationPeer.ListenerExists(AutomationEvents.StructureChanged);
            bool property = AutomationPeer.ListenerExists(AutomationEvents.PropertyChanged);
            bool focus = AutomationPeer.ListenerExists(AutomationEvents.AutomationFocusChanged);
            bool editorPeer = UIElementAutomationPeer.FromElement(_ed) != null;
            int checkedNodes = 0, withPeer = 0;
            foreach (var item in _ed.Items)
            {
                if (checkedNodes >= 50)
                {
                    break;
                }
                if (_ed.ItemContainerGenerator.ContainerFromItem(item) is UIElement c)
                {
                    checkedNodes++;
                    if (UIElementAutomationPeer.FromElement(c) != null)
                    {
                        withPeer++;
                    }
                }
            }
            return string.Create(CultureInfo.InvariantCulture,
                $"uia_listeners structure={OnOff(structure)} property={OnOff(property)} focus={OnOff(focus)} editor_peer={OnOff(editorPeer)} container_peers={withPeer}/{checkedNodes}");
        }

        private static string OnOff(bool b) => b ? "yes" : "no";

        private double Ms() => (Stopwatch.GetTimestamp() - _t0) * 1000.0 / Stopwatch.Frequency;

        private void Mark(string name)
        {
            double t = Ms();
            long alloc = GC.GetAllocatedBytesForCurrentThread();
            var d = _ed.Diagnostics;
            _marks.Add(string.Create(CultureInfo.InvariantCulture,
                $"{name} t={t:F1}ms dt={t - _lastMark:F1}ms alloc={(alloc - _a0) / 1048576.0:F1}MB d_alloc={(alloc - _lastAlloc) / 1048576.0:F1}MB gc={GC.CollectionCount(0) - _gc0}/{GC.CollectionCount(1) - _gc1}/{GC.CollectionCount(2) - _gc2} canvas_measures={d.CanvasMeasures} canvas_arranges={d.CanvasArranges} container_arranges={d.ContainerArranges} anchors={d.SocketAnchorUpdates}"));
            _lastMark = t;
            _lastAlloc = alloc;
        }

        private void OnStatus(object? sender, EventArgs e)
        {
            var status = _ed.ItemContainerGenerator.Status;
            if (status == GeneratorStatus.GeneratingContainers && !_genStarted)
            {
                _genStarted = true;
                Mark("generate_start");
            }
            else if (status == GeneratorStatus.ContainersGenerated && _genStarted)
            {
                Mark("generate_end");
            }
        }

        private void OnLayout(object? sender, EventArgs e)
        {
            if (++_layouts <= MaxLayoutMarks)
            {
                Mark(string.Create(CultureInfo.InvariantCulture, $"layout_updated#{_layouts}"));
            }
        }

        private void OnRendering(object? sender, EventArgs e)
        {
            // Rendering can fire more than once per frame; RenderingTime only advances on real frames.
            var t = ((RenderingEventArgs)e).RenderingTime;
            if (t == _lastRenderingTime)
            {
                return;
            }
            _lastRenderingTime = t;
            if (++_renders <= MaxRenderMarks)
            {
                Mark(string.Create(CultureInfo.InvariantCulture, $"rendering#{_renders}"));
            }
        }

        private void OnLoaded()
        {
            if (_loaded++ == 0)
            {
                Mark("loaded_first");
            }
            _loadedLastT = Ms();
        }

        /// <summary>The last Loaded event of a run so far, as a note: a marker per event would cost more than the events.</summary>
        private void ReportLoaded()
        {
            if (_loaded == _loadedReported)
            {
                return;
            }
            _loadedReported = _loaded;
            _marks.Add(string.Create(CultureInfo.InvariantCulture, $"loaded_last t={_loadedLastT:F1}ms events={_loaded}"));
        }

        private void OnOpStarted(object? sender, DispatcherHookEventArgs e)
            => _ops[e.Operation] = (Ms(), GC.GetAllocatedBytesForCurrentThread());

        private void OnOpEnded(object? sender, DispatcherHookEventArgs e)
        {
            if (!_ops.TryGetValue(e.Operation, out var start))
            {
                return;
            }
            _ops.Remove(e.Operation);
            double dur = Ms() - start.T;
            if (dur < LongOpMs)
            {
                return;
            }
            ReportLoaded();
            Mark(string.Create(CultureInfo.InvariantCulture,
                $"op_end[{e.Operation.Priority}] began={start.T:F1}ms ran={dur:F1}ms op_alloc={(GC.GetAllocatedBytesForCurrentThread() - start.Alloc) / 1048576.0:F1}MB"));
        }

        private void OnPriorityChanged(object? sender, DispatcherHookEventArgs e) => _priorityChanges++;
    }
}
