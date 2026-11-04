using System.Windows;
using FastNodes.Demo;

namespace FastNodes.Playground
{
    /// <summary>A reroute pin: one input and one output of the wire's type, drawn as a dot.</summary>
    public sealed class RerouteNode : NodeViewModel, IRerouteNode
    {
        public RerouteNode(EPortType type, Point position) : base("Reroute", position)
        {
            Input = In("", type);
            Output = Out("", type);
        }

        public SocketViewModel Input { get; }

        public SocketViewModel Output { get; }
    }
}
