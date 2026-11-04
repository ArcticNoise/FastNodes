using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using FastNodes.Core;
using FastNodes.Demo;

namespace FastNodes.LoadProbe
{
    /// <summary>
    /// The scenarios scripts/bench.ps1 runs through this probe. Each one times its operation (op_ms) and the frames that
    /// follow it (frame_ms), on the Playground's stress scene.
    /// </summary>
    internal sealed class Scenario
    {
        /// <summary>The ops this probe knows; bench.ps1 routes these to it.</summary>
        public static readonly string[] Ops = { "layout", "layoutrt", "tie", "cut", "gridzoom", "gridzoomdots", "tiedrag" };

        private const int AfterFrames = 90;

        private readonly NodeGraphView _ed;
        private readonly MainViewModel _vm;
        private readonly FrameClock _clock;
        private readonly Action<string> _log;

        public Scenario(NodeGraphView ed, MainViewModel vm, FrameClock clock, Action<string> log)
        {
            _ed = ed;
            _vm = vm;
            _clock = clock;
            _log = log;
        }

        /// <summary>Nodes in the scene for <paramref name="op"/>; wires are ten times that.</summary>
        public static int NodeCount(string op, int requested) => op == "tiedrag" ? 1000 : requested;

        /// <summary>Runs <paramref name="op"/> and returns the PROF line.</summary>
        public async Task<string> Run(string op)
        {
            double opMs;
            string detail;
            int first;
            switch (op)
            {
                case "layout":
                case "layoutrt":
                {
                    var options = new LayoutOptions();
                    if (op == "layoutrt")
                    {
                        Reflect.SetEnum(options, "Algorithm", "LayeredWithReroutesAndZipTies");
                    }
                    int before = _vm.Nodes.Count;
                    var sw = Stopwatch.StartNew();
                    bool done = _ed.AutoLayout(false, options);
                    opMs = sw.Elapsed.TotalMilliseconds;
                    first = _clock.Count;
                    await _clock.Wait(AfterFrames);
                    detail = $"laid_out={done} pins_added={_vm.Nodes.Count - before} ties={TieCount()}";
                    break;
                }
                case "tie":
                {
                    var before = StartTileCounters();
                    var b = Bounds();
                    int tied = 0;
                    var sw = Stopwatch.StartNew();
                    for (int i = 0; i < 8; i++)
                    {
                        double x = b.Left + (i + 0.5) * b.Width / 8;
                        tied += (int)Reflect.Call(_ed, "ZipTieStroke", Vertical(x, b))!;
                    }
                    opMs = sw.Elapsed.TotalMilliseconds;
                    first = _clock.Count;
                    await _clock.Wait(AfterFrames);
                    detail = $"strokes=8 wires_tied={tied} ties={TieCount()}" + " " + TileCounters(before);
                    break;
                }
                case "cut":
                {
                    var before = StartTileCounters();
                    var b = Bounds();
                    int wires = _ed.ConnectionCount;
                    var sw = Stopwatch.StartNew();
                    int cut = (int)Reflect.Call(_ed, "CutConnections", (IEnumerable<Point>)Vertical(b.Left + b.Width / 2, b))!;
                    opMs = sw.Elapsed.TotalMilliseconds;
                    first = _clock.Count;
                    await _clock.Wait(AfterFrames);
                    detail = $"wires_cut={cut} wires_before={wires} wires_after={_ed.ConnectionCount}" + " " + TileCounters(before);
                    break;
                }
                case "gridzoom":
                case "gridzoomdots":
                {
                    Reflect.SetEnum(_ed, "GridStyle", op == "gridzoom" ? "Lines" : "Dots");
                    Reflect.Set(_ed, "GridSpacing", 16.0);
                    Reflect.Set(_ed, "GridMajorEvery", 8);
                    var center = new Point(_ed.ActualWidth / 2, _ed.ActualHeight / 2);
                    _ed.Zoom = 1;
                    await _clock.Wait(30);
                    first = _clock.Count;
                    var sw = Stopwatch.StartNew();
                    for (int round = 0; round < 3; round++)
                    {
                        foreach (double delta in new[] { -120.0, 120.0 })
                        {
                            for (int i = 0; i < 12; i++)
                            {
                                Gesture("Wheel", V(center), delta);
                                await _clock.Next();
                            }
                        }
                    }
                    opMs = sw.Elapsed.TotalMilliseconds;
                    detail = "rounds=3 steps=12";
                    break;
                }
                case "tiedrag":
                {
                    var b = Bounds();
                    int tied = 0;
                    for (int i = 0; i < 4; i++)
                    {
                        tied += (int)Reflect.Call(_ed, "ZipTieStroke", Vertical(b.Left + (i + 0.5) * b.Width / 4, b))!;
                    }
                    var node = _vm.Nodes[0];
                    _ed.ZoomTo(new Rect(node.Position, new Size(400, 300)));
                    _ed.SelectAll();
                    await _clock.Wait(30);
                    var grab = _ed.WorldToScreen(node.Position + new Vector(30, 8));
                    var start = node.Position;
                    first = _clock.Count;
                    var sw = Stopwatch.StartNew();
                    Gesture("PointerMove", V(grab));
                    Gesture("PointerDown", V(grab), EPointerButton.Left, EInputModifiers.None);
                    for (int i = 1; i <= 120; i++)
                    {
                        Gesture("PointerMove", V(grab + new Vector(3 * i, 2 * i)));
                        await _clock.Next();
                    }
                    Gesture("PointerUp", V(grab + new Vector(360, 240)), EPointerButton.Left);
                    opMs = sw.Elapsed.TotalMilliseconds;
                    await _clock.Wait(30);
                    int selected = _vm.Nodes.Count(n => n.IsSelected);
                    detail = string.Create(CultureInfo.InvariantCulture, $"wires_tied={tied} ties={TieCount()} selected={selected} moved={(node.Position - start).Length:F0}");
                    break;
                }
                default:
                    throw new ArgumentException("unknown op " + op);
            }
            var line = string.Create(CultureInfo.InvariantCulture, $"PROF op={op} op_ms={opMs:F0} frame_ms {FrameStats.Format(_clock.Since(first + 1))} {detail} private_mb={PrivateMb():F0}");
            _log(line);
            return line;
        }

        /// <summary>Snapshots the tile counters and starts a new peak tile pass window.</summary>
        private EditorDiagnostics StartTileCounters()
        {
            _ed.Diagnostics.ResetPeakTilePass();
            _ed.Diagnostics.StaticDirtySources.Clear();
            return _ed.Diagnostics.Snapshot();
        }

        /// <summary>Tile work since <paramref name="before"/>, and the heaviest tile pass in it.</summary>
        private string TileCounters(EditorDiagnostics before)
        {
            var d = _ed.Diagnostics;
            var sites = string.Join(",", d.StaticDirtySources.Select(kv => kv.Key + ":" + kv.Value));
            return string.Create(CultureInfo.InvariantCulture,
                $"tile_content_renders={d.StaticTileContentRenders - before.StaticTileContentRenders} tiles_drawn={d.StaticTiles - before.StaticTiles} " +
                $"tile_wires_drawn={d.StaticTileConnections - before.StaticTileConnections} peak_pass content={d.PeakTilePassContent} tiles={d.PeakTilePassTiles} " +
                $"visible={d.PeakTilePassVisibleTiles} level={d.PeakTilePassLevelTiles} stale={d.PeakTilePassStaleTiles} wires={d.PeakTilePassConnections} " +
                $"ui_ms={d.PeakTilePassMs:F0} full_redraw_sites={(sites.Length == 0 ? "none" : sites)}");
        }

        /// <summary>A controller gesture as the view's input handlers make it, then the view's after-gesture sync.</summary>
        private void Gesture(string method, params object[] args)
        {
            Reflect.Call(Reflect.Field(_ed, "_ctl"), method, args);
            if (method != "PointerMove")
            {
                Reflect.Call(_ed, "AfterGesture");
            }
        }

        private static Vec V(Point p) => new Vec(p.X, p.Y);

        private int TieCount()
        {
            var ties = _ed.GetType().GetProperty("ZipTiesSource")?.GetValue(_ed) as System.Collections.IEnumerable;
            return ties?.Cast<object>().Count() ?? 0;
        }

        private Rect Bounds()
        {
            double l = double.MaxValue, t = double.MaxValue, r = double.MinValue, btm = double.MinValue;
            foreach (var n in _vm.Nodes)
            {
                l = Math.Min(l, n.Position.X);
                t = Math.Min(t, n.Position.Y);
                r = Math.Max(r, n.Position.X);
                btm = Math.Max(btm, n.Position.Y);
            }
            return new Rect(l, t, r - l, btm - t);
        }

        private static List<Point> Vertical(double x, Rect b) => new List<Point> { new Point(x, b.Top - 100), new Point(x, b.Bottom + 400) };

        private static double PrivateMb()
        {
            using var p = Process.GetCurrentProcess();
            return p.PrivateMemorySize64 / 1048576.0;
        }
    }
}
