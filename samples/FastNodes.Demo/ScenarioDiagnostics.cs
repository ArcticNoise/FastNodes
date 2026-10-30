using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FastNodes.Core;

namespace FastNodes.Demo
{
    /// <summary>
    /// Measure pass only, outside measured phases: visual tree dumps (visual-tree/*.txt), screen grabs of the composed
    /// editor pixels with a sharpness score, and a per-frame timeline of the measured phases (frames.csv).
    /// </summary>
    public sealed partial class Scenario
    {
        private int _dump;
        private readonly List<string> _frameRows = new List<string>
        {
            "preset,cull,phase,frame,t_ms,interval_ms,render_interval_ms,static_renders,grid_renders,cache_changes,cache_refreshes,vis_changes,editor_ms,"
            + "ui_mcycles,other_mcycles,dwm_period_ms,dwm_since_vblank_ms,dwm_refreshes,dwm_frames,dwm_missed,dwm_dropped",
        };

        private bool Diagnose(bool cull) => cull && !_video;

        /// <summary>Writes the editor's visual tree to visual-tree/NN-name.txt and logs a one-line summary.</summary>
        private void DumpTree(string name)
        {
            try { DumpTreeCore(name); }
            catch (Exception ex) when (ex is IOException || ex is InvalidOperationException || ex is UnauthorizedAccessException)
            { Log($"DIAG dump {name} failed: {ex.GetType().Name} {ex.Message}"); }
        }

        private void DumpTreeCore(string name)
        {
            string file = ArtifactPath.For(Path.Combine(_dir, "visual-tree"), ++_dump, name, ".txt");
            var sw = Stopwatch.StartNew();
            var s = VisualTreeDump.Write(_ed, file, ScenarioReport.Line($"{name} zoom={_ed.Zoom:F3} visible_nodes={_ed.VisibleNodeCount} settle_refreshes={_ed.Diagnostics.CacheScaleRefreshes}"));
            string top = string.Join(" ", s.ByType.Take(8).Select(kv => ScenarioReport.Line($"{kv.Key}={kv.Value}")));
            Log($"VTREE {name}: total={s.Total} depth={s.MaxDepth} not_visible={s.NotVisible} cached={s.Cached} cached_mpx={s.CachedPixels / 1e6:F2} drawings={s.Drawings} geometries={s.Geometries} took={sw.Elapsed.TotalMilliseconds:F0}ms | {top} | file {file}");
        }

        /// <summary>
        /// Zoom in by <paramref name="notches"/> like overview_zoom, then dump and grab the screen before the settle and
        /// again after it, at the same view, then zoom back out. The sharpness ratio settled/mid is the blur the cache shows mid-zoom.
        /// </summary>
        private async Task DiagnoseZoom(string preset, int notches, bool grab)
        {
            var at = EditorCenterDevice();
            Native.SetCursorPos((int)at.X, (int)at.Y);
            await Frames(2);
            for (int i = 0; i < notches; i++) { Native.mouse_event(Native.Wheel, 0, 0, 120, UIntPtr.Zero); await Frames(4); }
            long refreshes = _ed.Diagnostics.CacheScaleRefreshes;
            double mid = grab ? Grab(ScenarioReport.Line($"{preset}-mid-zoom")) : double.NaN;
            DumpTree(ScenarioReport.Line($"{preset}-mid-zoom"));
            bool settledEarly = _ed.Diagnostics.CacheScaleRefreshes != refreshes;
            await Task.Delay(NodeEditor.ZoomSettleDelay + TimeSpan.FromMilliseconds(400));
            await Frames(20);
            double settled = grab ? Grab(ScenarioReport.Line($"{preset}-zoom-settled")) : double.NaN;
            DumpTree(ScenarioReport.Line($"{preset}-zoom-settled"));
            if (grab)
                Log($"SHARPNESS {preset} zoom={_ed.Zoom:F3} mid={mid:F1} settled={settled:F1} ratio settled/mid={settled / mid:F3}{(settledEarly ? " (mid grab was after a settle)" : "")}");
            for (int i = 0; i < notches; i++) { Native.mouse_event(Native.Wheel, 0, 0, -120, UIntPtr.Zero); await Frames(4); }
            await Frames(30);
        }

        /// <summary>
        /// Per-frame rows for frames.csv while a measured phase runs. Dispose to stop. interval_ms is the Stopwatch delta at the frame
        /// callback, render_interval_ms the RenderingTime delta. Light skips the cycle and DWM reads, leaving those columns empty.
        /// </summary>
        private IDisposable FrameTimeline(string preset, bool cull, string phase, bool light = false)
        {
            var d = _ed.Diagnostics;
            var sw = Stopwatch.StartNew();
            double last = 0;
            long st = d.StaticRenders, ca = d.CacheModeChanges, re = d.CacheScaleRefreshes, vi = d.VisibilityChanges, gr = d.GridRenders;
            double ed = d.EditorFrameMs;
            ulong ui = light ? 0 : DisplayTiming.ThreadCycles(), proc = light ? 0 : DisplayTiming.ProcessCycles();
            DisplayTiming.DwmTimingInfo dwm = default;
            bool hasDwm = !light && DisplayTiming.Dwm(out dwm);
            int frame = 0;
            void OnFrame()
            {
                double t = sw.Elapsed.TotalMilliseconds;
                string extra = ",,,,,,,,";
                if (!light)
                {
                    ulong ui1 = DisplayTiming.ThreadCycles(), proc1 = DisplayTiming.ProcessCycles();
                    double uiM = (ui1 - ui) / 1e6, otherM = ((proc1 - proc) - (ui1 - ui)) / 1e6;
                    ui = ui1; proc = proc1;
                    string dwmCols = ",,,,,";
                    if (hasDwm && DisplayTiming.Dwm(out var now))
                    {
                        double sinceVBlank = DisplayTiming.QpcToMs(Stopwatch.GetTimestamp() - (long)now.QpcVBlank);
                        dwmCols = ScenarioReport.Line($"{DisplayTiming.PeriodMs(now):F3},{sinceVBlank:F2},{now.CRefresh - dwm.CRefresh},{now.CFrame - dwm.CFrame},{now.CFramesMissed - dwm.CFramesMissed},{now.CFramesDropped - dwm.CFramesDropped}");
                        dwm = now;
                    }
                    extra = ScenarioReport.Line($",{uiM:F3},{otherM:F3},{dwmCols}");
                }
                _frameRows.Add(ScenarioReport.Line($"{preset},{ScenarioReport.OnOff(cull)},{phase},{frame++},{t:F2},{t - last:F2},{_w.LastRenderingIntervalMs:F2},{d.StaticRenders - st},{d.GridRenders - gr},{d.CacheModeChanges - ca},{d.CacheScaleRefreshes - re},{d.VisibilityChanges - vi},{d.EditorFrameMs - ed:F2}{extra}"));
                last = t;
                st = d.StaticRenders; gr = d.GridRenders; ca = d.CacheModeChanges; re = d.CacheScaleRefreshes; vi = d.VisibilityChanges; ed = d.EditorFrameMs;
            }
            _w.FrameRendered += OnFrame;
            return new Unsubscribe(() => _w.FrameRendered -= OnFrame);
        }

        private sealed class Unsubscribe : IDisposable
        {
            private Action? _undo;
            public Unsubscribe(Action undo) { _undo = undo; }
            public void Dispose() { _undo?.Invoke(); _undo = null; }
        }

        /// <summary>
        /// Copies the centre of the editor's on-screen pixels with GDI, so the PNG shows what the compositor presented, stretched caches
        /// included (RenderTargetBitmap re-renders the tree instead). Saves NN-name.png and returns the sharpness score.
        /// </summary>
        private double Grab(string name)
        {
            try { return GrabCore(name); }
            catch (Exception ex) when (ex is IOException || ex is InvalidOperationException || ex is ExternalException || ex is ArgumentException)
            {
                Log($"DIAG grab {name} failed: {ex.GetType().Name} {ex.Message}");
                return double.NaN;
            }
        }

        private double GrabCore(string name)
        {
            var origin = _ed.PointToScreen(new Point(0, 0));
            double dpi = Dpi();
            // The centre half in each axis: a quarter of the pixels keeps the zip small and holds the zoomed nodes.
            int fw = (int)Math.Round(_ed.ActualWidth * dpi), fh = (int)Math.Round(_ed.ActualHeight * dpi);
            int w = fw / 2, h = fh / 2;
            int x = (int)Math.Round(origin.X) + fw / 4, y = (int)Math.Round(origin.Y) + fh / 4;
            BitmapSource src;
            IntPtr screen = Gdi.GetDC(IntPtr.Zero), mem = Gdi.CreateCompatibleDC(screen), bmp = Gdi.CreateCompatibleBitmap(screen, w, h);
            try
            {
                IntPtr old = Gdi.SelectObject(mem, bmp);
                Gdi.BitBlt(mem, 0, 0, w, h, screen, x, y, Gdi.SrcCopy | Gdi.CaptureBlt);
                Gdi.SelectObject(mem, old);
                src = Imaging.CreateBitmapSourceFromHBitmap(bmp, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            }
            finally
            {
                Gdi.DeleteObject(bmp);
                Gdi.DeleteDC(mem);
                Gdi.ReleaseDC(IntPtr.Zero, screen);
            }
            var bgra = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
            int stride = w * 4;
            var px = new byte[stride * h];
            bgra.CopyPixels(px, stride, 0);
            double score = ImageSharpness.LaplacianVariance(px, w, h, stride);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bgra));
            string file = ArtifactPath.For(_dir, ++_shot, name, ".png");
            using (var fs = File.Create(file)) enc.Save(fs);
            Log($"GRAB {file} {w}x{h} sharpness={score:F1}");
            return score;
        }

        private static class Gdi
        {
            public const int SrcCopy = 0x00CC0020, CaptureBlt = 0x40000000;
            [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr hwnd);
            [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
            [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
            [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int w, int h);
            [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
            [DllImport("gdi32.dll")] public static extern bool BitBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, int rop);
            [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr obj);
            [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr dc);
        }
    }
}
