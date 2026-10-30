using System;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;

namespace FastNodes.Demo
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            string? scenarioDir = null;
            bool video = false;
            for (int i = 0; i < e.Args.Length; i++)
            {
                if (e.Args[i] == "--scenario" && i + 1 < e.Args.Length) scenarioDir = e.Args[i + 1];
                if (e.Args[i] == "--video") video = true;
            }

            var vm = new MainViewModel();
            var window = new MainWindow { DataContext = vm };
            if (scenarioDir != null)
            {
                window.WindowState = WindowState.Maximized;
                window.Topmost = true;
                var scenario = new Scenario(window, vm, scenarioDir, video);
                window.ContentRendered += async (_, __) =>
                {
                    int code;
                    try
                    {
                        if (video) await WaitForRecorder(window, scenarioDir, scenario);
                        code = await scenario.RunAsync();
                    }
                    catch (Exception ex)
                    {
                        scenario.Log($"FATAL {ex}");
                        code = 2;
                    }
                    scenario.Flush();
                    Shutdown(code);
                };
            }
            else vm.LoadShowcase();
            window.Show();
        }

        /// <summary>
        /// Video mode handshake with the verification script. Writes the physical pixel rectangle of the monitor that shows the
        /// window to capture-rect.txt ("x y width height", invariant), then waits up to 15 s for the script to create a file named go
        /// once ffmpeg is recording. The process is per-monitor DPI aware, so GetMonitorInfo returns physical desktop pixels,
        /// which is what ffmpeg gdigrab's -offset_x, -offset_y and -video_size expect.
        /// </summary>
        private static async Task WaitForRecorder(Window window, string dir, Scenario scenario)
        {
            Directory.CreateDirectory(dir);
            var hwnd = new WindowInteropHelper(window).Handle;
            var mon = MonitorFromWindow(hwnd, 2);
            var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            string go = Path.Combine(dir, "go");
            if (File.Exists(go)) File.Delete(go);
            if (mon != IntPtr.Zero && GetMonitorInfo(mon, ref info))
            {
                var r = info.Monitor;
                string line = string.Create(CultureInfo.InvariantCulture, $"{r.Left} {r.Top} {r.Right - r.Left} {r.Bottom - r.Top}");
                File.WriteAllText(Path.Combine(dir, "capture-rect.txt"), line);
                scenario.Log($"CAPTURE monitor rect {line}");
            }
            else scenario.Log($"CAPTURE monitor rect unavailable; the script falls back");
            var deadline = DateTime.UtcNow.AddSeconds(15);
            while (!File.Exists(go) && DateTime.UtcNow < deadline) await Task.Delay(100);
            scenario.Log($"CAPTURE recorder {(File.Exists(go) ? "ready" : "not confirmed after 15 s, continuing")}");
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential)]
        private struct MonitorInfo
        {
            public int Size;
            public NativeRect Monitor;
            public NativeRect Work;
            public uint Flags;
        }

        [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    }
}
