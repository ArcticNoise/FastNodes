namespace FastNodes.Core
{
    /// <summary>
    /// One connection as <see cref="SubgraphPlanner"/> sees it: an output socket item feeding an input socket item, and the
    /// connection item when the link already exists (null for a link a plan asks the view model to create).
    /// </summary>
    public readonly struct GraphLink
    {
        public GraphLink(object source, object target, object? item = null)
        {
            Source = source;
            Target = target;
            Item = item;
        }

        /// <summary>The output socket item.</summary>
        public object Source { get; }

        /// <summary>The input socket item.</summary>
        public object Target { get; }

        /// <summary>The connection item, or null for a link to create.</summary>
        public object? Item { get; }
    }
}
