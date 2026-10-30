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
            var zoomDp = System.ComponentModel.DependencyPropertyDescriptor.FromProperty(NodeEditor.ZoomProperty, typeof(NodeEditor));
            var offsetDp = System.ComponentModel.DependencyPropertyDescriptor.FromProperty(NodeEditor.ViewportOffsetProperty, typeof(NodeEditor));
            zoomDp.AddValueChanged(Editor, (_, __) => UpdateGrid());
            offsetDp.AddValueChanged(Editor, (_, __) => UpdateGrid());
            DataContextChanged += (_, e) =>
            {
                if (e.NewValue is MainViewModel vm)
                    vm.PropertyChanged += (__, pe) =>
                    {
                        if (pe.PropertyName == nameof(MainViewModel.Nodes))
                            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => Editor.FitToContent()));
                    };
            };
        }

        /// <summary>Frame intervals since the last reset (ms). The HUD and the scenario read it.</summary>
        public FrameTimeStats Frames { get; } = new FrameTimeStats(4096);

        /// <summary>Connection layer render cost per frame (ms).</summary>
        public FrameTimeStats ConnectionRender { get; } = new FrameTimeStats(4096);

        /// <summary>Raised once per presented frame.</summary>
        public event Action? FrameRendered;

        private void OnRendering(object? sender, EventArgs e)
        {
            // Rendering can fire more than once per frame; RenderingTime only advances on real frames.
            var t = ((RenderingEventArgs)e).RenderingTime;
            if (t == _lastRender) return;
            if (_lastRender != TimeSpan.MinValue) Frames.Add((t - _lastRender).TotalMilliseconds);
            _lastRender = t;
            // Sample connection drawing only on frames where the editor drew connections; otherwise the last value repeats.
            var d = Editor.Diagnostics;
            long renders = d.StaticRenders + d.LiveRenders;
            double ms = d.StaticRenderMs + d.LiveRenderMs;
            if (renders != _lastConnRenders) ConnectionRender.Add(ms - _lastConnMs);
            _lastConnRenders = renders;
            _lastConnMs = ms;
            FrameRendered?.Invoke();
        }

        private long _lastConnRenders;
        private double _lastConnMs;

        /// <summary>
        /// Keeps grid dots 16 to 64 screen pixels apart at any zoom by changing the tile size, instead of scaling the brush with
        /// a transform. A scaled tile brush makes WPF re-rasterize the tile at every zoom step, and at low zoom it tiles thousands of tiny cells.
        /// </summary>
        private void UpdateGrid()
        {
            if (GridBrush.IsFrozen) return;
            double s = 32 * Editor.Zoom;
            while (s < 16) s *= 2;
            while (s >= 64) s /= 2;
            var o = Editor.ViewportOffset;
            double x = o.X % s, y = o.Y % s;
            GridBrush.Viewport = new Rect(x, y, s, s);
        }

        /// <summary>Scenario ablation: replace the grid with a flat color.</summary>
        public void SetGridVisible(bool visible)
        {
            if (visible) { Editor.Background = GridBrush; UpdateGrid(); }
            else Editor.Background = new SolidColorBrush(Color.FromRgb(0x1B, 0x1D, 0x22));
        }

        /// <summary>Scenario ablation: hide the connection layer or the node panel without touching the graph.</summary>
        public void SetLayerVisible(string part, bool visible)
        {
            UIElement? layer = part == "nodes"
                ? FindChild<NodeCanvas>(Editor)
                : Editor.Template.FindName("PART_Connections", Editor) as UIElement;
            if (layer != null) layer.Visibility = visible ? Visibility.Visible : Visibility.Hidden;
        }

        private static T? FindChild<T>(DependencyObject root) where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                var child = VisualTreeHelper.GetChild(root, i);
                if (child is T t) return t;
                var deeper = FindChild<T>(child);
                if (deeper != null) return deeper;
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
