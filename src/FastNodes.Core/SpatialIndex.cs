using System;
using System.Collections.Generic;

namespace FastNodes.Core
{
    /// <summary>Set of boxes keyed by small dense integer ids, queried by area.</summary>
    public interface ISpatialIndex
    {
        int Count { get; }
        /// <summary>Inserts or moves <paramref name="id"/>.</summary>
        void Set(int id, Box bounds);
        void Remove(int id);
        /// <summary>Appends every id whose box intersects <paramref name="area"/>. Never clears <paramref name="results"/>.</summary>
        void Query(Box area, List<int> results);
        void Clear();
    }

    /// <summary>Brute-force reference index. Also the baseline the grid is benchmarked against.</summary>
    public sealed class LinearIndex : ISpatialIndex
    {
        private Box[] _boxes = new Box[64];
        private bool[] _present = new bool[64];
        private int[] _dense = new int[64];
        private int[] _denseIndex = new int[64];
        private int _count;

        public int Count => _count;

        public void Set(int id, Box bounds)
        {
            EnsureCapacity(id);
            _boxes[id] = bounds;
            if (_present[id]) return;
            _present[id] = true;
            if (_count == _dense.Length) Array.Resize(ref _dense, _count * 2);
            _denseIndex[id] = _count;
            _dense[_count++] = id;
        }

        public void Remove(int id)
        {
            if (id < 0 || id >= _present.Length || !_present[id]) return;
            _present[id] = false;
            int at = _denseIndex[id];
            int last = _dense[--_count];
            _dense[at] = last;
            _denseIndex[last] = at;
        }

        public void Query(Box area, List<int> results)
        {
            for (int i = 0; i < _count; i++)
            {
                int id = _dense[i];
                if (_boxes[id].Intersects(area)) results.Add(id);
            }
        }

        public void Clear()
        {
            Array.Clear(_present, 0, _present.Length);
            _count = 0;
        }

        private void EnsureCapacity(int id)
        {
            if (id < 0) throw new ArgumentOutOfRangeException(nameof(id));
            if (id < _boxes.Length) return;
            int n = Math.Max(id + 1, _boxes.Length * 2);
            Array.Resize(ref _boxes, n);
            Array.Resize(ref _present, n);
            Array.Resize(ref _denseIndex, n);
        }
    }

    /// <summary>
    /// Uniform hash grid. Boxes covering more than <see cref="MaxCellsPerItem"/> cells live in an
    /// overflow list that every query scans, so one huge connection cannot flood the grid.
    /// Queries allocate nothing once warm.
    /// </summary>
    public sealed class GridIndex : ISpatialIndex
    {
        public const int MaxCellsPerItem = 64;

        private readonly double _cellSize;
        private readonly Dictionary<long, List<int>> _cells = new Dictionary<long, List<int>>();
        private readonly Stack<List<int>> _spareLists = new Stack<List<int>>();
        private readonly List<int> _overflow = new List<int>();
        private Box[] _boxes = new Box[64];
        private CellRange[] _ranges = new CellRange[64];
        private bool[] _present = new bool[64];
        private int[] _stamp = new int[64];
        private int _queryStamp;
        private int _count;

        public GridIndex(double cellSize = 256)
        {
            if (!(cellSize > 0)) throw new ArgumentOutOfRangeException(nameof(cellSize));
            _cellSize = cellSize;
        }

        public int Count => _count;

        public void Set(int id, Box bounds)
        {
            EnsureCapacity(id);
            CellRange range = RangeOf(bounds);
            if (_present[id])
            {
                if (range.Equals(_ranges[id]))
                {
                    _boxes[id] = bounds;
                    return;
                }
                Unlink(id);
            }
            else
            {
                _present[id] = true;
                _count++;
            }
            _boxes[id] = bounds;
            _ranges[id] = range;
            Link(id);
        }

        public void Remove(int id)
        {
            if (id < 0 || id >= _present.Length || !_present[id]) return;
            Unlink(id);
            _present[id] = false;
            _count--;
        }

        public void Query(Box area, List<int> results)
        {
            if (++_queryStamp == int.MaxValue)
            {
                Array.Clear(_stamp, 0, _stamp.Length);
                _queryStamp = 1;
            }
            int q = _queryStamp;
            for (int i = 0; i < _overflow.Count; i++)
            {
                int id = _overflow[i];
                if (_boxes[id].Intersects(area)) results.Add(id);
            }
            CellRange r = RangeOf(area);
            if (r.Oversized)
            {
                // A query wider than the grid budget is cheaper as a scan over live ids than a cell walk.
                for (int id = 0; id < _present.Length; id++)
                    if (_present[id] && !_ranges[id].Oversized && _boxes[id].Intersects(area)) results.Add(id);
                return;
            }
            for (int cx = r.MinX; cx <= r.MaxX; cx++)
            {
                for (int cy = r.MinY; cy <= r.MaxY; cy++)
                {
                    if (!_cells.TryGetValue(Key(cx, cy), out List<int>? list)) continue;
                    for (int i = 0; i < list.Count; i++)
                    {
                        int id = list[i];
                        if (_stamp[id] == q) continue;
                        _stamp[id] = q;
                        if (_boxes[id].Intersects(area)) results.Add(id);
                    }
                }
            }
        }

        public void Clear()
        {
            foreach (var list in _cells.Values)
            {
                list.Clear();
                _spareLists.Push(list);
            }
            _cells.Clear();
            _overflow.Clear();
            Array.Clear(_present, 0, _present.Length);
            _count = 0;
        }

        private void Link(int id)
        {
            CellRange r = _ranges[id];
            if (r.Oversized)
            {
                _overflow.Add(id);
                return;
            }
            for (int cx = r.MinX; cx <= r.MaxX; cx++)
                for (int cy = r.MinY; cy <= r.MaxY; cy++)
                {
                    long key = Key(cx, cy);
                    if (!_cells.TryGetValue(key, out List<int>? list))
                    {
                        list = _spareLists.Count > 0 ? _spareLists.Pop() : new List<int>(4);
                        _cells.Add(key, list);
                    }
                    list.Add(id);
                }
        }

        private void Unlink(int id)
        {
            CellRange r = _ranges[id];
            if (r.Oversized)
            {
                SwapRemove(_overflow, id);
                return;
            }
            for (int cx = r.MinX; cx <= r.MaxX; cx++)
                for (int cy = r.MinY; cy <= r.MaxY; cy++)
                {
                    long key = Key(cx, cy);
                    List<int> list = _cells[key];
                    SwapRemove(list, id);
                    if (list.Count == 0)
                    {
                        _cells.Remove(key);
                        _spareLists.Push(list);
                    }
                }
        }

        private static void SwapRemove(List<int> list, int id)
        {
            int i = list.IndexOf(id);
            int last = list.Count - 1;
            list[i] = list[last];
            list.RemoveAt(last);
        }

        private CellRange RangeOf(in Box b)
        {
            int minX = Cell(b.X), minY = Cell(b.Y), maxX = Cell(b.Right), maxY = Cell(b.Bottom);
            long cells = (long)(maxX - minX + 1) * (maxY - minY + 1);
            return new CellRange(minX, minY, maxX, maxY, cells > MaxCellsPerItem);
        }

        private int Cell(double v)
        {
            double c = Math.Floor(v / _cellSize);
            return c < int.MinValue / 2 ? int.MinValue / 2 : c > int.MaxValue / 2 ? int.MaxValue / 2 : (int)c;
        }

        private static long Key(int cx, int cy) => ((long)cx << 32) | (uint)cy;

        private void EnsureCapacity(int id)
        {
            if (id < 0) throw new ArgumentOutOfRangeException(nameof(id));
            if (id < _boxes.Length) return;
            int n = Math.Max(id + 1, _boxes.Length * 2);
            Array.Resize(ref _boxes, n);
            Array.Resize(ref _ranges, n);
            Array.Resize(ref _present, n);
            Array.Resize(ref _stamp, n);
        }

        private readonly struct CellRange : IEquatable<CellRange>
        {
            public readonly int MinX, MinY, MaxX, MaxY;
            public readonly bool Oversized;

            public CellRange(int minX, int minY, int maxX, int maxY, bool oversized)
            {
                MinX = minX; MinY = minY; MaxX = maxX; MaxY = maxY; Oversized = oversized;
            }

            public bool Equals(CellRange o) => MinX == o.MinX && MinY == o.MinY && MaxX == o.MaxX && MaxY == o.MaxY && Oversized == o.Oversized;
        }
    }
}
