using System.Collections.Generic;
using System.Windows;

namespace FastNodes
{
    /// <summary>
    /// Parameter of <see cref="NodeGraphView.InsertRerouteCommand"/>: split <see cref="Connection"/> at <see cref="WorldPoints"/>.
    /// <c>Execute</c> should add one <see cref="IRerouteNode"/> per point, remove the connection and chain
    /// Source→pin 1→…→pin n→Target. A double-click asks for one point; auto-layout can ask for several.
    /// </summary>
    public sealed class RerouteRequest
    {
        public RerouteRequest(object connection, object source, object target, object? sourceNode, object? targetNode, Point worldPoint)
            : this(connection, source, target, sourceNode, targetNode, new[] { worldPoint })
        {
        }

        public RerouteRequest(object connection, object source, object target, object? sourceNode, object? targetNode, IReadOnlyList<Point> worldPoints)
        {
            Connection = connection;
            Source = source;
            Target = target;
            SourceNode = sourceNode;
            TargetNode = targetNode;
            WorldPoints = worldPoints;
        }

        /// <summary>The connection item being split.</summary>
        public object Connection { get; }

        /// <summary>Item of its output socket.</summary>
        public object Source { get; }

        /// <summary>Item of its input socket.</summary>
        public object Target { get; }

        public object? SourceNode { get; }

        public object? TargetNode { get; }

        /// <summary>Where the first (or only) pin goes, in world coordinates; center the pin on it.</summary>
        public Point WorldPoint => WorldPoints[0];

        /// <summary>Pin centers in world coordinates, from source to target. Never empty.</summary>
        public IReadOnlyList<Point> WorldPoints { get; }
    }
}
