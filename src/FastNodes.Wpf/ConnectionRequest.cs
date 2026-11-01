namespace FastNodes
{
    /// <summary>
    /// Parameter of <see cref="NodeGraphView.ConnectCommand"/>. Endpoints are oriented output to input.
    /// <c>CanExecute</c> is the consumer's connection rule; <c>Execute</c> should add a connection item to
    /// <see cref="NodeGraphView.ConnectionsSource"/>.
    /// </summary>
    public sealed class ConnectionRequest
    {
        public ConnectionRequest(object source, object target, object? sourceNode, object? targetNode)
        {
            Source = source;
            Target = target;
            SourceNode = sourceNode;
            TargetNode = targetNode;
        }

        /// <summary>Item (usually a socket view model) of the output socket.</summary>
        public object Source { get; }

        /// <summary>Item of the input socket.</summary>
        public object Target { get; }

        /// <summary>Node item that owns <see cref="Source"/>.</summary>
        public object? SourceNode { get; }

        /// <summary>Node item that owns <see cref="Target"/>.</summary>
        public object? TargetNode { get; }
    }

    /// <summary>Highlight state of a socket while a connection is being dragged.</summary>
    public enum SocketDropState
    {
        None,
        Allowed,
        Rejected,
    }
}
