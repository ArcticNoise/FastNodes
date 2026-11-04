using System.Windows;
using FastNodes.Core;
using FastNodes.Demo;

namespace FastNodes.Playground
{
    /// <summary>A reroute pin: one input and one output of the wire's type, drawn as a mini node: input socket on the left edge, output on the right, the body drags it.</summary>
    public sealed class RerouteNode : NodeViewModel, IRerouteNode
    {
        public RerouteNode(EPortType type, Point position) : base("Reroute", position)
        {
            Input = In("", type);
            Output = Out("", type);
        }

        /// <summary>Pin size in world units: <see cref="RerouteGeometry"/>, shared by the template and the drawer.</summary>
        public const double Width = RerouteGeometry.Width;

        public const double Height = RerouteGeometry.Height;

        private double _angle;

        /// <summary>Clockwise degrees; the template rotates around the body centre and the editor turns the sockets with it.</summary>
        public double Angle { get => _angle; set => Set(ref _angle, value); }

        public SocketViewModel Input { get; }

        public SocketViewModel Output { get; }
    }
}
