using System.Collections.Generic;
using System.Windows.Media;
using FastNodes.Core;

namespace FastNodes
{
    public partial class NodeGraphView
    {
        /// <summary>The cells a tile's patch redrew, cut out of the tile, and the visual that shows them.</summary>
        private sealed class TilePatch
        {
            public TilePatch(HashSet<int> cells, DrawingVisual visual)
            {
                Cells = cells;
                Visual = visual;
            }

            public readonly HashSet<int> Cells;
            public readonly DrawingVisual Visual;
        }

        /// <summary>Stale tiles that only cells changed in (<see cref="StaleCellsUnder"/>): those cells, per tile.</summary>
        private readonly Dictionary<TileKey, HashSet<int>> _tileCells = new();

        /// <summary>Stale tiles that something marked whole: they redraw whole even when cells changed in them too.</summary>
        private readonly HashSet<TileKey> _tileWhole = new();

        private readonly HashSet<ConnectionId> _patchDrawn = new();

        /// <summary>
        /// Marks the cells under these connections stale, in the current level's drawn tiles. A tie moves about a thousand short
        /// wires per stroke across the whole view: marking whole tiles redrew every visible tile with all its wires, 97,855 wire
        /// draws and a 3.85 s frame (10k/100k tie). The cells hold 44% of those wires.
        /// </summary>
        private void StaleCellsUnder(IReadOnlyList<ConnectionId> connections)
        {
            ClearParkedTiles();
            var cur = _tileCur!;
            for (int i = 0; i < connections.Count; i++)
            {
                Box local = cur.Local(_graph.GetConnectionBounds(connections[i]).Inflate(TileStrokeReach));
                _tileDrop.Clear();
                TilePlan.Enumerate(local, cur.World, _tileDrop);
                foreach (var k in _tileDrop)
                {
                    if (!cur.Tiles.ContainsKey(k))
                    {
                        continue;
                    }
                    _tileStale.Add(k);
                    if (_tileWhole.Contains(k))
                    {
                        continue;
                    }
                    if (!_tileCells.TryGetValue(k, out var cells))
                    {
                        cells = new HashSet<int>();
                        _tileCells[k] = cells;
                    }
                    TileCells.Mark(local, k, cur.World, cells);
                }
            }
        }

        /// <summary>
        /// Redraws only the stale cells of tile <paramref name="k"/>: the tile keeps its bitmap with those cells clipped out,
        /// and a patch over them draws every wire crossing them. Both change in the same frame, so no stale wire shows. Clipping
        /// the tile does not re-rasterize its cache. A tile with too many cells, or marked whole, returns false and redraws.
        /// </summary>
        private bool TryPatchTile(TileLevel level, TileKey k, out int drawn)
        {
            drawn = 0;
            if (_tileWhole.Contains(k) || !_tileCells.TryGetValue(k, out var fresh) || !level.Tiles.TryGetValue(k, out var tile))
            {
                return false;
            }
            var cells = new HashSet<int>(fresh);
            if (level.Patches.TryGetValue(k, out var old))
            {
                cells.UnionWith(old.Cells);
            }
            if (cells.Count > TileCells.MaxPatchCells)
            {
                return false;
            }
            var shown = new GeometryGroup();
            var cut = new GeometryGroup { FillRule = FillRule.EvenOdd };
            cut.Children.Add(new RectangleGeometry(TilePlan.TileBox(k, level.World).ToRect()));
            _patchDrawn.Clear();
            BeginBatches(true);
            foreach (int cell in cells)
            {
                Box local = TileCells.CellBox(k, level.World, cell);
                var rect = new RectangleGeometry(local.ToRect());
                shown.Children.Add(rect);
                cut.Children.Add(rect);
                _query.Clear();
                _graph.QueryConnections(new Box(local.X + level.Origin.X, local.Y + level.Origin.Y, local.Width, local.Height).Inflate(0.5 / level.Scale), _query);
                for (int i = 0; i < _query.Count; i++)
                {
                    var id = _query[i];
                    if ((_drag.Active && _drag.All.Contains(id)) || !_patchDrawn.Add(id))
                    {
                        continue;
                    }
                    AddCurve(id);
                    drawn++;
                }
            }
            shown.Freeze();
            cut.Freeze();
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
            {
                dc.PushClip(shown);
                dc.PushTransform(new TranslateTransform(-level.Origin.X, -level.Origin.Y));
                FlushBatches(dc);
                dc.Pop();
                dc.Pop();
            }
            var cache = new BitmapCache(level.Scale) { EnableClearType = false, SnapsToDevicePixels = false };
            cache.Freeze();
            visual.CacheMode = cache;
            visual.Opacity = tile.Opacity;
            if (old != null)
            {
                level.Root.Children.Remove(old.Visual);
            }
            tile.Clip = cut;
            level.Root.Children.Add(visual);
            level.Patches[k] = new TilePatch(cells, visual);
            _tileStale.Remove(k);
            _tileCells.Remove(k);
            Diagnostics.StaticTilePatches++;
            drawn = System.Math.Max(1, drawn);
            return true;
        }

        /// <summary>Takes tile <paramref name="k"/> and its patch off the level and forgets it is stale.</summary>
        private void RemoveTile(TileLevel level, TileKey k)
        {
            if (level.Tiles.TryGetValue(k, out var tile))
            {
                level.Root.Children.Remove(tile);
                level.Tiles.Remove(k);
            }
            if (level.Patches.TryGetValue(k, out var patch))
            {
                level.Root.Children.Remove(patch.Visual);
                level.Patches.Remove(k);
            }
            _tileStale.Remove(k);
            _tileCells.Remove(k);
            _tileWhole.Remove(k);
        }

        private static void SetTileOpacity(TileLevel level, TileKey k, double opacity)
        {
            level.Tiles[k].Opacity = opacity;
            if (level.Patches.TryGetValue(k, out var patch))
            {
                patch.Visual.Opacity = opacity;
            }
        }

        private void ClearStale()
        {
            _tileStale.Clear();
            _tileCells.Clear();
            _tileWhole.Clear();
        }
    }
}
