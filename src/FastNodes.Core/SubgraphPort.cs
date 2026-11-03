using System.Collections.Generic;

namespace FastNodes.Core
{
    /// <summary>
    /// A boundary socket a plan asks the view model to create. For an input, <see cref="Key"/> is the outside output that
    /// feeds it; for an output, <see cref="Key"/> is the inside output it carries out. The view model makes the meganode
    /// socket and the boundary node (named and typed after <see cref="Key"/>, say), then connects every socket in
    /// <see cref="Outer"/> to the meganode socket and every socket in <see cref="Inner"/> to the boundary node's socket.
    /// </summary>
    public sealed class SubgraphPort
    {
        public SubgraphPort(ESocketDirection direction, object key, IReadOnlyList<object> outer, IReadOnlyList<object> inner)
        {
            Direction = direction;
            Key = key;
            Outer = outer;
            Inner = inner;
        }

        /// <summary>Input or Output, as the meganode sees it from outside.</summary>
        public ESocketDirection Direction { get; }

        /// <summary>The socket the port stands for: the outside source of an input, the inside source of an output.</summary>
        public object Key { get; }

        /// <summary>Parent-graph sockets to connect to the meganode socket: the source of an input, the targets of an output.</summary>
        public IReadOnlyList<object> Outer { get; }

        /// <summary>Inside sockets to connect to the boundary node: the targets of an input, the source of an output.</summary>
        public IReadOnlyList<object> Inner { get; }
    }
}
