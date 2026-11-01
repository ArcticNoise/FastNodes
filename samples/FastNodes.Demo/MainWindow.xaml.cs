using System.Globalization;
using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using FastNodes.Core;

namespace FastNodes.Demo
{
    public partial class MainWindow : Window
    {
        private readonly DispatcherTimer _hudTimer;
        private TimeSpan _lastRender = TimeSpan.MinValue;

        public MainWindow()
        {
            InitializeComponent();
            CompositionTarget.Rendering += OnRendering;
            _hudTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Background, (_, __) => UpdateHud(), Dispatcher);
            _hudTimer.Start();
            Editor.Loaded += (_, __) => Editor.FitToContent();
            DataContextChanged += (_, e) =>
            {
                if (e.NewValue is MainViewModel vm)
                {
                    vm.PropertyChanged += (__, pe) =>
                    {
                        if (pe.PropertyName == nameof(MainViewModel.Nodes))
                        {
                            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => Editor.FitToContent()));
                        }
                    };
                }
            };
        }

        /// <summary>Frame intervals since the last reset (ms). The HUD and the scenario read it.</summary>
        public FrameTimeStats Frames { get; } = new FrameTimeStats(4096);

        /// <summary>Connection layer render cost per frame (ms).</summary>
        public FrameTimeStats ConnectionRender { get; } = new FrameTimeStats(4096);

        /// <summary>RenderingTime delta of the last frame (ms), the clock WPF uses for animations; 0 on the first frame.</summary>
        public double LastRenderingIntervalMs { get; private set; }

        /// <summary>The 250 ms HUD refresh. Off removes its text layout and render from a low-instrumentation phase.</summary>
        public bool HudEnabled
        {
            get => _hudTimer.IsEnabled;
            set => _hudTimer.IsEnabled = value;
        }

        /// <summary>Raised once per presented frame.</summary>
        public event Action? FrameRendered;

        private void OnRendering(object? sender, EventArgs e)
        {
            // Rendering can fire more than once per frame; RenderingTime only advances on real frames.
            var t = ((RenderingEventArgs)e).RenderingTime;
            if (t == _lastRender)
            {
                return;
            }
            LastRenderingIntervalMs = _lastRender != TimeSpan.MinValue ? (t - _lastRender).TotalMilliseconds : 0;
            if (_lastRender != TimeSpan.MinValue)
            {
                Frames.Add(LastRenderingIntervalMs);
            }
            _lastRender = t;
            // Sample connection drawing only on frames where the editor drew connections; otherwise the last value repeats.
            var d = Editor.Diagnostics;
            long renders = d.StaticRenders + d.LiveRenders + d.RigidRenders;
            double ms = d.StaticRenderMs + d.LiveRenderMs + d.RigidRenderMs;
            if (renders != _lastConnRenders)
            {
                ConnectionRender.Add(ms - _lastConnMs);
            }
            _lastConnRenders = renders;
            _lastConnMs = ms;
            FrameRendered?.Invoke();
        }

        private long _lastConnRenders;
        private double _lastConnMs;

        /// <summary>
        /// Scenario ablation: no grid. The editor draws the grid into the cached connection bitmap, so this measures only what
        /// the grid adds to static renders.
        /// </summary>
        public void SetGridVisible(bool visible) => Editor.GridSpacing = visible ? 32 : 0;

        /// <summary>
        /// Scenario ablation: hide the connection layer or the node panel without touching the graph. The grid is drawn in the
        /// connection layer, so hiding connections hides the grid too.
        /// </summary>
        public void SetLayerVisible(string part, bool visible)
        {
            UIElement? layer = part == "nodes"
                ? FindChild<NodeCanvas>(Editor)
                : Editor.Template.FindName("PART_Connections", Editor) as UIElement;
            if (layer != null)
            {
                layer.Visibility = visible ? Visibility.Visible : Visibility.Hidden;
            }
        }

        private static T? FindChild<T>(DependencyObject root) where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                var child = VisualTreeHelper.GetChild(root, i);
                if (child is T t)
                {
                    return t;
                }
                var deeper = FindChild<T>(child);
                if (deeper != null)
                {
                    return deeper;
                }
            }
            return null;
        }

        private void UpdateHud()
        {
            // On-screen text for a person, so it follows the user's culture on purpose. Nothing parses it.
            var c = CultureInfo.CurrentCulture;
            Hud.Text =
                string.Create(c, $"fps {Frames.Fps,6:F1}  frame p50 {Frames.Percentile(50),5:F1}  p95 {Frames.Percentile(95),5:F1}  max {Frames.Max,6:F1} ms\n") +
                string.Create(c, $"nodes {Editor.NodeCount} (visible {Editor.VisibleNodeCount})  connections {Editor.ConnectionCount} (drawn {Editor.DrawnConnectionCount}, live {Editor.LiveConnectionCount})\n") +
                string.Create(c, $"connection draw p95 {ConnectionRender.Percentile(95),5:F2} ms  zoom {Editor.Zoom:F2}  mode {Editor.Mode}  mem {Environment.WorkingSet / 1048576} MB");
        }

        private void OnFit(object sender, RoutedEventArgs e) => Editor.FitToContent();

        private void OnSnap(object sender, RoutedEventArgs e)
            => Editor.GridSnap = ((System.Windows.Controls.CheckBox)sender).IsChecked == true ? 20 : 0;
    }
}
