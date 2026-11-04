using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using FastNodes.Core;

namespace FastNodes
{
    public partial class NodeGraphView
    {
        /// <summary>Tiles of one raster scale, under one container visual in the static layer.</summary>
        private sealed class TileLevel
        {
            public TileLevel(double scale)
            {
                Scale = scale;
                World = TilePlan.WorldSize(scale);
            }

            public readonly double Scale, World;
            /// <summary>
            /// False while the level is drawn behind an older one: its tiles stay hidden where the older level covers them,
            /// so the two never show the same wire twice. Set once the level covers the view, in the frame the older one goes.
            /// </summary>
            public bool Revealed;
            /// <summary>
            /// Set once the level alone covered the view with no zoom settling and no tile work left: a finished level for a
            /// zoom the user stopped at. Only such levels are parked for reuse (<see cref="ParkLevel"/>).
            /// </summary>
            public bool Settled;
            /// <summary><see cref="Graph.ConnectionVersion"/> when the level was parked.</summary>
            public long ParkedVersion;
            /// <summary>Connections its tiles drew since the level started: what rebuilding it would cost.</summary>
            public long DrawnConnections;
            /// <summary>The view zoom when the level settled.</summary>
            public double SettledZoom;
            public readonly ContainerVisual Root = new ContainerVisual();
            public readonly Dictionary<TileKey, DrawingVisual> Tiles = new Dictionary<TileKey, DrawingVisual>();
            /// <summary>Tiles redrawn in part: each one's patch over the cells it cut out of the tile (<see cref="TryPatchTile"/>).</summary>
            public readonly Dictionary<TileKey, TilePatch> Patches = new Dictionary<TileKey, TilePatch>();

            /// <summary>
            /// Where the tile grid sits in world space. A select-all drag that rode the tiles moves every wire with them, so
            /// the drop moves the grid instead of redrawing it (<see cref="TryRebaseRide"/>). Tiles are keyed and drawn in
            /// grid space, world minus this; <see cref="Root"/> carries the offset.
            /// </summary>
            public Vec Origin { get; private set; }
            private readonly TranslateTransform _origin = new TranslateTransform();

            /// <summary>
            /// World offset added to <see cref="Origin"/> so tile edges land on whole device pixels (<see cref="SnapTiles"/>).
            /// Not part of the grid: tiles are keyed and drawn without it.
            /// </summary>
            private Vec _snap;

            public void MoveOrigin(Vec by)
            {
                Origin += by;
                Apply();
            }

            /// <summary>Sets the sub-pixel snap offset; returns whether it changed.</summary>
            public bool Snap(Vec snap)
            {
                if (snap.X == _snap.X && snap.Y == _snap.Y)
                {
                    return false;
                }
                _snap = snap;
                Apply();
                return true;
            }

            private void Apply()
            {
                _origin.X = Origin.X + _snap.X; _origin.Y = Origin.Y + _snap.Y;
                if (!ReferenceEquals(Root.Transform, _origin))
                {
                    Root.Transform = _origin;
                }
            }

            /// <summary>A world box in this level's grid space.</summary>
            public Box Local(Box world) => new Box(world.X - Origin.X, world.Y - Origin.Y, world.Width, world.Height);

            /// <summary>Tile <paramref name="k"/> in world space.</summary>
            public Box WorldBox(TileKey k) { Box b = TilePlan.TileBox(k, World); return new Box(b.X + Origin.X, b.Y + Origin.Y, b.Width, b.Height); }
        }

        // _tileCur is the scale being drawn; _tilePrev the last level that covered the view, kept underneath until _tileCur does.
        private TileLevel? _tileCur, _tilePrev;
        private bool _tileWork, _tilesShown;
        private readonly List<TileKey> _tileKeys = new List<TileKey>();
        private readonly List<TileKey> _tileDrop = new List<TileKey>();

        /// <summary>Connections drawn into static tiles per frame before the rest wait for the next frame. At least one tile always renders.</summary>
        public int StaticTileFrameBudget { get; set; } = TilePlan.DefaultFrameBudget;

        private bool _tileRefresh;
        private readonly HashSet<TileKey> _tileStale = new();

        /// <summary>A tile behind the level still shown: near enough 0 that it does not show, above it so WPF caches it.</summary>
        private const double HiddenTileOpacity = 1.0 / 512;

        /// <summary>
        /// Settled tile levels taken off the layer when another scale replaced them, newest last. Returning to such a zoom with
        /// the same drawn wires puts the level back instead of drawing every tile again. Any change to what tiles show empties it
        /// (<see cref="ClearParkedTiles"/>).
        /// </summary>
        private readonly List<TileLevel> _tileParked = new List<TileLevel>();

        private int _wireTileCacheLevels = 2;

        /// <summary>
        /// Finished wire tile levels kept after the zoom leaves them, so zooming back to a zoom shown before, with no
        /// connection, node move or style change in between, shows its wires again without drawing them. Each kept level holds
        /// the drawings of the tiles it had (about the view and its margin at that zoom). 0 turns the cache off. Default 2.
        /// </summary>
        public int WireTileCacheLevels
        {
            get => _wireTileCacheLevels;
            set
            {
                if (value < 0)
                {
                    throw new ArgumentOutOfRangeException(nameof(value), value, "WireTileCacheLevels must be 0 or more.");
                }
                _wireTileCacheLevels = value;
                TrimParkedTiles();
            }
        }

        private int _wireTileCacheMegabytes = TileParkPolicy.DefaultBudgetMegabytes;
        private int _wireTileParkMinConnections = TileParkPolicy.DefaultMinConnections;

        /// <summary>
        /// Memory budget for kept wire tile levels, in megabytes (estimated as 1 MB per 512 px tile). The least recently
        /// used level goes first when a new one would exceed it. Default 256.
        /// </summary>
        public int WireTileCacheMegabytes
        {
            get => _wireTileCacheMegabytes;
            set
            {
                if (value < 0)
                {
                    throw new ArgumentOutOfRangeException(nameof(value), value, "WireTileCacheMegabytes must be 0 or more.");
                }
                _wireTileCacheMegabytes = value;
                TrimParkedTiles();
            }
        }

        /// <summary>
        /// Connections a settled level above <see cref="OverviewZoom"/> must have drawn to be kept; cheaper levels redraw
        /// quickly and are not worth their memory. Overview levels are always kept. Default 2000.
        /// </summary>
        public int WireTileParkMinConnections
        {
            get => _wireTileParkMinConnections;
            set
            {
                if (value < 0)
                {
                    throw new ArgumentOutOfRangeException(nameof(value), value, "WireTileParkMinConnections must be 0 or more.");
                }
                _wireTileParkMinConnections = value;
            }
        }

        /// <summary>Estimated bytes held by parked tile levels.</summary>
        public long ParkedTileBytes
        {
            get
            {
                long b = 0;
                foreach (var p in _tileParked)
                {
                    b += TileParkPolicy.LevelBytes(p.Tiles.Count);
                }
                return b;
            }
        }

        /// <summary>Tile levels parked for reuse now.</summary>
        public int ParkedTileLevelCount => _tileParked.Count;

        private bool UseTiles => _connLayer != null && Has(EConnectionRenderFeatures.Cache | EConnectionRenderFeatures.GridLayer | EConnectionRenderFeatures.Tiles);

        /// <summary>
        /// One frame of tile work. <paramref name="content"/> means the drawn connections changed: every tile is stale, so the
        /// visible ones redraw now and the margin follows over frames. Returns whether any tile was drawn.
        /// </summary>
        private bool RenderTiles(bool content)
        {
            var layer = _connLayer![1];
            if (!UseTiles)
            {
                ClearParkedTiles();
                DropLevel(ref _tileCur);
                DropLevel(ref _tilePrev);
                _tilesShown = false;
                _staticDirty = true; // the single-bitmap path takes over
                return false;
            }
            if (!_tilesShown)
            {
                // Leaving the single-bitmap path: empty the layer's own drawing; tiles are its children.
                using (layer.RenderOpen())
                {
                }
                layer.CacheMode = null;
                _hasStaticPlan = false;
                _tilesShown = true;
                content = true;
            }
            RenderGridLayer(true);
            Box view = ViewWorld();
            double want = DeviceScalePerWorld;
            _drawnConnVersion = _graph.ConnectionVersion;
            if (content)
            {
                Diagnostics.StaticTileContentRenders++;
                ClearParkedTiles();
                DropLevel(ref _tilePrev);
                DropLevel(ref _tileCur);
            }
            if (content || _tileCur == null)
            {
                ClearStale();
            }
            else if (_tileRefresh)
            {
                ClearParkedTiles();
                _tileStale.UnionWith(_tileCur.Tiles.Keys);
                _tileWhole.UnionWith(_tileCur.Tiles.Keys);
            }
            _tileRefresh = false;
            double scale = TilePlan.ChooseScale(_tileCur?.Scale ?? 0, want, !ZoomSettling, building: _tilePrev != null);
            if (_tileCur == null || scale != _tileCur.Scale)
            {
                scale = ParkedScaleFor(want, !ZoomSettling) ?? scale;
            }
            if (_tileCur == null || scale != _tileCur.Scale)
            {
                if (_tileCur != null)
                {
                    // Keep whichever level shows more of the view. Always dropping a half-drawn level blanked what it already
                    // showed: after a zoom-out from 4.0 the settle dropped it and only the old zoom-in level's patch had wires
                    // (Task F, V's misplaced wires) until the new level filled at the hole budget.
                    // The kept level's tiles hidden at opacity 0 behind the older one were never cached: revealing them
                    // rasterized them all in one render frame (Task I: the extra level a long zoom-out starts cost a 70 ms
                    // frame each time). They are dropped instead and redraw as holes; only what the level shows counts.
                    if (_tilePrev == null || TilePlan.KeepsBuildingLevel(CoveredFraction(_tileCur, view, shownOnly: true), CoveredFraction(_tilePrev, view)))
                    {
                        ParkLevel(ref _tilePrev);
                        DropUncached(_tileCur);
                        Reveal(_tileCur);
                        _tilePrev = _tileCur;
                    }
                    else
                    {
                        DropLevel(ref _tileCur);
                    }
                }
                ClearStale(); // the new level draws every tile fresh
                var parked = TakeParked(scale);
                if (parked != null)
                {
                    _tileCur = parked;
                    layer.Children.Add(parked.Root);
                    Diagnostics.StaticTileLevelReuses++;
                    if (_tilePrev != null && Covers(parked, view))
                    {
                        // Back at a zoom shown before: the kept level shows the whole view, so the older one goes now.
                        ParkLevel(ref _tilePrev);
                    }
                    parked.Revealed = _tilePrev == null;
                    if (_tilePrev != null)
                    {
                        HideUnder(parked, _tilePrev);
                    }
                }
                else
                {
                    _tileCur = new TileLevel(scale) { Revealed = _tilePrev == null };
                    Diagnostics.StaticTileLevels++;
                    layer.Children.Add(_tileCur.Root);
                }
            }
            var cur = _tileCur;
            _tileFresh.Clear();

            double edge = Math.Max(view.Width, view.Height);
            _tileKeys.Clear();
            TilePlan.Enumerate(cur.Local(view.Inflate(edge * TilePlan.Margin)), cur.World, _tileKeys);
            _tileKeys.RemoveAll(k => cur.Tiles.ContainsKey(k) && !_tileStale.Contains(k));
            TilePlan.Prioritize(_tileKeys, cur.Local(view), cur.World);

            // A content change shows no stale tiles: the visible ones all draw this frame, the margin over the next ones.
            // Margin work waits a frame when node caches changed this frame; both land on the render thread next frame.
            bool staleInView = false;
            foreach (var k in _tileStale)
            {
                if (cur.WorldBox(k).Intersects(view))
                {
                    staleInView = true;
                    break;
                }
            }
            if (!content && !staleInView && _lastNodeCacheFrame == _frame && (_tilePrev != null ? Covers(_tilePrev, view) || Covers(cur, view) : Covers(cur, view)))
            {
                _tileWork = true;
                Schedule();
                return false;
            }
            if (ZoomSettling)
            {
                _gestureHoles = true;
            }
            if (_staticShiftReset)
            {
                _staticShiftReset = false;
                _staticShift.X = _staticShift.Y = 0;
            } // lands with the redrawn tiles
            int budget = Math.Max(1, StaticTileFrameBudget);
            int staleAtStart = _tileStale.Count;
            long passStart = EditorDiagnostics.Now();
            int cost = 0, drawnTiles = 0;
            bool more = false;
            for (int i = 0; i < _tileKeys.Count; i++)
            {
                var k = _tileKeys[i];
                Box tileBox = cur.WorldBox(k);
                bool visible = tileBox.Intersects(view);
                bool uncovered = visible && !cur.Tiles.ContainsKey(k) && (_tilePrev == null || !CoversBox(_tilePrev, tileBox));
                if (!TilePlan.MustDrawNow(visible, content, _tileStale.Contains(k), TilePlan.HoleDrawsNow(uncovered, ZoomSettling, _gestureHoles, cost, budget)) && drawnTiles > 0 && cost >= budget)
                {
                    more = true;
                    continue;
                }
                int c = TryPatchTile(cur, k, out int patched) ? patched : DrawTile(cur, k);
                cost += c;
                cur.DrawnConnections += c;
                _tileFresh.Add(k);
                drawnTiles++;
            }

            // Drop tiles far outside the view.
            Box keep = view.Inflate(edge * TilePlan.KeepMargin);
            _tileDrop.Clear();
            foreach (var kv in cur.Tiles)
            {
                if (!cur.WorldBox(kv.Key).Intersects(keep))
                {
                    _tileDrop.Add(kv.Key);
                }
            }
            foreach (var k in _tileDrop)
            {
                RemoveTile(cur, k);
            }

            if (_tilePrev != null && Covers(cur, view))
            {
                ParkLevel(ref _tilePrev);
            }
            if (_tilePrev == null)
            {
                Reveal(cur);
            }
            if (more)
            {
                _tileWork = true;
                Schedule();
            }
            else if (!ZoomSettling)
            {
                _gestureHoles = false;
                if (_tilePrev == null && _tileStale.Count == 0)
                {
                    cur.Settled = true;
                    cur.SettledZoom = Zoom;
                }
            }
            Diagnostics.StaticTiles += drawnTiles;
            Diagnostics.StaticTileConnections += cost;
            NotePeakTilePass(cur, view, content, staleAtStart, drawnTiles, cost, EditorDiagnostics.Since(passStart));
            DrawnConnectionCount = cost;
            return drawnTiles > 0;
        }

        /// <summary>
        /// True when a local connection change can redraw just the tiles it touches: tiles are up, one level is shown, and
        /// nothing else is waiting on a full redraw (the version check below would otherwise lose it).
        /// </summary>
        /// <summary>Set while a zoom gesture's holes are still filling; those fill at a capped rate.</summary>
        private bool _gestureHoles;

        private bool CanRefreshTilesLocally()
            => UseTiles && _tilesShown && _tileCur != null && _tilePrev == null && !_staticDirty && _graph.ConnectionVersion == _drawnConnVersion;

        private readonly HashSet<TileKey> _tileStaleOld = new();

        /// <summary>Marks the current level's drawn tiles under these connections stale; each redraws in place, old bitmap up until then.</summary>
        private void StaleTilesUnder(IEnumerable<ConnectionId> connections)
        {
            ClearParkedTiles();
            var cur = _tileCur!;
            foreach (var c in connections)
            {
                Box b = _graph.GetConnectionBounds(c).Inflate(TileStrokeReach);
                _tileDrop.Clear();
                TilePlan.Enumerate(cur.Local(b), cur.World, _tileDrop);
                foreach (var k in _tileDrop)
                {
                    if (cur.Tiles.ContainsKey(k))
                    {
                        _tileStale.Add(k);
                        _tileWhole.Add(k);
                    }
                }
            }
        }

        private void StaleTilesUnder(IReadOnlyList<int> connections) => StaleTilesUnder(connections, _tileStale);

        private void StaleTilesUnder(IReadOnlyList<int> connections, HashSet<TileKey> into)
        {
            ClearParkedTiles();
            var cur = _tileCur!;
            for (int i = 0; i < connections.Count; i++)
            {
                Box b = _graph.GetConnectionBounds(new ConnectionId(connections[i])).Inflate(TileStrokeReach);
                _tileDrop.Clear();
                TilePlan.Enumerate(cur.Local(b), cur.World, _tileDrop);
                foreach (var k in _tileDrop)
                {
                    if (cur.Tiles.ContainsKey(k))
                    {
                        into.Add(k);
                        if (into == _tileStale)
                        {
                            _tileWhole.Add(k);
                        }
                    }
                }
            }
        }

        /// <summary>World distance a stroke, its arrow or its glow can reach past the curve's control box.</summary>
        private const double TileStrokeReach = 16;

        private bool Covers(TileLevel level, Box view)
        {
            _tileDrop.Clear();
            TilePlan.Enumerate(level.Local(view), level.World, _tileDrop);
            foreach (var k in _tileDrop)
            {
                if (!level.Tiles.ContainsKey(k))
                {
                    return false;
                }
            }
            return true;
        }

        /// <summary>Share of the view's tiles the level has drawn; with <paramref name="shownOnly"/>, those not hidden at opacity 0.</summary>
        private double CoveredFraction(TileLevel level, Box view, bool shownOnly = false)
        {
            _tileDrop.Clear();
            TilePlan.Enumerate(level.Local(view), level.World, _tileDrop);
            if (_tileDrop.Count == 0)
            {
                return 1;
            }
            int have = 0;
            foreach (var k in _tileDrop)
            {
                if (level.Tiles.TryGetValue(k, out var v) && !(shownOnly && v.Opacity == 0))
                {
                    have++;
                }
            }
            return (double)have / _tileDrop.Count;
        }

        private bool CoversBox(TileLevel level, Box box)
        {
            _tileProbe.Clear();
            TilePlan.Enumerate(level.Local(box.Inflate(-0.25 / level.Scale)), level.World, _tileProbe);
            foreach (var k in _tileProbe)
            {
                if (!level.Tiles.ContainsKey(k))
                {
                    return false;
                }
            }
            return true;
        }

        private readonly List<TileKey> _tileProbe = new List<TileKey>();

        /// <summary>
        /// Opacity of a tile hidden behind <paramref name="prev"/>. At the same scale, or once no zoom is settling (<paramref name="settled"/>), it caches as it
        /// is drawn: a level that finished behind the old one while the view panned revealed 44 never-cached tiles at once, one
        /// 1.4 s render frame (10k pan@0.2). Mid-zoom a hidden level at another scale stays at 0: caching those cost zoom-out
        /// frames (Task E).
        /// </summary>
        private static double HiddenOpacity(TileLevel level, TileLevel prev, bool settled) => level.Scale == prev.Scale || settled ? HiddenTileOpacity : 0;

        private void Reveal(TileLevel level)
        {
            if (level.Revealed)
            {
                return;
            }
            level.Revealed = true;
            foreach (var kv in level.Tiles)
            {
                if (kv.Value.Opacity == 0 && !(level == _tileCur && _tileFresh.Contains(kv.Key)))
                {
                    Diagnostics.StaticTilesRevealedUncached++;
                }
                SetTileOpacity(level, kv.Key, 1);
            }
        }

        /// <summary>Tiles the current level drew this frame: hidden or not, they rasterize this frame anyway.</summary>
        private readonly HashSet<TileKey> _tileFresh = new();

        /// <summary>Drops the level's tiles hidden at opacity 0: WPF never cached them, so a reveal would rasterize them all at once.</summary>
        private void DropUncached(TileLevel level)
        {
            _tileDrop.Clear();
            foreach (var kv in level.Tiles)
            {
                if (kv.Value.Opacity == 0)
                {
                    _tileDrop.Add(kv.Key);
                }
            }
            foreach (var k in _tileDrop)
            {
                RemoveTile(level, k);
            }
        }

        /// <summary>
        /// Takes the level off the layer like <see cref="DropLevel"/>, but keeps a settled one for <see cref="TakeParked"/>.
        /// Its tiles hidden at opacity 0 were never cached and are dropped; the rest show at full opacity when it returns.
        /// </summary>
        private void ParkLevel(ref TileLevel? level)
        {
            if (level == null)
            {
                return;
            }
            var l = level;
            DropLevel(ref level);
            if (!l.Settled || _wireTileCacheLevels == 0 || _staticRides
                || !TileParkPolicy.ShouldPark(l.SettledZoom, OverviewZoom, l.DrawnConnections, _wireTileParkMinConnections))
            {
                return;
            }
            DropUncached(l);
            foreach (var k in l.Tiles.Keys)
            {
                SetTileOpacity(l, k, 1);
            }
            l.Revealed = true;
            l.ParkedVersion = _graph.ConnectionVersion;
            _tileParked.RemoveAll(p => p.Scale == l.Scale);
            _tileParked.Add(l);
            TrimParkedTiles();
        }

        /// <summary>The scale of a parked level that can stand in for <paramref name="wanted"/>, or null (<see cref="TileParkPolicy.Pick"/>).</summary>
        private double? ParkedScaleFor(double wanted, bool settled)
        {
            _parkScales.Clear();
            foreach (var p in _tileParked)
            {
                _parkScales.Add(p.ParkedVersion == _graph.ConnectionVersion ? p.Scale : 0);
            }
            int i = TileParkPolicy.Pick(_parkScales, wanted, settled);
            return i < 0 ? null : _tileParked[i].Scale;
        }

        private readonly List<double> _parkScales = new List<double>();
        private readonly List<long> _parkBytes = new List<long>();

        private TileLevel? TakeParked(double scale)
        {
            for (int i = _tileParked.Count - 1; i >= 0; i--)
            {
                var p = _tileParked[i];
                if (p.Scale == scale && p.ParkedVersion == _graph.ConnectionVersion)
                {
                    _tileParked.RemoveAt(i);
                    return p;
                }
            }
            return null;
        }

        /// <summary>Hides a returning level's tiles where the older level still shows, as a new level's tiles start.</summary>
        private void HideUnder(TileLevel level, TileLevel prev)
        {
            foreach (var kv in level.Tiles)
            {
                if (CoversBox(prev, level.WorldBox(kv.Key)))
                {
                    SetTileOpacity(level, kv.Key, HiddenOpacity(level, prev, !ZoomSettling));
                }
            }
        }

        /// <summary>Forgets every parked level: what the tiles show changed (connections, nodes, style, a moved grid).</summary>
        private void ClearParkedTiles()
        {
            _tileParked.Clear();
        }

        private void TrimParkedTiles()
        {
            _parkBytes.Clear();
            foreach (var p in _tileParked)
            {
                _parkBytes.Add(TileParkPolicy.LevelBytes(p.Tiles.Count));
            }
            int drop = TileParkPolicy.EvictCount(_parkBytes, _wireTileCacheLevels, (long)_wireTileCacheMegabytes * 1024 * 1024);
            _tileParked.RemoveRange(0, drop);
        }

        private void DropLevel(ref TileLevel? level)
        {
            if (level == null)
            {
                return;
            }
            _connLayer![1].Children.Remove(level.Root);
            level = null;
        }

        /// <summary>
        /// A select-all ride whose shifted view reaches past the drawn tiles: those tiles draw now, under the ride, instead of
        /// ending it. Ending it split every wire into the rigid layer, which redrew each time the view left its region: a
        /// render-thread frame of 60-150 ms every third frame of a select-all drag past the view edge (Task L, offdrag).
        /// Visible tiles draw at once; the margin follows within the frame budget.
        /// </summary>
        private void FillRideTiles(Vec shift)
        {
            var cur = _tileCur!;
            Box view = ShiftedView(-shift.X, -shift.Y);
            double edge = Math.Max(view.Width, view.Height);
            _tileKeys.Clear();
            TilePlan.Enumerate(cur.Local(view.Inflate(edge * TilePlan.Margin)), cur.World, _tileKeys);
            _tileKeys.RemoveAll(k => cur.Tiles.ContainsKey(k));
            if (_tileKeys.Count == 0)
            {
                return;
            }
            TilePlan.Prioritize(_tileKeys, cur.Local(view), cur.World);
            int budget = Math.Max(1, StaticTileFrameBudget), cost = 0, drawn = 0;
            bool more = false;
            foreach (var k in _tileKeys)
            {
                if (!cur.WorldBox(k).Intersects(view) && drawn > 0 && cost >= budget)
                {
                    more = true;
                    continue;
                }
                cost += DrawTile(cur, k, true, shift);
                drawn++;
            }
            Diagnostics.StaticTiles += drawn;
            Diagnostics.StaticTileConnections += cost;
            Diagnostics.RideTileFills++;
            if (more)
            {
                Schedule();
            }
        }

        /// <summary>
        /// Moves each tile level by under half a device pixel so its tile edges land on whole device pixels. A tile bitmap
        /// drawn at the device scale then maps texel for texel, with no resampling, and its clip edge falls between pixels:
        /// neighbouring tiles meet with no pixel drawn twice or half-covered. Levels at another scale (mid-zoom) resample
        /// anyway and are left unsnapped.
        /// </summary>
        private void SnapTiles()
        {
            if (_tileCur == null && _tilePrev == null)
            {
                return;
            }
            var source = PresentationSource.FromVisual(this);
            if (source?.RootVisual == null || source.CompositionTarget == null || !_world!.IsDescendantOf(source.RootVisual))
            {
                return;
            }
            Matrix device = source.CompositionTarget.TransformToDevice;
            // World point (0, 0) in device pixels, with the layer's ride shift.
            Point zero = _world.TransformToAncestor(source.RootVisual).Transform(new Point(_staticShift.X, _staticShift.Y));
            zero = device.Transform(zero);
            double perWorld = DeviceScalePerWorld;
            SnapLevel(_tileCur, zero, perWorld);
            SnapLevel(_tilePrev, zero, perWorld);
        }

        private static void SnapLevel(TileLevel? level, Point zero, double perWorld)
        {
            if (level == null)
            {
                return;
            }
            Vec snap = default;
            if (Math.Abs(level.Scale - perWorld) <= 1e-9 * perWorld)
            {
                snap = new Vec(TilePlan.SnapOffset(zero.X + level.Origin.X * perWorld) / perWorld, TilePlan.SnapOffset(zero.Y + level.Origin.Y * perWorld) / perWorld);
            }
            level.Snap(snap);
        }

        /// <summary>Draws one tile and returns the connections drawn, at least 1.</summary>
        private void NotePeakTilePass(TileLevel level, Box view, bool content, int stale, int tiles, int cost, double ms)
        {
            var d = Diagnostics;
            if (cost <= d.PeakTilePassConnections)
            {
                return;
            }
            int visible = 0;
            foreach (var k in level.Tiles.Keys)
            {
                if (level.WorldBox(k).Intersects(view))
                {
                    visible++;
                }
            }
            d.PeakTilePassContent = content;
            d.PeakTilePassTiles = tiles;
            d.PeakTilePassVisibleTiles = visible;
            d.PeakTilePassLevelTiles = level.Tiles.Count;
            d.PeakTilePassStaleTiles = stale;
            d.PeakTilePassConnections = cost;
            d.PeakTilePassMs = ms;
        }

        private int DrawTile(TileLevel level, TileKey k) => DrawTile(level, k, false, default);

        /// <summary>
        /// With <paramref name="ride"/>, draws under a select-all ride: every wire moved by <paramref name="shift"/>, which the
        /// layer's transform adds back, so the tile draws the wires now under its box moved back by it.
        /// </summary>
        private int DrawTile(TileLevel level, TileKey k, bool ride, Vec shift)
        {
            Box local = TilePlan.TileBox(k, level.World), box = level.WorldBox(k);
            if (ride)
            {
                box = new Box(box.X + shift.X, box.Y + shift.Y, box.Width, box.Height);
            }
            // Tiles abut exactly: SnapTiles puts every edge on a whole device pixel, so neighbours share no pixel and leave
            // none uncovered. The half-pixel overlap this replaced drew the joint's pixel column in both tiles, so every
            // anti-aliased wire crossing it composited twice: a light stripe at each joint (Task W, measured +14.7 levels).
            Box clip = local;
            _query.Clear();
            _graph.QueryConnections(box.Inflate(0.5 / level.Scale), _query);
            BeginBatches(true);
            int drawn = 0;
            for (int i = 0; i < _query.Count; i++)
            {
                var id = _query[i];
                if (!ride && _drag.Active && _drag.All.Contains(id))
                {
                    continue;
                }
                AddCurve(id);
                drawn++;
            }
            var visual = new DrawingVisual();
            Present(visual, drawn > 0 ? new LayerCachePlan(clip, level.Scale, true) : (LayerCachePlan?)null, grid: false, shift: ride ? level.Origin + shift : level.Origin);
            // A refreshed tile replaces its old visual in the same frame, so the old bitmap shows until the new one does.
            // Behind an older level, only tiles it leaves uncovered show: zoom-out edges fill, nothing visibly draws twice.
            // Not opacity 0: WPF skips caching an invisible bitmap, so the reveal rasterized every hidden tile in one
            // render frame (run D: 250 ms after a select-all drop). At HiddenTileOpacity each caches as it is drawn.
            // Only a level rebuilt behind a rebased one at the same scale needs that. A zoom level's hidden tiles stay at 0:
            // caching them cost zoom-out frames (Task E, 6 runs: p95 43.3-57.2 ms at 1/512, 42.0-48.6 at 0).
            if (!level.Revealed && _tilePrev != null && CoversBox(_tilePrev, box))
            {
                visual.Opacity = HiddenOpacity(level, _tilePrev, !ZoomSettling);
            }
            RemoveTile(level, k);
            level.Tiles[k] = visual;
            level.Root.Children.Add(visual);
            return Math.Max(1, drawn);
        }
    }
}
