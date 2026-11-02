using System.Windows.Media;

namespace FastNodes.Demo
{
    public sealed class ConnectionViewModel
    {
        public ConnectionViewModel(SocketViewModel source, SocketViewModel target)
        {
            Source = source;
            Target = target;
        }

        public SocketViewModel Source { get; }
        public SocketViewModel Target { get; }
        public Brush Stroke => Source.Brush;
    }
}
