using System.Windows;

namespace FastNodes.Demo
{
    public sealed class OutputNode : NodeViewModel
    {
        public OutputNode(Point p) : base("Output", p) { Value = In("Value", EPortType.Number); Color = In("Color", EPortType.Color); Label = In("Label", EPortType.Text); }
        public SocketViewModel Value { get; }
        public SocketViewModel Color { get; }
        public SocketViewModel Label { get; }
    }
}
