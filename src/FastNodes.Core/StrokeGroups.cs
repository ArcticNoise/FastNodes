using System.Collections.Generic;

namespace FastNodes.Core
{
    /// <summary>
    /// Assigns drawn items to geometry groups by stroke key (a pen), in first-seen order. Batching puts every item with the same
    /// key in one group, so a layer with four stroke brushes draws four geometries. Without batching each item is its own group,
    /// which is the ablation for whether merged geometry is cheaper for the renderer.
    /// </summary>
    public sealed class StrokeGroups<TKey> where TKey : class
    {
        private readonly Dictionary<TKey, int> _byKey;
        private readonly List<TKey> _keys = new List<TKey>();

        public StrokeGroups(IEqualityComparer<TKey>? comparer = null)
        {
            _byKey = new Dictionary<TKey, int>(comparer ?? EqualityComparer<TKey>.Default);
        }

        /// <summary>One group per distinct key when true; one group per item when false.</summary>
        public bool Batch { get; set; } = true;

        public int Count => _keys.Count;

        public TKey KeyAt(int group) => _keys[group];

        public void Clear()
        {
            _byKey.Clear();
            _keys.Clear();
        }

        /// <summary>Group index for one more item stroked with <paramref name="key"/>. <paramref name="created"/> is true for a new group.</summary>
        public int Add(TKey key, out bool created)
        {
            if (Batch && _byKey.TryGetValue(key, out int g))
            {
                created = false;
                return g;
            }
            g = _keys.Count;
            _keys.Add(key);
            if (Batch)
            {
                _byKey[key] = g;
            }
            created = true;
            return g;
        }
    }
}
