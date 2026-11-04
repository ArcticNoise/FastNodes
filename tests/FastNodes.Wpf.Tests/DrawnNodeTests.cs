using System.IO;
using System.Collections.ObjectModel;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using FastNodes.Core;
using Xunit;

namespace FastNodes.Wpf.Tests
{
    public class DrawnNodeTests
    {
        private const string Xaml = @"
<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                    xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
                    xmlns:fn='https://github.com/fastnodes/wpf'>
  <DataTemplate x:Key='Node'>
    <Canvas Width='100' Height='60'>
      <fn:Socket Direction='Input' DataContext='{Binding Inputs[0]}' Canvas.Left='-7.5' Canvas.Top='24' />
      <fn:Socket Direction='Output' DataContext='{Binding Outputs[0]}' Canvas.Left='94.5' Canvas.Top='24' />
    </Canvas>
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
            public readonly TNodeDrawer Drawer = new TNodeDrawer();
            public readonly ObservableCollection<TNode> Nodes = new ObservableCollection<TNode>();
            public readonly ObservableCollection<TLink> Links = new ObservableCollection<TLink>();

            public Fixture(int count, bool snapshot)
            {
                var res = (ResourceDictionary)XamlReader.Parse(Xaml);
                for (int i = 0; i < count; i++)
                {
                    Nodes.Add(new TNode { Position = new Point(40 + i * 200, 40) });
                }
                Editor = new NodeGraphView
                {
                    ItemTemplate = (DataTemplate)res["Node"],
                    ItemContainerStyle = (Style)res["Container"],
                    ItemsSource = Nodes,
                    ConnectionsSource = Links,
                    ConnectionSourcePath = "From",
                    ConnectionTargetPath = "To",
                    NodeLocationPath = "Position",
                    NodeSelectedPath = "IsSelected",
                    RealizeLingerMs = 30,
                };
                ManualFrameSource.Attach(Editor);
                if (snapshot)
                {
                    Editor.DrawIdleNodes = true;
                }
                else
                {
                    Editor.NodeDrawer = Drawer;
                }
                Window = new Window
                {
                    Width = 800,
                    Height = 400,
                    Left = -20000,
                    Top = -20000,
                    ShowInTaskbar = false,
                    ShowActivated = false,
                    WindowStyle = WindowStyle.None,
                    Content = Editor,
                };
                Window.Show();
                Settle();
            }

            public void Settle(int frames = 6)
            {
                for (int i = 0; i < frames; i++)
                {
                    Frame();
                }
                Pump();
            }
        }

        private static void Sta(Action<Fixture> body, int nodes = 3, bool snapshot = false)
        {
            Exception? error = null;
            var t = new Thread(() =>
            {
                Fixture? f = null;
                try { f = new Fixture(nodes, snapshot); body(f); }
                catch (Exception e) { error = e; }
                finally { f?.Window.Close(); Dispatcher.CurrentDispatcher.InvokeShutdown(); }
            });
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
            t.Join();
            if (error != null)
            {
                ExceptionDispatchInfo.Capture(error).Throw();
            }
        }

        private static void Pump() => ManualFrameSource.Pump();

        private static void Frame() => ManualFrameSource.Current.Tick();

        /// <summary>Runs frames until the editor's timers (drag merge, zoom settle, realize linger) have fired and it has no work left.</summary>
        private static void WaitIdle() => ManualFrameSource.Current.RunUntilIdle();

        private static void Hover(NodeGraphView e, Point screen)
            => typeof(NodeGraphView).GetMethod("UpdateHover", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(e, new object[] { screen });

        private static byte[] Shot(FrameworkElement e, Int32Rect r)
        {
            var rtb = new RenderTargetBitmap((int)e.ActualWidth, (int)e.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(e);
            var px = new byte[r.Width * r.Height * 4];
            rtb.CopyPixels(r, px, r.Width * 4, 0);
            return px;
        }

        /// <summary>Writes a capture to ./shots when FASTNODES_SHOTS is set, for eyeballing a failed diff.</summary>
        private static void Save(string name, byte[] px)
        {
            if (Environment.GetEnvironmentVariable("FASTNODES_SHOTS") == null)
            {
                return;
            }
            Directory.CreateDirectory("shots");
            var bmp = BitmapSource.Create(NodeRect.Width, NodeRect.Height, 96, 96, PixelFormats.Pbgra32, null, px, NodeRect.Width * 4);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            using var fs = File.Create(Path.Combine("shots", name + ".png"));
            enc.Save(fs);
        }

        /// <summary>Share of pixels whose largest channel difference exceeds the tolerance.</summary>
        private static double Diff(byte[] a, byte[] b, int tol = 24)
        {
            int bad = 0, n = a.Length / 4;
            for (int i = 0; i < a.Length; i += 4)
            {
                int m = 0;
                for (int k = 0; k < 4; k++)
                {
                    m = Math.Max(m, Math.Abs(a[i + k] - b[i + k]));
                }
                if (m > tol)
                {
                    bad++;
                }
            }
            return (double)bad / n;
        }

        // Node 0 in screen space with room for the socket dots outside its chrome.
        private static readonly Int32Rect NodeRect = new Int32Rect(30, 34, 124, 76);

        [Fact]
        public void Idle_nodes_are_drawn_without_containers_and_wired_from_the_layout() => Sta(f =>
        {
            f.Links.Add(new TLink(f.Nodes[0].Outputs[0], f.Nodes[1].Inputs[0]));
            f.Settle();
            Assert.Equal(0, f.Editor.RealizedNodeCount);
            Assert.Equal(3, f.Editor.DrawnNodeCount);
            Assert.Equal(1, f.Editor.ConnectionCount);
            var p = f.Editor.GetSocketPosition(f.Nodes[0].Outputs[0])!.Value;
            Assert.Equal(40 + TNodeDrawer.OutCenter.X, p.X, 3);
            Assert.Equal(40 + TNodeDrawer.OutCenter.Y, p.Y, 3);

            f.Nodes[0].Position = new Point(60, 90);
            f.Settle();
            Assert.Equal(0, f.Editor.RealizedNodeCount);
            p = f.Editor.GetSocketPosition(f.Nodes[0].Outputs[0])!.Value;
            Assert.Equal(60 + TNodeDrawer.OutCenter.X, p.X, 3);
            Assert.Equal(90 + TNodeDrawer.OutCenter.Y, p.Y, 3);
        });

        [Fact]
        public void Dragging_more_selected_nodes_than_the_realize_limit_moves_all_of_them() => Sta(f =>
        {
            // Regression: select-all + drag crashed with ArgumentOutOfRange when a dragged node past the last realized id was drawn.
            int n = f.Editor.RealizeSelectedLimit + 4;
            Assert.Equal(n, f.Nodes.Count);
            f.Editor.SelectAll();
            f.Settle();
            Assert.Equal(0, f.Editor.RealizedNodeCount);
            var before = f.Nodes.Select(x => x.Position).ToList();
            var ctl = (InteractionController)typeof(NodeGraphView).GetField("_ctl", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(f.Editor)!;
            Assert.True(ctl.PointerDown(new Vec(60, 60), EPointerButton.Left, EInputModifiers.None));
            for (int i = 1; i <= 5; i++)
            {
                ctl.PointerMove(new Vec(60 + 10 * i, 60 + 5 * i));
                f.Settle(1);
            }
            ctl.PointerUp(new Vec(110, 85), EPointerButton.Left);
            f.Settle();
            for (int i = 0; i < n; i++)
            {
                Assert.Equal(before[i].X + 50, f.Nodes[i].Position.X, 3);
                Assert.Equal(before[i].Y + 25, f.Nodes[i].Position.Y, 3);
            }
        }, nodes: 20);

        private static InteractionController Ctl(NodeGraphView e)
            => (InteractionController)typeof(NodeGraphView).GetField("_ctl", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(e)!;

        private static Int32Rect Shifted(int dx, int dy) => new Int32Rect(NodeRect.X + dx, NodeRect.Y + dy, NodeRect.Width, NodeRect.Height);

        [Fact]
        public void Select_all_drag_draws_nodes_at_each_step_and_at_the_drop_without_a_pop() => Sta(f =>
        {
            f.Editor.SelectAll();
            f.Settle();
            var start = Shot(f.Editor, NodeRect);
            var ctl = Ctl(f.Editor);
            Assert.True(ctl.PointerDown(new Vec(60, 60), EPointerButton.Left, EInputModifiers.None));
            for (int i = 1; i <= 5; i++)
            {
                ctl.PointerMove(new Vec(60 + 10 * i, 60 + 5 * i));
                f.Settle(2);
                var step = Shot(f.Editor, Shifted(10 * i, 5 * i));
                Assert.True(Diff(start, step) < 0.01, "step " + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + ": the node is not at the pointer offset");
            }
            ctl.PointerUp(new Vec(110, 85), EPointerButton.Left);
            f.Settle(1);
            var dropped = Shot(f.Editor, Shifted(50, 25));
            f.Settle();
            WaitIdle();
            var settled = Shot(f.Editor, Shifted(50, 25));
            Assert.True(Diff(start, dropped) < 0.01, "drop: the node is not at the drop position");
            Assert.True(Diff(dropped, settled) < 0.01, "the node pops after the drop");
            for (int i = 0; i < f.Nodes.Count; i++)
            {
                Assert.Equal(40 + i * 200 + 50, f.Nodes[i].Position.X, 3);
                Assert.Equal(65, f.Nodes[i].Position.Y, 3);
                var p = f.Editor.GetSocketPosition(f.Nodes[i].Outputs[0])!.Value;
                Assert.Equal(f.Nodes[i].Position.X + TNodeDrawer.OutCenter.X, p.X, 3);
                Assert.Equal(f.Nodes[i].Position.Y + TNodeDrawer.OutCenter.Y, p.Y, 3);
            }
            // The dropped node is hit where it landed, not where it started.
            foreach (var n in f.Nodes)
            {
                n.IsSelected = false;
            }
            f.Settle();
            Assert.True(ctl.PointerDown(new Vec(150, 90), EPointerButton.Left, EInputModifiers.None));
            ctl.PointerUp(new Vec(150, 90), EPointerButton.Left);
            f.Settle();
            Assert.True(f.Nodes[0].IsSelected);
        }, nodes: 20);

        [Fact]
        public void Moving_a_drawn_node_moves_its_host_and_leaves_the_drawing_in_place() => Sta(f =>
        {
            // Perf guard: a DrawingVisual moved by its own Offset has its drawing walked for bounds on every frame
            // (28.8% of the UI thread in a 500-node select-all drag). The drawing must stay at offset 0 under a moving parent.
            f.Editor.SelectAll();
            f.Settle();
            var ctl = Ctl(f.Editor);
            Assert.True(ctl.PointerDown(new Vec(60, 60), EPointerButton.Left, EInputModifiers.None));
            ctl.PointerMove(new Vec(90, 75));
            f.Settle(2);
            var layer = Descendants<NodeDrawingLayer>(f.Editor).Single();
            int drawn = 0;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(layer); i++)
            {
                var host = (Visual)VisualTreeHelper.GetChild(layer, i);
                var drawing = Assert.IsType<DrawingVisual>(Assert.Single(Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(host)).Select(k => VisualTreeHelper.GetChild(host, k))));
                Assert.Equal(new Vector(0, 0), VisualTreeHelper.GetOffset(drawing));
                var o = VisualTreeHelper.GetOffset(host);
                Assert.Contains(f.Nodes, n => Math.Abs(n.Position.X - o.X) < 1e-6 && Math.Abs(n.Position.Y - o.Y) < 1e-6);
                drawn++;
            }
            Assert.True(drawn > 0);
            ctl.PointerUp(new Vec(90, 75), EPointerButton.Left);
            f.Settle();
        }, nodes: 20);

        [Fact]
        public void Select_all_drag_shifts_the_wire_layer_through_its_host_and_wires_land_with_the_nodes() => Sta(f =>
        {
            // Perf guard: a transform on the wire DrawingVisual itself makes WPF walk every wire geometry for bounds on
            // each drag frame (PathGeometry.GetPathBoundsAsRB, 28.8% of the UI thread with 5000 wires). Only hosts move.
            for (int i = 0; i + 1 < f.Nodes.Count; i++)
            {
                f.Links.Add(new TLink(f.Nodes[i].Outputs[0], f.Nodes[i + 1].Inputs[0]));
            }
            f.Settle();
            f.Editor.SelectAll();
            f.Settle();
            var ctl = Ctl(f.Editor);
            Assert.True(ctl.PointerDown(new Vec(60, 60), EPointerButton.Left, EInputModifiers.None));
            for (int i = 1; i <= 3; i++)
            {
                ctl.PointerMove(new Vec(60 + 10 * i, 60 + 5 * i));
                f.Settle(2);
            }
            var layers = Descendants<DrawingLayer>(f.Editor).ToList();
            Assert.NotEmpty(layers);
            bool shifted = false;
            foreach (var layer in layers)
            {
                for (int i = 0; i < VisualTreeHelper.GetChildrenCount(layer); i++)
                {
                    var host = Assert.IsType<ContainerVisual>(VisualTreeHelper.GetChild(layer, i));
                    var drawing = Assert.IsType<DrawingVisual>(Assert.Single(Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(host)).Select(k => VisualTreeHelper.GetChild(host, k))));
                    var t = VisualTreeHelper.GetTransform(drawing);
                    Assert.True(t == null || t.Value.IsIdentity, "a wire DrawingVisual carries a transform");
                    Assert.Equal(new Vector(0, 0), VisualTreeHelper.GetOffset(drawing));
                    var ht = VisualTreeHelper.GetTransform(host);
                    if (ht != null && ht.Value.OffsetX != 0)
                    {
                        shifted = true;
                    }
                }
            }
            Assert.True(shifted, "the rigid wires follow the drag by a shifted host");
            ctl.PointerUp(new Vec(90, 75), EPointerButton.Left);
            f.Settle();
            WaitIdle();
            var a = f.Editor.GetSocketPosition(f.Nodes[0].Outputs[0])!.Value;
            var b = f.Editor.GetSocketPosition(f.Nodes[1].Inputs[0])!.Value;
            Assert.Equal(40 + 30 + TNodeDrawer.OutCenter.X, a.X, 3);
            Assert.Equal(240 + 30 + TNodeDrawer.InCenter.X, b.X, 3);
            // A wire pixel at the dropped positions: midway between the two sockets, not at the pre-drag height.
            var mid = new Int32Rect((int)((a.X + b.X) / 2) - 2, (int)a.Y - 3, 4, 7);
            var rtb = new RenderTargetBitmap((int)f.Editor.ActualWidth, (int)f.Editor.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(f.Editor);
            var px = new byte[mid.Width * mid.Height * 4];
            rtb.CopyPixels(mid, px, mid.Width * 4, 0);
            var old = new Int32Rect(mid.X, mid.Y - 15, 4, 7);
            var pxOld = new byte[old.Width * old.Height * 4];
            rtb.CopyPixels(old, pxOld, old.Width * 4, 0);
            Assert.True(Diff(px, pxOld) > 0.1, "no wire where the dropped nodes put it");
        }, nodes: 3);

        private static void AfterGesture(NodeGraphView e)
            => typeof(NodeGraphView).GetMethod("AfterGesture", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(e, null);

        private static readonly Int32Rect WireRect = new Int32Rect(178, 50, 24, 44);

        /// <summary>
        /// Whether <paramref name="start"/> matches the probe rect shifted by (dx, dy) at least as well as by any neighbouring whole
        /// pixel. Tile levels snap to whole device pixels (seam fix), so at a fractional device offset (5 DIPs at 150 %) the
        /// wires sit within half a device pixel of the drag offset rather than exactly on it.
        /// </summary>
        private static bool BestMatchAt(byte[] start, NodeGraphView e, int dx, int dy)
        {
            double at = Diff(start, Shot(e, WireShifted(dx, dy)));
            for (int ox = -1; ox <= 1; ox++)
            {
                for (int oy = -1; oy <= 1; oy++)
                {
                    if ((ox != 0 || oy != 0) && Diff(start, Shot(e, WireShifted(dx + ox, dy + oy))) < at)
                    {
                        return false;
                    }
                }
            }
            return at < 0.05;
        }

        private static Int32Rect WireShifted(int dx, int dy) => new Int32Rect(WireRect.X + dx, WireRect.Y + dy, WireRect.Width, WireRect.Height);

        [Fact]
        public void Removing_wires_redraws_only_their_tiles_and_leaves_no_trace() => Sta(f =>
        {
            // Perf guard: a removed wire redrew every tile, and the render thread rasterized them all in one frame (a cut of
            // 1.5k of 100k wires held the next frame for 2.6 s). Only the tiles under the removed wires redraw.
            f.Settle();
            var empty = Shot(f.Editor, WireRect);
            for (int i = 0; i + 1 < f.Nodes.Count; i++)
            {
                f.Links.Add(new TLink(f.Nodes[i].Outputs[0], f.Nodes[i + 1].Inputs[0]));
            }
            f.Settle();
            Assert.True(Diff(empty, Shot(f.Editor, WireRect)) > 0.02, "no wire in the probe rect");
            var d = f.Editor.Diagnostics;
            long content0 = d.StaticTileContentRenders;
            while (f.Links.Count > 0)
            {
                f.Links.RemoveAt(f.Links.Count - 1);
            }
            WaitIdle();
            f.Settle();
            Assert.Equal(content0, d.StaticTileContentRenders);
            Assert.True(Diff(empty, Shot(f.Editor, WireRect)) < 0.01, "a removed wire is still drawn");
        });

        [Fact]
        public void Select_all_drag_moves_the_drawn_wires_without_redrawing_them_and_merges_without_a_pop() => Sta(f =>
        {
            // Perf guard: with every node selected, splitting the wires into the rigid layer re-rasterized all of them on the
            // render thread (a first drag frame of about 180 ms at 500/5000). The static tiles ride the drag instead.
            for (int i = 0; i + 1 < f.Nodes.Count; i++)
            {
                f.Links.Add(new TLink(f.Nodes[i].Outputs[0], f.Nodes[i + 1].Inputs[0]));
            }
            f.Settle();
            f.Editor.SelectAll();
            f.Settle();
            var d = f.Editor.Diagnostics;
            var start = Shot(f.Editor, WireRect);
            Assert.True(Diff(start, Shot(f.Editor, WireShifted(0, 30))) > 0.02, "no wire in the probe rect");
            long rigid0 = d.RigidRenders, tiles0 = d.StaticTiles, content0 = d.StaticTileContentRenders;
            var ctl = Ctl(f.Editor);
            Assert.True(ctl.PointerDown(new Vec(60, 60), EPointerButton.Left, EInputModifiers.None));
            for (int i = 1; i <= 4; i++)
            {
                ctl.PointerMove(new Vec(60 + 10 * i, 60 + 5 * i));
                f.Settle(2);
                Assert.True(BestMatchAt(start, f.Editor, 10 * i, 5 * i), "step " + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + ": the wire is not at the drag offset");
            }
            Assert.Equal(1, d.StaticRides);
            Assert.Equal(rigid0, d.RigidRenders);
            Assert.Equal(tiles0, d.StaticTiles);
            ctl.PointerUp(new Vec(100, 80), EPointerButton.Left);
            AfterGesture(f.Editor); // what the editor's mouse-up handler runs: holds the drag for the idle merge
            f.Settle(1);
            var dropped = Shot(f.Editor, WireShifted(40, 20));
            Assert.True(Diff(start, dropped) < 0.01, "drop: the wire is not where the nodes landed");
            WaitIdle();
            f.Settle();
            // Perf guard: the merge redrew every tile, and the render thread rasterized them all in one frame (about 295 ms
            // after a select-all drop at 500/5000). The tiles stay; their grid moves by the drop offset instead.
            Assert.Equal(1, d.StaticRebases);
            Assert.Equal(content0, d.StaticTileContentRenders);
            Assert.True(Diff(dropped, Shot(f.Editor, WireShifted(40, 20))) < 0.01, "the wire pops at the merge");
            var a = f.Editor.GetSocketPosition(f.Nodes[0].Outputs[0])!.Value;
            Assert.Equal(40 + 40 + TNodeDrawer.OutCenter.X, a.X, 3);

            // Tiles drawn after the rebase draw in the moved grid: a full refresh puts every wire where it already shows.
            typeof(NodeGraphView).GetField("_tileRefresh", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(f.Editor, true);
            typeof(NodeGraphView).GetField("_tileWork", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(f.Editor, true);
            typeof(NodeGraphView).GetMethod("Schedule", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(f.Editor, null);
            long beforeRefresh = d.StaticTiles;
            f.Settle();
            Assert.True(d.StaticTiles > beforeRefresh, "the refresh drew no tiles");
            Assert.True(Diff(dropped, Shot(f.Editor, WireShifted(40, 20))) < 0.01, "a tile drawn after the rebase is offset");

            // A later drag of one node redraws the tiles under its wires in the moved grid too.
            f.Editor.SelectAll(); f.Nodes[1].IsSelected = false; f.Nodes[2].IsSelected = false; f.Settle();
            var b0 = f.Editor.GetSocketPosition(f.Nodes[1].Inputs[0])!.Value;
            Assert.True(ctl.PointerDown(new Vec(100, 80), EPointerButton.Left, EInputModifiers.None));
            ctl.PointerMove(new Vec(100, 110)); f.Settle(2);
            ctl.PointerUp(new Vec(100, 110), EPointerButton.Left);
            AfterGesture(f.Editor);
            WaitIdle(); f.Settle();
            var b1 = f.Editor.GetSocketPosition(f.Nodes[1].Inputs[0])!.Value;
            Assert.Equal(b0.X, b1.X, 3);
            // The untouched wire (node 1 to node 2) still shows at its place, right of node 1.
            var keep = new Int32Rect((int)b1.X + 120, (int)b1.Y - 3, 4, 7);
            Assert.True(Diff(Shot(f.Editor, keep), Shot(f.Editor, new Int32Rect(keep.X, keep.Y - 15, 4, 7))) > 0.1, "the wire that did not move is gone");
        }, nodes: 3);

        private static void ForceFullTileRefresh(NodeGraphView e)
        {
            typeof(NodeGraphView).GetField("_tileRefresh", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(e, true);
            typeof(NodeGraphView).GetField("_tileWork", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(e, true);
            typeof(NodeGraphView).GetMethod("Schedule", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(e, null);
        }

        [Fact]
        public void Single_node_drop_merges_by_redrawing_only_the_tiles_under_its_wires() => Sta(f =>
        {
            // Perf guard: the merge after a single-node drop redrew every visible tile, and the render thread rasterized them
            // in one frame (about 290 ms at 500/5000, run D A/B). Only the tiles under the dropped node's wires redraw.
            for (int i = 0; i + 1 < f.Nodes.Count; i++)
            {
                f.Links.Add(new TLink(f.Nodes[i].Outputs[0], f.Nodes[i + 1].Inputs[0]));
            }
            f.Settle();
            var d = f.Editor.Diagnostics;
            long t0 = d.StaticTiles;
            ForceFullTileRefresh(f.Editor); f.Settle();
            long full = d.StaticTiles - t0;
            Assert.True(full > 1, "too few tiles to tell a local merge from a full one");
            var ctl = Ctl(f.Editor);
            f.Nodes[0].IsSelected = true; f.Settle();
            Assert.True(ctl.PointerDown(new Vec(60, 60), EPointerButton.Left, EInputModifiers.None));
            ctl.PointerMove(new Vec(60, 90)); f.Settle(2);
            ctl.PointerUp(new Vec(60, 90), EPointerButton.Left);
            AfterGesture(f.Editor);
            f.Settle(1);
            var screen = new Int32Rect(0, 0, (int)f.Editor.ActualWidth, (int)f.Editor.ActualHeight);
            var dropped = Shot(f.Editor, screen);
            long m0 = d.StaticTiles, merges0 = d.LocalMerges;
            WaitIdle(); f.Settle();
            Assert.Equal(merges0 + 1, d.LocalMerges);
            long merged = d.StaticTiles - m0;
            Assert.True(merged > 0 && merged < full, "the merge redrew " + merged.ToString(System.Globalization.CultureInfo.InvariantCulture) + " of " + full.ToString(System.Globalization.CultureInfo.InvariantCulture) + " tiles");
            var after = Shot(f.Editor, screen);
            Assert.True(Diff(dropped, after) < 0.002, "the wires pop at the merge");
            ForceFullTileRefresh(f.Editor); f.Settle();
            Assert.True(Diff(after, Shot(f.Editor, screen)) < 0.002, "the merged tiles differ from a full redraw");
        }, nodes: 6);

        private static bool Flag(NodeGraphView e, string field)
            => (bool)typeof(NodeGraphView).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(e)!;

        private static bool Riding(NodeGraphView e) => Flag(e, "_staticRides");

        [Fact]
        public void A_node_dropped_inside_a_ride_frame_ends_the_ride_before_the_tile_pass() => Sta(f =>
        {
            // Task G (V), the frame order from the PC trace (run g0-offdrag-1): the ride check passes, then ApplyRealization
            // drops a control whose node left the view, which sets _staticDirty, and the same frame's tile pass drew under the
            // ride with every wire dragged: empty tiles, no wires on screen until the drop. Past RealizeSelectedLimit the
            // selection stays drawn, so a hover gives the node its control here.
            for (int i = 0; i + 1 < f.Nodes.Count; i++)
            {
                f.Links.Add(new TLink(f.Nodes[i].Outputs[0], f.Nodes[i + 1].Inputs[0]));
            }
            f.Settle();
            f.Editor.SelectAll(); f.Settle(); WaitIdle(); f.Settle();
            var d = f.Editor.Diagnostics;
            const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic;
            var recs = (System.Collections.IDictionary)typeof(NodeGraphView).GetField("_recByItem", Any)!.GetValue(f.Editor)!;
            var rec = recs[f.Nodes[2]]!;
            var id = (NodeId)rec.GetType().GetField("Id")!.GetValue(rec)!;
            var tracker = (RealizationTracker)typeof(NodeGraphView).GetField("_tracker", Any)!.GetValue(f.Editor)!;
            var markRealize = typeof(NodeGraphView).GetMethod("MarkRealize", Any)!;
            static double Now() => System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            tracker.Set(id, ERealizeReason.Hovered, true, Now());
            markRealize.Invoke(f.Editor, null);
            f.Settle(); WaitIdle(); f.Settle();
            Assert.True(f.Editor.RealizedNodeCount >= 1, "the hovered node has no control");

            var ctl = Ctl(f.Editor);
            Assert.True(ctl.PointerDown(new Vec(60, 60), EPointerButton.Left, EInputModifiers.None));
            for (int i = 1; i <= 2; i++)
            {
                ctl.PointerMove(new Vec(60 + 10 * i, 60 + 5 * i));
                f.Settle(2);
            }
            Assert.True(Riding(f.Editor), "the drag does not ride the static tiles");

            long dropped = d.NodesDerealized;
            tracker.Set(id, ERealizeReason.Hovered, false, Now() - 10000); // past the linger
            for (int frame = 0; frame < 60 && d.NodesDerealized == dropped; frame++)
            {
                long tiles = d.StaticTiles, fills = d.RideTileFills;
                markRealize.Invoke(f.Editor, null);
                f.Settle(1); // each manual frame is a new frame, so the drop's wait for one is met
                // Tiles the ride itself fills draw with the wires moved back (FillRideTiles); a tile pass would draw them empty.
                Assert.False(Riding(f.Editor) && ((d.StaticTiles != tiles && d.RideTileFills == fills) || Flag(f.Editor, "_staticDirty") || Flag(f.Editor, "_tileWork")),
                    "a realization frame left static work under the ride");
            }
            Assert.True(d.NodesDerealized > dropped, "the node's control was not dropped");
            ctl.PointerUp(new Vec(80, 70), EPointerButton.Left);
            AfterGesture(f.Editor);
        }, nodes: 20);

        [Fact]
        public void Select_all_drops_rebase_the_tiles_and_settle_to_exactly_what_a_full_redraw_draws() => Sta(f =>
        {
            // The rebased tiles keep a grid a fresh level would not have
            // (run C: 0.65% of the screen off a full redraw); a fresh level replaces them over frames.
            for (int i = 0; i + 1 < f.Nodes.Count; i++)
            {
                f.Links.Add(new TLink(f.Nodes[i].Outputs[0], f.Nodes[i + 1].Inputs[0]));
            }
            f.Settle();
            f.Editor.SelectAll(); f.Settle();
            var d = f.Editor.Diagnostics;
            var ctl = Ctl(f.Editor);
            var screen = new Int32Rect(0, 0, (int)f.Editor.ActualWidth, (int)f.Editor.ActualHeight);
            // Pointer moves come in whole device pixels; at a display scale of 1.25 a DIP is not one.
            double px = 1 / (double)typeof(NodeGraphView).GetProperty("DeviceScale", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(f.Editor)!;

            // A whole-pixel drop rebases, and the moved tiles match a full redraw pixel for pixel.
            Assert.True(ctl.PointerDown(new Vec(60, 60), EPointerButton.Left, EInputModifiers.None));
            for (int i = 1; i <= 4; i++)
            {
                ctl.PointerMove(new Vec(60 + 10 * i * px, 60 + 5 * i * px));
                f.Settle(2);
            }
            ctl.PointerUp(new Vec(60 + 40 * px, 60 + 20 * px), EPointerButton.Left);
            AfterGesture(f.Editor);
            WaitIdle(); f.Settle();
            Assert.Equal(1, d.StaticRebases);
            var rebased = Shot(f.Editor, screen);
            ForceFullTileRefresh(f.Editor); f.Settle();
            Assert.True(Diff(rebased, Shot(f.Editor, screen), tol: 8) < 0.0005, "the rebased tiles differ from a full redraw");

            long rides = d.StaticRides;
            Assert.True(ctl.PointerDown(new Vec(60 + 40 * px, 60 + 20 * px), EPointerButton.Left, EInputModifiers.None));
            for (int i = 1; i <= 4; i++)
            {
                ctl.PointerMove(new Vec(60 + (40 + 10 * i + 0.4) * px, 60 + (20 + 5 * i) * px));
                f.Settle(2);
            }
            ctl.PointerUp(new Vec(60 + 80.4 * px, 60 + 40 * px), EPointerButton.Left);
            AfterGesture(f.Editor);
            WaitIdle(); f.Settle();
            Assert.Equal(rides + 1, d.StaticRides);
            Assert.Equal(2, d.StaticRebases);
            var merged = Shot(f.Editor, screen);
            ForceFullTileRefresh(f.Editor); f.Settle();
            Assert.True(Diff(merged, Shot(f.Editor, screen), tol: 8) < 0.0005, "the merge differs from a full redraw");
        }, nodes: 3);

        [Fact]
        public void A_select_all_drag_past_the_drawn_tiles_keeps_riding() => Sta(f =>
        {
            // Perf guard (Task L): a ride whose shifted view left the drawn tiles split every wire into the rigid layer, which
            // redrew each time the view left its region: a 60-150 ms render frame every third frame of offdrag at 500/5000.
            for (int i = 0; i + 1 < f.Nodes.Count; i++)
            {
                f.Links.Add(new TLink(f.Nodes[i].Outputs[0], f.Nodes[i + 1].Inputs[0]));
            }
            f.Settle();
            f.Editor.SelectAll();
            f.Settle();
            var d = f.Editor.Diagnostics;
            var start = Shot(f.Editor, WireRect);
            long rigid0 = d.RigidRenders;
            var ctl = Ctl(f.Editor);
            double w = f.Editor.ActualWidth;
            Assert.True(ctl.PointerDown(new Vec(60, 60), EPointerButton.Left, EInputModifiers.None));
            for (int i = 1; i <= 12; i++)
            {
                ctl.PointerMove(new Vec(60 + w * 0.3 * i, 60));
                f.Settle(1);
            }
            Assert.True(d.RideTileFills > 0, "the drag never reached past the drawn tiles");
            for (int i = 1; i <= 4; i++)
            {
                ctl.PointerMove(new Vec(60 + 10 * i, 60 + 5 * i));
                f.Settle(2);
            }
            Assert.True(Diff(start, Shot(f.Editor, WireShifted(40, 20))) < 0.01, "the wire is not at the drag offset");
            Assert.Equal(1, d.StaticRides);
            Assert.Equal(rigid0, d.RigidRenders);
            ctl.PointerUp(new Vec(100, 80), EPointerButton.Left);
            AfterGesture(f.Editor);
            WaitIdle(); f.Settle();
            Assert.Equal(1, d.StaticRebases);
            var screen = new Int32Rect(0, 0, (int)f.Editor.ActualWidth, (int)f.Editor.ActualHeight);
            var merged = Shot(f.Editor, screen);
            ForceFullTileRefresh(f.Editor); f.Settle();
            Assert.True(Diff(merged, Shot(f.Editor, screen), tol: 8) < 0.0005, "the merge differs from a full redraw");
        }, nodes: 3);

        [Fact]
        public void Mid_zoom_only_a_level_rebuilt_at_the_same_scale_caches_its_hidden_tiles()
        {
            // Perf guard (Task E): caching a zoom level's hidden tiles cost zoom-out frames. A level rebuilt behind a rebased one
            // still caches them, or its reveal rasterizes them all in one render frame (run D: 250 ms after a select-all drop).
            // Once settled every hidden tile caches: a level finished behind the old one during a pan revealed 44 uncached
            // tiles in one 1.4 s frame (10k pan@0.2).
            var lt = typeof(NodeGraphView).GetNestedType("TileLevel", BindingFlags.NonPublic)!;
            var m = typeof(NodeGraphView).GetMethod("HiddenOpacity", BindingFlags.NonPublic | BindingFlags.Static)!;
            object L(double s) => Activator.CreateInstance(lt, s)!;
            Assert.Equal(1.0 / 512, (double)m.Invoke(null, new[] { L(1), L(1), false })!);
            Assert.Equal(0.0, (double)m.Invoke(null, new[] { L(0.5), L(1), false })!);
            Assert.Equal(0.0, (double)m.Invoke(null, new[] { L(2), L(1), false })!);
            Assert.Equal(1.0 / 512, (double)m.Invoke(null, new[] { L(0.5), L(1), true })!);
            Assert.Equal(1.0 / 512, (double)m.Invoke(null, new[] { L(2), L(1), true })!);
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern uint GetGuiResources(IntPtr process, uint flags);

        /// <summary>Appends a line to the file FASTNODES_PROBE_OUT names, so a probe that crashes the process still reports.</summary>
        private static void Probe(string line)
        {
            var o = Environment.GetEnvironmentVariable("FASTNODES_PROBE_OUT");
            if (o != null)
            {
                File.AppendAllText(o, line + Environment.NewLine);
            }
        }

        private static int GdiObjects() => (int)GetGuiResources(System.Diagnostics.Process.GetCurrentProcess().Handle, 0);

        [Fact]
        public void Panning_across_ten_thousand_drawn_nodes_keeps_images_and_gdi_objects_bounded() => Sta(f =>
        {
            // V's crash (a89cadf): every drawn node kept its node image after leaving view, one GDI bitmap each, until a
            // pan across the 10 000 node preset hit the 10 000 GDI objects per process limit in RenderTargetBitmap.
            const int cols = 100, rows = 100;
            var grid = new List<TNode>(cols * rows);
            for (int i = 0; i < cols * rows; i++)
            {
                grid.Add(new TNode { Position = new Point(i % cols * 200, i / cols * 120) });
            }
            f.Nodes.Clear();
            f.Links.Clear();
            foreach (var n in grid)
            {
                f.Nodes.Add(n);
            }
            var rng = new Random(42);
            for (int i = 0; i < grid.Count; i++)
            {
                if (i % cols != cols - 1)
                {
                    f.Links.Add(new TLink(grid[i].Outputs[0], grid[i + 1].Inputs[0]));
                }
                if (i % 10 == 0)
                {
                    f.Links.Add(new TLink(grid[i].Outputs[0], grid[rng.Next(grid.Count)].Inputs[0]));
                }
            }
            f.Editor.NodeCacheMinVisible = 1;
            f.Editor.Zoom = 0.5;
            f.Editor.ViewportOffset = new Point(0, 0);
            f.Settle();
            WaitIdle();
            Probe(FormattableString.Invariant($"loaded: gdi {GdiObjects()} drawn {f.Editor.DrawnNodeCount}"));
            int gdiStart = GdiObjects(), gdiMax = gdiStart, drawnMax = 0;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            double worst = 0;
            for (int row = 0; row < 15; row++)
            {
                for (int col = 0; col < 25; col++)
                {
                    int c = row % 2 == 0 ? col : 24 - col;
                    f.Editor.ViewportOffset = new Point(-c * 800 * 0.5, -row * 800 * 0.5);
                    var t0 = sw.Elapsed.TotalMilliseconds;
                    f.Settle(2);
                    worst = Math.Max(worst, sw.Elapsed.TotalMilliseconds - t0);
                    gdiMax = Math.Max(gdiMax, GdiObjects());
                    drawnMax = Math.Max(drawnMax, f.Editor.DrawnNodeCount);
                }
                Probe(FormattableString.Invariant($"row {row}: {sw.Elapsed.TotalMilliseconds:F0} ms gdi {GdiObjects()} drawn {f.Editor.DrawnNodeCount} images {f.Editor.Diagnostics.NodeImageDraws}"));
            }
            f.Editor.FitToContent();
            f.Settle();
            WaitIdle();
            Probe(FormattableString.Invariant($"fit: zoom {f.Editor.Zoom:F3} gdi {GdiObjects()} drawn {f.Editor.DrawnNodeCount} images {f.Editor.Diagnostics.NodeImageDraws}"));
            gdiMax = Math.Max(gdiMax, GdiObjects());
            string report = FormattableString.Invariant(
                $"gdi start {gdiStart} max {gdiMax} end {GdiObjects()}; drawn max {drawnMax}; images {f.Editor.Diagnostics.NodeImageDraws}; failed {f.Editor.Diagnostics.NodeImageFailures}; evicted {f.Editor.Diagnostics.NodeImagesEvicted}; pan {sw.Elapsed.TotalMilliseconds:F0} ms, worst step {worst:F0} ms");
            Probe(report);
            Assert.True(f.Editor.Diagnostics.NodeImageDraws > 1000, report);
            Assert.True(drawnMax <= 2500, report);
            Assert.Equal(0, f.Editor.Diagnostics.NodeImageFailures);
            Assert.True(gdiMax - gdiStart < 7000, report);
        });

        [Fact]
        public void Drawn_nodes_switch_to_the_overview_look_below_the_overview_zoom_and_back_above_it() => Sta(f =>
        {
            Assert.Equal(0.16, f.Editor.OverviewZoom); // the default
            var drawer = new TOverviewDrawer();
            f.Editor.NodeDrawer = drawer;
            f.Editor.OverviewZoom = 0.4;
            f.Settle();
            Assert.Equal(0, drawer.Overviews);
            long images = f.Editor.Diagnostics.NodeImageDraws;
            f.Editor.Zoom = 0.3;
            f.Settle();
            WaitIdle();
            Assert.True(drawer.Overviews >= 3, "the nodes did not switch to the overview look");
            Assert.Equal(images, f.Editor.Diagnostics.NodeImageDraws); // overview nodes are not imaged
            int overviews = drawer.Overviews, full = drawer.Inner.Draws;
            f.Editor.Zoom = 0.5;
            f.Settle();
            WaitIdle();
            Assert.True(drawer.Inner.Draws - full >= 3, "the nodes did not switch back to the full look");
            Assert.Equal(overviews, drawer.Overviews);
        }, nodes: 3);

        [Fact]
        public void Below_the_overview_zoom_hover_and_selection_keep_the_overview_look() => Sta(f =>
        {
            // V on dffbc1d: a band over overview nodes showed their full look while the cursor was on them, because the hover
            // (and a small selection) realized the node's control, which draws the full look.
            var drawer = new TOverviewDrawer();
            f.Editor.NodeDrawer = drawer;
            f.Editor.OverviewZoom = 0.4;
            f.Editor.Zoom = 0.5;
            f.Settle();
            Hover(f.Editor, new Point(90 * 0.5, 70 * 0.5));
            f.Settle();
            Assert.Equal(1, f.Editor.RealizedNodeCount); // above the overview zoom a hover realizes, as before
            Hover(f.Editor, new Point(700, 380));
            WaitIdle(); f.Settle();
            Assert.Equal(0, f.Editor.RealizedNodeCount);

            f.Editor.Zoom = 0.3;
            f.Settle();
            WaitIdle(); f.Settle();
            Hover(f.Editor, new Point(90 * 0.3, 70 * 0.3));
            f.Settle(); WaitIdle(); f.Settle();
            Assert.Equal(0, f.Editor.RealizedNodeCount);
            int full = drawer.Inner.Draws;
            f.Nodes[1].IsSelected = true;
            f.Settle(); WaitIdle(); f.Settle();
            Assert.Equal(0, f.Editor.RealizedNodeCount);
            Assert.Equal(full, drawer.Inner.Draws); // the selected look is redrawn as an overview, not the full look
        }, nodes: 3);

        [Fact]
        public void A_detail_drawer_draws_without_text_below_the_label_zoom_and_with_it_above() => Sta(f =>
        {
            Assert.Equal(0.3, f.Editor.LabelZoom); // the default
            var drawer = new TDetailDrawer();
            f.Editor.NodeDrawer = drawer;
            f.Editor.LabelZoom = 0.6;
            f.Editor.Zoom = 0.8;
            f.Settle(); WaitIdle(); f.Settle();
            Assert.NotEmpty(drawer.Levels);
            Assert.All(drawer.Levels, l => Assert.Equal(EDetailLevel.Full, l));
            drawer.Levels.Clear();
            f.Editor.Zoom = 0.5;
            f.Settle(); WaitIdle(); f.Settle();
            Assert.True(drawer.Levels.Count >= 3, "the nodes were not redrawn below the label zoom");
            Assert.All(drawer.Levels, l => Assert.Equal(EDetailLevel.NoText, l));
            drawer.Levels.Clear();
            f.Editor.Zoom = 0.8;
            f.Settle(); WaitIdle(); f.Settle();
            Assert.True(drawer.Levels.Count >= 3, "the nodes were not redrawn above the label zoom");
            Assert.All(drawer.Levels, l => Assert.Equal(EDetailLevel.Full, l));
        }, nodes: 3);

        [Fact]
        public void A_drawer_without_detail_support_keeps_the_full_look_below_the_label_zoom() => Sta(f =>
        {
            var drawer = new TNodeDrawer();
            f.Editor.NodeDrawer = drawer;
            f.Editor.LabelZoom = 0.6;
            f.Editor.Zoom = 0.5;
            f.Settle(); WaitIdle(); f.Settle();
            Assert.True(drawer.Draws >= 3);
            Hover(f.Editor, new Point(90 * 0.5, 70 * 0.5));
            f.Settle();
            Assert.Equal(1, f.Editor.RealizedNodeCount); // no text-free level, so hover realizes as before
        }, nodes: 3);

        [Fact]
        public void Below_the_label_zoom_hover_and_selection_keep_the_text_free_look() => Sta(f =>
        {
            var drawer = new TDetailDrawer();
            f.Editor.NodeDrawer = drawer;
            f.Editor.LabelZoom = 0.6;
            f.Editor.Zoom = 0.5;
            f.Settle(); WaitIdle(); f.Settle();
            Hover(f.Editor, new Point(90 * 0.5, 70 * 0.5));
            f.Settle(); WaitIdle(); f.Settle();
            Assert.Equal(0, f.Editor.RealizedNodeCount);
            drawer.Levels.Clear();
            f.Nodes[1].IsSelected = true;
            f.Settle(); WaitIdle(); f.Settle();
            Assert.Equal(0, f.Editor.RealizedNodeCount);
            Assert.All(drawer.Levels, l => Assert.Equal(EDetailLevel.NoText, l));
        }, nodes: 3);

        [Fact]
        public void Below_the_label_zoom_nodes_show_the_overview_look_until_their_image_is_ready() => Sta(f =>
        {
            var drawer = new TOverviewDrawer();
            f.Editor.NodeDrawer = drawer;
            f.Editor.NodeCacheMinVisible = 1;
            f.Editor.LabelZoom = 0.6;
            f.Editor.Zoom = 0.5;
            f.Settle(); WaitIdle(); f.Settle();
            int full = drawer.Inner.Draws, before = drawer.Overviews;
            for (int i = 0; i < 3; i++)
            {
                f.Nodes.Add(new TNode { Position = new Point(400 + i * 200, 300) });
            }
            f.Settle();
            Assert.True(drawer.Overviews - before >= 3, "the first show drew full vectors, not placeholders");
            WaitIdle(); f.Settle();
            Assert.True(drawer.Inner.Draws - full >= 3, "the placeholders were not imaged with the full look");
            Assert.True(f.Editor.Diagnostics.NodeImageDraws >= 3);
            int overviews = drawer.Overviews;
            WaitIdle(); f.Settle();
            Assert.Equal(overviews, drawer.Overviews); // imaged nodes stay images
        }, nodes: 3);

        [Fact]
        public void Without_node_images_below_the_label_zoom_nodes_keep_full_vectors() => Sta(f =>
        {
            var drawer = new TOverviewDrawer();
            f.Editor.NodeDrawer = drawer;
            f.Editor.CacheNodes = false;
            f.Editor.LabelZoom = 0.6;
            f.Editor.Zoom = 0.5;
            f.Settle(); WaitIdle(); f.Settle();
            Assert.Equal(0, drawer.Overviews);
            Assert.True(drawer.Inner.Draws >= 3);
        }, nodes: 3);

        [Fact]
        public void Zoomed_out_drawn_nodes_draw_as_one_image_that_matches_the_vector_drawing() => Sta(f =>
        {
            // Perf guard (03bd1c5): at each new zoom the render thread re-realized node text and pens, about 160 ms a zoom-out
            // frame at 500 nodes, even with BitmapCache. A drawn node at a cached scale is one frozen image instead.
            f.Editor.NodeCacheMinVisible = 1;
            f.Editor.Zoom = 0.5;
            f.Settle();
            WaitIdle();
            var d = f.Editor.Diagnostics;
            Assert.True(d.NodeImageDraws > 0, "no drawn node became an image");
            var node = new Int32Rect(15, 15, 60, 40);
            var image = Shot(f.Editor, node);
            f.Editor.CacheNodes = false; // vectors at the same zoom
            f.Settle();
            WaitIdle();
            Assert.True(Diff(image, Shot(f.Editor, node), tol: 48) < 0.03, "the node image does not match its vector drawing");
        }, nodes: 3);

        [Fact]
        public void A_node_going_back_to_its_drawing_keeps_the_static_wires() => Sta(f =>
        {
            // Task H: every control the band select's linger dropped redrew all static wire tiles, then a 300 ms frame.
            for (int i = 0; i + 1 < f.Nodes.Count; i++)
            {
                f.Links.Add(new TLink(f.Nodes[i].Outputs[0], f.Nodes[i + 1].Inputs[0]));
            }
            f.Settle(); WaitIdle(); f.Settle();
            var d = f.Editor.Diagnostics;
            var wires = Shot(f.Editor, WireRect);
            f.Nodes[1].IsSelected = true; f.Settle(); WaitIdle(); f.Settle();
            Assert.True(f.Editor.RealizedNodeCount >= 1, "the selected node has no control");
            long renders = d.StaticRenders, dropped = d.NodesDerealized;
            f.Nodes[1].IsSelected = false;
            WaitIdle(); f.Settle();
            Assert.True(d.NodesDerealized > dropped, "the control was not dropped");
            Assert.Equal(renders, d.StaticRenders);
            Assert.True(Diff(wires, Shot(f.Editor, WireRect)) < 0.01, "the wires moved when the node went back to its drawing");
        }, nodes: 3);

        [Fact]
        public void A_long_zoom_out_builds_one_level_and_never_reveals_uncached_tiles() => Sta(f =>
        {
            // Task I: a level that superseded the shown one revealed its opacity-0 tiles, which WPF had never cached,
            // so the render thread rasterized them all in one frame (a 70-170 ms zoom-out frame).
            for (int i = 3; i < 400; i++)
            {
                f.Nodes.Add(new TNode { Position = new Point(40 + i % 20 * 200, 40 + i / 20 * 120) });
            }
            for (int i = 0; i + 1 < f.Nodes.Count; i++)
            {
                f.Links.Add(new TLink(f.Nodes[i].Outputs[0], f.Nodes[i + 1].Inputs[0]));
            }
            for (int i = 0; i + 21 < f.Nodes.Count; i += 3)
            {
                f.Links.Add(new TLink(f.Nodes[i].Outputs[0], f.Nodes[i + 21].Inputs[0]));
            }
            f.Window.Width = 2400; f.Window.Height = 1400; // many tiles, which fill over several frames as in a big graph
            f.Editor.StaticTileFrameBudget = 20; // each level fills over several frames, under the one shown
            f.Editor.ViewportOffset = new Point(-1800 * 4 + 1200, -1200 * 4 + 700); // the middle of the graph
            f.Editor.Zoom = 4; WaitIdle(); f.Settle();
            var d = f.Editor.Diagnostics;
            long levels = d.StaticTileLevels, uncached = d.StaticTilesRevealedUncached;
            for (double z = 4; z > 0.3; z *= 0.82)
            {
                f.Editor.Zoom = z;
                f.Editor.ViewportOffset = new Point(-1800 * z + 1200, -1200 * z + 700);
                f.Settle(1);
            }
            // One building level for the whole gesture: a coarser one started mid-gesture rasterized dense tiles while zooming.
            Assert.Equal(1, d.StaticTileLevels - levels);
            Assert.Equal(uncached, d.StaticTilesRevealedUncached);
            WaitIdle(); f.Settle(); // the settle switches to the sharp level and keeps whichever shows more of the view
            Assert.True(d.StaticTileLevels - levels >= 2, "the settle started no sharp level");
        }, nodes: 3);

        [Fact]
        public void A_drag_that_leaves_some_wires_behind_splits_them_as_before() => Sta(f =>
        {
            for (int i = 0; i + 1 < f.Nodes.Count; i++)
            {
                f.Links.Add(new TLink(f.Nodes[i].Outputs[0], f.Nodes[i + 1].Inputs[0]));
            }
            f.Settle();
            f.Nodes[0].IsSelected = true;
            f.Nodes[1].IsSelected = true;
            f.Settle();
            var ctl = Ctl(f.Editor);
            Assert.True(ctl.PointerDown(new Vec(60, 60), EPointerButton.Left, EInputModifiers.None));
            var start = Shot(f.Editor, WireRect);
            ctl.PointerMove(new Vec(70, 65));
            f.Settle(2);
            Assert.Equal(0, f.Editor.Diagnostics.StaticRides);
            Assert.True(Diff(start, Shot(f.Editor, WireShifted(10, 5))) < 0.01, "the rigid wire is not at the drag offset");
            ctl.PointerUp(new Vec(70, 65), EPointerButton.Left);
            f.Settle();
        }, nodes: 3);

        private static int GeometryDrawings(Drawing? d) => d switch
        {
            GeometryDrawing => 1,
            DrawingGroup g => g.Children.Sum(GeometryDrawings),
            _ => 0,
        };

        [Fact]
        public void The_live_drag_layer_draws_one_geometry_per_boundary_wire() => Sta(f =>
        {
            // Task J: the live layer batched its boundary wires into one geometry per pen. 100 of 500 nodes dragged
            // (334 wires) ran 40 ms frames; split like the cached layers, 33 ms.
            for (int i = 0; i + 1 < f.Nodes.Count; i++)
            {
                f.Links.Add(new TLink(f.Nodes[i].Outputs[0], f.Nodes[i + 1].Inputs[0]));
            }
            f.Settle();
            f.Nodes[1].IsSelected = true;
            f.Settle();
            var ctl = Ctl(f.Editor);
            Assert.True(ctl.PointerDown(new Vec(260, 60), EPointerButton.Left, EInputModifiers.None));
            ctl.PointerMove(new Vec(270, 75));
            f.Settle(2);
            var layer = (DrawingLayer)typeof(NodeGraphView).GetField("_connLayer", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(f.Editor)!;
            var live = (DrawingVisual)typeof(DrawingLayer).GetProperty("Item", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(layer, new object[] { 3 })!;
            Assert.Equal(2, GeometryDrawings(VisualTreeHelper.GetDrawing(live)));
            ctl.PointerUp(new Vec(270, 75), EPointerButton.Left);
            f.Settle();
        }, nodes: 4);

        [Fact]
        public void Select_all_redraws_imaged_nodes_as_vectors_and_images_them_within_the_budget() => Sta(f =>
        {
            // Task J: a select-all zoomed out re-imaged every drawn node in one frame, 520 ms at 500 nodes.
            for (int i = 3; i < 60; i++)
            {
                f.Nodes.Add(new TNode());
            }
            for (int i = 0; i < 60; i++)
            {
                f.Nodes[i].Position = new Point(40 + i % 10 * 140, 40 + i / 10 * 100);
            }
            f.Editor.RealizeSelectedLimit = 0; // every selected node stays drawn
            f.Editor.NodeCacheMinVisible = 1;
            f.Editor.Zoom = 0.5;
            f.Settle();
            WaitIdle();
            var d = f.Editor.Diagnostics;
            long images = d.NodeImageDraws, draws = d.NodeDraws;
            Assert.True(images >= 60, "the nodes did not become images");
            foreach (var n in f.Nodes)
            {
                n.IsSelected = true;
            }
            f.Settle(1);
            Assert.True(d.NodeDraws - draws >= 60, "the selection did not redraw the nodes");
            Assert.True(d.NodeImageDraws - images < 60, "every node was re-imaged in the selection frame");
            WaitIdle(); f.Settle();
            Assert.True(d.NodeImageDraws - images >= 60, "the selected nodes did not become images again");
        }, nodes: 3);

        [Fact]
        public void A_selection_overlay_drawer_selects_without_redrawing_nodes() => Sta(f =>
        {
            // Task K: with the overlay a 500-node select-all redraws no node (was 180-240 ms UI plus a ~150 ms render frame).
            for (int i = 3; i < 60; i++)
            {
                f.Nodes.Add(new TNode());
            }
            for (int i = 0; i < 60; i++)
            {
                f.Nodes[i].Position = new Point(40 + i % 10 * 140, 40 + i / 10 * 100);
            }
            var drawer = new TSelDrawer();
            f.Editor.NodeDrawer = drawer;
            f.Editor.RealizeSelectedLimit = 0;
            f.Editor.NodeCacheMinVisible = 1;
            f.Editor.Zoom = 0.5;
            f.Settle();
            WaitIdle(); f.Settle();
            var d = f.Editor.Diagnostics;
            long images = d.NodeImageDraws, draws = d.NodeDraws, sels = d.NodeSelectionDraws, inner = drawer.Inner.Draws;
            Assert.True(images >= 60, "the nodes did not become images");
            foreach (var n in f.Nodes)
            {
                n.IsSelected = true;
            }
            f.Settle(2);
            Assert.Equal(60, d.NodeSelectionDraws - sels);
            Assert.Equal(draws, d.NodeDraws);
            Assert.Equal(images, d.NodeImageDraws);
            Assert.Equal(inner, drawer.Inner.Draws);
            foreach (var n in f.Nodes)
            {
                n.IsSelected = false;
            }
            f.Settle(2);
            Assert.Equal(draws, d.NodeDraws);
            Assert.Equal(60, d.NodeSelectionDraws - sels);
        }, nodes: 3);

        [Fact]
        public void Any_drawer_wrapped_with_a_selection_overlay_selects_without_redrawing_and_looks_the_same() => Sta(f =>
        {
            // Task M: the overlay is open to any INodeDrawer. Items whose overlay is null keep the redraw path.
            for (int i = 3; i < 20; i++)
            {
                f.Nodes.Add(new TNode());
            }
            for (int i = 0; i < 20; i++)
            {
                f.Nodes[i].Position = new Point(40 + i % 5 * 140, 40 + i / 5 * 100);
            }
            // Reference: the Task K overlay drawer, which implements INodeSelectionDrawer itself.
            f.Editor.NodeDrawer = new TSelDrawer();
            f.Editor.RealizeSelectedLimit = 0;
            f.Settle(); WaitIdle(); f.Settle();
            foreach (var n in f.Nodes)
            {
                n.IsSelected = true;
            }
            f.Settle(); WaitIdle(); f.Settle();
            var screen = new Int32Rect(0, 0, (int)f.Editor.ActualWidth, (int)f.Editor.ActualHeight);
            var reference = Shot(f.Editor, screen);
            foreach (var n in f.Nodes)
            {
                n.IsSelected = false;
            }

            var inner = new RecordingDrawer();
            var outline = NodeSelectionOverlayDrawer.Outline(new RectangleGeometry(
                new Rect(TNodeDrawer.B / 2, TNodeDrawer.B / 2, TNodeDrawer.W + TNodeDrawer.B, TNodeDrawer.H + TNodeDrawer.B), 6 - TNodeDrawer.B / 2, 6 - TNodeDrawer.B / 2),
                new Pen(new SolidColorBrush(Color.FromRgb(0xFF, 0xB0, 0x3B)), TNodeDrawer.B));
            var first = f.Nodes[0];
            f.Editor.NodeDrawer = new NodeSelectionOverlayDrawer(inner, item => ReferenceEquals(item, first) ? null : outline);
            f.Settle(); WaitIdle(); f.Settle();
            var d = f.Editor.Diagnostics;
            long sels = d.NodeSelectionDraws;
            inner.Drawn.Clear();
            foreach (var n in f.Nodes)
            {
                n.IsSelected = true;
            }
            f.Settle(); WaitIdle(); f.Settle();
            Assert.Equal(19, d.NodeSelectionDraws - sels);
            // Only the item with no overlay redrew, with the selected look.
            Assert.NotEmpty(inner.Drawn);
            Assert.All(inner.Drawn, x => { Assert.Same(first, x.Item); Assert.True(x.Selected); });
            var wrapped = Shot(f.Editor, screen);
            // Node 0 redraws instead of showing an overlay, so its antialiased edge differs; compare the rest.
            Blank(reference, screen.Width, 190, 150); Blank(wrapped, screen.Width, 190, 150);
            double diff = Diff(reference, wrapped, tol: 8);
            Assert.True(diff == 0, "the wrapped drawer's overlay differs from a built-in overlay: " + diff.ToString("P3", System.Globalization.CultureInfo.InvariantCulture));
            inner.Drawn.Clear();
            foreach (var n in f.Nodes)
            {
                n.IsSelected = false;
            }
            f.Settle(); WaitIdle(); f.Settle();
            Assert.NotEmpty(inner.Drawn);
            Assert.All(inner.Drawn, x => { Assert.Same(first, x.Item); Assert.False(x.Selected); });
        }, nodes: 3);

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void A_selected_drawn_node_shows_its_sockets_over_the_frame_like_a_realized_one(bool image) => Sta(f =>
        {
            // Task N (V): with 20+ selected the drawn nodes showed the overlay's frame over their sockets; a realized node
            // draws its sockets above the frame.
            for (int i = 3; i < 24; i++)
            {
                f.Nodes.Add(new TNode { Position = new Point(40 + i % 4 * 200, 40 + i / 4 * 120) });
            }
            f.Editor.NodeDrawer = new TSelDrawer();
            if (image)
            {
                f.Editor.NodeCacheMinVisible = 1;
            }
            f.Editor.RealizeSelectedLimit = 0;
            f.Settle(); WaitIdle(); f.Settle();
            var inPlain = Shot(f.Editor, new Int32Rect(32, 63, 17, 17));
            var outPlain = Shot(f.Editor, new Int32Rect(133, 63, 17, 17));
            foreach (var n in f.Nodes)
            {
                n.IsSelected = true;
            }
            f.Settle(); WaitIdle(); f.Settle();
            Assert.Equal(0, f.Editor.RealizedNodeCount);
            var drawn = Shot(f.Editor, NodeRect);
            var inDrawn = Shot(f.Editor, new Int32Rect(32, 63, 17, 17));
            var outDrawn = Shot(f.Editor, new Int32Rect(133, 63, 17, 17));
            // The frame leaves the socket discs alone: they match the unselected node's.
            double pIn = DiscDiff(inPlain, inDrawn, 8, 8.5), pOut = DiscDiff(outPlain, outDrawn, 8.5, 8.5);

            f.Editor.RealizeSelectedLimit = 1000;
            foreach (var n in f.Nodes)
            {
                n.IsSelected = false;
            }
            f.Settle();
            foreach (var n in f.Nodes)
            {
                n.IsSelected = true;
            }
            f.Settle(); WaitIdle(); f.Settle();
            Assert.True(f.Editor.RealizedNodeCount >= 1, "the selected nodes have no controls");
            var real = Shot(f.Editor, NodeRect);
            double all = Diff(drawn, real), dIn = DiscDiff(inDrawn, Shot(f.Editor, new Int32Rect(32, 63, 17, 17)), 8, 8.5),
                dOut = DiscDiff(outDrawn, Shot(f.Editor, new Int32Rect(133, 63, 17, 17)), 8.5, 8.5);
            Save(image ? "sel-drawn-img" : "sel-drawn", drawn); Save(image ? "sel-real-img" : "sel-real", real);
            Console.WriteLine(FormattableString.Invariant($"PIXELDIFF selected drawn-vs-control={all:P2} in={dIn:P2} out={dOut:P2} vs-unselected in={pIn:P2} out={pOut:P2}"));
            Assert.True(pIn < 0.05 && pOut < 0.05, FormattableString.Invariant($"the frame covers a socket: in {pIn:P2}, out {pOut:P2}"));
            // Against the control only the ring's antialiased rim differs (12% here; 31-40% with the frame over the sockets).
            Assert.True(dIn < 0.2 && dOut < 0.2, FormattableString.Invariant($"the sockets differ from the control's: in {dIn:P2}, out {dOut:P2}"));
            // The whole node differs a few % either way: the control's frame lands on other pixels (layout rounding).
        }, nodes: 3);

        /// <summary>The share of differing pixels within the socket disc (radius 6) around (cx, cy) of two 17x17 captures.</summary>
        private static double DiscDiff(byte[] a, byte[] b, double cx, double cy, int tol = 24)
        {
            int n = 0, bad = 0;
            for (int y = 0; y < 17; y++)
            {
                for (int x = 0; x < 17; x++)
                {
                    double dx = x + 0.5 - cx, dy = y + 0.5 - cy;
                    if (dx * dx + dy * dy > 36)
                    {
                        continue;
                    }
                    n++;
                    int i = (y * 17 + x) * 4;
                    for (int c = 0; c < 4; c++)
                    {
                        if (Math.Abs(a[i + c] - b[i + c]) > tol)
                        {
                            bad++;
                            break;
                        }
                    }
                }
            }
            return (double)bad / n;
        }

        private static void Blank(byte[] px, int stride, int w, int h)
        {
            for (int y = 0; y < h; y++)
            {
                Array.Clear(px, y * stride * 4, w * 4);
            }
        }

        private sealed class RecordingDrawer : INodeDrawer
        {
            private readonly TNodeDrawer _t = new TNodeDrawer();
            public readonly List<(object Item, bool Selected)> Drawn = new();
            public NodeLayout? Describe(object item) => _t.Describe(item);
            public void Draw(DrawingContext dc, object item, NodeDrawContext context) { Drawn.Add((item, context.IsSelected)); _t.Draw(dc, item, context); }
        }

        [Fact]
        public void The_overlay_wrapper_rejects_nulls_and_freezes_a_shared_outline()
        {
            Assert.Throws<ArgumentNullException>(() => new NodeSelectionOverlayDrawer(null!, _ => null));
            Assert.Throws<ArgumentNullException>(() => new NodeSelectionOverlayDrawer(new TNodeDrawer(), (Func<object, Drawing?>)null!));
            var open = new GeometryDrawing(null, new Pen(Brushes.Red, 1), new RectangleGeometry(new Rect(0, 0, 10, 10)));
            var w = new NodeSelectionOverlayDrawer(new TNodeDrawer(), open);
            var a = w.GetSelectionDrawing(new object())!;
            Assert.True(a.IsFrozen);
            Assert.Same(a, w.GetSelectionDrawing(new object()));
            Assert.True(NodeSelectionOverlayDrawer.Outline(new RectangleGeometry(new Rect(0, 0, 1, 1)), new Pen(Brushes.Red, 1)).IsFrozen);
        }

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
        public void Selecting_a_node_realizes_it_with_sockets_at_the_described_anchors() => Sta(f =>
        {
            var before = f.Editor.GetSocketPosition(f.Nodes[1].Inputs[0])!.Value;
            f.Nodes[1].IsSelected = true;
            f.Settle();
            Assert.Equal(1, f.Editor.RealizedNodeCount);
            Assert.Equal(2, f.Editor.DrawnNodeCount);
            var after = f.Editor.GetSocketPosition(f.Nodes[1].Inputs[0])!.Value;
            Assert.Equal(before.X, after.X, 3);
            Assert.Equal(before.Y, after.Y, 3);

            f.Nodes[1].IsSelected = false;
            WaitIdle();
            Assert.Equal(0, f.Editor.RealizedNodeCount);
            Assert.Equal(3, f.Editor.DrawnNodeCount);
            Assert.True(f.Editor.Diagnostics.NodesDerealized >= 1);
        });

        [Fact]
        public void Hover_realizes_and_the_control_goes_after_the_linger() => Sta(f =>
        {
            Hover(f.Editor, new Point(90, 70));
            f.Settle();
            Assert.Equal(1, f.Editor.RealizedNodeCount);
            Hover(f.Editor, new Point(700, 380));
            f.Settle(1);
            Assert.Equal(1, f.Editor.RealizedNodeCount);
            WaitIdle();
            Assert.Equal(0, f.Editor.RealizedNodeCount);
        });

        [Fact]
        public void Swap_between_drawing_and_control_does_not_pop() => Sta(f =>
        {
            var drawn = Shot(f.Editor, NodeRect);
            var empty = new byte[drawn.Length];
            Assert.True(Diff(drawn, empty) > 0.5, "the drawing is on screen");
            var frames = new List<byte[]>();
            Hover(f.Editor, new Point(90, 70));
            for (int i = 0; i < 8; i++)
            {
                Frame();
                frames.Add(Shot(f.Editor, NodeRect));
            }
            f.Settle();
            Assert.Equal(1, f.Editor.RealizedNodeCount);
            var real = Shot(f.Editor, NodeRect);
            double dr = Diff(drawn, real);
            Save("swap-drawn", drawn);
            Save("swap-control", real);
            Hover(f.Editor, new Point(700, 380));
            for (int i = 0; i < 8; i++)
            {
                Frame();
                frames.Add(Shot(f.Editor, NodeRect));
            }
            WaitIdle();
            Assert.Equal(0, f.Editor.RealizedNodeCount);
            frames.Add(Shot(f.Editor, NodeRect));
            double worst = frames.Max(fr => Math.Min(Diff(fr, drawn), Diff(fr, real)));
            Console.WriteLine(FormattableString.Invariant($"PIXELDIFF drawn-vs-control={dr:P2} worst-swap-frame={worst:P2} frames={frames.Count}"));
            Assert.True(dr < 0.01, FormattableString.Invariant($"drawn vs control differ in {dr:P2} of pixels"));
            Assert.True(worst < 0.01, FormattableString.Invariant($"a swap frame differs in {worst:P2} of pixels"));
        });

        [Fact]
        public void Without_a_drawer_idle_nodes_are_snapshotted_and_drawn_from_the_capture() => Sta(f =>
        {
            WaitIdle();
            Assert.Equal(3, f.Editor.Diagnostics.NodeSnapshots);
            Assert.Equal(0, f.Editor.RealizedNodeCount);
            Assert.Equal(3, f.Editor.DrawnNodeCount);
            var snap = Shot(f.Editor, NodeRect);
            var p = f.Editor.GetSocketPosition(f.Nodes[0].Outputs[0])!.Value;
            Console.WriteLine(FormattableString.Invariant($"SNAPSOCKET {p.X} {p.Y}"));
            Save("snap-drawn", snap);
            Hover(f.Editor, new Point(90, 70));
            f.Settle();
            Assert.Equal(1, f.Editor.RealizedNodeCount);
            var ctl = Shot(f.Editor, NodeRect);
            Save("snap-control", ctl);
            var q = f.Editor.GetSocketPosition(f.Nodes[0].Outputs[0])!.Value;
            Assert.Equal(q.X, p.X, 3);
            Assert.Equal(q.Y, p.Y, 3);
            double d = Diff(snap, ctl);
            Console.WriteLine(FormattableString.Invariant($"PIXELDIFF snapshot-vs-control={d:P2}"));
            Assert.True(d < 0.01, FormattableString.Invariant($"snapshot vs control differ in {d:P2}"));
        }, snapshot: true);

        [Fact]
        public void A_live_node_keeps_its_control_up_to_the_limit() => Sta(f =>
        {
            var e = f.Editor;
            e.RealizeLiveLimit = 1;
            Assert.True(e.SetNodeLive(f.Nodes[2], true));
            Assert.False(e.SetNodeLive(f.Nodes[0], true));
            Assert.Equal(1, e.Diagnostics.LiveLimitRejections);
            Assert.True(e.IsNodeLive(f.Nodes[2]));
            f.Settle();
            WaitIdle();
            Assert.Equal(1, e.RealizedNodeCount);
            Assert.True(e.SetNodeLive(f.Nodes[2], false));
            f.Settle();
            WaitIdle();
            Assert.Equal(0, e.RealizedNodeCount);

            Assert.True(e.SetNodeLive(f.Nodes[1], true));
            f.Nodes.Remove(f.Nodes[1]);
            Assert.Equal(0, e.LiveNodeCount);
        }, snapshot: true);

        [Fact]
        public void Losing_focus_takes_a_new_snapshot() => Sta(f =>
        {
            var e = f.Editor;
            e.SetNodeLive(f.Nodes[0], true);
            f.Settle();
            var c = (NodeContainer)e.ItemContainerGenerator.ContainerFromItem(f.Nodes[0]);
            var focus = typeof(NodeGraphView).GetMethod("OnContainerFocusChanged", BindingFlags.Instance | BindingFlags.NonPublic)!;
            focus.Invoke(e, new object[] { c, true });
            e.SetNodeLive(f.Nodes[0], false);
            f.Settle();
            long before = e.Diagnostics.NodeSnapshots;
            focus.Invoke(e, new object[] { c, false });
            f.Settle();
            WaitIdle();
            Assert.True(e.Diagnostics.NodeSnapshots > before);
            Assert.Equal(0, e.RealizedNodeCount);
        }, snapshot: true);

        private sealed class RedStyler : IConnectionStyler
        {
            public int Calls;
            public double Thickness = 6;

            public ConnectionStyle GetStyle(object connection, bool isSelected)
            {
                Calls++;
                return new ConnectionStyle(Brushes.Red, Thickness);
            }
        }

        private static int RedPixels(byte[] px)
        {
            int n = 0;
            for (int i = 0; i < px.Length; i += 4)
            {
                if (px[i + 2] > 200 && px[i + 1] < 60 && px[i] < 60)
                {
                    n++;
                }
            }
            return n;
        }

        [Fact]
        public void A_connection_styler_sets_each_wire_brush_and_thickness() => Sta(f =>
        {
            var wire = new Int32Rect(150, 44, 80, 40);
            f.Links.Add(new TLink(f.Nodes[0].Outputs[0], f.Nodes[1].Inputs[0]));
            f.Settle();
            Assert.Equal(0, RedPixels(Shot(f.Editor, wire)));

            var styler = new RedStyler();
            f.Editor.ConnectionStyler = styler;
            f.Settle();
            int thick = RedPixels(Shot(f.Editor, wire));
            Assert.True(styler.Calls > 0);
            Assert.True(thick > 200, FormattableString.Invariant($"red pixels {thick}"));

            styler.Thickness = 2;
            f.Editor.InvalidateConnectionStyles();
            f.Settle();
            int thin = RedPixels(Shot(f.Editor, wire));
            Assert.True(thin > 0 && thin < thick * 0.6, FormattableString.Invariant($"thin {thin} thick {thick}"));
        });

        private sealed class TBadges : INodeBadgeDrawer
        {
            private static readonly Drawing Dot = Freeze(new GeometryDrawing(Brushes.Red, null, new RectangleGeometry(new Rect(80, -6, 14, 14))));
            public object? Flagged;

            private static Drawing Freeze(Drawing d)
            {
                d.Freeze();
                return d;
            }

            public Drawing? GetBadge(object item) => ReferenceEquals(item, Flagged) ? Dot : null;
        }

        [Fact]
        public void A_badge_change_redraws_no_node() => Sta(f =>
        {
            var badges = new TBadges { Flagged = f.Nodes[0] };
            var area = new Int32Rect(110, 26, 30, 30);
            f.Editor.NodeBadgeDrawer = badges;
            f.Settle();
            Assert.True(RedPixels(Shot(f.Editor, area)) > 100);

            long draws = f.Editor.Diagnostics.NodeDraws;
            badges.Flagged = null;
            f.Editor.InvalidateNodeBadge(f.Nodes[0]);
            f.Settle();
            Assert.Equal(0, RedPixels(Shot(f.Editor, area)));
            badges.Flagged = f.Nodes[0];
            f.Editor.InvalidateNodeBadge();
            f.Settle();
            Assert.True(RedPixels(Shot(f.Editor, area)) > 100);
            Assert.Equal(draws, f.Editor.Diagnostics.NodeDraws);
        });

        [Fact]
        public void Setting_a_theme_redraws_every_node_with_it() => Sta(f =>
        {
            int before = f.Drawer.Draws;
            var theme = new object();
            f.Editor.NodeTheme = theme;
            f.Settle();
            Assert.True(f.Drawer.Draws >= before + f.Nodes.Count);
            Assert.Same(theme, f.Drawer.LastTheme);
        });

        [Fact]
        public void A_socket_added_to_a_drawn_node_wires_after_InvalidateNodeDrawing_and_a_removed_one_unwires() => Sta(f =>
        {
            var extra = new TSocket("in2");
            f.Nodes[1].Inputs.Add(extra);
            f.Links.Add(new TLink(f.Nodes[0].Outputs[0], extra));
            f.Settle();
            Assert.Equal(0, f.Editor.ConnectionCount); // the node was described before the socket existed

            f.Editor.InvalidateNodeDrawing(f.Nodes[1]);
            f.Settle();
            Assert.Equal(0, f.Editor.RealizedNodeCount);
            Assert.Equal(1, f.Editor.ConnectionCount);
            var p = f.Editor.GetSocketPosition(extra)!.Value;
            Assert.Equal(240 + TNodeDrawer.InCenter.X, p.X, 3);
            Assert.Equal(40 + TNodeDrawer.InCenter.Y + 20, p.Y, 3);

            f.Nodes[1].Inputs.Remove(extra);
            f.Editor.InvalidateNodeDrawing(f.Nodes[1]);
            f.Settle();
            Assert.Equal(0, f.Editor.ConnectionCount);
            Assert.Null(f.Editor.GetSocketPosition(extra));
            Assert.NotNull(f.Editor.GetSocketPosition(f.Nodes[1].Inputs[0]));
        });

        [Fact]
        public void A_socket_added_to_a_drawn_node_wires_when_the_node_reports_the_change() => Sta(f =>
        {
            var extra = new TSocket("in2");
            f.Nodes[1].Inputs.Add(extra);
            f.Links.Add(new TLink(f.Nodes[0].Outputs[0], extra));
            f.Nodes[1].RaiseInputsChanged();
            f.Settle();
            Assert.Equal(0, f.Editor.RealizedNodeCount);
            Assert.Equal(1, f.Editor.ConnectionCount);
            Assert.Equal(40 + TNodeDrawer.InCenter.Y + 20, f.Editor.GetSocketPosition(extra)!.Value.Y, 3);
        });

        [Fact]
        public void Zoom_thresholds_keep_their_defaults_and_reject_nan_and_negative_values() => Sta(f =>
        {
            var e = f.Editor;
            Assert.Equal(NodeGraphView.DefaultOverviewZoom, e.OverviewZoom);
            Assert.Equal(0.16, NodeGraphView.DefaultOverviewZoom);
            Assert.Equal(NodeGraphView.DefaultLabelZoom, e.LabelZoom);
            Assert.Equal(0.3, NodeGraphView.DefaultLabelZoom);
            Assert.Equal(double.PositiveInfinity, e.RealizeZoomThreshold);
            foreach (double bad in new[] { double.NaN, -0.01, double.NegativeInfinity })
            {
                Assert.ThrowsAny<ArgumentException>(() => e.OverviewZoom = bad);
                Assert.ThrowsAny<ArgumentException>(() => e.LabelZoom = bad);
                Assert.ThrowsAny<ArgumentException>(() => e.RealizeZoomThreshold = bad);
            }
            Assert.Equal(0.16, e.OverviewZoom); // a rejected value leaves the old one
            e.OverviewZoom = 0;
            e.OverviewZoom = 0.05;
            e.OverviewZoom = double.PositiveInfinity;
            e.LabelZoom = 0;
            e.RealizeZoomThreshold = 0.5;
            e.RealizeZoomThreshold = double.PositiveInfinity;
            f.Settle();
            Assert.Equal(double.PositiveInfinity, e.OverviewZoom);
        });

        /// <summary>A 20 x 20 grid of wired nodes, settled at zoom 0.5 in the middle of a large window.</summary>
        private static void WireGrid(Fixture f, bool keepCheapLevels = true)
        {
            // The grid's levels are cheap (a few hundred wires); these tests check the cache mechanics, so keep them all.
            if (keepCheapLevels)
            {
                f.Editor.WireTileParkMinConnections = 0;
            }
            for (int i = 3; i < 400; i++)
            {
                f.Nodes.Add(new TNode { Position = new Point(40 + i % 20 * 200, 40 + i / 20 * 120) });
            }
            for (int i = 0; i + 1 < f.Nodes.Count; i++)
            {
                f.Links.Add(new TLink(f.Nodes[i].Outputs[0], f.Nodes[i + 1].Inputs[0]));
            }
            f.Window.Width = 1600; f.Window.Height = 900;
            ZoomAt(f, 0.5);
        }

        /// <summary>Waits until no node images are drawn for a while: they are imaged over frames, a budget per frame.</summary>
        private static void WaitForNodeImages(Fixture f)
        {
            long last = -1;
            for (int i = 0; i < 50 && f.Editor.Diagnostics.NodeImageDraws != last; i++)
            {
                last = f.Editor.Diagnostics.NodeImageDraws;
                WaitIdle();
                f.Settle();
            }
        }

        private static void ZoomAt(Fixture f, double z)
        {
            f.Editor.Zoom = z;
            f.Editor.ViewportOffset = new Point(-2000 * z + 800, -1200 * z + 450);
            WaitIdle(); f.Settle();
        }

        private static readonly Int32Rect GridRect = new Int32Rect(0, 0, 1400, 800);

        [Fact]
        public void A_zoom_round_trip_over_an_unchanged_graph_puts_the_wire_tiles_back_without_drawing_them() => Sta(f =>
        {
            WireGrid(f);
            var d = f.Editor.Diagnostics;
            var before = Shot(f.Editor, GridRect);
            ZoomAt(f, 4);
            Assert.True(f.Editor.ParkedTileLevelCount > 0, "the zoomed-out level was not kept");
            long tiles = d.StaticTiles, levels = d.StaticTileLevels, reuses = d.StaticTileLevelReuses;
            ZoomAt(f, 0.5);
            Assert.Equal(reuses + 1, d.StaticTileLevelReuses);
            Assert.Equal(levels, d.StaticTileLevels);
            Assert.Equal(tiles, d.StaticTiles); // not one tile drawn again
            Assert.True(Diff(before, Shot(f.Editor, GridRect)) < 0.01, "the returned tiles do not show the wires as before");
            ZoomAt(f, 4); // and back in: the zoomed-in level was kept too
            Assert.Equal(reuses + 2, d.StaticTileLevelReuses);
            Assert.Equal(tiles, d.StaticTiles);
        }, nodes: 3);

        [Fact]
        public void A_new_wire_between_zooms_empties_the_wire_tile_cache() => Sta(f =>
        {
            WireGrid(f);
            var d = f.Editor.Diagnostics;
            ZoomAt(f, 4);
            f.Links.Add(new TLink(f.Nodes[0].Outputs[0], f.Nodes[60].Inputs[0]));
            f.Settle();
            Assert.Equal(0, f.Editor.ParkedTileLevelCount);
            long tiles = d.StaticTiles, reuses = d.StaticTileLevelReuses;
            ZoomAt(f, 0.5);
            Assert.Equal(reuses, d.StaticTileLevelReuses);
            Assert.True(d.StaticTiles > tiles, "the level was not drawn again");
        }, nodes: 3);

        [Fact]
        public void A_moved_node_between_zooms_empties_the_wire_tile_cache() => Sta(f =>
        {
            WireGrid(f);
            var d = f.Editor.Diagnostics;
            ZoomAt(f, 4);
            f.Nodes[42].Position = new Point(f.Nodes[42].Position.X + 300, f.Nodes[42].Position.Y + 50);
            f.Settle();
            long reuses = d.StaticTileLevelReuses;
            ZoomAt(f, 0.5);
            Assert.Equal(reuses, d.StaticTileLevelReuses);
        }, nodes: 3);

        [Theory]
        [InlineData("thickness")]
        [InlineData("stroke")]
        [InlineData("curvature")]
        [InlineData("routes")]
        public void A_style_change_between_zooms_empties_the_wire_tile_cache(string change) => Sta(f =>
        {
            WireGrid(f);
            var d = f.Editor.Diagnostics;
            ZoomAt(f, 4);
            switch (change)
            {
                case "thickness":
                    f.Editor.ConnectionThickness = f.Editor.ConnectionThickness + 2;
                    break;
                case "stroke":
                    f.Editor.ConnectionStroke = Brushes.OrangeRed;
                    break;
                case "curvature":
                    f.Editor.Curvature = 0.1;
                    break;
                default:
                    f.Editor.InvalidateWireRoutes();
                    break;
            }
            f.Settle();
            long reuses = d.StaticTileLevelReuses;
            ZoomAt(f, 0.5);
            Assert.Equal(reuses, d.StaticTileLevelReuses);
        }, nodes: 3);

        [Fact]
        public void Wire_tile_cache_levels_of_zero_turn_the_cache_off_and_negative_throws() => Sta(f =>
        {
            Assert.Equal(2, f.Editor.WireTileCacheLevels);
            Assert.Throws<ArgumentOutOfRangeException>(() => f.Editor.WireTileCacheLevels = -1);
            WireGrid(f);
            ZoomAt(f, 4);
            Assert.True(f.Editor.ParkedTileLevelCount > 0, "the zoomed-out level was not kept");
            f.Editor.WireTileCacheLevels = 0;
            Assert.Equal(0, f.Editor.ParkedTileLevelCount);
            long reuses = f.Editor.Diagnostics.StaticTileLevelReuses;
            ZoomAt(f, 0.5);
            ZoomAt(f, 4);
            Assert.Equal(reuses, f.Editor.Diagnostics.StaticTileLevelReuses);
            Assert.Equal(0, f.Editor.ParkedTileLevelCount);
        }, nodes: 3);

        [Fact]
        public void A_cheap_detail_level_is_not_kept_by_the_default_policy() => Sta(f =>
        {
            Assert.Equal(2000, f.Editor.WireTileParkMinConnections);
            WireGrid(f, keepCheapLevels: false);
            ZoomAt(f, 4);
            Assert.Equal(0, f.Editor.ParkedTileLevelCount); // 0.5 is above OverviewZoom and drew under 2000 wires
            ZoomAt(f, 0.1);
            WaitForNodeImages(f); // the level settles only after the frames that image the nodes in view
            ZoomAt(f, 4);
            Assert.Equal(1, f.Editor.ParkedTileLevelCount); // an overview level is always kept
        }, nodes: 3);

        [Fact]
        public void A_zero_megabyte_budget_keeps_nothing_and_negative_throws() => Sta(f =>
        {
            Assert.Equal(256, f.Editor.WireTileCacheMegabytes);
            Assert.Throws<ArgumentOutOfRangeException>(() => f.Editor.WireTileCacheMegabytes = -1);
            WireGrid(f);
            ZoomAt(f, 4);
            Assert.True(f.Editor.ParkedTileBytes > 0);
            f.Editor.WireTileCacheMegabytes = 0;
            Assert.Equal(0, f.Editor.ParkedTileLevelCount);
            Assert.Equal(0, f.Editor.ParkedTileBytes);
        }, nodes: 3);
    }
}
