using System;
using System.Collections.Generic;

namespace FastNodes.Core
{
    /// <summary>Dense array of records addressed by int handles, recycling freed handles.</summary>
    internal sealed class SlotStore<T>
    {
        private T[] _items = new T[16];
        private bool[] _alive = new bool[16];
        private readonly Stack<int> _free = new Stack<int>();
        private int _high;

        public int Count { get; private set; }
        public int HighWater => _high;

        public int Add(T item)
        {
            int id = _free.Count > 0 ? _free.Pop() : _high++;
            if (id >= _items.Length)
            {
                Array.Resize(ref _items, _items.Length * 2);
                Array.Resize(ref _alive, _alive.Length * 2);
            }
            _items[id] = item;
            _alive[id] = true;
            Count++;
            return id;
        }

        public void Remove(int id)
        {
            _alive[id] = false;
            _items[id] = default!;
            _free.Push(id);
            Count--;
        }

        public bool IsAlive(int id) => id >= 0 && id < _high && _alive[id];

        public ref T this[int id]
        {
            get
            {
                if (!IsAlive(id))
                {
                    throw new KeyNotFoundException(FormattableString.Invariant($"Handle {id} is not alive."));
                }
                return ref _items[id];
            }
        }

        public void Clear()
        {
            Array.Clear(_items, 0, _high);
            Array.Clear(_alive, 0, _high);
            _free.Clear();
            _high = 0;
            Count = 0;
        }
    }
}
