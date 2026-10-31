using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using FastNodes.Demo;

namespace FastNodes.Playground
{
    /// <summary>
    /// Runs the user's repro on an unmodified Playground window: right after its own load, set the view, drag the leftmost
    /// node at once, grab the screen after the release and compare with a from-scratch redraw.
    /// </summary>
    internal static class GhostRepro
    {
        [ModuleInitializer]
        internal static void Init()
        {
            EventManager.RegisterClassHandler(typeof(MainWindow), FrameworkElement.LoadedEvent,
                new RoutedEventHandler((s, e) => { var w = (MainWindow)s; if (!_started) { _started = true; _ = Run(w); } }));
        }

        private static bool _started;
        private static string _dir = ".";
        private static StreamWriter? _log;

        private static void Log(string s) { _log!.WriteLine(s); _log.Flush(); }

        private static async Task Run(MainWindow w)
        {
            var a = Environment.GetCommandLineArgs();
            _dir = a.Length > 1 ? a[1] : ".";
            Directory.CreateDirectory(_dir);
            _log = new StreamWriter(Path.Combine(_dir, "repro.txt"));
            double P(int i, double d) => a.Length > i ? double.Parse(a[i], CultureInfo.InvariantCulture) : d;
            double zoom = P(2, 0.309), ox = P(3, 40), oy = P(4, 173.5);
            int delay = (int)P(5, 2);
            var ed = (NodeEditor)w.FindName("Editor");
            var vm = (MainViewModel)w.DataContext;
            try
            {
                // Playground fits at Loaded priority after the load; let that run, then take the user's view.
                w.Topmost = true; w.Activate();
                await Frames(delay);
                // User clarified: drag after the load has fully finished, not during it.
                await Task.Delay(2000); await Frames(60);
                ed.Zoom = zoom;
                ed.ViewportOffset = new Point(ox, oy);
                await Frames(1);
                Log("before-view " + State(ed));
                var node = vm.Nodes.OrderBy(n => n.Position.X).ThenBy(n => n.Position.Y).First();
                Log(F($"view zoom={ed.Zoom} offset={ed.ViewportOffset} node={node.Title} at {node.Position}"));
                var grip = ed.PointToScreen(ed.WorldToScreen(new Point(node.Position.X + 40, node.Position.Y + 12)));
                SetCursorPos((int)grip.X, (int)grip.Y);
                w.Activate(); await Frames(3);
                Log("before-drag " + State(ed));
                if (GetForegroundWindow() != new WindowInteropHelper(w).Handle) { Log("ABORT not foreground"); return; }
                mouse_event(LeftDown, 0, 0, 0, UIntPtr.Zero);
                await Frames(5);
                SetCursorPos((int)grip.X - 3, (int)grip.Y - 3); await Frames(3);
                for (int i = 1; i <= 12; i++) { SetCursorPos((int)grip.X - i * 60 / 12, (int)grip.Y - i * 160 / 12); await Frames(2); }
                await Frames(2);
                mouse_event(LeftUp, 0, 0, 0, UIntPtr.Zero);
                Log(F($"moved to {node.Position}"));
                if (node.Position == new Point(0, 0)) { Log("ABORT drag did not move the node"); return; }
                var shots = new (string, byte[])[4];
                shots[0] = ("release", Grab(ed, "01-release"));
                await Task.Delay(250); await Frames(2);
                shots[1] = ("250ms", Grab(ed, "02-250ms"));
                await Task.Delay(2000); await Frames(60);
                shots[2] = ("settled", Grab(ed, "03-settled"));
                await Task.Delay(4000); await Frames(60);
                shots[3] = ("settled6s", Grab(ed, "04-settled6s"));
                var f = ed.ConnectionRendering;
                ed.ConnectionRendering = f & ~ConnectionRenderFeatures.Tiles;
                await Frames(10);
                ed.ConnectionRendering = f;
                await Task.Delay(1500); await Frames(90);
                var fresh = Grab(ed, "05-fresh");
                foreach (var (when, px) in shots)
                {
                    int diff = 0;
                    for (int i = 0; i < px.Length; i += 4)
                        if (Math.Abs(px[i] - fresh[i]) + Math.Abs(px[i + 1] - fresh[i + 1]) + Math.Abs(px[i + 2] - fresh[i + 2]) > 48) diff++;
                    Log(F($"GHOST {when} differing-pixels={diff} of {px.Length / 4}"));
                }
            }
            catch (Exception e) { Log("ERROR " + e); }
            finally { _log.Dispose(); Application.Current.Shutdown(); }
        }

        private static string F(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);

        private static Task Frames(int n)
        {
            var tcs = new TaskCompletionSource<bool>();
            int left = n;
            void H(object? s, EventArgs e)
            {
                if (--left > 0) return;
                CompositionTarget.Rendering -= H;
                Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(() => tcs.TrySetResult(true)));
            }
            CompositionTarget.Rendering += H;
            return tcs.Task;
        }

        private static string State(NodeEditor ed)
        {
            var d = ed.Diagnostics;
            object? Fld(string n) => typeof(NodeEditor).GetField(n, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.GetValue(ed);
            return F($"content={d.StaticTileContentRenders} levels={d.StaticTileLevels} tiles={d.StaticTiles} live={d.LiveRenders} rigid={d.RigidRenders} anchors={d.SocketAnchorUpdates} late={d.NodesRealizedLate} prev={(Fld("_tilePrev") != null)} held={Fld("_dragHeld")} unrealized={(Fld("_unrealized") as System.Collections.ICollection)?.Count}");
        }

        private static string Layers(NodeEditor ed)
        {
            var layer = typeof(NodeEditor).GetField("_connLayer", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(ed)!;
            var idx = layer.GetType().GetProperty("Item", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < 4; i++)
            {
                var v = (DrawingVisual)idx.GetValue(layer, new object[] { i })!;
                var dr = VisualTreeHelper.GetDrawing(v);
                sb.Append(F($" L{i}[own={(dr == null ? "none" : dr.Bounds.ToString(CultureInfo.InvariantCulture))} cache={v.CacheMode != null} kids={v.Children.Count}"));
                foreach (Visual k in v.Children)
                    if (k is ContainerVisual cv) { int hid = 0; foreach (Visual t in cv.Children) if (((DrawingVisual)t).Opacity == 0) hid++; sb.Append(F($" root:{cv.Children.Count}/hidden{hid}")); }
                sb.Append(']');
            }
            return sb.ToString();
        }

        private static byte[] Grab(NodeEditor ed, string name)
        {
            Log(name + " layers" + Layers(ed));
            Log(name + " " + State(ed));
            var o = ed.PointToScreen(new Point(0, 0));
            double dpi = PresentationSource.FromVisual(ed)!.CompositionTarget!.TransformToDevice.M11;
            int w = (int)Math.Round(ed.ActualWidth * dpi), h = (int)Math.Round(ed.ActualHeight * dpi);
            IntPtr screen = GetDC(IntPtr.Zero), mem = CreateCompatibleDC(screen), bmp = CreateCompatibleBitmap(screen, w, h);
            BitmapSource src;
            try
            {
                IntPtr old = SelectObject(mem, bmp);
                BitBlt(mem, 0, 0, w, h, screen, (int)Math.Round(o.X), (int)Math.Round(o.Y), 0x00CC0020 | 0x40000000);
                SelectObject(mem, old);
                src = Imaging.CreateBitmapSourceFromHBitmap(bmp, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            }
            finally { DeleteObject(bmp); DeleteDC(mem); ReleaseDC(IntPtr.Zero, screen); }
            var bgra = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
            var px = new byte[w * h * 4];
            bgra.CopyPixels(px, w * 4, 0);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bgra));
            using (var fs = File.Create(Path.Combine(_dir, name + ".png"))) enc.Save(fs);
            return px;
        }

        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        private const uint LeftDown = 0x0002, LeftUp = 0x0004;
        [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")] private static extern void mouse_event(uint flags, int dx, int dy, int data, UIntPtr extra);
        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int w, int h);
        [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
        [DllImport("gdi32.dll")] private static extern bool BitBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, int rop);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
    }
}
