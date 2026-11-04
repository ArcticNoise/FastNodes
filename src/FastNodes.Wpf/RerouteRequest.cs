using System.Windows;

namespace FastNodes
{
    /// <summary>
    /// Parameter of <see cref="NodeGraphView.InsertRerouteCommand"/>: split <see cref="Connection"/> at <see cref="WorldPoint"/>.
    /// <c>Execute</c> should add an <see cref="IRerouteNode"/> there, remove the connection and add Source→pin and pin→Target.
    /// </summary>
    public sealed class RerouteRequest
    {
        public RerouteRequest(object connection, object source, object target, object? sourceNode, object? targetNode, Point worldPoint)
        {
            Connection = connection;
            Source = source;
            Target = target;
            SourceNode = sourceNode;
            TargetNode = targetNode;
            WorldPoint = worldPoint;
        }

        /// <summary>The connection item being split.</summary>
        public object Connection { get; }

        /// <summary>Item of its output socket.</summary>
        public object Source { get; }

        /// <summary>Item of its input socket.</summary>
        public object Target { get; }

        public object? SourceNode { get; }

        public object? TargetNode { get; }

        /// <summary>Where the pin goes, in world coordinates; center the pin on it.</summary>
        public Point WorldPoint { get; }
    }
}
