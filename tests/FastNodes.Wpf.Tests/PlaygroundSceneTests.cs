using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using FastNodes.Core;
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

        /// <summary>Puts one pin on the first wire of the experiment scene and returns it.</summary>
        private static RerouteNode Pin(Window w, NodeGraphView editor)
        {
            Find<Button>(w, "Experiment 50").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Settle(w);
            var wire = ((IEnumerable<ConnectionViewModel>)editor.ConnectionsSource!).First();
            var a = editor.GetSocketPosition(wire.Source)!.Value;
            var b = editor.GetSocketPosition(wire.Target)!.Value;
            Assert.True(editor.InsertReroute(wire, new Point((a.X + b.X) / 2, (a.Y + b.Y) / 2)));
            Settle(w);
            var pin = ((IEnumerable<NodeViewModel>)editor.ItemsSource).OfType<RerouteNode>().Single();
            // Zoom in on the pin: at the scene's overview zoom the socket pick tolerance (4 px / zoom) covers the whole 28x16 body.
            editor.ZoomTo(new Rect(pin.Position.X - 100, pin.Position.Y - 100, RerouteNode.Width + 200, RerouteNode.Height + 200));
            Settle(w);
            return pin;
        }

        [Fact]
        public void A_pin_is_a_mini_node_dragged_by_its_whole_body_with_real_sockets_on_its_edges() => RunPlayground(w =>
        {
            var editor = (NodeGraphView)w.FindName("Editor");
            var pin = Pin(w, editor);
            var p = pin.Position;
            var center = editor.WorldToScreen(new Point(p.X + RerouteNode.Width / 2, p.Y + RerouteNode.Height / 2));
            var body = editor.HitTest(center);
            Assert.Equal(EHitKind.Node, body.Kind);
            Assert.Same(pin, body.Node);
            // Anywhere on the body away from the sockets is still the body (the old centre circle was the only grab spot).
            Assert.Equal(EHitKind.Node, editor.HitTest(editor.WorldToScreen(new Point(p.X + RerouteNode.Width / 2, p.Y + 2))).Kind);
            var input = editor.GetSocketPosition(pin.Input)!.Value;
            var output = editor.GetSocketPosition(pin.Output)!.Value;
            Assert.Equal(p.X, input.X, 1);
            Assert.Equal(p.X + RerouteNode.Width, output.X, 1);
            Assert.Equal(p.Y + RerouteNode.Height / 2, input.Y, 1);
            Assert.Same(pin.Input, editor.HitTest(editor.WorldToScreen(input)).Socket);
            Assert.Same(pin.Output, editor.HitTest(editor.WorldToScreen(output)).Socket);
        });

        [Fact]
        public void Rotating_a_pin_turns_its_sockets_and_round_trips_through_undo() => RunPlayground(w =>
        {
            var editor = (NodeGraphView)w.FindName("Editor");
            var pin = Pin(w, editor);
            var c = new Point(pin.Position.X + RerouteNode.Width / 2, pin.Position.Y + RerouteNode.Height / 2);
            Assert.True(editor.RotateReroute(pin, 6));
            Settle(w);
            Assert.Equal(90, pin.Angle);
            // Clockwise 90°: input on top, output at the bottom of the body centre.
            var input = editor.GetSocketPosition(pin.Input)!.Value;
            var output = editor.GetSocketPosition(pin.Output)!.Value;
            Assert.Equal(c.X, input.X, 1);
            Assert.Equal(c.Y - RerouteNode.Width / 2, input.Y, 1);
            Assert.Equal(c.X, output.X, 1);
            Assert.Equal(c.Y + RerouteNode.Width / 2, output.Y, 1);
            // The whole container turns, chrome included, not just the template inside it. Pins draw as images below the
            // realize zoom, so keep this one a live control to read its container.
            Assert.True(editor.SetNodeLive(pin, true));
            Settle(w);
            var box = (NodeContainer)editor.ItemContainerGenerator.ContainerFromItem(pin);
            Assert.Equal(90, Assert.IsType<RotateTransform>(box.RenderTransform).Angle);
            Assert.True(editor.RotateReroute(pin, -7));
            Assert.Equal(345, pin.Angle);
            editor.UndoCommand!.Execute(null);
            Settle(w);
            Assert.Equal(90, pin.Angle);
            editor.UndoCommand!.Execute(null);
            Settle(w);
            Assert.Equal(0, pin.Angle);
            Assert.Equal(c.Y, editor.GetSocketPosition(pin.Output)!.Value.Y, 1);
            editor.RedoCommand!.Execute(null);
            Settle(w);
            Assert.Equal(90, pin.Angle);
        });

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
