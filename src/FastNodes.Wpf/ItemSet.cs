using System.Collections;
using System.Collections.Generic;

namespace FastNodes
{
    /// <summary>The items a source last held, so a reset can be turned into item-level adds and removes.</summary>
    internal sealed class ItemSet
    {
        private HashSet<object> _items = new HashSet<object>(RefComparer.Instance);

        public bool Add(object? item) => item != null && _items.Add(item);

        public bool Remove(object? item) => item != null && _items.Remove(item);

        public bool Contains(object item) => _items.Contains(item);

        /// <summary>Replaces the set with <paramref name="source"/>'s items and returns what left and what joined.</summary>
        public void Reset(IEnumerable? source, List<object> removed, List<object> added)
        {
            var next = new HashSet<object>(RefComparer.Instance);
            if (source != null)
            {
                foreach (var item in source)
                {
                    if (item != null && next.Add(item) && !_items.Contains(item))
                    {
                        added.Add(item);
                    }
                }
            }
            foreach (var item in _items)
            {
                if (!next.Contains(item))
                {
                    removed.Add(item);
                }
            }
            _items = next;
        }
    }
}
