using System;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Threading;
using FastNodes.Demo;

namespace FastNodes.Playground
{
    public partial class MainWindow : Window
    {
        public MainWindow()
        {
            InitializeComponent();
            var vm = new MainViewModel();
            vm.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(MainViewModel.Nodes))
                {
                    Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => Editor.FitToContent()));
                }
            };
            DataContext = vm;
            vm.LoadStress(500, 5000);
            foreach (var dp in new[] { NodeGraphView.ZoomProperty, NodeGraphView.ViewportOffsetProperty })
            {
                DependencyPropertyDescriptor.FromProperty(dp, typeof(NodeGraphView)).AddValueChanged(Editor, (_, _) => UpdateViewInfo());
            }
            Editor.PreviewMouseMove += (_, e) => { _mouse = e.GetPosition(Editor); UpdateViewInfo(); };
            Loaded += (_, _) => UpdateViewInfo();
            _demos = new PlaygroundDemos(Editor, EventsLog, Minimap);
        }

        private readonly PlaygroundDemos _demos;

        private Point? _mouse;

        private void OnDemo(object sender, RoutedEventArgs e)
        {
            var box = (System.Windows.Controls.CheckBox)sender;
            _demos.Set((string)box.Tag, box.IsChecked == true);
        }

        // screen = world * Zoom + ViewportOffset, so the canvas top-left is -ViewportOffset / Zoom.
        private void UpdateViewInfo()
        {
            double z = Editor.Zoom;
            var o = Editor.ViewportOffset;
            string m = _mouse is Point p ? string.Create(CultureInfo.InvariantCulture, $"{(p.X - o.X) / z:F1}, {(p.Y - o.Y) / z:F1}") : "-";
            ViewInfo.Text = string.Create(CultureInfo.InvariantCulture,
                $"zoom {z:F3}\ntop-left {-o.X / z:F1}, {-o.Y / z:F1}\noffset {o.X:F1}, {o.Y:F1}\nmouse {m}");
        }

        private void OnFit(object sender, RoutedEventArgs e) => Editor.FitToContent();
    }
}
