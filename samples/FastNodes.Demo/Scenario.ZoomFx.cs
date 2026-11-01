using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FastNodes;

namespace FastNodes.Demo
{
    public partial class Scenario
    {
        /// <summary>
        /// Wheel zoom-in notch by notch, then a fast zoom-out, grabbing the screen every frame. The GRAB lines' colored share
        /// shows a wire flash as a spike within a notch and a gap as a dip.
        /// </summary>
        private async Task ZoomFx()
        {
            var c = EditorCenterDevice();
            Native.SetCursorPos((int)c.X, (int)c.Y);
            await Frames(3);
            Grab("fx-start");
            for (int n = 0; n < 4; n++)
            {
                Native.mouse_event(Native.Wheel, 0, 0, 120, UIntPtr.Zero);
                for (int f = 0; f < 30; f++)
                {
                    await Frames(1);
                    Grab(ScenarioReport.Line($"fx-in{n}-f{f}"));
                }
            }
            await SettleZoom();
            Grab("fx-in-settled");
            for (int n = 0; n < 6; n++)
            {
                Native.mouse_event(Native.Wheel, 0, 0, -120, UIntPtr.Zero);
                await Frames(1);
                Grab(ScenarioReport.Line($"fx-out-n{n}"));
            }
            for (int f = 0; f < 40; f++)
            {
                await Frames(1);
                Grab(ScenarioReport.Line($"fx-out-f{f}"));
            }
            await SettleZoom();
            Grab("fx-out-settled");
            Log($"ZOOMFX done");
        }

        /// <summary>
        /// FASTNODES_ZOOMOUT_ONLY: zoom in 3 notches and settle, then 6 notches out one frame apart, grabbing the full editor every
        /// frame. Logs the coloured share of each cell of a 4x4 grid: a cell at ~0 while its settled value is not is a gap.
        /// </summary>
        private async Task ZoomOutFull()
        {
            var c = EditorCenterDevice();
            Native.SetCursorPos((int)c.X, (int)c.Y);
            for (int n = 0; n < 3; n++)
            {
                Native.mouse_event(Native.Wheel, 0, 0, 120, UIntPtr.Zero);
                await Frames(2);
            }
            await SettleZoom();
            await Frames(60);
            FullGrab("zo-start");
            for (int n = 0; n < 6; n++)
            {
                Native.mouse_event(Native.Wheel, 0, 0, -120, UIntPtr.Zero);
                await Frames(1);
                FullGrab(ScenarioReport.Line($"zo-n{n}"));
            }
            for (int f = 0; f < 60; f++)
            {
                await Frames(1);
                FullGrab(ScenarioReport.Line($"zo-f{f}"));
            }
            await SettleZoom();
            await Frames(60);
            FullGrab("zo-settled");
            Log($"ZOOMOUT done");
        }

        private void FullGrab(string name)
        {
            var origin = _ed.PointToScreen(new Point(0, 0));
            double dpi = Dpi();
            int w = (int)Math.Round(_ed.ActualWidth * dpi), h = (int)Math.Round(_ed.ActualHeight * dpi);
            BitmapSource src;
            IntPtr screen = Gdi.GetDC(IntPtr.Zero), mem = Gdi.CreateCompatibleDC(screen), bmp = Gdi.CreateCompatibleBitmap(screen, w, h);
            try
            {
                IntPtr old = Gdi.SelectObject(mem, bmp);
                Gdi.BitBlt(mem, 0, 0, w, h, screen, (int)Math.Round(origin.X), (int)Math.Round(origin.Y), Gdi.SrcCopy | Gdi.CaptureBlt);
                Gdi.SelectObject(mem, old);
                src = Imaging.CreateBitmapSourceFromHBitmap(bmp, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            }
            finally { Gdi.DeleteObject(bmp); Gdi.DeleteDC(mem); Gdi.ReleaseDC(IntPtr.Zero, screen); }
            var bgra = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
            var px = new byte[w * h * 4];
            bgra.CopyPixels(px, w * 4, 0);
            var cells = new long[16];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int i = (y * w + x) * 4, b = px[i], g = px[i + 1], r = px[i + 2];
                    if (Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b)) > 80)
                    {
                        cells[(y * 4 / h) * 4 + x * 4 / w]++;
                    }
                }
            }
            double area = (double)w * h / 16;
            var share = cells.Select(n => 100.0 * n / area).ToArray();
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(new TransformedBitmap(bgra, new ScaleTransform(0.25, 0.25))));
            string file = ArtifactPath.For(_dir, ++_shot, name, ".png");
            using (var fs = File.Create(file))
            {
                enc.Save(fs);
            }
            var d = _ed.Diagnostics;
            string zl = ScenarioReport.Line($"ZO {name} min={share.Min():F2} cells={string.Join(",", share.Select(v => v.ToString("F1", System.Globalization.CultureInfo.InvariantCulture)))} levels={d.StaticTileLevels} content={d.StaticTileContentRenders} zoom={_ed.Zoom:F3}");
            Log($"{zl}");
        }
    }
}
