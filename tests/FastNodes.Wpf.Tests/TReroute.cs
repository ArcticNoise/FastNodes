namespace FastNodes.Wpf.Tests
{
    public sealed class TReroute : TNode, IRerouteNode
    {
        private double _angle;

        public double Angle { get => _angle; set { _angle = value; Raise(); } }
    }
}
