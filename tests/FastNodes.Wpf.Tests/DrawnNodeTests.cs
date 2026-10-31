using System.Linq;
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
    /// <summary>Draws a TNode the way the test template renders it in the default container chrome.</summary>
    public sealed class TNodeDrawer : INodeDrawer
    {
        public const double W = 100, H = 60, B = 1.5;
        public static Vec InCenter => new Vec(0, B + 30);
        public static Vec OutCenter => new Vec(B + W + 0.5, B + 30);
        private static readonly Brush Fill = F(new SolidColorBrush(Color.FromRgb(0x2B, 0x2F, 0x38)));
        private static readonly Pen Edge = F(new Pen(new SolidColorBrush(Color.FromRgb(0x3D, 0x43, 0x50)), B));
        private static readonly Pen SelectedEdge = F(new Pen(new SolidColorBrush(Color.FromRgb(0xFF, 0xB0, 0x3B)), B));
        private static readonly Pen Dot = F(new Pen(new SolidColorBrush(Color.FromRgb(0x9A, 0xA4, 0xB5)), 2));
        private static readonly Brush DotFill = F(new SolidColorBrush(Color.FromRgb(0x1B, 0x1D, 0x22)));
        private static T F<T>(T f) where T : Freezable { f.Freeze(); return f; }
        public int Draws;

        public NodeLayout? Describe(object item)
        {
            var n = (TNode)item;
            return new NodeLayout(new Vec(W + 2 * B, H + 2 * B), new[]
            {
                new SocketSpec(n.Inputs[0], SocketDirection.Input, InCenter, 6),
                new SocketSpec(n.Outputs[0], SocketDirection.Output, OutCenter, 6),
            });
        }

        public void Draw(DrawingContext dc, object item, NodeDrawContext context)
        {
            Draws++;
            var n = (TNode)item;
            dc.DrawRoundedRectangle(Fill, null, new Rect(B, B, W, H), 6 - B / 2, 6 - B / 2);
            dc.DrawRoundedRectangle(null, context.IsSelected ? SelectedEdge : Edge, new Rect(B / 2, B / 2, W + B, H + B), 6 - B / 2, 6 - B / 2);
            dc.DrawEllipse(context.IsConnected(n.Inputs[0]) ? Dot.Brush : DotFill, Dot, new Point(InCenter.X, InCenter.Y), 5, 5);
            dc.DrawEllipse(context.IsConnected(n.Outputs[0]) ? Dot.Brush : DotFill, Dot, new Point(OutCenter.X, OutCenter.Y), 5, 5);
        }
    }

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
            public readonly NodeEditor Editor;
            public readonly TNodeDrawer Drawer = new TNodeDrawer();
            public readonly ObservableCollection<TNode> Nodes = new ObservableCollection<TNode>();
            public readonly ObservableCollection<TLink> Links = new ObservableCollection<TLink>();

            public Fixture(int count, bool snapshot)
            {
                var res = (ResourceDictionary)XamlReader.Parse(Xaml);
                for (int i = 0; i < count; i++) Nodes.Add(new TNode { Position = new Point(40 + i * 200, 40) });
                Editor = new NodeEditor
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
                if (snapshot) Editor.DrawIdleNodes = true; else Editor.NodeDrawer = Drawer;
                Window = new Window
                {
                    Width = 800, Height = 400, Left = -20000, Top = -20000,
                    ShowInTaskbar = false, ShowActivated = false, WindowStyle = WindowStyle.None,
                    Content = Editor,
                };
                Window.Show();
                Settle();
            }

            public void Settle(int frames = 6) { for (int i = 0; i < frames; i++) Frame(); Pump(); }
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
            if (error != null) ExceptionDispatchInfo.Capture(error).Throw();
        }

        private static void Pump() => Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ApplicationIdle, new Action(() => { }));

        /// <summary>Runs the dispatcher until the next CompositionTarget.Rendering has been handled (by the editor too).</summary>
        private static void Frame()
        {
            var frame = new DispatcherFrame();
            EventHandler? h = null;
            h = (_, __) => { CompositionTarget.Rendering -= h; Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => frame.Continue = false)); };
            CompositionTarget.Rendering += h;
            var guard = new DispatcherTimer(TimeSpan.FromSeconds(2), DispatcherPriority.Send, (_, __) => frame.Continue = false, Dispatcher.CurrentDispatcher);
            Dispatcher.PushFrame(frame);
            guard.Stop();
        }

        private static void Wait(int ms) { var sw = System.Diagnostics.Stopwatch.StartNew(); while (sw.ElapsedMilliseconds < ms) Frame(); Pump(); }

        private static void Hover(NodeEditor e, Point screen)
            => typeof(NodeEditor).GetMethod("UpdateHover", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(e, new object[] { screen });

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
            if (Environment.GetEnvironmentVariable("FASTNODES_SHOTS") == null) return;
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
                for (int k = 0; k < 4; k++) m = Math.Max(m, Math.Abs(a[i + k] - b[i + k]));
                if (m > tol) bad++;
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
            var ctl = (InteractionController)typeof(NodeEditor).GetField("_ctl", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(f.Editor)!;
            Assert.True(ctl.PointerDown(new Vec(60, 60), PointerButton.Left, InputModifiers.None));
            for (int i = 1; i <= 5; i++) { ctl.PointerMove(new Vec(60 + 10 * i, 60 + 5 * i)); f.Settle(1); }
            ctl.PointerUp(new Vec(110, 85), PointerButton.Left);
            f.Settle();
            for (int i = 0; i < n; i++)
            {
                Assert.Equal(before[i].X + 50, f.Nodes[i].Position.X, 3);
                Assert.Equal(before[i].Y + 25, f.Nodes[i].Position.Y, 3);
            }
        }, nodes: 20);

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
            Wait(200);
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
            Wait(200);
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
            for (int i = 0; i < 8; i++) { Frame(); frames.Add(Shot(f.Editor, NodeRect)); }
            f.Settle();
            Assert.Equal(1, f.Editor.RealizedNodeCount);
            var real = Shot(f.Editor, NodeRect);
            double dr = Diff(drawn, real);
            Save("swap-drawn", drawn);
            Save("swap-control", real);
            Hover(f.Editor, new Point(700, 380));
            for (int i = 0; i < 8; i++) { Frame(); frames.Add(Shot(f.Editor, NodeRect)); }
            Wait(200);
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
            Wait(300);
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
    }
}
