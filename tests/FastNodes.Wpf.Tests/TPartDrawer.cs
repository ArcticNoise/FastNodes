using System.Windows.Media;
using FastNodes.Core;

namespace FastNodes.Wpf.Tests
{
    /// <summary>Draws like <see cref="TNodeDrawer"/> except the nodes in <see cref="Live"/>, which get templated containers.</summary>
    public sealed class TPartDrawer : INodeDrawer
    {
        private readonly TNodeDrawer _inner = new TNodeDrawer();
        public readonly HashSet<object> Live = new HashSet<object>();

        public NodeLayout? Describe(object item) => Live.Contains(item) ? null : _inner.Describe(item);

        public void Draw(DrawingContext dc, object item, NodeDrawContext context) => _inner.Draw(dc, item, context);
    }
}
