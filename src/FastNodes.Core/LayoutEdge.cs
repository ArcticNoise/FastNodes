namespace FastNodes.Core
{
    /// <summary>A directed edge for <see cref="LayeredLayout"/>: data flows from node <see cref="Source"/> to node <see cref="Target"/>.</summary>
    public readonly struct LayoutEdge
    {
        public LayoutEdge(int source, int target)
        {
            Source = source;
            Target = target;
        }

        /// <summary>Index of the upstream node.</summary>
        public int Source { get; }

        /// <summary>Index of the downstream node.</summary>
        public int Target { get; }
    }
}
