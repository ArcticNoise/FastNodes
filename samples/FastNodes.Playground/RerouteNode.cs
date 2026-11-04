using System.Windows;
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

        /// <summary>Body size in world units, matching the DataTemplate in MainWindow.xaml.</summary>
        public const double Width = 28;

        public const double Height = 16;

        private double _angle;

        /// <summary>Clockwise degrees; the template rotates around the body centre and the editor turns the sockets with it.</summary>
        public double Angle { get => _angle; set => Set(ref _angle, value); }

        public SocketViewModel Input { get; }

        public SocketViewModel Output { get; }
    }
}
