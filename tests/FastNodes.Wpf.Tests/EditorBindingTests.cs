using System.Collections.ObjectModel;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using Xunit;

namespace FastNodes.Wpf.Tests
{
    public class EditorBindingTests
    {
        private const string Xaml = @"
<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                    xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
                    xmlns:fn='https://github.com/fastnodes/wpf'>
  <DataTemplate x:Key='Node'>
    <StackPanel Width='100'>
      <Border Height='20' Background='Gray' />
      <ItemsControl ItemsSource='{Binding Inputs}'>
        <ItemsControl.ItemTemplate><DataTemplate><fn:Socket Direction='Input' HorizontalAlignment='Left' /></DataTemplate></ItemsControl.ItemTemplate>
      </ItemsControl>
      <ItemsControl ItemsSource='{Binding Outputs}'>
        <ItemsControl.ItemTemplate><DataTemplate><fn:Socket Direction='Output' HorizontalAlignment='Right' /></DataTemplate></ItemsControl.ItemTemplate>
      </ItemsControl>
    </StackPanel>
  </DataTemplate>
  <Style x:Key='Container' TargetType='fn:NodeContainer' BasedOn='{StaticResource {x:Type fn:NodeContainer}}'>
    <Setter Property='Location' Value='{Binding Position}' />
    <Setter Property='IsSelected' Value='{Binding IsSelected}' />
  </Style>
</ResourceDictionary>";

        private sealed class Fixture
        {
            public readonly Window Window;
            public readonly NodeGraphView Editor;
            public readonly ObservableCollection<TNode> Nodes = new ObservableCollection<TNode>();
            public readonly ObservableCollection<TLink> Links = new ObservableCollection<TLink>();

            public Fixture(int nodeCount)
            {
                var res = (ResourceDictionary)XamlReader.Parse(Xaml);
                for (int i = 0; i < nodeCount; i++)
                {
                    Nodes.Add(new TNode { Position = new Point(i * 200, 0) });
                }
                Editor = new NodeGraphView
                {
                    ItemTemplate = (DataTemplate)res["Node"],
                    ItemContainerStyle = (Style)res["Container"],
                    ItemsSource = Nodes,
                    ConnectionsSource = Links,
                    ConnectionSourcePath = "From",
                    ConnectionTargetPath = "To",
                };
                Window = new Window
                {
                    Width = 800,
                    Height = 600,
                    Left = -20000,
                    Top = -20000,
                    ShowInTaskbar = false,
                    ShowActivated = false,
                    WindowStyle = WindowStyle.None,
                    Content = Editor,
                };
                Window.Show();
                Pump();
            }

            public void Link(int a, int b) => Links.Add(new TLink(Nodes[a].Outputs[0], Nodes[b].Inputs[0]));
        }

        private static void Sta(Action<Fixture> body, int nodes = 3)
        {
            Exception? error = null;
            var t = new Thread(() =>
            {
                Fixture? f = null;
                try { f = new Fixture(nodes); body(f); }
                catch (Exception e) { error = e; }
                finally
                {
                    f?.Window.Close();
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

        private static void Pump()
            => Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ApplicationIdle, new Action(() => { }));

        private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                var c = VisualTreeHelper.GetChild(root, i);
                if (c is T t)
                {
                    yield return t;
                }
                foreach (var d in Descendants<T>(c))
                {
                    yield return d;
                }
            }
        }

        [Fact]
        public void Items_and_connection_items_resolve_through_binding_paths() => Sta(f =>
        {
            f.Link(0, 1);
            f.Link(1, 2);
            Pump();
            Assert.Equal(3, f.Editor.NodeCount);
            Assert.Equal(2, f.Editor.ConnectionCount);
            Assert.Equal(6, Descendants<Socket>(f.Editor).Count());
        });

        [Fact]
        public void Socket_position_follows_the_bound_node_location() => Sta(f =>
        {
            Pump();
            var socket = f.Nodes[1].Outputs[0];
            var before = f.Editor.GetSocketPosition(socket);
            Assert.NotNull(before);
            Assert.InRange(before!.Value.X, 200 + 80, 200 + 100);

            f.Nodes[1].Position = new Point(250, 40);
            Pump();
            var after = f.Editor.GetSocketPosition(socket)!.Value;
            Assert.Equal(before.Value.X + 50, after.X, 3);
            Assert.Equal(before.Value.Y + 40, after.Y, 3);
        });

        [Fact]
        public void Adding_and_removing_connection_items_updates_editor_and_socket_state() => Sta(f =>
        {
            f.Link(0, 1);
            Pump();
            var connected = Descendants<Socket>(f.Editor).Where(s => s.IsConnected).ToList();
            Assert.Equal(2, connected.Count);

            f.Links.Clear();
            Pump();
            Assert.Equal(0, f.Editor.ConnectionCount);
            Assert.DoesNotContain(Descendants<Socket>(f.Editor), s => s.IsConnected);
        });

        [Fact]
        public void Removing_a_node_drops_its_connections_until_it_returns() => Sta(f =>
        {
            f.Link(0, 1);
            f.Link(1, 2);
            Pump();
            var middle = f.Nodes[1];
            f.Nodes.RemoveAt(1);
            Pump();
            Assert.Equal(2, f.Editor.NodeCount);
            Assert.Equal(0, f.Editor.ConnectionCount);

            f.Nodes.Insert(1, middle);
            Pump();
            Assert.Equal(2, f.Editor.ConnectionCount);
        });

        [Fact]
        public void Selection_syncs_both_ways_with_the_view_model() => Sta(f =>
        {
            f.Editor.SelectAll();
            Pump();
            Assert.All(f.Nodes, n => Assert.True(n.IsSelected));

            f.Editor.ClearSelection();
            Pump();
            Assert.All(f.Nodes, n => Assert.False(n.IsSelected));

            f.Nodes[2].IsSelected = true;
            Pump();
            var containers = Descendants<NodeContainer>(f.Editor).ToList();
            Assert.Single(containers, c => c.IsSelected);
        });

        [Fact]
        public void Zoom_and_offset_properties_drive_the_view_transform() => Sta(f =>
        {
            f.Editor.Zoom = 2;
            f.Editor.ViewportOffset = new Point(10, 20);
            Pump();
            var m = ((MatrixTransform)f.Editor.ViewTransform).Matrix;
            Assert.Equal(2, m.M11, 6);
            Assert.Equal(10, m.OffsetX, 6);
            Assert.Equal(20, m.OffsetY, 6);
            Assert.Equal(new Point(210, 220), f.Editor.WorldToScreen(new Point(100, 100)));
            Assert.Equal(new Point(100, 100), f.Editor.ScreenToWorld(new Point(210, 220)));
        });

        [Fact]
        public void Fit_to_content_shows_every_node() => Sta(f =>
        {
            f.Editor.FitToContent(10);
            Pump();
            var view = f.Editor.VisibleWorld;
            foreach (var n in f.Nodes)
            {
                Assert.True(view.Contains(n.Position));
            }
        });

        [Fact]
        public void Replacing_the_sources_rebuilds_the_graph() => Sta(f =>
        {
            f.Link(0, 1);
            Pump();
            var nodes = new ObservableCollection<TNode> { new TNode(), new TNode { Position = new Point(300, 0) } };
            var links = new ObservableCollection<TLink> { new TLink(nodes[0].Outputs[0], nodes[1].Inputs[0]) };
            f.Editor.ItemsSource = nodes;
            f.Editor.ConnectionsSource = links;
            Pump();
            Assert.Equal(2, f.Editor.NodeCount);
            Assert.Equal(1, f.Editor.ConnectionCount);
        });

        [Fact]
        public void Default_theme_styles_apply() => Sta(f =>
        {
            Pump();
            Assert.NotNull(f.Editor.Template);
            Assert.All(Descendants<NodeContainer>(f.Editor), c => Assert.NotNull(c.Template));
            Assert.All(Descendants<Socket>(f.Editor), s => Assert.NotNull(s.Template));
        });

        /// <summary>
        /// Waits for <paramref name="n"/> render frames; the editor applies culling and caches on a frame. Rendering fires
        /// more than once per frame when the dispatcher is busy (a loaded machine), and the editor counts only events with a
        /// new RenderingTime, so this counts those too.
        /// </summary>
        private static void Frames(int n)
        {
            int left = n;
            var last = TimeSpan.MinValue;
            var frame = new DispatcherFrame();
            EventHandler onFrame = (_, e) =>
            {
                var time = ((RenderingEventArgs)e).RenderingTime;
                if (time == last)
                {
                    return;
                }
                last = time;
                if (--left <= 0)
                {
                    frame.Continue = false;
                }
            };
            CompositionTarget.Rendering += onFrame;
            var timeout = new DispatcherTimer(TimeSpan.FromSeconds(5), DispatcherPriority.Normal, (_, __) => frame.Continue = false, Dispatcher.CurrentDispatcher);
            Dispatcher.PushFrame(frame);
            timeout.Stop();
            CompositionTarget.Rendering -= onFrame;
            Assert.True(left <= 0, "no render frames within 5 s");
            Pump();
        }

        [Fact]
        public void Few_nodes_render_live_and_an_app_cache_mode_is_left_alone() => Sta(f =>
        {
            f.Editor.NodeCacheMinVisible = 150; // the default is 0 since 26d9aba, so set a threshold above 3 nodes
            Frames(3);
            var containers = Descendants<NodeContainer>(f.Editor).ToList();
            Assert.Equal(3, containers.Count);
            Assert.All(containers, c => Assert.Null(c.CacheMode)); // 3 visible nodes, below NodeCacheMinVisible

            var mine = new BitmapCache(3);
            containers[0].CacheMode = mine;
            f.Editor.NodeCacheMinVisible = 0;
            Frames(3);
            Assert.Same(mine, containers[0].CacheMode);
            Assert.All(containers.Skip(1), c => Assert.IsType<BitmapCache>(c.CacheMode));

            f.Editor.NodeCacheMinVisible = 150;
            Frames(3);
            Assert.Same(mine, containers[0].CacheMode);
            Assert.All(containers.Skip(1), c => Assert.Null(c.CacheMode));
        });

        [Fact]
        public void A_node_added_later_is_drawn_live_first_and_then_cached() => Sta(f =>
        {
            f.Editor.NodeCacheMinVisible = 0;
            Frames(3);
            // Watched per frame: under load the dispatcher can render several frames before a Pump returns, so a check
            // after the Pump could already see the cache.
            var node = new TNode { Position = new Point(100, 150) };
            CacheMode? first = null;
            bool seen = false;
            System.EventHandler watch = (_, __) =>
            {
                var c = seen ? null : Descendants<NodeContainer>(f.Editor).SingleOrDefault(x => ReferenceEquals(x.DataContext, node));
                if (c != null)
                {
                    seen = true;
                    first = c.CacheMode;
                }
            };
            CompositionTarget.Rendering += watch;
            f.Nodes.Add(node);
            Frames(6);
            CompositionTarget.Rendering -= watch;
            Assert.True(seen, "the added node never got a container");
            Assert.Null(first); // the first frame it is in draws it live
            var added = Descendants<NodeContainer>(f.Editor).Single(c => ReferenceEquals(c.DataContext, node));
            Assert.IsType<BitmapCache>(added.CacheMode);
        });

        [Fact]
        public void A_new_connection_redraws_the_static_layer_but_not_the_grid_bitmap() => Sta(f =>
        {
            f.Editor.GridSpacing = 32;
            Frames(3);
            long grid = f.Editor.Diagnostics.GridRenders, statics = f.Editor.Diagnostics.StaticRenders;
            Assert.True(grid > 0, "the grid layer was never drawn");
            f.Link(0, 1);
            Frames(3);
            Assert.True(f.Editor.Diagnostics.StaticRenders > statics, "the static layer did not redraw for the new connection");
            Assert.Equal(grid, f.Editor.Diagnostics.GridRenders);

            f.Editor.ConnectionRendering = EConnectionRenderFeatures.All & ~EConnectionRenderFeatures.GridLayer;
            Frames(3);
            f.Link(1, 2);
            Frames(3);
            Assert.Equal(grid, f.Editor.Diagnostics.GridRenders); // drawn into the static layer instead
        });

        [Fact]
        public void Switching_to_the_line_grid_and_its_settings_redraw_the_grid_once_each() => Sta(f =>
        {
            Assert.Equal(FastNodes.Core.EGridStyle.Dots, f.Editor.GridStyle);
            f.Editor.GridSpacing = 16;
            Frames(3);
            long grid = f.Editor.Diagnostics.GridRenders;
            f.Editor.GridStyle = FastNodes.Core.EGridStyle.Lines;
            Frames(3);
            Assert.True(f.Editor.Diagnostics.GridRenders > grid, "the line grid was not drawn");
            grid = f.Editor.Diagnostics.GridRenders;
            f.Editor.GridMajorEvery = 4;
            f.Editor.GridMajorThickness = 3;
            Frames(3);
            Assert.True(f.Editor.Diagnostics.GridRenders > grid, "changing the major cells did not redraw");
            grid = f.Editor.Diagnostics.GridRenders;
            Frames(3);
            Assert.Equal(grid, f.Editor.Diagnostics.GridRenders); // idle: no redraw
            Assert.Throws<System.ArgumentException>(() => f.Editor.GridMajorEvery = 0);
            Assert.Throws<System.ArgumentException>(() => f.Editor.GridLineThickness = 0);
        });

        [Fact]
        public void Wires_re_raster_at_the_final_zoom_after_a_zoom_settles_without_a_pan() => Sta(f =>
        {
            f.Link(0, 1);
            f.Link(1, 2);
            Frames(5);
            double dpi = VisualTreeHelper.GetDpi(f.Editor).DpiScaleX;
            f.Editor.Zoom = f.Editor.Zoom * 1.5; // under the mid-gesture sharpen stretch, so only the settle redraws
            var until = DateTime.UtcNow + NodeGraphView.ZoomSettleDelay + TimeSpan.FromMilliseconds(700);
            while (DateTime.UtcNow < until)
            {
                Frames(1);
            }
            Frames(10);
            double want = f.Editor.Zoom * dpi;
            var scales = Descendants<DrawingVisual>(f.Editor)
                .Select(v => (v.CacheMode as BitmapCache)?.RenderAtScale)
                .Where(s => s.HasValue).Select(s => s!.Value).ToList();
            Assert.NotEmpty(scales);
            Assert.All(scales, s => Assert.True(Math.Abs(s - want) <= 0.01 * want, FormattableString.Invariant($"layer bitmap at {s} after the settle, want {want}")));
        });

        [Fact]
        public void Visual_tree_dump_lists_containers_and_the_connection_layer() => Sta(f =>
        {
            f.Link(0, 1);
            Frames(3);
            var records = VisualTreeDump.Capture(f.Editor);
            Assert.Equal("NodeGraphView", records[0].Type);
            Assert.Equal(3, records.Count(r => r.Type == "NodeContainer"));
            Assert.Contains(records, r => r.HasDrawing && r.Geometries > 0);
            var summary = FastNodes.Core.VisualTreeReport.Summarize(records);
            Assert.Equal(records.Count, summary.Total);
            Assert.StartsWith("# visual tree: after load\n", VisualTreeDump.Format(f.Editor, "after load"), StringComparison.Ordinal);
        });
    }
}
