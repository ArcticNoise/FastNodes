namespace FastNodes.Wpf.Tests
{
    /// <summary>Allows one link per input socket, the way a view model would.</summary>
    public sealed class TMaxLinks : IConnectionValidator
    {
        private readonly NodeGraphView _editor;

        public TMaxLinks(NodeGraphView editor)
        {
            _editor = editor;
        }

        public ConnectVerdict Validate(ConnectionRequest request) =>
            _editor.GetConnectionCount(request.Target) >= 1 ? ConnectVerdict.Reject("input already connected") : ConnectVerdict.Allow;
    }
}
