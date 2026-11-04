using System.Collections.ObjectModel;
using FastNodes.Demo;

namespace FastNodes.Playground
{
    /// <summary>One graph the editor can show: the top level or the inside of a <see cref="SubgraphNode"/>.</summary>
    public sealed class GraphLevel
    {
        public GraphLevel(ObservableCollection<NodeViewModel> nodes, ObservableCollection<ConnectionViewModel> connections, SubgraphNode? owner)
        {
            Nodes = nodes;
            Connections = connections;
            Owner = owner;
        }

        public ObservableCollection<NodeViewModel> Nodes { get; }

        public ObservableCollection<ConnectionViewModel> Connections { get; }

        public ObservableCollection<ZipTie> ZipTies { get; } = new ObservableCollection<ZipTie>();

        /// <summary>The subgraph this level is the inside of; null for the top level.</summary>
        public SubgraphNode? Owner { get; }
    }
}
