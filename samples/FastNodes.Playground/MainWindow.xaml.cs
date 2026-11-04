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
            _vm = vm;
            _subgraphs = new SubgraphController(Editor);
            Editor.SubgraphHost = _subgraphs;
            Editor.UndoSink = _subgraphs;
            Editor.ConnectCommand = _subgraphs.ConnectCommand;
            Editor.DisconnectCommand = _subgraphs.DisconnectCommand;
            Editor.DeleteNodesCommand = _subgraphs.DeleteNodesCommand;
            Editor.InsertRerouteCommand = _subgraphs.InsertRerouteCommand;
            Editor.CreateZipTieCommand = _subgraphs.CreateZipTieCommand;
            Editor.RemoveZipTieCommand = _subgraphs.RemoveZipTieCommand;
            Editor.UndoCommand = _subgraphs.UndoCommand;
            Editor.RedoCommand = _subgraphs.RedoCommand;
            Breadcrumb.DataContext = _subgraphs;
            vm.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName is nameof(MainViewModel.Nodes) or nameof(MainViewModel.Connections))
                {
                    _subgraphs.Reset(vm.Nodes, vm.Connections);
                }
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

        private readonly MainViewModel _vm;

        private readonly SubgraphController _subgraphs;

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
                $"zoom {z:F3}\ntop-left {-o.X / z:F1}, {-o.Y / z:F1}\noffset {o.X:F1}, {o.Y:F1}\nmouse {m}\nwire tile cache {Editor.ParkedTileLevelCount} levels, {Editor.ParkedTileBytes / (1024 * 1024)} MB");
        }

        private void OnExperiment(object sender, RoutedEventArgs e)
        {
            _vm.Clear();
            ExperimentScene.Build(_vm.Nodes, _vm.Connections);
            _subgraphs.Reset(_vm.Nodes, _vm.Connections);
        }

        private void OnFit(object sender, RoutedEventArgs e) => Editor.FitToContent();

        private void OnLayoutAlgorithm(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            if (Editor != null)
            {
                Editor.AutoLayoutOptions = new FastNodes.Core.LayoutOptions { Algorithm = (FastNodes.Core.EAutoLayoutAlgorithm)LayoutAlgorithm.SelectedIndex };
            }
        }
    }
}
