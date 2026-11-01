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
            "preset,cull,phase,frame,t_ms,interval_ms,render_interval_ms,static_renders,grid_renders,cache_changes,visible_cache_changes,cache_refreshes,vis_changes,editor_ms,"
            + "static_px_w,static_px_h,ui_mcycles,other_mcycles,dwm_period_ms,dwm_since_vblank_ms,dwm_refreshes,dwm_frames,dwm_missed,dwm_dropped,node_sharp_ms,static_tiles,tile_conns",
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
            for (int i = 0; i < notches; i++)
            {
                Native.mouse_event(Native.Wheel, 0, 0, 120, UIntPtr.Zero);
                await Frames(4);
            }
            long refreshes = _ed.Diagnostics.CacheScaleRefreshes;
            double mid = grab ? Grab(ScenarioReport.Line($"{preset}-mid-zoom")) : double.NaN;
            DumpTree(ScenarioReport.Line($"{preset}-mid-zoom"));
            bool settledEarly = _ed.Diagnostics.CacheScaleRefreshes != refreshes;
            await Task.Delay(NodeGraphView.ZoomSettleDelay + TimeSpan.FromMilliseconds(400));
            await Frames(20);
            double settled = grab ? Grab(ScenarioReport.Line($"{preset}-zoom-settled")) : double.NaN;
            DumpTree(ScenarioReport.Line($"{preset}-zoom-settled"));
            if (grab)
            {
                Log($"SHARPNESS {preset} zoom={_ed.Zoom:F3} mid={mid:F1} settled={settled:F1} ratio settled/mid={settled / mid:F3}{(settledEarly ? " (mid grab was after a settle)" : "")}");
            }
            for (int i = 0; i < notches; i++)
            {
                Native.mouse_event(Native.Wheel, 0, 0, -120, UIntPtr.Zero);
                await Frames(4);
            }
            await Frames(30);
        }

        /// <summary>
        /// Per-frame samples for frames.csv while a measured phase runs. Dispose to stop and format the rows. The frame callback only
        /// copies numbers into a preallocated list; strings are built after the phase, so formatting never lands inside a measured frame.
        /// interval_ms is the Stopwatch delta at the frame callback, render_interval_ms the RenderingTime delta.
        /// <paramref name="inst"/> picks the per-frame reads: <see cref="EInstrumentation.Cycles"/> adds the UI and process cycle
        /// counters, <see cref="EInstrumentation.Dwm"/> the DWM timing read. Columns for reads that are off stay empty.
        /// </summary>
        private IDisposable FrameTimeline(string preset, bool cull, string phase, EInstrumentation inst)
        {
            var d = _ed.Diagnostics;
            bool cycles = (inst & EInstrumentation.Cycles) != 0, dwmOn = (inst & EInstrumentation.Dwm) != 0;
            var samples = new List<FrameSample>(512);
            var sw = Stopwatch.StartNew();
            DwmTimingInfo dwm0 = default;
            bool hasDwm = dwmOn && DisplayTiming.Dwm(out dwm0);
            var first = FrameSample.Take(d, _w, sw, cycles, hasDwm);
            void OnFrame() => samples.Add(FrameSample.Take(d, _w, sw, cycles, hasDwm));
            _w.FrameRendered += OnFrame;
            return new Unsubscribe(() =>
            {
                _w.FrameRendered -= OnFrame;
                var prev = first;
                for (int i = 0; i < samples.Count; i++)
                {
                    var s = samples[i];
                    _frameRows.Add(s.Row(preset, cull, phase, i, prev, cycles, hasDwm));
                    prev = s;
                }
            });
        }

        /// <summary>Raw numbers read at one frame callback. Deltas against the previous sample become one frames.csv row.</summary>
        private readonly struct FrameSample
        {
            private readonly double _t, _renderInterval, _editorMs, _sharpMs;
            private readonly long _sharpEvents;
            private readonly long _tiles, _tileConns;
            private readonly long _static, _grid, _cache, _visCache, _refresh, _vis, _ui, _proc;
            private readonly int _staticW, _staticH;
            private readonly DwmTimingInfo _dwm;
            private readonly long _sinceVBlankQpc;

            private FrameSample(EditorDiagnostics d, MainWindow w, Stopwatch sw, bool cycles, bool dwm)
            {
                _t = sw.Elapsed.TotalMilliseconds;
                _renderInterval = w.LastRenderingIntervalMs;
                _tiles = d.StaticTiles; _tileConns = d.StaticTileConnections;
                _static = d.StaticRenders; _grid = d.GridRenders; _cache = d.CacheModeChanges; _visCache = d.VisibleCacheModeChanges;
                _refresh = d.CacheScaleRefreshes; _vis = d.VisibilityChanges; _editorMs = d.EditorFrameMs;
                _staticW = d.LastStaticCacheWidth; _staticH = d.LastStaticCacheHeight;
                _sharpEvents = d.NodeSharpEvents; _sharpMs = d.LastNodeSharpMs;
                // Signed: the two counters are read a moment apart, so process minus UI can dip below zero on a quiet frame.
                _ui = cycles ? (long)DisplayTiming.ThreadCycles() : 0;
                _proc = cycles ? (long)DisplayTiming.ProcessCycles() : 0;
                _dwm = default;
                _sinceVBlankQpc = 0;
                if (dwm && DisplayTiming.Dwm(out var now))
                {
                    _dwm = now;
                    _sinceVBlankQpc = Stopwatch.GetTimestamp() - (long)now.QpcVBlank;
                }
            }

            public static FrameSample Take(EditorDiagnostics d, MainWindow w, Stopwatch sw, bool cycles, bool dwm) => new FrameSample(d, w, sw, cycles, dwm);

            public string Row(string preset, bool cull, string phase, int frame, in FrameSample p, bool cycles, bool dwm)
            {
                string cyc = cycles ? ScenarioReport.Line($"{(_ui - p._ui) / 1e6:F3},{((_proc - p._proc) - (_ui - p._ui)) / 1e6:F3}") : ",";
                string dw = dwm && _dwm.Size != 0 && p._dwm.Size != 0
                    ? ScenarioReport.Line($"{DisplayTiming.PeriodMs(_dwm):F3},{DisplayTiming.QpcToMs(_sinceVBlankQpc):F2},{_dwm.CRefresh - p._dwm.CRefresh},{_dwm.CFrame - p._dwm.CFrame},{_dwm.CFramesMissed - p._dwm.CFramesMissed},{_dwm.CFramesDropped - p._dwm.CFramesDropped}")
                    : ",,,,,";
                // Empty unless a zoom wait ended since the last sample: then milliseconds from the last zoom step to every visible node sharp.
                string sharp = _sharpEvents != p._sharpEvents ? ScenarioReport.Line($"{_sharpMs:F1}") : "";
                return ScenarioReport.Line(
                    $"{preset},{ScenarioReport.OnOff(cull)},{phase},{frame},{_t:F2},{_t - p._t:F2},{_renderInterval:F2},{_static - p._static},{_grid - p._grid},{_cache - p._cache},{_visCache - p._visCache},{_refresh - p._refresh},{_vis - p._vis},{_editorMs - p._editorMs:F2},{_staticW},{_staticH},{cyc},{dw},{sharp},{_tiles - p._tiles},{_tileConns - p._tileConns}");
            }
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
            // Share of strongly coloured pixels: wires are saturated, the background and node bodies grey.
            long colored = 0;
            for (int i = 0; i < px.Length; i += 4)
            {
                int b = px[i], g = px[i + 1], r = px[i + 2];
                if (Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b)) > 80)
                {
                    colored++;
                }
            }
            double wire = 100.0 * colored / ((long)w * h);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bgra));
            string file = ArtifactPath.For(_dir, ++_shot, name, ".png");
            using (var fs = File.Create(file))
            {
                enc.Save(fs);
            }
            Log($"GRAB {file} {w}x{h} sharpness={score:F1} colored={wire:F2}% zoom={_ed.Zoom:F3}");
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
