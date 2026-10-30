using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using FastNodes.Core;

namespace FastNodes.Demo
{
    /// <summary>
    /// Scripted end-to-end run driven by real OS input (SetCursorPos, mouse_event, keybd_event).
    /// WPF synthesizes positions from the real mouse device, so this goes through the same path as a user.
    /// Every step asserts an observable outcome and logs PASS or FAIL. Exit code 0 means every check passed.
    /// </summary>
    public sealed class Scenario
    {
        private readonly MainWindow _w;
        private readonly MainViewModel _vm;
        private readonly string _dir;
        private readonly NodeEditor _ed;
        private readonly StringBuilder _log = new StringBuilder();
        private readonly List<string> _perfRows = new List<string>();
        private int _failures;
        private int _shot;

        public Scenario(MainWindow window, MainViewModel vm, string outDir)
        {
            _w = window;
            _vm = vm;
            _dir = Path.GetFullPath(outDir);
            _ed = window.Editor;
            Directory.CreateDirectory(_dir);
            _perfRows.Add("preset,cull,phase,frames,mean_ms,p50_ms,p95_ms,p99_ms,max_ms,fps,conn_layer_mean_ms,conn_layer_p95_ms,drawn_connections,visible_nodes,working_set_mb");
        }

        public void Log(string line)
        {
            string stamped = DateTime.Now.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture) + " " + line;
            _log.AppendLine(stamped);
            Console.WriteLine(stamped);
        }

        public void Flush()
        {
            File.WriteAllText(Path.Combine(_dir, "scenario.log"), _log.ToString());
            File.WriteAllLines(Path.Combine(_dir, "perf.csv"), _perfRows);
        }

        public async Task<int> RunAsync()
        {
            Log($"FastNodes scenario. OS {Environment.OSVersion}. .NET {Environment.Version}. Render tier {RenderCapability.Tier >> 16}.");
            Native.SetForegroundWindow(new WindowInteropHelper(_w).Handle);
            await Frames(30);
            Log($"Editor size {_ed.ActualWidth:F0}x{_ed.ActualHeight:F0} DIP.");

            await InteractionChecks();

            foreach (var (n, l) in new[] { (100, 1000), (500, 5000) })
                foreach (bool cull in new[] { true, false })
                    await StressRun(n, l, cull);

            Log(_failures == 0 ? "RESULT PASS" : $"RESULT FAIL ({_failures} failed checks)");
            return _failures == 0 ? 0 : 1;
        }

        // ---------------- interaction checks on the showcase graph ----------------

        private async Task InteractionChecks()
        {
            _vm.LoadShowcase();
            await Frames(20);
            _ed.FitToContent(120);
            await Frames(20);
            await Shot("showcase");

            var a = _vm.NumberA!; var math = _vm.Math!; var color = _vm.Color!; var note = _vm.Note!;

            // Connect by dragging NumberA.Value to Color.G.
            int before = _vm.Connections.Count;
            await DragLeft(SocketScreen(a.Output), SocketScreen(color.G), 25, midShot: "connecting");
            Check("connect by dragging output to input", _vm.Connections.Count == before + 1 && _vm.Connections.Any(c => c.Source == a.Output && c.Target == color.G));
            await Shot("connected");

            // Type rule: Color output into a Number input is rejected through ConnectCommand.CanExecute.
            before = _vm.Connections.Count;
            await DragLeft(SocketScreen(color.Output), SocketScreen(math.A), 20, midShot: "rejected-drop");
            Check("type rule rejects color to number", _vm.Connections.Count == before);

            // Disconnect with Alt+click on the input socket.
            before = _vm.Connections.Count;
            await AltClick(SocketScreen(color.G));
            Check("alt+click socket disconnects", _vm.Connections.Count == before - 1 && !_vm.Connections.Any(c => c.Target == color.G));
            await Shot("disconnected");

            // Move a node by dragging its header.
            var p0 = note.Position;
            var header = WorldToDevice(new Point(note.Position.X + 30, note.Position.Y + 12));
            await DragLeft(header, new Point(header.X + 160, header.Y + 90), 20);
            double z = _ed.Zoom * Dpi();
            var moved = note.Position - p0;
            Check($"drag node header moves node (moved {moved.X:F0},{moved.Y:F0} world)", Math.Abs(moved.X - 160 / z) < 3 && Math.Abs(moved.Y - 90 / z) < 3);
            await Shot("node-moved");

            // Rubber band selects the two number nodes.
            var bandFrom = WorldToDevice(new Point(-60, -60));
            var bandTo = WorldToDevice(new Point(260, 330));
            await DragLeft(bandFrom, bandTo, 15, midShot: "rubber-band");
            var selected = _vm.Nodes.Where(n => n.IsSelected).ToList();
            Check($"rubber band selects number nodes ({selected.Count} selected)", selected.Count == 2 && selected.Contains(a) && selected.Contains(_vm.NumberB!));

            // Group drag moves both selected nodes.
            var a0 = a.Position; var b0 = _vm.NumberB!.Position;
            var aHeader = WorldToDevice(new Point(a.Position.X + 30, a.Position.Y + 12));
            await DragLeft(aHeader, new Point(aHeader.X + 40, aHeader.Y + 60), 15);
            Check("group drag moves the whole selection", a.Position != a0 && _vm.NumberB!.Position - b0 == a.Position - a0);

            // Pan with the right button.
            var off0 = _ed.ViewportOffset;
            var c = EditorCenterDevice();
            await DragButton(c, new Point(c.X + 200, c.Y + 120), 20, Native.RightDown, Native.RightUp);
            var dOff = _ed.ViewportOffset - off0;
            Check($"right drag pans (offset moved {dOff.X:F0},{dOff.Y:F0} DIP)", Math.Abs(dOff.X * Dpi() - 200) < 3 && Math.Abs(dOff.Y * Dpi() - 120) < 3);

            // Wheel zoom keeps the world point under the cursor fixed.
            var cursorDip = DeviceToEditor(c);
            var anchor = _ed.ScreenToWorld(cursorDip);
            double z0 = _ed.Zoom;
            Native.SetCursorPos((int)c.X, (int)c.Y);
            await Frames(2);
            for (int i = 0; i < 3; i++) { Native.mouse_event(Native.Wheel, 0, 0, 120, UIntPtr.Zero); await Frames(3); }
            var after = _ed.WorldToScreen(anchor);
            Check($"wheel zooms around the cursor (zoom {z0:F2} to {_ed.Zoom:F2}, drift {(after - cursorDip).Length:F2} DIP)", _ed.Zoom > z0 * 1.2 && (after - cursorDip).Length < 1.5);
            await Shot("pan-zoom");

            // Delete key removes the selection and its connections.
            int nodesBefore = _vm.Nodes.Count;
            Native.Key(Native.VkDelete);
            await Frames(5);
            Check("delete removes selected nodes", _vm.Nodes.Count == nodesBefore - 2 && !_vm.Connections.Any(x => x.Source.Node == a));
            await Shot("deleted");
        }

        // ---------------- stress presets ----------------

        private async Task StressRun(int nodes, int links, bool cull)
        {
            string preset = $"{nodes}/{links}";
            _ed.CullNodes = cull;
            var sw = Stopwatch.StartNew();
            _vm.LoadStress(nodes, links);
            await Frames(1);
            sw.Stop();
            await Frames(20);
            Log($"LOAD {preset} cull={cull} first frame after {sw.Elapsed.TotalMilliseconds:F0} ms. Editor nodes={_ed.NodeCount} connections={_ed.ConnectionCount}.");
            Check($"{preset} all connections resolved", _ed.NodeCount == nodes && _ed.ConnectionCount == links);
            _perfRows.Add(Row(preset, cull, "load_first_frame", 1, sw.Elapsed.TotalMilliseconds));

            _ed.FitToContent(20);
            await Frames(20);
            if (cull) await Shot($"stress-{nodes}-overview");
            await Measure(preset, cull, "overview_idle", Idle(120));
            await Measure(preset, cull, "overview_pan", PanCircle(90, 120));
            await Measure(preset, cull, "overview_zoom", ZoomInOut(EditorCenterDevice(), 6));

            // Close-up at zoom 1 on the middle of the graph: culling matters here.
            var mid = _ed.ScreenToWorld(new Point(_ed.ActualWidth / 2, _ed.ActualHeight / 2));
            _ed.Zoom = 1;
            _ed.ViewportOffset = new Point(_ed.ActualWidth / 2 - mid.X, _ed.ActualHeight / 2 - mid.Y);
            await Frames(20);
            if (cull) await Shot($"stress-{nodes}-closeup");
            await Measure(preset, cull, "closeup_pan", PanCircle(250, 120));

            var target = NodeNearCenter();
            if (target != null)
            {
                var h = WorldToDevice(new Point(target.Position.X + 40, target.Position.Y + 12));
                await Measure(preset, cull, "closeup_drag_one_node", DragCircle(h, 150, 120));
            }

            // Worst case: select every node and drag them all, so every connection is live.
            _ed.SelectAll();
            await Frames(5);
            target = NodeNearCenter();
            if (target != null)
            {
                var h = WorldToDevice(new Point(target.Position.X + 40, target.Position.Y + 12));
                await Measure(preset, cull, "closeup_drag_all_nodes", DragCircle(h, 150, 120));
            }
            _ed.ClearSelection();
            await Frames(5);
        }

        private async Task Measure(string preset, bool cull, string phase, Func<Task> action)
        {
            await Frames(10);
            _w.Frames.Reset();
            _w.ConnectionRender.Reset();
            await action();
            var f = _w.Frames;
            var r = _w.ConnectionRender;
            _perfRows.Add(string.Join(",", preset, cull ? "on" : "off", phase, f.Count.ToString(CultureInfo.InvariantCulture),
                F(f.Mean), F(f.Percentile(50)), F(f.Percentile(95)), F(f.Percentile(99)), F(f.Max), F(f.Fps),
                F(r.Mean), F(r.Percentile(95)), _ed.DrawnConnectionCount.ToString(CultureInfo.InvariantCulture),
                _ed.VisibleNodeCount.ToString(CultureInfo.InvariantCulture), (Environment.WorkingSet / 1048576).ToString(CultureInfo.InvariantCulture)));
            Log($"PERF {preset} cull={(cull ? "on" : "off")} {phase}: {f} connLayer mean={r.Mean:F2}ms p95={r.Percentile(95):F2}ms drawn={_ed.DrawnConnectionCount} visibleNodes={_ed.VisibleNodeCount}");
        }

        private static string Row(string preset, bool cull, string phase, int frames, double ms)
            => string.Join(",", preset, cull ? "on" : "off", phase, frames.ToString(CultureInfo.InvariantCulture), F(ms), "", "", "", "", "", "", "", "", "", (Environment.WorkingSet / 1048576).ToString(CultureInfo.InvariantCulture));

        private static string F(double v) => v.ToString("F3", CultureInfo.InvariantCulture);

        private Func<Task> Idle(int frames) => () => Frames(frames);

        private Func<Task> PanCircle(double radius, int steps) => async () =>
        {
            var c = EditorCenterDevice();
            Native.SetCursorPos((int)c.X, (int)c.Y);
            await Frames(2);
            Native.mouse_event(Native.RightDown, 0, 0, 0, UIntPtr.Zero);
            await Frames(1);
            for (int i = 0; i <= steps; i++)
            {
                double t = 2 * Math.PI * i / steps;
                Native.SetCursorPos((int)(c.X + radius * Math.Sin(t)), (int)(c.Y + radius * (1 - Math.Cos(t)) * 0.5));
                await Frames(1);
            }
            Native.mouse_event(Native.RightUp, 0, 0, 0, UIntPtr.Zero);
            await Frames(2);
        };

        private Func<Task> ZoomInOut(Point at, int notches) => async () =>
        {
            Native.SetCursorPos((int)at.X, (int)at.Y);
            await Frames(2);
            for (int i = 0; i < notches; i++) { Native.mouse_event(Native.Wheel, 0, 0, 120, UIntPtr.Zero); await Frames(4); }
            for (int i = 0; i < notches; i++) { Native.mouse_event(Native.Wheel, 0, 0, -120, UIntPtr.Zero); await Frames(4); }
        };

        private Func<Task> DragCircle(Point start, double radius, int steps) => async () =>
        {
            Native.SetCursorPos((int)start.X, (int)start.Y);
            await Frames(2);
            Native.mouse_event(Native.LeftDown, 0, 0, 0, UIntPtr.Zero);
            await Frames(1);
            for (int i = 0; i <= steps; i++)
            {
                double t = 2 * Math.PI * i / steps;
                Native.SetCursorPos((int)(start.X + radius * Math.Sin(t)), (int)(start.Y + radius * (1 - Math.Cos(t)) * 0.5));
                await Frames(1);
            }
            Native.mouse_event(Native.LeftUp, 0, 0, 0, UIntPtr.Zero);
            await Frames(3);
        };

        // ---------------- input helpers ----------------

        private async Task DragLeft(Point from, Point to, int steps, string? midShot = null)
            => await DragButton(from, to, steps, Native.LeftDown, Native.LeftUp, midShot);

        private async Task DragButton(Point from, Point to, int steps, uint down, uint up, string? midShot = null)
        {
            Native.SetCursorPos((int)from.X, (int)from.Y);
            await Frames(3);
            Native.mouse_event(down, 0, 0, 0, UIntPtr.Zero);
            await Frames(2);
            for (int i = 1; i <= steps; i++)
            {
                double t = (double)i / steps;
                Native.SetCursorPos((int)Math.Round(from.X + (to.X - from.X) * t), (int)Math.Round(from.Y + (to.Y - from.Y) * t));
                await Frames(1);
            }
            await Frames(3);
            if (midShot != null) await Shot(midShot);
            Native.mouse_event(up, 0, 0, 0, UIntPtr.Zero);
            await Frames(4);
        }

        private async Task AltClick(Point at)
        {
            Native.SetCursorPos((int)at.X, (int)at.Y);
            await Frames(3);
            Native.keybd_event(Native.VkMenu, 0, 0, UIntPtr.Zero);
            await Frames(2);
            Native.mouse_event(Native.LeftDown, 0, 0, 0, UIntPtr.Zero);
            await Frames(2);
            Native.mouse_event(Native.LeftUp, 0, 0, 0, UIntPtr.Zero);
            await Frames(2);
            Native.keybd_event(Native.VkMenu, 0, Native.KeyUp, UIntPtr.Zero);
            await Frames(4);
        }

        // ---------------- coordinates ----------------

        private double Dpi() => VisualTreeHelper.GetDpi(_ed).DpiScaleX;

        private Point WorldToDevice(Point world) => _ed.PointToScreen(_ed.WorldToScreen(world));

        private Point DeviceToEditor(Point device) => _ed.PointFromScreen(device);

        private Point SocketScreen(SocketViewModel socket)
        {
            var p = _ed.GetSocketPosition(socket) ?? throw new InvalidOperationException("Socket not realized: " + socket.Name);
            return WorldToDevice(p);
        }

        private Point EditorCenterDevice() => _ed.PointToScreen(new Point(_ed.ActualWidth / 2, _ed.ActualHeight / 2));

        private NodeViewModel? NodeNearCenter()
        {
            var c = _ed.ScreenToWorld(new Point(_ed.ActualWidth / 2, _ed.ActualHeight / 2));
            return _vm.Nodes.OrderBy(n => (n.Position - c).LengthSquared).FirstOrDefault();
        }

        // ---------------- frames, checks, screenshots ----------------

        private Task Frames(int count)
        {
            var tcs = new TaskCompletionSource<bool>();
            int left = count;
            void Handler()
            {
                if (--left > 0) return;
                _w.FrameRendered -= Handler;
                // Continue after the frame has been presented and input has been processed.
                _w.Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(() => tcs.TrySetResult(true)));
            }
            _w.FrameRendered += Handler;
            return tcs.Task;
        }

        private void Check(string what, bool ok)
        {
            if (!ok) _failures++;
            Log((ok ? "PASS " : "FAIL ") + what);
        }

        private async Task Shot(string name)
        {
            await Frames(2);
            var root = (FrameworkElement)_w.Content;
            var dpi = VisualTreeHelper.GetDpi(root);
            var bmp = new RenderTargetBitmap(
                (int)Math.Ceiling(root.ActualWidth * dpi.DpiScaleX), (int)Math.Ceiling(root.ActualHeight * dpi.DpiScaleY),
                dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
            bmp.Render(root);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            string file = Path.Combine(_dir, $"{++_shot:D2}-{name}.png");
            using (var fs = File.Create(file)) enc.Save(fs);
            Log("SHOT " + file);
        }

        private static class Native
        {
            public const uint LeftDown = 0x0002, LeftUp = 0x0004, RightDown = 0x0008, RightUp = 0x0010, Wheel = 0x0800;
            public const byte VkMenu = 0x12, VkDelete = 0x2E;
            public const uint KeyUp = 0x0002;

            [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
            [DllImport("user32.dll")] public static extern void mouse_event(uint flags, int dx, int dy, int data, UIntPtr extra);
            [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
            [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hwnd);

            public static void Key(byte vk)
            {
                keybd_event(vk, 0, 0, UIntPtr.Zero);
                keybd_event(vk, 0, KeyUp, UIntPtr.Zero);
            }
        }
    }
}
