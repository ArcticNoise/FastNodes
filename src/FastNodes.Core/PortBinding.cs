namespace FastNodes.Core
{
    /// <summary>
    /// One boundary socket of a subgraph: <see cref="Outer"/> is the socket on the meganode in the parent graph and
    /// <see cref="Inner"/> is the single socket of its boundary node inside. A subgraph input (<see cref="Direction"/> is
    /// <see cref="ESocketDirection.Input"/>) has an input socket outside and an output socket inside; an output the reverse.
    /// </summary>
    public readonly struct PortBinding
    {
        public PortBinding(object outer, object inner, ESocketDirection direction)
        {
            Outer = outer;
            Inner = inner;
            Direction = direction;
        }

        /// <summary>The meganode's socket item in the parent graph.</summary>
        public object Outer { get; }

        /// <summary>The boundary node's socket item inside the subgraph.</summary>
        public object Inner { get; }

        /// <summary>Input or Output, as the meganode sees it from outside.</summary>
        public ESocketDirection Direction { get; }
    }
}
