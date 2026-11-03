using System.Windows;
using FastNodes.Demo;

namespace FastNodes.Playground
{
    /// <summary>
    /// The inside end of a subgraph socket: one socket of the opposite direction. A subgraph input shows up inside as a
    /// boundary node with one output, a subgraph output as one with one input.
    /// </summary>
    public sealed class BoundaryNode : NodeViewModel
    {
        public BoundaryNode(string name, EPortType type, bool isSubgraphInput, Point position) : base(name, position)
        {
            IsSubgraphInput = isSubgraphInput;
            Socket = new SocketViewModel(this, name, type, !isSubgraphInput);
            (isSubgraphInput ? Outputs : Inputs).Add(Socket);
        }

        public bool IsSubgraphInput { get; }

        public SocketViewModel Socket { get; }
    }
}
