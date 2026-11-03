using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Windows;
using FastNodes.Core;
using FastNodes.Demo;

namespace FastNodes.Playground
{
    /// <summary>
    /// A meganode: its sockets are the boundary sockets of the graph inside. Inner node positions are kept in the world
    /// coordinates they had when they moved in; <see cref="Anchor"/> is the meganode position at that time, so moving the
    /// meganode moves its content along when it is expanded.
    /// </summary>
    public sealed class SubgraphNode : NodeViewModel
    {
        public SubgraphNode(string title, Point position) : base(title, position)
        {
            Anchor = position;
            Inner = new GraphLevel(new ObservableCollection<NodeViewModel>(), new ObservableCollection<ConnectionViewModel>(), this);
        }

        public GraphLevel Inner { get; }

        public List<PortBinding> Ports { get; } = new List<PortBinding>();

        public Point Anchor { get; }

        /// <summary>Inner node position to world position in the parent level.</summary>
        public Vector Offset => Position - Anchor;
    }
}
