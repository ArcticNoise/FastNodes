using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using FastNodes.Demo;
using FastNodes.Playground;
using Xunit;

namespace FastNodes.Wpf.Tests
{
    public class PlaygroundSceneTests
    {
        [Fact]
        public void The_experiment_scene_wires_fifty_showcase_nodes_into_valid_connections()
        {
            var nodes = new List<NodeViewModel>();
            var connections = new List<ConnectionViewModel>();
            ExperimentScene.Build(nodes, connections);

            Assert.Equal(50, nodes.Count);
            Assert.Equal(50, connections.Count);
            Assert.All(connections, c =>
            {
                Assert.False(c.Source.IsInput);
                Assert.True(c.Target.IsInput);
                Assert.True(c.Target.Accepts(c.Source));
                Assert.Contains(c.Source.Node, nodes);
                Assert.Contains(c.Target.Node, nodes);
            });
            Assert.Equal(connections.Count, connections.Select(c => c.Target).Distinct().Count());
            Assert.Equal(nodes.Count, nodes.Select(n => n.Position).Distinct().Count());
        }

        [Fact]
        public void The_experiment_button_loads_the_scene_into_the_playground() => RunPlayground(w =>
        {
            var editor = (NodeGraphView)w.FindName("Editor");
            var minimap = (NodeGraphMinimap)w.FindName("Minimap");
            var button = Find<Button>(w, "Experiment 50");
            Find<CheckBox>(w, "Minimap").IsChecked = true;

            button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Settle(w);

            Assert.Equal(50, editor.NodeCount);
            var items = ((IEnumerable<NodeViewModel>)editor.ItemsSource).ToList();
            Assert.Equal(50, items.Count);
            Assert.Equal(50, ((IEnumerable<ConnectionViewModel>)editor.ConnectionsSource!).Count());
            Assert.All(items, n => Assert.True(editor.GetNodeBounds(n)!.Value.Width > 0));
            Assert.Equal(editor.ContentBounds, minimap.WorldArea);
        });

        [Fact]
        public void The_minimap_follows_a_subgraph_and_its_level() => RunPlayground(w =>
        {
            var editor = (NodeGraphView)w.FindName("Editor");
            var minimap = (NodeGraphMinimap)w.FindName("Minimap");
            Find<CheckBox>(w, "Minimap").IsChecked = true;
            Find<Button>(w, "Experiment 50").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Settle(w);
            editor.SelectAll();
            Settle(w);

            Execute(NodeGraphCommands.CreateSubgraph, editor, w);
            Assert.Equal(1, editor.NodeCount);
            Assert.True(minimap.WorldArea.Width > 0);
            Assert.Equal(editor.ContentBounds, minimap.WorldArea);

            editor.SelectAll();
            Execute(NodeGraphCommands.EnterSubgraph, editor, w);
            Assert.True(editor.NodeCount >= 50);
            Assert.Equal(editor.ContentBounds, minimap.WorldArea);

            Execute(NodeGraphCommands.ExitSubgraph, editor, w);
            Assert.Equal(1, editor.NodeCount);
            Assert.Equal(editor.ContentBounds, minimap.WorldArea);
        });

        private static void Execute(System.Windows.Input.RoutedCommand command, NodeGraphView editor, Window w)
        {
            Assert.True(command.CanExecute(null, editor));
            command.Execute(null, editor);
            Settle(w);
        }

        private static T Find<T>(DependencyObject root, string content) where T : ContentControl =>
            Walk(root).OfType<T>().First(c => Equals(c.Content, content));

        private static IEnumerable<DependencyObject> Walk(DependencyObject root)
        {
            yield return root;
            foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            {
                foreach (var d in Walk(child))
                {
                    yield return d;
                }
            }
        }

        private static void Settle(Window w)
        {
            for (int i = 0; i < 10; i++)
            {
                w.UpdateLayout();
                Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ApplicationIdle, new Action(() => { }));
            }
        }

        private static void RunPlayground(Action<Window> body)
        {
            Exception? error = null;
            var t = new Thread(() =>
            {
                Window? w = null;
                try
                {
                    w = new MainWindow { Left = -20000, Top = -20000, Width = 1200, Height = 800, ShowInTaskbar = false, ShowActivated = false };
                    w.WindowState = WindowState.Normal;
                    w.Show();
                    Settle(w);
                    body(w);
                }
                catch (Exception e)
                {
                    error = e;
                }
                finally
                {
                    w?.Close();
                    Dispatcher.CurrentDispatcher.InvokeShutdown();
                }
            });
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
            t.Join();
            if (error != null)
            {
                ExceptionDispatchInfo.Capture(error).Throw();
            }
        }
    }
}
