using System;
using System.Collections.Generic;

namespace FastNodes.Core
{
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
            if (_present[id])
            {
                return;
            }
            _present[id] = true;
            if (_count == _dense.Length)
            {
                Array.Resize(ref _dense, _count * 2);
            }
            _denseIndex[id] = _count;
            _dense[_count++] = id;
        }

        public void Remove(int id)
        {
            if (id < 0 || id >= _present.Length || !_present[id])
            {
                return;
            }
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
                if (_boxes[id].Intersects(area))
                {
                    results.Add(id);
                }
            }
        }

        public void Clear()
        {
            Array.Clear(_present, 0, _present.Length);
            _count = 0;
        }

        private void EnsureCapacity(int id)
        {
            if (id < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(id));
            }
            if (id < _boxes.Length)
            {
                return;
            }
            int n = Math.Max(id + 1, _boxes.Length * 2);
            Array.Resize(ref _boxes, n);
            Array.Resize(ref _present, n);
            Array.Resize(ref _denseIndex, n);
        }
    }
}
