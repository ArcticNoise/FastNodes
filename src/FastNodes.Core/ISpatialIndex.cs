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
}
