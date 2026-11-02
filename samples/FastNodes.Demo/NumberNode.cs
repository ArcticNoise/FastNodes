using System.Windows;

namespace FastNodes.Demo
{
    public sealed class NumberNode : NodeViewModel
    {
        private double _value;
        public NumberNode(string title, Point p, double value) : base(title, p) { _value = value; Output = Out("Value", EPortType.Number); }
        public double Value { get => _value; set => Set(ref _value, value); }
        public SocketViewModel Output { get; }
    }
}
